namespace Oracles;

internal sealed partial class DekuScrubEnemy : CoveredEnemyCharacter
{
    private const int TextGroup = 0x4500, RequiredHits = 2, HitFlashFrames = 12;
    private const int HideAnimation = 6, SurrenderAnimation = 7, ShootParameter = 1, EndParameter = 0xff;
    private readonly OracleRoomData _room;
    private readonly RoomEntityManager _owner;
    private readonly Func<CoveredEnemyCharacter, SpinyBeetleCoverCharacter?> _createCover;
    private SpinyBeetleCoverCharacter? _cover;
    private bool _talkPending;
    internal readonly DekuScrubEnemyData Data;
    internal readonly int TextId;
    internal DekuScrubState State { get; private set; }
    internal int Counter { get; set; }
    internal int HitsLeft { get; private set; }
    internal int Angle { get; private set; }
    internal override bool InitializationPending => State == DekuScrubState.Initializing;
    private bool _collisionEnabled;
    private readonly bool _initialCollision;
    internal override bool CollisionEnabled => _collisionEnabled;
    internal override int CoverZ => Data.Height[State switch
    {
        DekuScrubState.Emerging or DekuScrubState.Hiding => 2,
        DekuScrubState.Firing or DekuScrubState.Defeated => 3,
        _ => 0
    }];

    internal DekuScrubEnemy(ImportedEnemyDefinition record, OracleRoomData room, Vector2 position, int text,
        int collisionMode, DekuScrubEnemyData data, RoomEntityManager owner,
        Func<CoveredEnemyCharacter, SpinyBeetleCoverCharacter?> createCover)
    {
        Data = data;
        _room = room;
        _owner = owner;
        _createCover = createCover;
        _initialCollision = (collisionMode & ObjectCollisionFlags.Enabled) != 0;
        TextId = TextGroup | text;
        var covers = EnemyCoverData.For(record.AssetRoot);
        var bush = covers[record.SubId];
        // bushOrRock.s @checkDisableDestruction overrides only the collision mode.
        InitializeCovered(record, room, position,
            new(record.SubId, bush.Tile, covers.RockMode, bush.Debris, covers.ScrubAllowsGrab), positionedOam: true);
        Visible = false;
        ZIndex = ObjectDrawPriority.FixedLowPriorityZIndex;
    }

    internal void InitializeState()
    {
        if (!InitializationPending) return;
        _owner.Random.Next();
        // enemyData enables collision even while hidden until the first retreat.
        _collisionEnabled = _initialCollision;
        _cover = _createCover(this);
        if (_cover is null) return;
        const byte emptyTile = 0, solid = 0x0f;
        _room.SetPositionTileAndCollision(Position, emptyTile, solid, _owner.AnimationTick(), preserveRenderedTile: true);
        _owner.OnRoomTileChanged();
        State = DekuScrubState.Waiting;
        Counter = unchecked((byte)(Counter + 1));
        HitsLeft = RequiredHits;
    }

    internal override void DetachCover() => _cover = null;

    internal void HitByProjectile()
    {
        HitsLeft = unchecked((byte)(HitsLeft - 1));
        InvincibilityCounter = HitFlashFrames;
        DeferNativeHitStatus();
    }

    internal void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        bool hit = NativeHitPending;
        if (BeginFrame())
        {
            if (hit && HitsLeft == 0)
            {
                State = DekuScrubState.Defeated;
                if (_cover is not null) _cover.Health = 0;
            }
            return;
        }

        var delta = (frame.Player.Position.Floor() - Position).Abs();
        bool close = delta.X + delta.Y < Data.Distance;
        switch (State)
        {
            case DekuScrubState.Initializing:
                InitializeState();
                return;
            case DekuScrubState.Waiting:
                if (close) return;
                Counter = unchecked((byte)(Counter - 1));
                if (Counter != 0) return;
                Counter = Data.EmergeFrames;
                State = DekuScrubState.Emerging;
                RestartAnimation(0);
                Visible = true;
                return;
            case DekuScrubState.Emerging:
                if (close) { HideInBush(); return; }
                if (--Counter != 0) break;
                int aim = OracleObjectMovement.Shared.RelativeAngle(Position, frame.LinkTarget ?? frame.Player.Position);
                int shot = Data.Aim[aim];
                if (shot == 0) { HideInBush(); return; }
                Angle = shot;
                _collisionEnabled = true;
                State = DekuScrubState.Firing;
                const int eighthTurn = ObjectAngle.FullTurn / 8;
                RestartAnimation(Data.Fire[(Angle - ObjectAngle.Right) / eighthTurn]);
                return;
            case DekuScrubState.Firing:
                if (close || AnimationParameter == EndParameter) { HideInBush(); return; }
                if (AnimationParameter == ShootParameter)
                {
                    Animation.ConsumeParameter();
                    TrySpawnNativePart(new DekuScrubShotSpawn(this, Angle), spawns);
                }
                break;
            case DekuScrubState.Hiding:
                if (AnimationParameter != EndParameter) break;
                State = DekuScrubState.Waiting;
                Visible = false;
                return;
            case DekuScrubState.Defeated:
                _collisionEnabled = false;
                State = DekuScrubState.Talking;
                RestartAnimation(SurrenderAnimation);
                goto case DekuScrubState.Talking;
            case DekuScrubState.Talking:
                ZIndex = ObjectDrawPriority.RelativeToLink(Position.Y, frame.Player.Position.Y, 0);
                if (!_talkPending) break;
                _talkPending = false;
                _owner.OnRoomEntityDialogueRequested(TextId, Data.Text(TextId), Position);
                return;
        }
        AdvanceAnimation();
    }

    private void HideInBush()
    {
        _collisionEnabled = false;
        State = DekuScrubState.Hiding;
        Counter = Data.HideFrames;
        RestartAnimation(HideAnimation);
    }

    internal bool TryInteract(Player player)
    {
        if (State != DekuScrubState.Talking) return false;
        const int reach = 10;
        var delta = (player.Position.Floor() + (Vector2)player.FacingVector * reach - Position).Abs();
        if (delta.X >= Record.RadiusX || delta.Y >= Record.RadiusY) return false;
        _talkPending = true;
        player.ApplyObjectInteractionGrace();
        return true;
    }
}

internal enum DekuScrubState { Initializing, Waiting = 8, Emerging, Firing, Hiding, Defeated, Talking }
