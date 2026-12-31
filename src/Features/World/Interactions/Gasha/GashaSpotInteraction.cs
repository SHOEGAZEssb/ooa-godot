
namespace Oracles;

/// <summary>
/// INTERAC_GASHA_SPOT $b6. Room graphics own the sprout/tree; this object owns
/// soft-soil interaction, the nut after PART $17 signals a hit, Link's reward pose, and the
/// nine-frame background-tile disappearance sequence.
/// </summary>
internal partial class GashaSpotInteraction : TransitionOffsetNode2D
{

    private const float PlantRadius = 10.0f;
    private const int NutReadyRadius = 4, NutAirborneRadius = 6, CatchHeight = 7, GrabMask = 0xbe;
    private const int Enabled = 0x40, Id = 0x41, SubId = 0x42, Var03 = 0x43, StateOffset = 0x44,
        Angle = 0x49, Z = 0x4e, Speed = 0x50, SpeedZ = 0x54, Visibility = 0x5a,
        RadiusY = 0x66, RadiusX = 0x67, PressedA = 0x71, SoilY = 0x77, SoilX = 0x78, DiscoveryCue = 0x7c;
    private const int NutGraphic = 0x0a, TreeCenterOffset = 8, VisibleLow = 0x83, VisibleHigh = 0x80;
    private const byte DisableAllButInteractions = 0x80;

    private GashaSpotDatabase _database = null!;
    private OracleRoomData _room = null!;
    private OracleSaveData _save = null!;
    private InventoryState? _inventory;
    private Action<GashaSpotInteraction, Player> _interactionRequested = null!;
    private Action<GashaSpotInteraction, Player> _nutCaught = null!;
    private Action<Result, Player>? _rewardPresentation;
    private Func<bool>? _displayedCountersCaughtUp;
    private Action<GashaSpotInteraction>? _harvestRetired;
    private Action<int> _soundRequested = null!;
    private Action _roomTileChanged = null!;
    private Func<long> _animationTick = null!;
    private Texture2D? _texture;
    private int _renderPalette;
    internal int NativeRenderOamFlags =>
        (InteractionGraphicsHeaders.For(AssetRoot).GetInitialOamFlags(InteractionId.GashaSpot,_native[SubId]) & 0xf8) | _renderPalette;
    private Vector2 _textureOffset;
    private int _disappearanceCounter;
    private int _disappearancePhase;
    private RoomEntityManager _owner = null!;
    private NativeInteractionState _native = null!;
    private NativeScriptInputControl _control = null!;
    private int _slot;

    internal SpotRecord Spot { get; private set; }
    internal GashaSpotDatabase Database => _database;
    internal OracleSaveData Save => _save;
    internal InteractionState State
    {
        get => Finished ? InteractionState.Finished : (InteractionState)_native[StateOffset];
        private set => _native[StateOffset] = (int)value;
    }
    internal bool RestrictsPlayer => State is
        InteractionState.NutAirborne or
        InteractionState.AwaitingNutText or
        InteractionState.RewardHeld or
        InteractionState.Disappearing;
    internal bool Finished { get; private set; }
    internal int RewardType { get; private set; } = -1;
    internal int DisappearancePhase => _disappearancePhase;
    internal byte? PendingNutGraphics => State == InteractionState.Initializing &&
        _save.IsGashaSpotPlanted(Spot.SubId) && _save.GetGashaSpotKillCounter(Spot.SubId) >= _database.NutKills &&
        _owner.PartSlotAvailable
        ? InteractionGraphicsHeaders.For(AssetRoot).Get(InteractionId.GashaSpot, NutGraphic) : null;


    internal static IRoomEntity Create(GashaSpotDatabase database, SpotRecord spot, OracleRoomData room,
        OracleSaveData save, RoomEntityManager owner)
    {
        var gasha = new GashaSpotInteraction
        {
            Name = $"GashaSpot_{spot.SubId:x2}",
            ZIndex = ObjectDrawPriority.FixedHighPriorityZIndex
        };
        gasha.Initialize(owner, database, spot, room, save, owner.Inventory,
            owner.OnGashaInteractionRequested, owner.OnGashaNutCaught, owner.OnSoundRequested,
            owner.OnRoomTileChanged, owner.AnimationTick);
        return new GashaSpotRoomEntity(gasha);
    }

