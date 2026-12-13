using Handler = Oracles.SeasonsDungeonScriptDispatch.Handler;

namespace Oracles;

// INTERAC $20. The native helpers in scripts/seasons/scriptHelper.s share the
// trigger byte with PART $09 and the shutter scripts.
internal sealed class PoisonMothScript(RoomEntityManager world, RoomSession rooms, OracleRoomData room,
    Handler script, Func<IRoomEntity> createDoor) : IRoomEntity, IFixedRoomEntity,
    IRoomEntityLifetime, IScreenTransitionPreloadRoomEntity
{
    internal const byte Upstairs = 0x44, Downstairs = 0x45, EssenceDoorPosition = 0x07;
    internal const int BossRoom = 0x53, BelowBoss = 0x43;
    private const byte StatueStart = 0x84, Blue = 0x2c, Red = 0x2d;
    private const int StatuePairs = 3;
    private bool _initialized;
    public Node2D? PresentationNode => null;
    public bool Finished { get; private set; }
    public NativeObjectPool NativePool => NativeObjectPool.Interaction;
    public void SetTransitionDrawOffset(Vector2 offset) { }
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        Advance();
        return ScreenTransitionPresentation.Hidden;
    }
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (!frame.Player.IsDying && !world.IsScriptTextActive()) Advance();
    }

    private void Advance()
    {
        if (!_initialized)
        {
            _initialized = true;
            world.RuntimeState.SetWramByte(0xcfc1, 0);
            world.RuntimeState.SetWramByte(0xcfc2, 0);
            if (script == Handler.HallwayTrap && world.PartSlotAvailable)
                world.AddEntity(new HallwayFloorTrap(world, rooms, room));
        }
        switch (script)
        {
            case Handler.HallwayTrap:
                if (world.ActiveTriggers != 1) return;
                world.RuntimeState.SetWramByte(HallwayFloorTrap.StartSignal, 1);
                Finished = true;
                return;
            case Handler.StatuePuzzle:
                bool solved = true;
                for (int i = 0; i < StatuePairs * 2; i++)
                    solved &= room.GetPackedStorageMetatile((byte)(StatueStart + i)) == (i < StatuePairs ? Blue : Red);
                for (int bit = 0; bit < 8; bit++) world.SetTrigger(bit, solved && bit == 0);
                return;
            case Handler.EssenceDoor:
                if (world.SaveData!.HasRoomFlag(room.Group, BossRoom, OracleSaveData.RoomFlag80) && world.InteractionSlotAvailable)
                    world.AddEntity(createDoor());
                Finished = true;
                return;
            default: throw new InvalidOperationException($"INTERAC $20 unknown D3 script {script}.");
        }
    }
}
