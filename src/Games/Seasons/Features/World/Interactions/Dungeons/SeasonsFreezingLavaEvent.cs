namespace Oracles;

// INTERAC $69: the lower-floor lava face and its falling ice own distinct
// physical slots; the controller freezes both imported tile lists in order.
internal sealed class SeasonsFreezingLavaEvent : NativeNpcRoomEntity, ISeasonsPaletteUpdate
{
    private const int Signal = 0xcfc0, ReturnPosition = 0xcfd0;
    private static readonly Lazy<(int Upper, byte[] Tiles)[]> Profiles = new(() =>
        GeneratedTable.Load(SeasonsGameContent.AssetRoot + "objects/d8_freezing_lava.tsv",
            new("D8 lava freeze paths", GeneratedTableKeySemantics.Unique,
                ["variant", "upper-room", "positions", "source"], ["variant"], headerRequired:true))
            .Rows.OrderBy(r => r.UnsignedDecimal(0)).Select(r => (r.HexByte(1), Convert.FromHexString(r.RequiredString(2)))).ToArray());
    private readonly SeasonsGameplaySession _session;
    private readonly SeasonsTalkNpcDatabase _npcs;
    private readonly NativeObjectInstruction _source;
    private readonly OracleRoomData _room;
    private bool _fadeOwned;
    private int _variant, _tileIndex;
    private SeasonsFreezingLavaEvent? _shadow;
    protected override bool Initialized
    {
        get => _source.SubId == 4 ? Npc.NativeState is not null : base.Initialized;
        set { if (_source.SubId != 4) base.Initialized = value; }
    }
    public override bool UpdatesDuringDialogue => true;
    public override bool UpdatesDuringRoomEntityFreeze => true;

    internal SeasonsFreezingLavaEvent(SeasonsGameplaySession session, SeasonsTalkNpcDatabase npcs,
        NativeObjectInstruction source, OracleRoomData room)
        : base(source.SubId is 0 or 4 ? NpcCharacter.CreateLogicOnly(room, source) :
            npcs.Create(source, room, session.World.SpritePalettes), session.Memory, session.Link,
            index => npcs.Animation(0x69, index), npcs.Text)
    {
        _session = session; _npcs = npcs; _source = source; _room = room;
        Npc.SetBlocksLink(false); Npc.SetScriptVisible(false);
        if (source.SubId is >= 1 and <= 3)
        {
            InitializationGraphics = () => InteractionGraphicsHeaders.For(room.AssetRoot).Get(0x69, source.SubId);
            InitializationGraphicsOnlyOnRoomArrival = false;
        }
    }

