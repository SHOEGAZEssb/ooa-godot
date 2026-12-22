namespace Oracles;

// troy.s, INTERAC_TROY $ca. State 2 owns counter1 while the script is suspended.
internal sealed class SeasonsTroyRoomEntity : NativeNpcRoomEntity, ISeasonsPaletteUpdate
{
    internal const int Reward = 0x43, State = 0x44, Counter = 0x46, Cursor = 0x78, Corner = 0x79,
        GameResult = 0x7a, Hidden = 0x7b, Playing = 2;
    internal const int Frames = 0xccf7, Seconds = 0xccf8, Minutes = 0xccf9;
    private const int RefillFrames = 180, Capacity = 4, TimeoutBcd = 0x30;
    internal const int SecondsSubstitution = 0xcbaa;
    private readonly SeasonsGameplaySession _session;
    private readonly SeasonsTalkNpcDatabase _data;
    private readonly NativeObjectInstruction _source;
    private readonly CommonRoomEntityFactory _factory;
    private bool _fading;

    internal SeasonsTroyRoomEntity(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data,
        NativeObjectInstruction source, OracleRoomData room, CommonRoomEntityFactory factory)
        : base(data.Create(source, room, session.World.SpritePalettes), session.Memory, session.Link,
            index => data.Animation(source.Id, index), data.Text)
    { _session = session; _data = data; _source = source; _factory = factory; }

    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (!_data.ShouldShow(Npc.Record, _session.Save, _session.Memory)) { Delete(); return false; }
        var inventory = _session.Inventory;
        WriteByte(Reward, inventory.HasTreasure(TreasureId.Sword) && inventory.SwordLevel < 3 ? inventory.SwordLevel - 1 : 1);
        SetHighTextIndex(SeasonsTalkNpcDatabase.LinkedSecretPage);
        var program = _session.Save.HasGlobalFlag(SeasonsGlobalFlag.DoneClockShopSecret) ? "troyScript_doneSecret" :
            _session.Save.HasGlobalFlag(SeasonsGlobalFlag.BeganClockShopSecret) ? "troyScript_beganSecret" : "troyScript_beginningSecret";
        Script = new SeasonsTroyScriptHost(this, _session, _data, _data.Program(program));
        Npc.SetScriptVisible(true);
        SetAnimation(2);
        Npc.AnimateAsNpcOneUpdate(frame.Player);
        return false;
    }

    protected override void AdvanceNpc(RoomEntityFrame frame)
    {
        if (ReadByte(Hidden) == 0) base.AdvanceNpc(frame);
    }

    public override bool BlocksLink(Vector2 center) => ReadByte(Hidden) == 0 && base.BlocksLink(center);

    internal void StartGame()
    {
        for (int address = Frames; address <= Minutes; address++) _session.Memory.SetWramByte(address, 0);
        WriteByte(Cursor, 0);
        WriteByte(Counter, 1);
        _session.Entities.ClearPhysicalPlayerItems();
        _session.Link.PutOnGroundForScript();
    }

    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (ReadByte(State) != Playing) return false;
        var memory = _session.Memory;
        // func_79df counts packed BCD frames and seconds. The game ends before the first minute.
        if (Tick(Frames)) Tick(Seconds);
        WriteByte(Counter, ReadByte(Counter) - 1);
        var waves = _data.NativeTable("troy-waves");
        if (ReadByte(Counter) == 0)
        {
            WriteByte(Counter, RefillFrames);
            Refill(waves);
        }

        bool timeout = memory.ReadWramByte(Seconds) == TimeoutBcd && memory.ReadWramByte(Minutes) == 0;
        if (!timeout && (ReadByte(Cursor) != waves.Length || _session.Entities.RoomEnemyCount != 0)) return true;
        WriteByte(GameResult, timeout ? 1 : 0);
        WriteByte(State, 1);
        memory.SetWramByte(SecondsSubstitution, memory.ReadWramByte(Seconds));
        memory.SetWramByte(SecondsSubstitution + 1, 0);
        memory.SetField("wTextNumberSubstitution", memory.ReadWramByte(Minutes));
        memory.SetField("wTextNumberSubstitution", 0, 1);
        ((SeasonsTroyScriptHost)Script!).FinishGame();
        return true;

        bool Tick(int address)
        {
            int value = memory.ReadWramByte(address) + 1;
            if ((value & 15) == 10) value += 6;
            memory.SetWramByte(address, (byte)(value == 0x60 ? 0 : value));
            return value == 0x60;
        }
    }

    private void Refill(byte[] waves)
    {
        var entities = _session.Entities;
        int missing = Capacity - entities.RoomEnemyCount;
        if (missing == 0) return;
        var enemies = _data.NativeTable("troy-enemies");
        var positions = _data.NativeTable("troy-positions");
        WriteByte(Corner, entities.Random.Next().Value & (Capacity - 1));
        while (missing-- > 0 && ReadByte(Cursor) < waves.Length)
        {
            int index = waves[ReadByte(Cursor)] * 2;
            WriteByte(Cursor, ReadByte(Cursor) + 1); // func_7a49 can fail after consuming the entry.
            int id = enemies[index], subId = enemies[index + 1];
            int corner = (ReadByte(Corner) + 1) & (Capacity - 1);
            Vector2 point = new(positions[corner * 2 + 1], positions[corner * 2]);
            if (entities.TryAllocateEnemy(slot => _factory.CreateNativeEnemy(
                new(entities.AssetRoot, id, subId, ObjectCollisionDatabase.For(entities.AssetRoot).EnemyMode(id),
                    0, 0, "troy.s:table_7a76"), _session.Room, point, $"TroyEnemy_{slot}")) is null) continue;
            WriteByte(Corner, corner);
            if (id != EnemyId.Rope) entities.TryCreatePuzzlePuff(point);
        }
    }

    internal void CreateSparkle() => _session.Entities.TryAllocateInteraction(() =>
        new SeasonsTempleSparkleRoomEntity(_session, _data, _source with { Id = 0x84, SubId = 0 }, _session.Room));

    internal void Fade(bool fadeOut, int delay = 1)
    {
        _session.Transitions.BeginNativeWhiteFade(fadeOut, delay);
        _fading = true;
    }

    void ISeasonsPaletteUpdate.AdvancePaletteBeforeObjects()
    {
        if (!_fading) return;
        if (_session.Transitions.NativePaletteFadeActive) _session.Transitions.AdvanceNativeWhiteFade();
        else _fading = false;
    }

    public override void ReleaseNativeInteractionSlot()
    {
        if (_fading) _session.Transitions.CancelNativeWhiteFade(clearPresentation: true);
        base.ReleaseNativeInteractionSlot();
    }
}
