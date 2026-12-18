namespace Oracles;

// moblinKeepScenes.s $ab:$00 checks the approach once, then waits for script contact.
internal sealed class SeasonsMoblinKeepEntrance : NativeNpcRoomEntity
{
    private const byte MinimumEntryX = 0x3d, TextGroup = 0x3f;
    private readonly SeasonsGameplaySession _session;
    private readonly SeasonsTalkNpcDatabase _data;
    private readonly OracleRoomData _room;
    private readonly NativeObjectInstruction _source;

    internal SeasonsMoblinKeepEntrance(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data,
        OracleRoomData room, NativeObjectInstruction source)
        : base(data.CreateUninitializedActor(source, room, session.World.SpritePalettes), session.Memory, session.Link,
            index => data.Animation(source.Id, index), data.Text)
    {
        _session = session;
        _data = data;
        _room = room;
        _source = source;
        Npc.SetScriptVisible(false);
    }

    // setcollisionradii defines a trigger area. Only the spawned king prevents passing.
    public override bool BlocksLink(Vector2 center) => false;

    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        var memory = _session.Memory;
        var position = CompanionRuntimeState.ControlsLink(memory) ? CompanionRuntimeState.Read(memory).Position : frame.Player.Position;
        if (_session.Save.HasGlobalFlag(SeasonsGlobalFlag.MoblinsKeepDestroyed) ||
            OracleObjectPosition.HighByte(position.X) < MinimumEntryX)
        {
            Delete();
            return false;
        }
        // the controller never calls interactionInitGraphics. Its script supplies both radii.
        Npc.SetCollisionRadii(0, 0);
        WriteByte(0x73, TextGroup);
        WriteByte(0x70, TextGroup | 0x80);
        Script = new SeasonsTalkNpcScriptHost(this, _session, _data, _data.Program(_source.Id, _source.SubId, 0));

        // the toll script still runs when getFreeInteractionSlot fails.
        var spawn = _data.NativeTable("keep-king");
        var child = _source with { Id = SeasonsInteractionId.KingMoblin, SubId = spawn[0], Y = spawn[1], X = spawn[2] };
        _session.Entities.TryAllocateInteraction(() => new KingMoblin(_session, _data, _room, child));
        return true;
    }

    protected override void AdvanceNpc(RoomEntityFrame frame) { }

    private sealed class KingMoblin(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data,
        OracleRoomData room, NativeObjectInstruction source)
        : NativeNpcRoomEntity(data.Create(source, room, session.World.SpritePalettes), session.Memory, session.Link,
            index => data.Animation(source.Id, index), data.Text)
    {
        protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
        {
            Npc.SetScriptVisible(true);
            return true;
        }

        protected override void AdvanceNpc(RoomEntityFrame frame) => Npc.AnimateAsNpcOneUpdate(frame.Player);
    }
}
