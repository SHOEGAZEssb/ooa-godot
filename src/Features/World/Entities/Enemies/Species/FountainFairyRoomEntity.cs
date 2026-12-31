
namespace Oracles;

/// <summary>ENEMY_GREAT_FAIRY $38, the noncombat fountain encounter.</summary>
internal sealed partial class FountainFairyRoomEntity : TransitionOffsetNode2D,
    IRoomEntity, IFixedRoomEntity, IRoomEntityLifetime, IRoomEnemyCounterEntity, IPlayerRestriction,
    IScreenTransitionPreloadRoomEntity, IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze
{
    public bool UpdatesDuringDialogue => State == 0;
    public bool UpdatesDuringRoomEntityFreeze => State == 0;
    private readonly FountainFairyDatabase _database;
    private readonly EnemyAnimationPlayer _animation;
    private const int AppearancePuffSubId = 0x02;
    private const int PuffCompleteMask = 0x80;
    private const byte DisableLinkAndCompanion = 0x21;
    private const byte DisableMenu = 0x80;
    private const int FullRefillQuarters = 0x40; // constants/common/other.s: MAX_LINK_HEALTH
    private readonly RoomEntityManager _world;
    private readonly int _flags;
    private int _puffSlot;
    private Player? _controlledPlayer;
    private int _counter;
    private int _remainingHearts;
    private byte _floatCounter;

    public Node2D Node => this;
    public bool CountsAsEnemy => !Finished && (_flags & EnemyCombatSourceDescriptor.Uncounted) == 0;
    public bool Finished { get; private set; }
    internal int State { get; private set; }
    internal int Height { get; private set; } = -16;
    internal int HeartCount { get; private set; }
    public bool DisablesSword => _controlledPlayer is not null;
    public bool DisablesItems => DisablesSword;
    public bool DisablesMovement => DisablesSword;
    public bool DisablesMenus => DisablesSword;
    public bool DisablesPlayerContact => DisablesSword;
    public bool DisablesCompanion => DisablesSword;

    internal FountainFairyRoomEntity(ImportedEnemyDefinition visual,
        FountainFairyDatabase database, Vector2 position, RoomEntityManager world, int flags)
    {
        AssetRoot = visual.AssetRoot;
        _database = database;
        _world = world;
        _flags = flags;
        Position = position;
        Name = "FountainFairy_38_00";
        Visible = false;
        _animation = new EnemyAnimationPlayer(this, visual.Animations.Length);
        _animation.Load(EnemyVisualSource.LoadComposite(visual.Sprites, visual.AssetRoot),
            visual.Animations, visual.TileBase, visual.Palette,
            sourceGrayscaleInverted: visual.SourceGrayscaleInverted, positionedOam: true);
        _animation.SetAnimation(0);
    }

    void IRoomEntity.SetTransitionDrawOffset(Vector2 offset) => SetTransitionDrawOffset(offset);

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        // only source state 0 runs during incoming-room initialization.
        InitializeState();
        return ScreenTransitionPresentation.Hidden;
    }

    private void InitializeState()
    {
        if (State != 0) return;
        _world.Random.Next(); // bank0.s: enemyStandardUpdate initializes var3d before enemyCode38.
        State = 1;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (Finished) return;
        switch (State)
        {
            case 0:
                InitializeState();
                return;
            case 1:
                // greatFairy_createPuff retries before changing state or starting music.
                _puffSlot = _world.TryCreateVirePuff(Position, Height, AppearancePuffSubId);
                if (_puffSlot < 0) return;
                _counter = 0x11;
                State = 2;
                _world.SetNativeActiveMusic(SoundId.MusFairyFountain);
                return;
            case 2:
                if ((_world.InteractionAnimationParameter(_puffSlot) & PuffCompleteMask) == 0) return;
                State = 3;
                goto case 3;
            case 3:
                if (frame.Player.NativeObjectVulnerable && LinkApproached(frame.LinkTarget ?? frame.Player.EnemyContactPosition))
                {
                    _controlledPlayer = frame.Player;
                    _world.RuntimeState.SetField("wMenuDisabled", DisableMenu);
                    _world.RuntimeState.SetField("wDisabledObjects", DisableLinkAndCompanion);
                    // greatFairy_state3 disables Link and the companion without replacing Link's object.
                    frame.Player.BeginCutsceneControl(owner: this, retainsNativeNormalDispatch: true);
                    bool full = frame.Player.HealthQuarters == frame.Player.MaxHealthQuarters;
                    State = full ? 8 : 4;
                    if (full) _counter = 30;
                    int text = full ? 0x4105 : 0x4100;
                    _world.OnRoomEntityDialogueRequested(text, _database.Text(text), frame.Player.Position);
                }
                break;
            case 4:
                State = 5;
                _counter = 12;
                _remainingHearts = 9;
                goto case 5;
            case 5:
                PlayHealingSound(frame.Counter);
                if (--_counter == 0)
                {
                    _counter = 12;
                    if (--_remainingHearts == 0)
                    {
                        _counter = 30;
                        State = 6;
                    }
                    else
                    {
                        // greatFairy.s increments var31 only after the checked
                        // PART$30 allocation succeeds; the cadence still advances.
                        if (_world.TryCreatePart(new FountainFairyHeartSpawn(this))) HeartCount++;
                    }
                }
                break;
            case 6:
                PlayHealingSound(frame.Counter);
                if (--_counter != 0) break;
                State = 7;
                frame.Player.Inventory.GiveTreasure(TreasureId.HeartRefill, FullRefillQuarters);
                goto case 7;
            case 7:
                // source falls through from state 6, including a second sound
                // request on its zero update when wFrameCounter & $07 is zero.
                PlayHealingSound(frame.Counter);
                if (HeartCount != 0) break;
                State = 8;
                _counter = 30;
                goto case 8;
            case 8:
                if (--_counter != 0) break;
                _counter = 60;
                State = 9;
                ReleasePlayer();
                _world.OnSoundRequested(SoundId.SndFairyCutscene);
                goto case 9;
            case 9:
                if (--_counter == 0)
                {
                    Finished = true;
                    _world.RetainPlacementCount(_flags); // plain enemyDelete leaves wNumEnemies intact.
                    Visible = false;
                    return;
                }
                break;
            default:
                throw new InvalidOperationException($"ENEMY_GREAT_FAIRY $38: invalid state ${State:x2}.");
        }
        Animate(frame.Player);
        if (State == 9 && (_counter & 1) == 0) Visible = false;
    }

    private bool LinkApproached(Vector2 target) =>
        (((int)target.Y - (int)Position.Y - 0x10) & 0xff) < 0x21 &&
        (((int)target.X - (int)Position.X + 0x18) & 0xff) < 0x31;

    private void Animate(Player player)
    {
        _floatCounter = unchecked((byte)(_floatCounter - 1));
        if ((_floatCounter & 7) == 0)
        {
            int offset = ((_floatCounter & 0x18) >> 3) - 2;
            if ((_floatCounter & 0x20) == 0) offset = -offset;
            Height = offset - 16;
        }
        _animation.Advance();
        Visible = true;
        ZIndex = (Mathf.FloorToInt(player.Position.Y) & 0xff) < (Mathf.FloorToInt(Position.Y) & 0xff)
            ? ObjectDrawPriority.InFrontOfLinkZIndex : ObjectDrawPriority.BehindLinkZIndex;
        QueueRedraw();
    }

    private void PlayHealingSound(int counter)
    {
        if ((counter & 7) == 0) _world.OnSoundRequested(SoundId.SndFairyHeal);
    }

    internal FountainFairyHeartRoomEntity CreateHeart() => new(this, _database, _world.ReadDisplayedHealth, _world.RuntimeState);
    internal void HeartFinished() => HeartCount--;

    private void ReleasePlayer()
    {
        if (_controlledPlayer is null) return;
        _world.RuntimeState.SetField("wDisabledObjects", 0);
        _world.RuntimeState.SetField("wMenuDisabled", 0);
        _controlledPlayer.EndCutsceneControl(this);
        _controlledPlayer = null;
    }

    public override void _ExitTree() => ReleasePlayer();
    public override void _Draw()
    {
        if (Visible)
            DrawTexture(_animation.CurrentTexture,
                _animation.CurrentOffset + SourceOamDrawOffset + new Vector2(0, Height));
    }
}

internal sealed record FountainFairyHeartSpawn(FountainFairyRoomEntity Owner) : RoomEntitySpawn;
