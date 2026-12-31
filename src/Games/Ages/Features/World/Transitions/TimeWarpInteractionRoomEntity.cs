namespace Oracles;

// object_code/ages/interactions/timewarp.s. All five subids have their own
// interaction slot and use the same source animation runner as other actors.
internal sealed partial class TimeWarpInteractionRoomEntity : TransitionOffsetNode2D,
    INativeInteractionRoomEntity, IFixedRoomEntity, IRoomEntityLifetime,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze, INativeObjectGraphicsInitialization
{
    private readonly TimeWarpEffect _owner;
    private readonly EnemyAnimationPlayer _animation;
    private TimeWarpInteractionRoomEntity? _beam;
    private readonly IReadOnlyList<ParticleRecord> _particles;
    internal int Subid { get; }
    internal int Var03 { get; }
    internal int State { get; private set; }
    internal int Counter1 { get; private set; }
    internal int AnimationFrame => _animation.FrameIndex;
    internal int AnimationCounter => State == 0 ? 0 : _animation.RemainingUpdates;
    internal int AnimationParameter => State == 0 ? 0 : _animation.CurrentParameter;
    internal int VisibleFlags { get; private set; }
    internal int NativeRenderOamFlags =>
        (InteractionGraphicsHeaders.For(AssetRoot).GetInitialOamFlags(0xdd, Subid) & 0xf8) |
        _animation.BasePalette;
    internal bool Contracting => Subid == 3 && State == 4 || Subid == 4 && State == 3;
    public bool Finished { get; private set; }
    public bool NativeInitializationPending => State == 0;
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => NativeInitializationPending
        ? InteractionGraphicsHeaders.For(AssetRoot).Get(0xdd, Subid) : null;
    // The cutscene admits its own effects independently of the source Link
    // and room-object masks, including a direct harp timewarp.
    public bool UpdatesDuringDialogue => true;
    public bool UpdatesDuringRoomEntityFreeze => true;
    public Node2D Node => this;

    internal TimeWarpInteractionRoomEntity(TimeWarpEffect owner, TimeWarpEffectDatabase data,
        int subid, int var03, Vector2 position, int counter)
    {
        _owner = owner;
        _particles = data.Particles;
        Subid = subid;
        Var03 = var03;
        Counter1 = counter;
        AssetRoot = AgesGameContent.AssetRoot;
        Name = $"TimeWarp_dd_{subid:x2}";
        Position = subid is 0 or 1 ? Vector2.Zero : position.Floor();
        Visible = false;
        int tileBase, palette, priority;
        string sprite;
        string[] animations;
        IReadOnlyDictionary<int, Color[]>? paletteOverrides = null;
        switch (subid)
        {
            case 0 or 1:
                (sprite, tileBase, palette, priority) = (data.TimeWarpSprite, data.PrimaryTileBase, data.PrimaryPalette, data.PrimaryPriority);
                animations = [data.ExpandAnimation, data.ContractAnimation];
                break;
            case 2:
                (sprite, tileBase, palette, priority) = (data.CommonSprite, data.TrailTileBase, data.TrailPalette, data.TrailPriority);
                animations = [data.TrailAnimation];
                break;
            case 3 or 4:
                (sprite, tileBase, palette, priority) = (data.TimeWarpSprite, 0, data.BeamPalette, data.BeamPriority);
                paletteOverrides = new Dictionary<int, Color[]> { [palette] = var03 == 2 ? data.IndoorBeamPalette : data.OutdoorBeamPalette };
                animations = [data.BeamIntroAnimation, data.BeamLoopAnimation, data.BeamContractAnimation];
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(subid));
        }
        ZIndex = ObjectDrawPriority.FromVisible(priority);
        _animation = new(this, animations.Length);
        _animation.Load(OracleGraphicsCache.LoadImage(AssetRoot + $"gfx/{sprite}.png"), animations,
            tileBase, palette, paletteOverrides: paletteOverrides, positionedOam: true);
        _animation.PrepareAnimation(0);
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (Finished) return;
        if (State == 0)
        {
            State = 1;
            if (Subid is 0 or 1)
                Position = frame.Player.EnemyContactPosition.Floor() + Vector2.Down * 8;
            if (Subid == 2) Counter1 = 6;
            _animation.SetAnimation(0);
            Visible = true;
            VisibleFlags = 0x80 | ObjectDrawPriority.ToVisibleBucket(ZIndex);
            return;
        }
        switch (Subid)
        {
            case 0 or 1: UpdateGround(); break;
            case 2: UpdateTrail(); break;
            case 3 or 4: UpdateBeam(); break;
        }
        QueueRedraw();
    }

    private void UpdateGround()
    {
        if (State == 1)
        {
            _animation.Advance();
            if (_animation.CurrentParameter == 0xff)
            {
                if (Subid == 0) State = 2;
                else BeginGroundContraction();
            }
            else if (_animation.CurrentParameter != 0)
            {
                _animation.ConsumeParameter();
                _beam = _owner.SpawnBeam(this);
            }
            return;
        }
        if (Subid == 0 && State == 2)
        {
            if (--Counter1 == 0)
            {
                BeginGroundContraction();
                return;
            }
            if (Counter1 >= 36 && (Counter1 & 7) == 0 && _beam is not null)
                _owner.SpawnParticle(this, _beam, _particles[(Counter1 & 0x38) >> 3]);
            return;
        }
        _animation.Advance();
        if (_animation.CurrentParameter == 0xff) Delete();
    }

    private void BeginGroundContraction()
    {
        _animation.SetAnimation(1);
        State++;
        if (_beam is { Finished: false }) _beam.State++;
    }

    private void UpdateBeam()
    {
        if (Subid == 3 && State == 1)
        {
            _animation.Advance();
            if (_animation.CurrentParameter == 0xff)
            {
                _animation.SetAnimation(1);
                State = 2;
            }
        }
        else if (Subid == 3 && State == 3 || Subid == 4 && State == 2)
        {
            // Parent increments the child's state before its later slot visit.
            State++;
            _animation.SetAnimation(2);
        }
        else
        {
            _animation.Advance();
            if (Contracting && _animation.CurrentParameter == 0xff) Delete();
        }
    }

    private void UpdateTrail()
    {
        if (State == 1)
        {
            _animation.Advance();
            if (_animation.CurrentParameter == 0xff) State = 2;
            return;
        }
        Position = new(Position.X, ((int)Position.Y - 4) & 255);
        if (Position.Y >= 0xf0)
        {
            Delete();
            return;
        }
        if (--Counter1 == 0)
        {
            Counter1 = 6;
            _owner.SpawnSparkle(Position);
        }
    }

    private void Delete()
    {
        Finished = true;
        Visible = false;
    }

    public void OnRetired() => Finished = true;
    void IRoomEntity.SetTransitionDrawOffset(Vector2 offset) => SetTransitionDrawOffset(offset);
    public override void _Draw()
    {
        if (Visible && !Finished)
            DrawTexture(_animation.CurrentTexture, _animation.CurrentOffset + SourceOamDrawOffset);
    }
}
