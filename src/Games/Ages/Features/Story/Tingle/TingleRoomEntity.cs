
namespace Oracles;

/// <summary>
/// INTERAC_TINGLE $c8:$00. The independently dispatched balloon PART
/// owns its native slot, bobbing motion and hit detection.
/// </summary>
internal sealed partial class TingleRoomEntity : Node2D,
    IRoomEntity,
    IFixedRoomEntity,
    IScreenTransitionPreloadRoomEntity,
    IAlwaysUpdateDuringScreenTransitionRoomEntity,
    IUpdatesDuringDialogueRoomEntity,
    IUpdatesDuringRoomEntityFreeze,
    IRoomBlocker,
    ITalkTarget,
    IOrdinaryNpcEntity,
    IObjectCollisionHeightRoomEntity, INativeObjectGraphicsInitialization, INativeInteractionSlotBinding
{
    public NativeObjectPool NativePool => NativeObjectPool.Interaction;
    public byte? PendingGraphicsHeader => _state == 0
        ? InteractionGraphicsHeaders.For(_tingle.AssetRoot).Get(_tingle.Record.Id, _tingle.Record.SubId) : null;
    private readonly RoomEntityManager _world;
    private readonly TingleDatabase _database;
    private readonly InventoryState _inventory;
    private readonly TingleRecord _record;
    private readonly NpcCharacter _tingle;
    private readonly NpcCharacter _balloon;
    private int _state;
    private int _counter;
    private int _zFixed;
    private int _speedZ;
    private TingleBalloonPartRoomEntity? _balloonPart;
    private TingleEvent? _script;

    private NativeInteractionState? _allocation;
    public Node2D Node => this;
    public TransitionOffsetNode2D NativeDrawNode => _tingle;
    internal int? NativeEnabled => _allocation?[0x40];
    internal NativeInteractionState NativeScriptState => _allocation ??
        throw new InvalidOperationException("Tingle has no physical interaction allocation.");
    internal int NativeFallCounter => _counter;
    internal int NativeFallSpeedZ => _speedZ;
    public void BindNativeInteractionSlot(int slot)
    {
        _allocation = new(_world.RuntimeState, slot);
        _allocation[0x40] = 1;
        _allocation[0x41] = _tingle.Record.Id;
        _allocation[0x42] = _tingle.Record.SubId;
        _allocation.Position = _tingle.Position;
    }
    public void ReleaseNativeInteractionSlot()
    {
        _allocation?.Clear();
        _allocation = null;
    }
    public bool UpdatesDuringRoomEntityFreeze => true;
    internal void BindScript(TingleEvent? script) => _script = script;
    public NpcCharacter Npc => _tingle;
    internal bool Grounded => _state == 4;
    internal bool BalloonActive => _balloonPart is { Finished: false };
    internal int State => _state;
    internal int ZFixed => _zFixed;
    internal int BalloonCounter => BalloonActive ? _balloonPart!.Counter : _counter;
    internal int BalloonSpeedZ => BalloonActive ? _balloonPart!.SpeedZ : _speedZ;
    internal bool KoolooActive => _allocation?[0x7f] != 0 &&
        _tingle.CurrentScriptAnimationSource == _database.Animation("tingle", 3);
    internal bool KoolooComplete => _allocation?[0x7f] == 0 && !KoolooActive;
    public int CollisionZ => _zFixed >> 8;

    internal bool HasEnoughSeedTypes => _allocation?[0x7e] > 0;

    internal TingleRoomEntity(
        NpcRecord record,
        TingleDatabase database,
        InventoryState inventory, RoomEntityManager world)
    {
        if (!database.Matches(record) || record.Implementation !=
            NpcImplementationClassification.SpecializedNative)
        {
            throw new InvalidOperationException(
                $"NPC {record.Group:x1}:{record.Room:x2} " +
                $"${record.Id:x2}:${record.SubId:x2} cannot use Tingle's native owner.");
        }

        _world = world;
        _database = database;
        _record = database.Record;
        _inventory = inventory;
        // Tingle's state zero does not set Z; the balloon publishes its high byte.

        _tingle = new NpcCharacter
        {
            Name = "Tingle",
            // objectSetVisiblec0 fixes airborne Tingle at source priority $00.
            // His first grounded interactionAnimateAsNpc update replaces this
            // with Link-relative priority.
            ZIndex = ObjectDrawPriority.InFrontOfLinkZIndex
        };
        _tingle.Initialize(record, AgesGameContent.AssetRoot);
        _tingle.SetScriptAnimation(database.Animation("tingle", 0));
        _tingle.SetScriptButtonSensitive(false);
        _tingle.SetBlocksLink(false);
        _tingle.SetScriptVisible(false);

        string balloonAnimation = database.Animation("balloon", 0);
        NpcRecord balloonRecord = record with
        {
            TextId = 0,
            TileBase = _record.BalloonTileBase,
            Palette = _record.BalloonPalette,
            DefaultAnimation = 0,
            CanFace = false,
            UpAnimation = balloonAnimation,
            RightAnimation = balloonAnimation,
            DownAnimation = balloonAnimation,
            LeftAnimation = balloonAnimation,
            Message = string.Empty
        };
        _balloon = new NpcCharacter
        {
            Name = "TingleBalloon",
            ZIndex = ObjectDrawPriority.InFrontOfLinkZIndex
        };
        _balloon.Initialize(balloonRecord, AgesGameContent.AssetRoot);
        _balloon.SetScriptAnimation(balloonAnimation);
        _balloon.SetBlocksLink(false);
        _balloon.SetScriptVisible(false);

        AddChild(_tingle);
        Name = "TingleInteraction";
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(
        ICollection<RoomEntitySpawn> spawns)
    {
        if (_state == 0) InitializeNative();
        return ScreenTransitionPresentation.Visible;
    }

    public void SetTransitionDrawOffset(Vector2 offset)
    {
        _tingle.SetTransitionDrawOffset(offset);
    }

    public void OnRetired()
    {
        if (_balloonPart is null && GodotObject.IsInstanceValid(_balloon))
            _balloon.Free();
    }

    public void UpdateDuringScreenTransition(RoomEntityFrame frame) =>
        AdvancePhysical(player: null, spawns: null);

    public void UpdateFrame(
        RoomEntityFrame frame,
        ICollection<RoomEntitySpawn> spawns) =>
        AdvancePhysical(frame.Player, spawns);

    public bool BlocksLink(Vector2 linkCenter) =>
        Grounded && _tingle.BlocksLinkCenter(linkCenter);

    public NpcCharacter? FindTalkTarget(Player player) =>
        Grounded && !KoolooActive &&
        _tingle.CanScriptTalkTo(
            player,
            NpcCharacter.CollisionRadius,
            NpcCharacter.CollisionRadius,
            NpcCharacter.AButtonPointOffset)
            ? _tingle
            : null;

    // Existing component fixtures call the source collision helper directly.
    public bool ApplySwordHit(Rect2 hitbox, Vector2 sourcePosition, int damage,
        EnemyKnockbackStrength knockbackStrength, ICollection<RoomEntitySpawn> spawns) =>
        _balloonPart?.ApplySwordHit(hitbox, sourcePosition, damage, knockbackStrength, spawns) == true;

    public bool ApplyItemCollision(RoomEntityItemCollision collision, Rect2 hitbox,
        Vector2 sourcePosition, int damage, ICollection<RoomEntitySpawn> spawns) =>
        _balloonPart?.ApplyItemCollision(collision, hitbox, sourcePosition, damage, spawns) == true;

    internal void PublishBalloonZ(int z)
    {
        // partCode44 copies only Part.zh to Interaction.zh.
        _zFixed = unchecked((short)(z & 0xff00));
        UpdateZOffsets();
    }

    internal void BalloonPopped() => _state = 2;

    private void InitializeNative()
    {
        _state = 1;
        if (_allocation is { } allocation)
        {
            allocation[0x40] |= 0x80;
            // tingle.s state0 retains the actual sufficient seed-type count.
            int seeds = 0;
            for (int treasure = TreasureId.EmberSeeds; treasure <= TreasureId.EmberSeeds + 4; treasure++)
                if (_inventory.HasTreasure(treasure)) seeds++;
            allocation[0x7e] = seeds >= _record.SeedThreshold ? seeds : 0;
            allocation[0x70] = 0x9e; // interactionSetHighTextIndex(TX_1e00).
            allocation[0x73] = 0x1e;
        }
        _tingle.SetScriptVisible(true);
        _tingle.SetExplicitDrawPriority(ObjectDrawPriority.FixedHighPriorityZIndex, withTerrainEffects: true);

        if (!_world.PartSlotAvailable) return;
        _balloonPart = new TingleBalloonPartRoomEntity(this, _balloon, _database);
        _world.AddEntity(_balloonPart);
    }

    internal void SetInteractionEnabled(bool enabled) =>
        _tingle.SetScriptButtonSensitive(enabled && Grounded);

    internal void StartKooloo()
    {
        if (!Grounded)
            throw new InvalidOperationException("Airborne Tingle cannot start kooloo-limpah.");
        NativeScriptState[0x7f] = 1;
        ApplyKoolooAnimation();
    }

    internal void ApplyKoolooAnimation()
    {
        if (!Grounded || NativeScriptState[0x7f] == 0)
            throw new InvalidOperationException("Kooloo animation requires the script's native var3f signal.");
        _tingle.SetScriptAnimation(_database.Animation("tingle", 3));
    }

    private void AdvancePhysical(
        Player? player,
        ICollection<RoomEntitySpawn>? spawns)
    {
        switch (_state)
        {
            case 0:
                InitializeNative();
                return;
            case 1:
                return;
            case 2:
                _state = 3;
                _counter = _record.FallWait;
                _speedZ = 0;
                _tingle.SetScriptAnimation(_database.Animation("tingle", 2));
                return;
            case 3:
                if (_counter > 0)
                {
                    _counter--;
                    return;
                }
                if (!OracleObjectMath.UpdateSpeedZ(
                        ref _zFixed, ref _speedZ, _record.FallGravity))
                {
                    UpdateZOffsets();
                    return;
                }
                _state = 4;
                _script?.InitializeActor(this);
                _zFixed = 0;
                _speedZ = 0;
                _tingle.SetScriptAnimation(_database.Animation("tingle", 1));
                _tingle.SetScriptButtonSensitive(true);
                _tingle.SetBlocksLink(true);
                UpdateZOffsets();
                return;
            case 4:
                NativeScriptState[0x7d] = unchecked((byte)(_inventory.SeedSatchelLevel - 1));
                _script?.UpdateActor(this);
                if (player is null)
                    _tingle.AdvanceAnimationUpdates(1);
                else
                    _tingle.AnimateAsNpcOneUpdate(player);
                AdvanceKooloo(spawns);
                return;
            default:
                throw new InvalidOperationException(
                    $"INTERAC_TINGLE entered unsupported state ${_state:x2}.");
        }
    }

    private void AdvanceKooloo(ICollection<RoomEntitySpawn>? spawns)
    {
        if (!KoolooActive) return;
        int parameter = _tingle.CurrentAnimationParameter;
        if ((parameter & 0x01) != 0)
        {
            _speedZ = _record.KoolooSpeedZ;
            if (spawns is null)
            {
                throw new InvalidOperationException(
                    "INTERAC_TINGLE $c8:$00 cannot create its three " +
                    "INTERAC_SPARKLE $84:$00 children during a transition.");
            }
            foreach (Vector2 offset in _record.KoolooSparkleOffsets)
            {
                spawns.Add(new TingleKoolooSparkleSpawn(
                    _tingle.Position + offset,
                    _record.KoolooSparkleAngle,
                    _database.KoolooSparkleVisual));
            }
        }

        bool landed = OracleObjectMath.UpdateSpeedZ(
            ref _zFixed, ref _speedZ, _record.KoolooGravity);
        UpdateZOffsets();
        if (!landed || (parameter & 0x80) == 0)
            return;

        NativeScriptState[0x7f] = 0;
        _tingle.SetScriptAnimation(_database.Animation("tingle", 1));
    }

    private void UpdateZOffsets()
    {
        Vector2 offset = new(0, _zFixed >> 8);
        _tingle.SetScriptDrawOffset(offset);

    }
}

// tingleBalloon.s writes through getFreeInteractionSlot's failure pointer;
// other explosion producers have distinct checked/retry policies.
internal sealed record TingleBalloonExplosionSpawn(
    Vector2 Position, int ZOffset, InteractionExplosionVisual Visual)
    : RoomEntitySpawn(UpdateThisFrame: true);