    internal void Initialize(
        RoomEntityManager owner,
        GashaSpotDatabase database,
        SpotRecord spot,
        OracleRoomData room,
        OracleSaveData save,
        InventoryState? inventory,
        Action<GashaSpotInteraction, Player> interactionRequested,
        Action<GashaSpotInteraction, Player> nutCaught,
        Action<int> soundRequested,
        Action roomTileChanged,
        Func<long> animationTick)
    {
        _owner = owner;
        _control = new(owner.RuntimeState);
        AssetRoot = database.AssetRoot;
        _database = database;
        Spot = spot;
        _room = room;
        _save = save;
        _inventory = inventory;
        _interactionRequested = interactionRequested;
        _nutCaught = nutCaught;
        _soundRequested = soundRequested;
        _roomTileChanged = roomTileChanged;
        _animationTick = animationTick;

        Position = spot.Position;
        Visible = false;
    }

    internal void BindSlot(int slot)
    {
        _slot = slot;
        _native = new(_owner.RuntimeState, slot);
        _native.Clear();
        _native[Enabled] = 1;
        _native[Id] = InteractionId.GashaSpot;
        _native[SubId] = Spot.SubId;
        _native.Position = Spot.Position;
    }

    internal void ReleaseSlot()
    {
        _control.Cancel();
        if (_native[Id] == InteractionId.GashaSpot) _native.Clear();
        Finished = true;
        _harvestRetired?.Invoke(this);
        _harvestRetired = null;
        _rewardPresentation = null;
        _displayedCountersCaughtUp = null;
    }

    internal void BindHarvestPresentation(Action<Result, Player> showReward,
        Func<bool> displayedCountersCaughtUp, Action<GashaSpotInteraction> retired)
    {
        _rewardPresentation = showReward;
        _displayedCountersCaughtUp = displayedCountersCaughtUp;
        _harvestRetired = retired;
    }

    internal bool TryQueueAButton(Player player)
    {
        if (State != InteractionState.WaitingForPlant || (_native[PressedA] & 1) != 0 ||
            !NativeAButtonProbe.Contains(player, _native.Position, _native[RadiusY], _native[RadiusX]))
            return false;
        _native[PressedA] = 1;
        return true;
    }

    private bool Plant()
    {
        if (State != InteractionState.AwaitingPlantChoice ||
            _room.GetMetatile(Spot.Position) != _database.SoftSoilTile ||
            _inventory?.ConsumeGashaSeed() != true)
        {
            return false;
        }
        _room.SetPositionTileAndCollision(
            Spot.Position, (byte)_database.PlantedSoilTile, 0, _animationTick());
        _save.SetGashaSpotPlanted(Spot.SubId, true);
        _save.SetGashaSpotKillCounter(Spot.SubId, 0);
        _soundRequested(SoundId.SndGetSeed);
        _roomTileChanged();
        Finished = true;
        return true;
    }

    private void LaunchNut(Player player)
    {
        // state 3 freezes the part before its first movement visit. State 4
        // moves the nut with its own gravity, starting on the following update.
        _control.SetDisabledObjects(DisableAllButInteractions);
        _control.SetMenuDisabled(DisableAllButInteractions);
        State = InteractionState.NutAirborne;
        _native[RadiusY] = _native[RadiusX] = NutAirborneRadius;
        _native.SetWord(SpeedZ, _database.NutSpeedZ);
        _native[Speed] = _database.NutSpeedRaw;
        _native[Angle] = OracleObjectMovement.Shared.RelativeAngle(Position, player.Position);
        _native[Visibility] = VisibleHigh;
        ZIndex = ObjectDrawPriority.FixedHighPriorityZIndex;
    }

