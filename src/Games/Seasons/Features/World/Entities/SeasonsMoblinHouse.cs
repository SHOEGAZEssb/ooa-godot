using static Oracles.SeasonsInteractionId;

namespace Oracles;

// $9b inside and $9a:$02 outside share func_5a82 and the death handoff.
internal sealed class SeasonsMoblinHouse : NativeNpcRoomEntity, ISeasonsPaletteUpdate
{
    internal const int ExteriorRoom = 0x6f;
    private const int InteriorGroup = 3, InteriorRoom = 0xaa;
    internal const string Armed = "wcdd7", HouseSignal = "wTmpcfc0.genericCutscene.cfd0",
        Departures = "wTmpcfc0.genericCutscene.cfd1";
    internal const byte Exploding = 1, Trap = 2, Dismiss = 0xff, DamageMask = 0xc0, Repeat = 0x80;
    private const byte First = 0x40, RepairBit = 2;
    private const int Delay = 0x46, Index = 0x47, Timer = 0x70, Phase = 0x45;
    private const int DeathDelay = 30, RowSize = 4;
    private readonly SeasonsGameplaySession _session;
    private readonly SeasonsTalkNpcDatabase _data;
    private readonly OracleRoomData _room;
    private readonly NativeObjectInstruction _source;
    private OracleRuntimeState Memory => _session.Memory;
    private bool Interior => _source.Id == MoblinHouseInterior;

    internal SeasonsMoblinHouse(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data, OracleRoomData room,
        NativeObjectInstruction source)
        : base(data.CreateUninitializedActor(source, room, session.World.SpritePalettes), session.Memory, session.Link,
            index => data.Animation(source.Id, index), data.Text)
    {
        _session = session;
        _data = data;
        _room = room;
        _source = source;
        Npc.SetScriptVisible(false);
        Npc.SetBlocksLink(false);
    }

    internal static bool RepairDue(OracleSaveData save, OracleRuntimeState memory) =>
        save.HasRoomFlag(0, ExteriorRoom, DamageMask) && (memory.ReadField("wSeedTreeRefilledBitset") & RepairBit) != 0;

    internal static void ApplyLayout(OracleRoomData room, OracleSaveData save, OracleRuntimeState memory, long tick)
    {
        if (!save.HasRoomFlag(0, ExteriorRoom, DamageMask)) return;
        var tiles = SeasonsTalkNpcDatabase.HouseLayout(RepairDue(save, memory) ||
            save.HasGlobalFlag(SeasonsGlobalFlag.MoblinHouseRepaired));
        const int width = 3, topLeft = 0x36;
        for (int i = 0; i < tiles.Length; i++)
            room.SetPositionTileAndCollision(OracleRoomData.MetatileCenter(topLeft + (i / width << 4) + i % width),
                tiles[i], null, tick);
    }

