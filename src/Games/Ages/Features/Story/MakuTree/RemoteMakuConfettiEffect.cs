namespace Oracles;

/// <summary>Screen-layer presentation for the physically allocated $62 confetti and shared $84 sparkles.</summary>
internal sealed partial class RemoteMakuConfettiEffect : Node2D
{
    private readonly List<ConfettiSlot> _pieces = [];
    private readonly List<InteractionSparkleRoomEntity> _sparkles = [];
    private ConfettiSlot? _spawner;
    private RoomEntityManager _world = null!;
    private RemoteMakuEventRecord _record;
    private RemoteMakuEventDatabase _database = null!;
    private OracleSoundEngine _sound = null!;
    private Vector2 _cameraOrigin;
    private int _spawnedPieces;

    internal int SpawnedPieces => _spawnedPieces;
    internal int LivePieces => _pieces.Count(piece => !piece.Finished && piece.State == 2);
    internal bool Finished => (_spawner is null || _spawner.Finished) &&
        _pieces.All(piece => piece.Finished) && _sparkles.All(sparkle => sparkle.Finished);
    internal IReadOnlyList<Vector2> PiecePositions => _pieces.Where(piece => !piece.Finished && piece.State == 2)
        .Select(piece => piece.DrawPosition).ToArray();

    internal void Initialize(RemoteMakuEventDatabase database, OracleSoundEngine sound,
        Vector2 cameraOrigin, RoomEntityManager world)
    {
        _database = database;
        _record = database.Record;
        _sound = sound;
        _cameraOrigin = cameraOrigin;
        _world = world;
        _spawner = world.TryAllocateInteraction(() => new ConfettiSlot(this, 0));
    }

    internal void UpdateFrame()
    {
        _pieces.RemoveAll(piece => piece.Finished);
        _sparkles.RemoveAll(sparkle => sparkle.Finished);
        QueueRedraw();
    }

    internal void Cancel()
    {
        if (_spawner != null) _world.RetireEntity(_spawner);
        foreach (var piece in _pieces) _world.RetireEntity(piece);
        foreach (var sparkle in _sparkles) _world.RetireEntity(sparkle);
        _pieces.Clear();
        _sparkles.Clear();
    }

    private bool TrySpawnPiece()
    {
        var piece = _world.TryAllocateInteraction(() => new ConfettiSlot(this, _spawnedPieces + 1));
        if (piece == null) return false;
        _pieces.Add(piece);
        _spawnedPieces++;
        return true;
    }

    private void TrySpawnSparkle(Vector2 position)
    {
        var visual = _database.Visual("sparkle");
        var sparkle = _world.TryAllocateInteraction(() =>
        {
            var effect = new InteractionSparkleEffect { ZIndex = ObjectDrawPriority.FromVisible(0x82) };
            effect.Initialize(position, 0, new(AgesGameContent.AssetRoot, visual.Sprite, visual.TileBase,
                visual.Palette, visual.Animation), subid: 2);
            return new InteractionSparkleRoomEntity(effect, externalPresentation: true);
        });
        if (sparkle != null) _sparkles.Add(sparkle);
    }

    public override void _Draw()
    {
        // $84:02 visible82 is behind the $62 visible80 flowers.
        foreach (var slot in _sparkles)
            if (!slot.Finished && slot.Sparkle.NativeState == 1)
            {
                Vector2 origin = slot.Sparkle.RenderedTextureOrigin;
                if (slot.Sparkle.Position.Y >= 0xd8) origin.Y -= 256;
                DrawTexture(slot.Sparkle.CurrentTexture, origin);
            }
        foreach (var piece in _pieces)
            if (!piece.Finished && piece.State == 2 && piece.Animation is { } animation)
                DrawTexture(animation.CurrentTexture, piece.DrawPosition - new Vector2(16, 16));
    }

