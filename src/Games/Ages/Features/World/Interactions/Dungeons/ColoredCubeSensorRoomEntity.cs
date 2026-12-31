
namespace Oracles;

internal sealed partial class ColoredCubeSensorRoomEntity : Node2D,
    INativeInteractionRoomEntity, IFixedRoomEntity, IUpdatesDuringDialogueRoomEntity,
    IUpdatesDuringRoomEntityFreeze, IScreenTransitionPreloadRoomEntity
{
    public NativeObjectPool NativePool => NativeObjectPool.Interaction;
    private readonly ColoredCubePuzzleState _puzzle;
    private readonly bool _light;
    private readonly int _packedPosition;
    private readonly Action<int, bool> _setTrigger;
    private readonly Action<int> _playSound;
    private int _lastPosition = -1;
    internal DungeonObjectRecord Record { get; }
    internal bool IsLightSensor => _light;
    internal int NativeState => _lastPosition < 0 ? 0 : 1;
    internal int NativeLastPosition => _lastPosition;


    public Node2D Node => this;
    // The restricted native interaction pass still admits state zero.
    // The light sensor becomes state one on its first actual visit;
    // the trigger-only variant never increments its native state.
    public bool NativeInitializationPending => !_light || _lastPosition < 0;
    public bool UpdatesDuringDialogue => NativeInitializationPending;
    public bool UpdatesDuringRoomEntityFreeze => UpdatesDuringDialogue;

    internal ColoredCubeSensorRoomEntity(
        DungeonObjectRecord record,
        OracleRoomData room,
        ColoredCubePuzzleState puzzle,
        Action<int, bool> setTrigger,
        Action<int> playSound)
    {
        Record = record;
        _puzzle = puzzle;
        _light = record.Kind == DungeonObjectKind.CubeLightSensor;
        _packedPosition = _light ? room.GetPackedPosition(record.Position) : 0;
        _setTrigger = setTrigger;
        _playSound = playSound;
        Name = _light ? "ColoredCubeLightSensor" : "ColoredCubeTriggerSensor";
        Visible = false;
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (NativeInitializationPending) Advance();
        return ScreenTransitionPresentation.Hidden;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) => Advance();

    private void Advance()
    {
        if (_light)
        {
            if (_lastPosition != _puzzle.CubePosition &&
                _puzzle.CubePosition == _packedPosition)
            {
                _puzzle.CubeColor |= 0x80;
                _playSound(SoundId.SndLightTorch);
            }
            _lastPosition = _puzzle.CubePosition;
        }
        else
        {
            _setTrigger(0, _puzzle.CubeColor == 0x82);
        }
    }

    public void SetTransitionDrawOffset(Vector2 offset) { }
}
