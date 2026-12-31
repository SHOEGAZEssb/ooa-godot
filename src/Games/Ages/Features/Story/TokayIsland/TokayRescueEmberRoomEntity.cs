
namespace Oracles;

/// <summary>INTERAC_TOKAY_CUTSCENE_EMBER_SEED $8f; stepped after its source Tokay slots.</summary>
internal sealed partial class TokayRescueEmberRoomEntity : TransitionOffsetNode2D, IRoomEntity, IRoomEntityLifetime,
    IFixedRoomEntity,IUpdatesDuringDialogueRoomEntity,IUpdatesDuringRoomEntityFreeze,INativeObjectGraphicsInitialization
{
    public NativeObjectPool NativePool => NativeObjectPool.Interaction;
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => Phase == 0
        ? InteractionGraphicsHeaders.For(AgesGameContent.AssetRoot).Get(AgesInteractionId.TokayCutsceneEmberSeed, 0) : null;
    private readonly TokayRescueEmberRecord _record;
    private readonly EnemyAnimationPlayer _seed;
    private readonly EnemyAnimationPlayer _flame;
    private int _zFixed;
    private int _speedZ;
    private readonly Func<bool> _textActive;
    public bool UpdatesDuringDialogue=>true;
    public bool UpdatesDuringRoomEntityFreeze=>true;
    internal int Phase { get; private set; }
    internal int Counter { get; private set; }
    internal int ZFixed => _zFixed;
    // State0 selects objectSetVisible80; landing and the flame merely
    // clear/set bit7. The flame selects its explicit $0a graphics bank.
    internal int NativeVisibleFlags => Visible ? 0x80 : 0;
    internal int NativeRenderOamFlags => Phase == 3
        ? (0x0a & 0xf8) | _flame.BasePalette
        : (InteractionGraphicsHeaders.For(AssetRoot).GetInitialOamFlags(AgesInteractionId.TokayCutsceneEmberSeed,0) & 0xf8) | _seed.BasePalette;
    internal Texture2D CurrentTexture => (Phase == 3 ? _flame : _seed).CurrentTexture;
    public Node2D Node => this;
    public bool Finished => Phase == 4;

    internal TokayRescueEmberRoomEntity(TokayRescueEmberSpawn spawn,Func<bool> textActive)
    {
        AssetRoot = AgesGameContent.AssetRoot;
        _textActive=textActive;
        _record = spawn.Record;
        Position = spawn.Position;
        _seed = new(this, 1);
        _flame = new(this, 1);
        _seed.Load(EnemyVisualSource.LoadComposite([_record.Sprite], AgesGameContent.AssetRoot), [_record.SeedAnimation],
            _record.TileBase, _record.Palette, positionedOam: true);
        _flame.Load(EnemyVisualSource.LoadComposite([_record.FlameSprite], AgesGameContent.AssetRoot), [_record.FlameAnimation],
            _record.FlameTileBase, _record.FlamePalette, positionedOam: true);
        _seed.SetAnimation(0);
        _flame.SetAnimation(0);
        Visible = false;
        ZIndex = ObjectDrawPriority.FixedHighPriorityZIndex;
    }
    public void UpdateFrame(RoomEntityFrame frame,System.Collections.Generic.ICollection<RoomEntitySpawn> spawns)=>UpdateNative(_textActive());

    internal void UpdateNative(bool dialogueOpen)
    {
        switch (Phase)
        {
            case 0:
                _speedZ = _record.SpeedZ;
                Visible = true;
                Phase = 1;
                break;
            case 1:
                if (!OracleObjectMath.UpdateSpeedZ(ref _zFixed, ref _speedZ, _record.Gravity)) break;
                Visible = false;
                if (dialogueOpen) Phase = 2;
                break;
            case 2:
                if (dialogueOpen) break;
                Phase = 3;
                Counter = _record.FlameCounter;
                _flame.SetAnimation(0);
                Visible = true;
                break;
            case 3:
                _flame.Advance();
                if (--Counter == 0) Finish();
                break;
            case 4: return;
            default: throw new InvalidOperationException($"Unsupported INTERAC $8f state ${Phase:x2}.");
        }
        QueueRedraw();
    }

    internal void Finish() { Phase = 4; Visible = false; }
    public override void _Draw()
    {
        if (!Visible) return;
        EnemyAnimationPlayer animation = Phase == 3 ? _flame : _seed;
        DrawTexture(animation.CurrentTexture, animation.CurrentOffset + new Vector2(0, _zFixed >> 8) + SourceOamDrawOffset);
    }
    void IRoomEntity.SetTransitionDrawOffset(Vector2 offset) => SetTransitionDrawOffset(offset);
}

internal sealed record TokayRescueEmberSpawn(TokayRescueEmberRecord Record, Vector2 Position) : RoomEntitySpawn;
