
namespace Oracles;

/// <summary>PART_SHADOW_HAG_SHADOW $41.</summary>
internal sealed partial class ShadowHagShadowEffect : TransitionOffsetNode2D
{
    private static readonly int[] InitialAngles = [0x04, 0x0c, 0x14, 0x1c];
    private ShadowHagBoss _owner = null!;
    private EnemyAnimationPlayer _animation = null!;
    private ShadowHagShadowState _state;
    private int _counter1;
    private int _angleIndex;
    private int _angle;
    private bool _initialized;
    private OracleRuntimeState _runtime = null!;

    internal bool Finished { get; private set; }
    internal ShadowHagShadowState State => _state;
    internal int Angle => _angle;
    internal int NativeState => _initialized ? (int)_state + 1 : 0;
    internal int NativeCounter => _counter1;
    internal int NativeAngle => _initialized ? _angle : _angleIndex;
    internal int NativeSpeed => _initialized ? 0x28 : 0;
    internal int NativeRenderOamFlags => _animation.BasePalette; // PART$41 partData bank zero.
    internal int NativeRenderVisibleFlags => (Visible ? 0x80 : 0) | ObjectDrawPriority.ToVisibleBucket(ZIndex);

    internal void Initialize(
        ShadowHagBoss owner,
        int angleIndex,
        DungeonInteractionVisual visual,
        OracleRuntimeState runtime)
    {
        AssetRoot = visual.AssetRoot;
        if (angleIndex is < 0 or > 3 ||
            visual.Key != "shadow-hag-shadow" ||
            visual.Animations.Length != 5)
        {
            throw new InvalidOperationException(
                "PART_SHADOW_HAG_SHADOW requires angle $00-$03 and its " +
                "five imported animations.");
        }
        _owner = owner;
        _runtime = runtime;
        _angleIndex = angleIndex;
        // ecom_spawnProjectile calls objectCopyPosition, which copies high bytes only.
        Position = new Vector2(OracleObjectPosition.HighByte(owner.Position.X),
            OracleObjectPosition.HighByte(owner.Position.Y));
        ZIndex = ObjectDrawPriority.BehindLinkZIndex;
        Visible = false;
        _animation = new EnemyAnimationPlayer(this, visual.Animations.Length);
        _animation.Load(
            EnemyVisualSource.LoadComposite(visual.Sprites, visual.AssetRoot),
            visual.Animations,
            visual.TileBase,
            visual.Palette,
            sourceGrayscaleInverted: visual.SourceGrayscaleInverted);
        _animation.SetAnimation(1);
        QueueRedraw();
    }

    internal void UpdateFrame(Vector2 linkTarget)
    {
        if (Finished)
            return;
        if (_owner.Defeated)
        {
            Finish();
            return;
        }
        if (!_initialized)
        {
            _initialized = true;
            _state = ShadowHagShadowState.Chasing;
            _counter1 = 8;
            _angle = InitialAngles[_angleIndex];
            Visible = true;
            QueueRedraw();
            return;
        }

        switch (_state)
        {
            case ShadowHagShadowState.Chasing:
                if (_owner.ShadowsConverging)
                    _state = ShadowHagShadowState.Converging;
                if (_counter1 != 0)
                    _counter1--;
                if (_counter1 == 0)
                {
                    _counter1 = 8;
                    int target = OracleObjectMovement.Shared.RelativeAngle(
                        Position, linkTarget);
                    _angle = OracleObjectMath.NudgeAngleTowards(_angle, target);
                }
                Move();
                break;

            case ShadowHagShadowState.Converging:
                Vector2 targetPosition = _owner.Position;
                Vector2 pixels = OracleObjectMath.ToPixelPosition(Position);
                Vector2 targetPixels =
                    OracleObjectMath.ToPixelPosition(targetPosition);
                if (unchecked((byte)((int)pixels.X - (int)targetPixels.X + 4)) < 9 &&
                    unchecked((byte)((int)pixels.Y - (int)targetPixels.Y + 4)) < 9)
                {
                    _owner.ShadowReturned();
                    _state = ShadowHagShadowState.DeletePending;
                }
                _angle = OracleObjectMovement.Shared.RelativeAngle(
                    Position, targetPosition);
                Move();
                break;

            case ShadowHagShadowState.DeletePending:
                Finish();
                break;
        }
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (!Finished && Visible)
        {
            DrawTexture(
                _animation.CurrentTexture,
                _animation.CurrentOffset + TransitionDrawOffset);
        }
    }

    private void Move()
    {
        // objectApplySpeed retains an unsigned wrapping 8.8 position. A
        // shadow can circle far enough during a later cycle to cross $00;
        // keeping the host-space negative coordinate makes its high byte
        // equivalent to the boss while the convergence distance stays 256
        // pixels away forever.
        Vector2 precisePosition = Position;
        NativeObjectMovement.ApplySpeed(
            _runtime, ref precisePosition, 0x28, _angle);
        Position = precisePosition;
    }

    private void Finish()
    {
        Finished = true;
        Visible = false;
    }

}

internal enum ShadowHagShadowState
{
    Chasing,
    Converging,
    DeletePending
}