    internal void UpdateFrame(Player player)
    {
        switch (State)
        {
            case InteractionState.Initializing:
                PrepareForScreenTransition();
                return;
            case InteractionState.WaitingForPlant:
                if (_native[PressedA] == 0) return;
                _native[PressedA] = 0;
                if (_inventory?.GashaSeeds > 0) State = InteractionState.AwaitingPlantChoice;
                _interactionRequested(this, player);
                return;
            case InteractionState.AwaitingPlantChoice:
                if (_owner.TextChoiceSource() is not int choice) return;
                if (choice != 0 || !Plant()) State = InteractionState.WaitingForPlant;
                return;
            case InteractionState.NutReady:
                if (_native[GashaTreePart.HitSignal] == GashaTreePart.NutHit) LaunchNut(player);
                return;
            case InteractionState.NutAirborne:
                if (_owner.RuntimeState.ReadField("wLinkDeathTrigger") != 0)
                {
                    Finished = true;
                    Visible = false;
                    return;
                }
                Vector2 radius = Vector2.One * NutAirborneRadius;
                int zFixed = (short)_native.Word(Z);
                if ((_owner.RuntimeState.ReadField("wLinkGrabState") & GrabMask) == 0 &&
                    RoomEntityManager.ObjectCollisionZOverlaps(player.EnemyContactZ, zFixed >> 8, CatchHeight) &&
                    Player.EnemyCollisionOverlaps(player.EnemyContactPosition, new(Position - radius, radius * 2)))
                {
                    State = InteractionState.AwaitingNutText;
                    _native[Visibility] = 0;
                    Visible = false;
                    _nutCaught(this, player);
                    return;
                }
                var precisePosition = _native.Position;
                Position = NativeObjectMovement.ApplySpeed(
                    _owner.RuntimeState, ref precisePosition, _native[Speed], _native[Angle]);
                _native.Position = precisePosition;
                int speedZ = (short)_native.Word(SpeedZ);
                OracleObjectMath.UpdateSpeedZ(ref zFixed, ref speedZ, _database.NutGravity);
                _native.SetWord(Z, zFixed);
                _native.SetWord(SpeedZ, speedZ);
                QueueRedraw();
                return;

            case InteractionState.AwaitingNutText:
                // gashaSpot.s state5: the physical interaction visit owns the
                // RNG calls, reward, Link request, position, graphics and text.
                if (_rewardPresentation is null || _inventory is null)
                    throw new InvalidOperationException("Gasha harvest has no reward presentation binding.");
                Result reward = GashaRewardResolver.Give(_database, Spot, _save,
                    _inventory, _owner.NextRandomValue);
                BeginReward(reward.RewardType, reward.Reward, player);
                _rewardPresentation(reward, player);
                return;

            case InteractionState.RewardHeld:
                // state6 is admitted after text and waits for the displayed
                // counters, then falls through to the first state7 decrement.
                if (_displayedCountersCaughtUp?.Invoke() == true)
                    BeginDisappearance();
                return;

            case InteractionState.Disappearing:
                UpdateDisappearance();
                return;
        }
    }

    /// <summary>
    /// INTERAC_GASHA_SPOT state 0 resolves the invisible soft-soil controller
    /// or the visible mature nut while interactions are otherwise frozen by
    /// scrolling.
    /// </summary>
    internal ScreenTransitionPresentation PrepareForScreenTransition()
    {
        if (State != InteractionState.Initializing)
        {
            return Visible
                ? ScreenTransitionPresentation.Visible
                : ScreenTransitionPresentation.Hidden;
        }

        _native[Var03] = Spot.SubId;
        if (!_save.IsGashaSpotPlanted(Spot.SubId))
        {
            if (_native[DiscoveryCue] == 0 && _inventory is not null &&
                RingEffects.DetectsSoftSoil(_inventory))
            {
                _native[DiscoveryCue] = SoundId.SndCompass;
                _soundRequested(SoundId.SndCompass);
            }
            if (_room.GetMetatile(Spot.Position) == _database.SoftSoilTile)
            {
                State = InteractionState.WaitingForPlant;
                _native[RadiusY] = _native[RadiusX] = (int)PlantRadius;
                _owner.RegisterAButtonInteractionSlot(_slot);
            }
            return ScreenTransitionPresentation.Hidden;
        }
        if (_save.GetGashaSpotKillCounter(Spot.SubId) < _database.NutKills)
        {
            Finished = true;
            return ScreenTransitionPresentation.Hidden;
        }

        // getFreePartSlot failure leaves state zero and the original soil coordinates intact.
        if (!_owner.PartSlotAvailable) return ScreenTransitionPresentation.Hidden;
        _owner.AddEntity(new GashaTreePart(_owner, _slot, GashaTreeVariant.Nut));
        _native[SoilY] = Spot.Y;
        _native[SoilX] = Spot.X;
        Position = Spot.Position + new Vector2(TreeCenterOffset, -TreeCenterOffset);
        _native.Position = Position;
        _native[RadiusY] = _native[RadiusX] = NutReadyRadius;
        State = InteractionState.NutReady;
        _native[SubId] = NutGraphic;
        SetVisual(_database.NutVisual);
        _native[Visibility] = VisibleLow;
        ZIndex = ObjectDrawPriority.FixedLowPriorityZIndex;
        Visible = true;
        return ScreenTransitionPresentation.Visible;
    }

