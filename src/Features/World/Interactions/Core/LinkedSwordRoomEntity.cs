
namespace Oracles;

// INTERAC_SWORD $5e follows its parent's animParameter and high XYZ bytes.
internal sealed class LinkedSwordRoomEntity : IRoomEntity, IFixedRoomEntity, IRoomEntityLifetime,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze, INativeNpcObservationSource
{
    private readonly NpcCharacter _actor;
    private readonly Func<NpcCharacter?> _parent;
    private readonly Func<int, string> _animation;
    private readonly Func<int>? _parentVar3f;
    private bool _initialized;
    private int _lastAnimation = -1;

    internal LinkedSwordRoomEntity(NpcCharacter actor, Func<NpcCharacter?> parent, Func<int, string> animation,
        Func<int>? parentVar3f = null)
    {
        _actor = actor;
        _parent = parent;
        _animation = animation;
        _parentVar3f = parentVar3f;
        // objectCopyPosition copies high bytes only and leaves a new
        // interaction allocated but invisible before its first handler.
        actor.SetStatePosition(OracleObjectMath.ToPixelPosition(actor.Position));
        actor.ClearNativeVisibility();
    }

    public NativeObjectPool NativePool => NativeObjectPool.Interaction;
    public Node2D Node => _actor;
    public bool Finished { get; private set; }
    public bool UpdatesDuringDialogue => !_initialized;
    public bool UpdatesDuringRoomEntityFreeze => !_initialized;
    public void SetTransitionDrawOffset(Vector2 offset) => _actor.SetTransitionDrawOffset(offset);
    NativeNpcObservation? INativeNpcObservationSource.CaptureNativeNpcSlot() =>
        new(_initialized ? 1 : 0, OracleObjectPosition.FromPixels(_actor.Position), _initialized, Var37: _initialized ? unchecked((byte)_lastAnimation) : null);

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (!_initialized)
        {
            _initialized = true;
            _actor.SetScriptAnimation(_animation(0));
        }
        _actor.HideNativeSprite();
        NpcCharacter? source = _parent();
        if (source is null || !GodotObject.IsInstanceValid(source) || !source.Active)
        {
            Finished = true;
            return;
        }
        // relatedObj1 remains in HL: the mask uses the parent's var3f,
        // not the sword's own byte. A parent write of $ff wraps it to zero.
        int mask = ((_parentVar3f?.Invoke() ?? source.NativeState?[0x7f] ?? 0) + 1) & 0xff;
        if ((mask & (source.NativeState?[0x40] ?? 1)) == 0)
        {
            Finished = true;
            return;
        }
        int parameter = source.CurrentAnimationParameter;
        if ((parameter & 0x80) == 0) return;
        int next = parameter & 0x7f;
        if (next != _lastAnimation)
        {
            _lastAnimation = next;
            _actor.SetScriptAnimation(_animation(next));
        }
        _actor.SetStatePosition(OracleObjectMath.ToPixelPosition(source.Position));
        _actor.SetScriptDrawOffset(source.ScriptDrawOffset);
        _actor.SetFixedDrawPriority(ObjectDrawPriority.FromVisible(0x83));
        _actor.SetScriptVisible(true);
    }
}
