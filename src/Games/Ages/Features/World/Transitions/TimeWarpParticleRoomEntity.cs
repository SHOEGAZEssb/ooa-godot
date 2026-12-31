namespace Oracles;

// Ages PART_TIMEWARP_ANIMATION $2b. Allocation is after the part phase;
// state zero sets the always-update bit and falls through to movement.
internal sealed partial class TimeWarpParticleRoomEntity : TransitionOffsetNode2D,
    IRoomEntity, IFixedRoomEntity, IRoomEntityLifetime,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze
{
    private readonly TimeWarpInteractionRoomEntity _beam;
    private readonly Texture2D _texture;
    private readonly Vector2 _textureOffset;
    private readonly OracleRuntimeState _memory;
    private readonly int _speed;
    // partData $2b selects bank zero and the palette of the actual particle texture.
    internal int NativeRenderOamFlags { get; }
    internal int Subid { get; }
    internal int State { get; private set; }
    internal int Speed => _speed;
    internal int VisibleFlags { get; private set; }
    internal Vector2 PrecisePosition { get; private set; }
    public NativeObjectPool NativePool => NativeObjectPool.Part;
    public Node2D Node => this;
    public bool Finished { get; private set; }
    public bool UpdatesDuringDialogue => true;
    public bool UpdatesDuringRoomEntityFreeze => true;

    internal TimeWarpParticleRoomEntity(TimeWarpEffectDatabase data, TimeWarpInteractionRoomEntity beam,
        Vector2 position, ParticleRecord record, OracleRuntimeState memory)
    {
        _beam = beam;
        _memory = memory;
        _speed = record.SpeedFixed * 5 / 32;
        Subid = record.SubId;
        NativeRenderOamFlags = data.ParticlePalette;
        AssetRoot = AgesGameContent.AssetRoot;
        Name = $"TimeWarpParticle_2b_{Subid:x2}";
        ZIndex = ObjectDrawPriority.FromVisible(data.ParticlePriority);
        Position = PrecisePosition = position.Floor();
        Visible = false;
        (_texture, _textureOffset) = OracleOamCompositor.BuildPositionedOamTexture(
            OracleGraphicsCache.LoadImage(AssetRoot + $"gfx/{data.TimeWarpSprite}.png"),
            "8,4,0,0", data.ParticleTileBase, data.ParticlePalette,
            paletteOverride: null, sourceGrayscaleInverted: true);
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (Finished) return;
        State = 1;
        var position = NativeObjectMovement.ApplySpeed(_memory, OracleObjectPosition.FromPixels(PrecisePosition),
            _speed, ObjectAngle.Up);
        PrecisePosition = position.PrecisePosition;
        Position = position.PixelPosition;
        if ((((position.YFixed >> 8) + 4) & 255) >= 0xf4 || _beam.State >= 3 && (Subid & 2) != 0)
        {
            Finished = true;
            Visible = false;
            return;
        }
        // objectGetRelatedObject1Var leaves HL on the beam page;
        // $61 is that interaction's animParameter, not wFrameCounter.
        // Parts visit before interactions, so this is the prior beam pose.
        Visible = ((_beam.AnimationParameter ^ Subid) & 1) == 0;
        VisibleFlags = Visible ? 0x83 : VisibleFlags & 0x7f;
        QueueRedraw();
    }

    public void OnRetired() => Finished = true;
    void IRoomEntity.SetTransitionDrawOffset(Vector2 offset) => SetTransitionDrawOffset(offset);
    public override void _Draw()
    {
        if (Visible && !Finished) DrawTexture(_texture, _textureOffset + SourceOamDrawOffset);
    }
}
