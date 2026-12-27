
namespace Oracles;

internal sealed class VolcanoRoomEntity : RoomEntityAdapter<Node2D>, INativeInteractionRoomEntity, IFixedRoomEntity,
    IRoomEntityLifetime, IScreenTransitionPreloadRoomEntity,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze
{
    public bool NativeInitializationPending => !Finished && State == 0;
    public bool UpdatesDuringDialogue => State == 0;
    public bool UpdatesDuringRoomEntityFreeze => State == 0;
    private readonly VolcanoPlacement _record;
    private readonly VolcanoDatabase _data;
    private readonly OracleRoomData _room;
    private readonly OracleSaveData? _save;
    private readonly OracleRuntimeState _runtime;
    private NativeInteractionState? _slot;
    private readonly OracleRandom _random;
    private readonly Action<int> _sound;
    private readonly Action<int, int, int> _shake;
    private readonly Action<int> _magnitude;
    private readonly Func<RoomEntitySpawn, Node2D?>? _createInteraction;
    internal int State { get; private set; }
    internal int Counter { get; private set; }
    public bool Finished { get; private set; }

    internal VolcanoRoomEntity(VolcanoPlacement record, VolcanoDatabase data, OracleRoomData room,
        OracleSaveData? save, OracleRuntimeState runtime, OracleRandom random, Action<int> sound,
        Action<int, int, int> shake, Action<int> magnitude,
        Func<RoomEntitySpawn, Node2D?>? createInteraction = null)
        : base(new Node2D { Name = $"Volcano_{record.SubId:x2}_{record.Order}", Visible = false }, static _ => { }, NativeObjectPool.Interaction)
    {
        _record = record; _data = data; _room = room; _save = save; _runtime = runtime;
        _random = random; _sound = sound; _shake = shake;
        _magnitude = magnitude;
        _createInteraction = createInteraction;
        Entity.Position = new(record.X, record.Y);
    }

    public void BindNativeInteractionSlot(int slot)
    {
        _slot = new(_runtime, slot);
        _slot.Clear();
        _slot[0x40] = 1; _slot[0x41] = 0xdc; _slot[0x42] = _record.SubId;
        _slot.Position = Entity.Position;
    }

    public void ReleaseNativeInteractionSlot() { _slot?.Clear(); _slot = null; }

    private void PublishState()
    {
        if (_slot is null) return;
        _slot[0x44] = State;
        _slot[0x46] = Counter;
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        // $05/$13 wait for SCROLLMODE_01. $06 can initialize during preload.
        if (_record.SubId == 0x06) Initialize(0, spawns);
        return ScreenTransitionPresentation.Hidden;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (Finished) return;
        if (State == 0) { Initialize(frame.Counter, spawns); PublishState(); return; }
        if (State == 2 && (frame.Counter & 15) == 0) _sound(_data.Constant("rumble"));
        _shake(State == 2 ? 8 : 0, State == 2 ? 8 : 0, 1);
        if ((frame.Counter & 1) != 0) return;
        Counter = (Counter - 1) & 0xff;
        if (Counter != 0) { PublishState(); return; }
        State = State == 1 ? 2 : 1;
        // @state2 falls through into @setRandomShakeDuration after
        // selecting @state1. Both transitions draw a fresh $20..$9f
        // half-rate duration; the quiet interval never starts at zero.
        SetAmbientCounter();
        PublishState();
    }

    private void Initialize(int frameCounter, ICollection<RoomEntitySpawn> spawns)
    {
        if (Finished || State != 0) return;
        if (_record.SubId == 0x13)
        {
            if ((_runtime.ReadField("wScrollMode") & 1) == 0) return;
            // direct wRoomLayout writes leave the already rendered waterfall intact.
            foreach (int position in new[] { 0x14, 0x15, 0x24, 0x25, 0x34, 0x35 })
                _room.SetPositionTileAndCollision(new((position & 15) * 16 + 8, (position >> 4) * 16 + 8),
                    (byte)_data.Constant("lava-tile"), null, 0, preserveRenderedTile: true);
            Finished = true;
            return;
        }
        if (_save?.HasGlobalFlag(_data.Constant("restored-flag")) == true)
        { Finished = true; return; }
        if (_record.SubId == 0x05 && (_runtime.ReadField("wScrollMode") & 1) == 0) return;
        State = 1;
        if (_record.SubId == 0x06)
        {
            var child = new VolcanoHandlerSpawn(Entity.Position);
            // the checked attempt precedes interactionDelete. Retain this
            // parent's physical slot until the real allocation has completed.
            if (_createInteraction is not null) _createInteraction(child);
            else spawns.Add(child);
            Finished = true;
        }
        else if (_record.SubId == 0x05)
        {
            _sound(_data.Constant("stop-sfx"));
            _magnitude(1);
            SetAmbientCounter();
            State += frameCounter & 1;
        }
        else throw new NotSupportedException($"miscellaneous2.s: unsupported volcano subid ${_record.SubId:x2}.");
    }

    private void SetAmbientCounter() => Counter = (_random.Next().Value & 0x7f) + 0x20;
}

internal sealed record VolcanoHandlerSpawn(Vector2 Position) : RoomEntitySpawn;
