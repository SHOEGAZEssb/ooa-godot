namespace Oracles;

// miscPuzzles.s, interactionCodedc_subid0. A press starts a complete cycle.
// Only the waiting states sample wActiveTriggers.
internal sealed class SeasonsTimedBridgeRoomEntity(RoomEntityManager entities, Action<byte, byte> setTile) :
    IRoomEntity, IFixedRoomEntity, IScreenTransitionPreloadRoomEntity,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze
{
    private enum Phase { Initialize, AwaitPress, Extend, Hold, Retract, AwaitRelease }
    private static readonly BridgeData Data = BridgeData.Load();
    private Phase _phase;
    private int _length;
    private byte _ticks;

    public NativeObjectPool NativePool => NativeObjectPool.Interaction;
    public Node2D? PresentationNode => null;
    public bool UpdatesDuringDialogue => _phase == Phase.Initialize;
    public bool UpdatesDuringRoomEntityFreeze => _phase == Phase.Initialize;
    public void SetTransitionDrawOffset(Vector2 offset) { }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        _phase = Phase.AwaitPress;
        return ScreenTransitionPresentation.Hidden;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        switch (_phase)
        {
            case Phase.Initialize:
                _phase = Phase.AwaitPress;
                return;
            case Phase.AwaitPress:
                if (entities.ActiveTriggers == 0) return;
                _ticks = 1;
                _phase = Phase.Extend;
                return;
            case Phase.Extend:
                if (--_ticks != 0) return;
                if (_length < Data.Positions.Length)
                {
                    ReplaceTile(Data.Positions[_length++], Data.BridgeTile, Data.ExtendTicks);
                    return;
                }
                // The final extension interval expires before the hold starts.
                // The ROM falls through and decrements the hold on this update.
                _phase = Phase.Hold;
                _ticks = Data.HoldTicks;
                goto case Phase.Hold;
            case Phase.Hold:
                if (--_ticks != 0) return;
                _ticks = 1;
                _phase = Phase.Retract;
                return;
            case Phase.Retract:
                if (--_ticks != 0) return;
                if (_length == 0) _phase = Phase.AwaitRelease;
                else ReplaceTile(Data.Positions[--_length], Data.GapTile, Data.RetractTicks);
                return;
            case Phase.AwaitRelease:
                if (entities.ActiveTriggers == 0) _phase = Phase.AwaitPress;
                return;
        }
    }

    private void ReplaceTile(byte position, byte tile, byte delay)
    {
        setTile(position, tile);
        // func_6744 writes counter1 only on successful allocation. Otherwise
        // the next interactionDecCounter1 wraps the zero byte to $ff.
        if (entities.TryCreatePuzzlePuff(DungeonMechanicRoomEntity.PositionFromPacked(position)))
            _ticks = delay;
    }

    private sealed record BridgeData(byte[] Positions, byte BridgeTile, byte GapTile,
        byte ExtendTicks, byte HoldTicks, byte RetractTicks)
    {
        internal static BridgeData Load()
        {
            var row = GeneratedTable.Load(SeasonsGameContent.AssetRoot + "objects/timed_bridge.tsv",
                new("INTERAC $dc:$00", GeneratedTableKeySemantics.Ordered,
                    ["positions", "bridge-tile", "gap-tile", "extend-ticks", "hold-ticks", "retract-ticks"],
                    headerRequired: true)).SingleRow();
            return new(row.SplitRequired(0, ',').Select(byte.Parse).ToArray(),
                (byte)row.Decimal(1, 0, byte.MaxValue), (byte)row.Decimal(2, 0, byte.MaxValue),
                (byte)row.Decimal(3, 1, byte.MaxValue), (byte)row.Decimal(4, 1, byte.MaxValue),
                (byte)row.Decimal(5, 1, byte.MaxValue));
        }
    }
}