    private void AdvanceDamage()
    {
        var save = _session.Save;
        int flags = save.GetRoomFlags(_room.Group, _room.Id);
        byte next = (byte)((flags & First) == 0 ? flags | First : (flags & ~First) | Repeat);
        // func_5b65 copies the entire byte, including unrelated room flags.
        save.AddRoomFlagByte(0, ExteriorRoom, next - save.GetRoomFlags(0, ExteriorRoom));
        save.AddRoomFlagByte(InteriorGroup, InteriorRoom, next - save.GetRoomFlags(InteriorGroup, InteriorRoom));
    }

    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (Interior)
        {
            Memory.SetField(HouseSignal, 0);
            Memory.SetField(Departures, 0);
            return true;
        }
        var save = _session.Save;
        if (!save.HasGlobalFlag(SeasonsGlobalFlag.MoblinsKeepDestroyed) || Memory.ReadField(Armed) == 0)
        {
            Delete();
            return false;
        }
        Memory.SetField(Armed, 0);
        bool trapped = save.HasRoomFlag(0, ExteriorRoom, Repeat);
        save.SetGlobalFlag(SeasonsGlobalFlag.MoblinHouseRepaired, trapped);
        if (trapped)
        {
            Memory.SetWramByte(0xd100, 0);
            Memory.SetWramByte(0xd11a, 0);
            SpawnMoblins("house-trap");
            WriteByte(0x42, 3);
        }
        else AdvanceDamage();
        WriteByte(Timer, trapped ? 185 : 180);
        LockObjects(1);
        WriteByte(Delay, 90);
        return false;
    }

    private void LockObjects(byte value)
    {
        Memory.SetField("wDisabledObjects", value);
        Memory.SetField("wMenuDisabled", value);
    }

    private void SpawnMoblins(string name)
    {
        var rows = _data.NativeTable(name);
        for (int i = 0; i < rows.Length; i += RowSize)
        {
            var source = _source with { Id = rows[i], SubId = rows[i + 1], Y = rows[i + 2], X = rows[i + 3] };
            var actor = _session.Entities.TryAllocateInteraction(() => new SeasonsHouseMoblin(_session, _data, _room, source));
            if (actor is null) break;
            actor.WriteByte(Delay, 10);
        }
    }

    private bool Tick(int offset)
    {
        WriteByte(offset, (ReadByte(offset) - 1) & 0xff);
        return ReadByte(offset) == 0;
    }

    private bool ExplosionsDone()
    {
        if (!Tick(Delay)) return false;
        var rows = _data.NativeTable(Interior ? "house-inside" : "house-outside");
        int i = ReadByte(Index) * RowSize;
        WriteByte(Delay, rows[i]);
        if (rows[i] == 0xff) return true;
        WriteByte(Index, ReadByte(Index) + 1);
        var source = _source with { Id = MoblinHouseExplosion, SubId = 0, Var03 = rows[i + 1], Y = rows[i + 2], X = rows[i + 3] };
        if (_session.Entities.TryAllocateInteraction(() => new Blast(_session, _data, _room, source)) is not null)
        {
            _session.Sound.PlaySound(SoundId.SndExplosion);
            _session.Entities.BeginScreenShake(8);
        }
        return false;
    }

    protected override void AdvanceNpc(RoomEntityFrame frame)
    {
        if (Interior) { AdvanceInterior(); return; }
        if (ReadByte(Phase) == 0)
        {
            if ((Memory.ReadField("wScrollMode") & 1) != 0) WriteByte(Phase, 1);
            return;
        }
        if (ReadByte(0x42) == 2)
        {
            if (ReadByte(Phase) == 1 && Tick(Timer))
            {
                WriteByte(Phase, 2);
                SpawnMoblins("house-escape");
            }
            if (!ExplosionsDone()) return;
            Memory.SetField("wSeedTreeRefilledBitset", (byte)(Memory.ReadField("wSeedTreeRefilledBitset") & ~RepairBit));
            LockObjects(0);
            Delete();
            return;
        }
        switch (ReadByte(Phase))
        {
            case 1:
                if (Tick(Timer))
                {
                    WriteByte(Phase, 2);
                    _session.Transitions.BeginNativeWhiteFade(true);
                }
                ExplosionsDone();
                break;
            case 2:
                if (_session.Transitions.NativePaletteFadeActive) return;
                Memory.SetField(HouseSignal, Dismiss);
                _session.Transitions.FlashMoblinHouse(false);
                _session.RoomView.SetBackgroundFade(Colors.White, 1);
                _session.Hud.HideStatusBar();
                PrepareDeath();
                break;
            case 3: FinishDeath(); break;
        }
    }

    void ISeasonsPaletteUpdate.AdvancePaletteBeforeObjects()
    {
        if (!Interior && ReadByte(0x42) == 3 && ReadByte(Phase) == 2 && _session.Transitions.NativePaletteFadeActive)
            _session.Transitions.AdvanceNativeWhiteFade();
    }

    private void AdvanceInterior()
    {
        if (Memory.ReadField(HouseSignal) == Trap)
        {
            if (Memory.ReadField(Departures) != 3) return;
            Memory.SetField("wMenuDisabled", 3);
            _session.Transitions.RequestNativeFadeOutWarp(new(_room.Group, _room.Id, _room.GetPackedPosition(_session.Link.Position),
                0, WarpSourceTransition.LeaveScreen, 0, ExteriorRoom, 0x55, 0, WarpDestinationTransition.Invisible,
                DirectFadeOut: true, NativeSource: _source.Source));
            Delete();
            return;
        }
        switch (ReadByte(Phase))
        {
            case 0:
                if (Memory.ReadField(HouseSignal) == 0) return;
                Memory.SetField("wTmpcbb3", 0);
                Memory.SetField("wTmpcbba", 0xff);
                WriteByte(Phase, 1);
                break;
            case 1:
                int frame = Memory.ReadField("wTmpcbb3") + 1;
                Memory.SetField("wTmpcbb3", (byte)frame);
                var flash = _data.NativeTable("house-flash");
                int step = Array.FindIndex(flash, limit => limit >= frame);
                if (flash[step] != 0xff)
                {
                    Memory.SetField("wTmpcbba", (byte)(step & 1));
                    _session.Transitions.FlashMoblinHouse((step & 1) == 0);
                    return;
                }
                Memory.SetField(HouseSignal, Dismiss);
                _session.Hud.HideStatusBar();
                _session.Link.ClearNativeItemParents();
                _session.Link.Visible = false;
                _session.Transitions.FlashMoblinHouse(false);
                _session.RoomView.SetBackgroundFade(Colors.White, 1);
                WriteByte(Phase, 2);
                WriteByte(Delay, DeathDelay);
                break;
            case 2:
                if (ExplosionsDone()) PrepareDeath();
                break;
            case 3: FinishDeath(); break;
        }
    }

    private void PrepareDeath()
    {
        WriteByte(Phase, 3);
        WriteByte(Delay, DeathDelay);
        var link = _session.Link;
        link.SetScriptedCoordinateHigh(false, 0x40);
        link.SetScriptedCoordinateHigh(true, 0x50);
        link.Visible = true;
        link.Face(Vector2I.Down);
        link.RequestNativeState08Control(this);
        DeathRespawnPresets.Load(_session.Save, 2);
    }

    private void FinishDeath()
    {
        if (!Tick(Delay)) return;
        if (Interior)
        {
            _session.Save.SetGlobalFlag(SeasonsGlobalFlag.MoblinHouseRepaired, false);
            AdvanceDamage();
        }
        Memory.SetField("wLinkForceState", 3);
        _session.Inventory.SetScriptedHealth(0);
        Delete();
    }

    private sealed class Blast(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data, OracleRoomData room,
        NativeObjectInstruction source)
        : NativeNpcRoomEntity(data.Create(source, room, session.World.SpritePalettes), session.Memory, session.Link,
            index => data.Animation(source.Id, index), data.Text)
    {
        protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
        {
            if (!session.Save.HasGlobalFlag(SeasonsGlobalFlag.MoblinsKeepDestroyed)) { Delete(); return false; }
            Npc.SetBlocksLink(false);
            Npc.SetScriptVisible(true);
            Npc.SetFixedDrawPriority(ObjectDrawPriority.FromVisible(0x82));
            return false;
        }

        protected override void AdvanceNpc(RoomEntityFrame frame)
        {
            if (source.SubId == 1)
            {
                Move(ReadByte(0x50), ReadByte(0x49));
                if (AdvanceScriptedJump(0x28)) Delete();
                return;
            }
            Npc.AdvanceAnimationUpdates(1);
            int marker = Npc.ConsumeAnimationParameter();
            if (marker == 0xff) { Delete(); return; }
            if (marker == 0 || source.Var03 == 0) return;
            var tiles = data.NativeTable("house-tiles");
            int offset = 0;
            for (int row = 1; row < source.Var03; row++) offset += 1 + tiles[offset] * 2;
            int count = tiles[offset++];
            for (int tile = 0; tile < count; tile++)
                if (session.Rooms.TrySetTile(tiles[offset++], tiles[offset++])) session.Entities.OnRoomTileChanged();
            int angle = (session.Random.Next().Value & 3) + 2;
            var speeds = data.NativeTable("house-speeds");
            // $9a:$00 loads BC=$fe80 for objectSetSpeedZ. That routine replaces H with D,
            // so the position copy targets the blast itself. DEC B then leaves $fd
            // on every pass. Only slot exhaustion ends the loop.
            while (true)
            {
                var debris = session.Entities.TryAllocateInteraction(() =>
                    new Blast(session, data, room, source with { SubId = 1, Var03 = 0, X = 0, Y = 0 }));
                if (debris is null) return;
                debris.WriteByte(0x49, angle);
                debris.WriteByte(0x50, speeds[session.Random.Next().Value & 3]);
                SetSpeedZ(-0x180);
                angle = (0xfd * 8 + 0x80) & ObjectAngle.Mask;
            }
        }
    }
}