    private void Show(int flags)
    {
        WriteByte(0x5a, flags);
        Npc.SetFixedDrawPriority(ObjectDrawPriority.FromVisible(flags));
        Npc.SetScriptVisible(true);
    }
    private SeasonsFreezingLavaEvent? Spawn(int sub, Vector2 position) =>
        _session.Entities.TryAllocateInteraction(() => new SeasonsFreezingLavaEvent(_session, _npcs,
            _source.FreshInteraction(0x69, sub, (int)position.Y, (int)position.X), _room));
    private void BeginFlash()
    {
        _session.Transitions.BeginNativeWhiteFade(true, speed:3);
        _fadeOwned = true;
    }
    void ISeasonsPaletteUpdate.AdvancePaletteBeforeObjects()
    {
        if (_fadeOwned && _session.Transitions.NativePaletteFadeActive) _session.Transitions.AdvanceNativeWhiteFade();
    }
    private bool PaletteBusy => _session.Transitions.NativePaletteFadeActive || _session.Memory.ReadField("wPaletteThread_mode") != 0;
    private bool Tick(int offset) { WriteByte(offset, ReadByte(offset) - 1); return ReadByte(offset) == 0; }
    private void Shake() => _session.Entities.BeginScreenShake(60);
    private void SetTile(byte position, byte tile) => _session.Entities.TryWriteQueuedRoomTile(_session.Rooms, position, tile);
    private void ClearEnemies()
    {
        for (int i = 0; i < EnemySlotPool.Capacity; i++)
            if (_session.Entities.EnemySlots.At(i) is { } enemy) _session.Entities.RetireEntity(enemy);
    }
    private bool WaitForPaletteAndSpawn()
    {
        ClearEnemies();
        if (PaletteBusy) { Initialized = false; return false; }
        WriteByte(0x44, 1); WriteByte(0x45, 0);
        var p = OracleRoomData.MetatileCenter(_source.Y);
        if (Spawn(1, p) is null) Delete();
        return false;
    }

    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        switch (_source.SubId)
        {
            case 0:
                if (ReadByte(0x45) == 0)
                {
                    _variant = _source.X;
                    if (_variant >= Profiles.Value.Length) throw new InvalidOperationException("D8 lava profile is invalid.");
                    if (_session.Save.HasRoomFlag(_room.Group, _room.Id, 0x40) ||
                        !_session.Save.HasRoomFlag(_room.Group, Profiles.Value[_variant].Upper, 0x40))
                    { Delete(); return false; }
                    WriteByte(0x43, _variant); WriteByte(0x45, 1);
                    _session.Save.SetRoomFlag(_room.Group, _room.Id, 0x40);
                    _session.Sound.PlaySound(0xf0); _session.Sound.SetNativeActiveMusic(0xff);
                    _session.Memory.SetField("wDisabledObjects", 0x80);
                }
                return WaitForPaletteAndSpawn();
            case 1:
                SetAnimation(0);
                // objectGetZAboveScreen clamps the signed result to at least -128.
                int z = (-8 - (int)_session.Transitions.WorldToGameplayScreen(Npc.Position).Y) & 255;
                SetZHigh(z >= 0x80 ? z : 0x80);
                Show(0xc0);
                _shadow = Spawn(2, Npc.Position);
                if (_shadow is not null)
                {
                    _shadow.SetZHigh(ReadByte(0x4f));
                    WriteByte(0x59, 0xd0 + _session.Entities.InteractionSlots.RequireIndex(_shadow));
                }
                return false;
            case 2: SetAnimation(1); Show(0x83); break;
            case 3: SetAnimation(2); Show(0x83); _session.Sound.PlaySound(0x5c); break;
            case 4: break;
        }
        return true;
    }

    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        switch (_source.SubId)
        {
            case 0: AdvanceController(); break;
            case 1:
                if (_shadow is not null && !_shadow.Finished)
                    for (int offset = 0x4a; offset <= 0x4f; offset++) _shadow.WriteByte(offset, ReadByte(offset));
                if (!AdvanceScriptedJump(8)) break;
                if (Spawn(3, Npc.Position) is not null) _session.Memory.SetWramByte(Signal, 1);
                Delete(); break;
            case 2:
                if (_session.Memory.ReadWramByte(Signal) != 0) Delete();
                else Npc.AdvanceAnimationUpdates(1);
                break;
            case 3:
                Npc.AdvanceAnimationUpdates(1);
                if (Npc.CurrentAnimationParameter != 0xff) break;
                _session.Memory.SetWramByte(Signal, 0xff);
                SetTile((byte)_room.GetPackedPosition(Npc.Position), 0xd5);
                Delete(); break;
            case 4:
                if (PaletteBusy || !Tick(0x46)) break;
                WriteByte(0x46, 8);
                if (AdvanceTile(0xd7)) break;
                var target = _session.Rooms.DungeonMaps.DungeonStairDestination(_session.Rooms.CurrentDungeonIndex, _room.Id, 1);
                _session.Save.SetRoomFlag(_room.Group, _room.Id, 0x10, false);
                _session.Memory.SetField("wDisabledObjects", 0); _session.Memory.SetField("wMenuDisabled", 0);
                _session.Transitions.RequestNativeFadeOutWarp(new(_room.Group, _room.Id, 0, 0, 0, _room.Group,
                    target.Room, _session.Memory.ReadWramByte(ReturnPosition), 0, 0, DirectFadeOut:true,
                    NativeSource:"swordShieldMazeFreezingLavaEvent.s:func_5a0a"));
                Delete(); break;
        }
        return true;
    }
    private bool AdvanceTile(byte tile)
    {
        var tiles = Profiles.Value[_variant].Tiles;
        if (_tileIndex == tiles.Length) return false;
        SetTile(tiles[_tileIndex++], tile);
        return true;
    }
    private void AdvanceController()
    {
        switch (ReadByte(0x44))
        {
            case 1:
                if (_session.Memory.ReadWramByte(Signal) != 0xff) return;
                WriteByte(0x44, 2); WriteByte(0x46, 20); WriteByte(0x47, 3); BeginFlash();
                goto case 2;
            case 2:
                Shake();
                if (!Tick(0x46)) return;
                WriteByte(0x46, 20);
                if (!Tick(0x47)) { BeginFlash(); return; }
                WriteByte(0x44, 3);
                _session.Transitions.CancelNativeWhiteFade(clearPresentation:true); _fadeOwned = false;
                if (Spawn(4, Npc.Position) is { } child)
                {
                    child._variant = _variant;
                    child.WriteByte(0x46, 0x84);
                }
                goto case 3;
            case 3:
                Shake();
                if (PaletteBusy || !Tick(0x46)) return;
                WriteByte(0x46, 8);
                _session.Sound.PlaySound(0x7a);
                if (!AdvanceTile(0xd6)) Delete();
                return;
        }
    }
    public override void ReleaseNativeInteractionSlot()
    {
        if (_fadeOwned) _session.Transitions.CancelNativeWhiteFade(clearPresentation:true);
        base.ReleaseNativeInteractionSlot();
    }
    protected override void AdvanceNpc(RoomEntityFrame frame) { }
}