    internal void BeginReward(
        int rewardType,
        RewardRecord reward,
        Player player)
    {
        if (State != InteractionState.AwaitingNutText || reward.Type != rewardType)
            throw new InvalidOperationException("Gasha reward began from the wrong state.");
        RewardType = rewardType;
        _native[SubId] = rewardType;
        // state5 switches interaction subid before interactionInitGraphics.
        // Publish the real header to native residency, not merely the new texture.
        if (_owner.InteractionSlots.At(_slot) is { } actor)
            _owner.ObjectGraphics.RequireForRoomObject(actor,
                InteractionGraphicsHeaders.For(AssetRoot).Get(InteractionId.GashaSpot, rewardType));
        player.RequestGetItemState(1);
        _native.SetPositionHighBytes(player.Position + new Vector2(0, -13),
            _owner.RuntimeState.ReadWramByte(0xd00f));
        Position = _native.Position;
        _native[Visibility] = VisibleHigh;
        SetVisual(reward.Visual);
        Visible = true;
        State = InteractionState.RewardHeld;
        if (rewardType != 0)
            _soundRequested(SoundId.SndGetItem);
    }

    internal void BeginDisappearance()
    {
        if (State != InteractionState.RewardHeld)
            throw new InvalidOperationException("Gasha disappearance began without a held reward.");
        _native.SetPositionHighBytes(new Vector2(_native[SoilX], _native[SoilY]));
        Position = _native.Position;
        _native[Visibility] = 0;
        Visible = false;
        _soundRequested(SoundId.SndFairyCutscene);
        _database.BeginDisappearance(_room, Spot, _animationTick());
        _roomTileChanged();
        State = InteractionState.Disappearing;
        _disappearanceCounter = _database.DisappearancePeriod - 1;
        _disappearancePhase = 0;
    }

    private void UpdateDisappearance()
    {
        _disappearanceCounter--;
        if (_disappearanceCounter > 0)
            return;
        _disappearanceCounter = _database.DisappearancePeriod;
        _disappearancePhase++;
        if (_disappearancePhase <= _database.DisappearancePhases)
        {
            _database.ApplyDisappearanceFrame(
                _room, Spot, _disappearancePhase, _animationTick());
            _roomTileChanged();
            return;
        }

        _control.SetDisabledObjects(0);
        _control.SetMenuDisabled(0);
        _save.SetGashaSpotPlanted(Spot.SubId, false);
        _database.CompleteHarvest(_room, Spot, _animationTick());
        _roomTileChanged();
        Finished = true;
    }

    private void SetVisual(GashaSpotDatabaseVisualRecord visual)
    {
        _renderPalette = visual.Palette;
        Image source = OracleGraphicsCache.LoadImage(
            AssetRoot + $"gfx/{visual.Sprite}.png");
        AnimationDefinition animation =
            OracleGraphicsCache.GetAnimationDefinition(visual.Animation);
        if (animation.Frames.Length == 0)
            throw new InvalidOperationException("Gasha visual has no animation frame.");
        (_texture, _textureOffset) = OracleOamCompositor.BuildPositionedOamTexture(
            source, animation.Frames[0].EncodedOam,
            visual.TileBase, visual.Palette,
            paletteOverride: null,
            sourceGrayscaleInverted: true);
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (Visible && _texture is not null)
        {
            DrawTexture(
                _texture,
                _textureOffset + new Vector2(0, (short)_native.Word(Z) >> 8) +
                TransitionDrawOffset);
        }
    }
}

internal enum InteractionState
{
    Initializing = 0,
    WaitingForPlant = 1,
    AwaitingPlantChoice = 2,
    NutReady = 3,
    NutAirborne,
    AwaitingNutText,
    RewardHeld,
    Disappearing,
    Finished
}