    // One slot per source interaction, including the invisible spawner.
    // The shared live interaction walk admits later-slot births immediately
    // and leaves earlier-slot births to the next update.
    internal sealed class ConfettiSlot(RemoteMakuConfettiEffect owner, int index) :
        INativeInteractionRoomEntity, IFixedRoomEntity, IRoomEntityLifetime, INativeObjectGraphicsInitialization
    {
        private NativeInteractionState? _native;
        private NativeInteractionState Native => _native ?? throw new InvalidOperationException("Unbound $62 slot.");
        private bool Past => owner._record.ConfettiKind == RemoteMakuConfettiKind.Past;
        private int Subid => Past ? 1 : 0;
        internal int State => _native?[0x44] ?? 0;
        internal EnemyAnimationPlayer? Animation { get; private set; }
        internal int? NativeRenderOamFlags => State == 2 && Animation is { } visual
            ? (InteractionGraphicsHeaders.For(AgesGameContent.AssetRoot).GetInitialOamFlags(0x62, Subid) & 0xf8) | visual.BasePalette
            : null;
        public bool Finished { get; private set; }
        public bool NativeInitializationPending => State == 0 && !Finished;
        public bool GraphicsOnlyOnRoomArrival => false;
        public byte? PendingGraphicsHeader => index != 0 && NativeInitializationPending
            ? InteractionGraphicsHeaders.For(AgesGameContent.AssetRoot).Get(0x62, Subid) : null;
        public Node2D? PresentationNode => null;
        public void SetTransitionDrawOffset(Vector2 offset) { }
        internal Vector2 DrawPosition
        {
            get
            {
                int y = Native[0x4b];
                if (!Past && y >= 0xd8) y -= 0x100;
                return new(Native[0x4d], y);
            }
        }

        public void BindNativeInteractionSlot(int slot)
        {
            _native = new(owner._world.RuntimeState, slot);
            Native.Clear();
            Native[0x40] = 1;
            Native[0x41] = 0x62;
            Native[0x42] = Subid;
            Native[0x43] = index;
            if (index != 0 && !Past) Native[0x47] = owner._record.SoundCounter;
        }
        public void ReleaseNativeInteractionSlot() => Delete();
        private void Delete()
        {
            if (Finished) return;
            Finished = true;
            Native.Clear();
        }

        public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
        {
            switch (State)
            {
                case 0:
                    Native[0x44] = index == 0 ? 1 : 2;
                    if (index == 0)
                    {
                        Native[0x77] = owner._record.SpawnDelays[0];
                        if (Past) Native[0x47] = owner._record.SoundInitialCounter;
                        return;
                    }
                    InitializePiece();
                    return;
                case 1:
                    UpdateSpawner();
                    return;
                case 2:
                    UpdatePiece();
                    return;
            }
        }

        private void InitializePiece()
        {
            var source = owner._record.Pieces[index - 1];
            Native.Position = owner._cameraOrigin.Floor() + new Vector2(source.X, source.Y);
            Native.SetWord(0x50, owner._record.InitialSpeedY);
            Native.SetWord(0x52, owner._record.InitialSpeedX);
            if (Past) Native.SetWord(0x54, owner._record.AccelerationX);
            else
            {
                Native[0x7a] = owner._record.SparkleInitialDelay;
                Native.SetWord(0x7c, source.AccelerationY);
                Native.SetWord(0x7e, source.AccelerationX);
            }
            var first = owner._database.Visual(Past ? "confetti-past" : "confetti-left");
            var second = Past ? first : owner._database.Visual("confetti-right");
            Animation = new EnemyAnimationPlayer(owner, Past ? 1 : 2);
            Animation.Load(EnemyVisualSource.LoadComposite([first.Sprite], AgesGameContent.AssetRoot),
                Past ? [first.Animation] : [first.Animation, second.Animation], first.TileBase, first.Palette);
            Animation.SetAnimation(0);
            PublishAnimation();
            Native[0x5a] = 0x80;
        }

        private void UpdateSpawner()
        {
            if (Past && --Native[0x47] == 0)
            {
                Native[0x47] = owner._record.SoundCounter;
                owner._sound.PlaySound(owner._record.Sound);
            }
            if (--Native[0x77] != 0) return;
            if (!Past) Native[0x77] = 1; // source retries present flowers at the next visit when full
            if (!owner.TrySpawnPiece()) return;
            Native[0x46] = owner._spawnedPieces;
            if (!Past) owner._sound.PlaySound(owner._record.Sound);
            if (owner._spawnedPieces == owner._record.ConfettiPieces) { Delete(); return; }
            Native[0x77] = owner._record.SpawnDelays[owner._spawnedPieces];
        }

        private void UpdatePiece()
        {
            if (Past)
            {
                int speedX = unchecked((short)(Native.Word(0x52) + Native.Word(0x54)));
                Native.SetWord(0x52, speedX);
                if (speedX < 0) { Delete(); return; }
                Native.SetWord(0x4a, Native.Word(0x4a) + Native.Word(0x50));
                Native.SetWord(0x4c, Native.Word(0x4c) + speedX);
                return;
            }
            if (--Native[0x47] == 0)
            {
                Native[0x47] = owner._record.SoundCounter;
                owner._sound.PlaySound(owner._record.Sound);
            }
            if (--Native[0x7a] == 0)
            {
                Native[0x7a] = owner._record.SparkleRepeatDelay;
                owner.TrySpawnSparkle(Native.Position.Floor());
            }
            var step = MakuConfettiMotion.Advance(Native.Word(0x4a), Native.Word(0x4c),
                unchecked((short)Native.Word(0x50)), unchecked((short)Native.Word(0x52)),
                unchecked((short)Native.Word(0x7c)), unchecked((short)Native.Word(0x7e)),
                owner._record.YOffsetFixed, owner._record.YSpeedLimit, owner._record.XSpeedLimit, owner._record.DeleteY);
            Native.SetWord(0x4a, step.Y);
            Native.SetWord(0x4c, step.X);
            Native.SetWord(0x50, step.SpeedY);
            Native.SetWord(0x52, step.SpeedX);
            Native.SetWord(0x7c, step.AccelerationY);
            Native.SetWord(0x7e, step.AccelerationX);
            if (!step.Alive) { Delete(); return; }
            int direction = step.SpeedX < 0 ? 1 : 0;
            if (Native[0x48] != direction)
            {
                Native[0x48] = direction;
                Animation!.SetAnimation(direction);
                PublishAnimation();
            }
        }

        private void PublishAnimation()
        {
            Native[0x60] = Animation!.RemainingUpdates;
            Native[0x61] = Animation.CurrentParameter;
        }
    }
}
