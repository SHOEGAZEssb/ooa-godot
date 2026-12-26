
namespace Oracles;

/// <summary>
/// Invisible INTERAC_PIRATE $c4:$04. The native push counter and script A-button
/// loop share the Tokay Eyeball insertion sequence.
/// </summary>
internal sealed partial class TokayEyeballSlotRoomEntity : Node2D,
    INativeInteractionRoomEntity,
    IFixedRoomEntity,
    IRoomBlocker,
    IRoomPushableEntity,
    IPlayerInteractable,
    IPlayerRestriction,
    IRoomEntityLifetime,
    IScreenTransitionPreloadRoomEntity
{
    public NativeObjectPool NativePool => NativeObjectPool.Interaction;
    private const float CombinedLinkRadius = 11.0f;
    private readonly NpcRecord _placement;
    private readonly TokayEntranceEyeDatabase _database;
    private readonly TokayEyeballSlotRecord _record;
    private readonly OracleRoomData _room;
    private readonly OracleSaveData _save;
    private readonly InventoryState _inventory;
    private readonly Action<int, string, Vector2> _showText;
    private readonly Action<int> _playSound;
    private readonly Action<int> _beginScreenShake;
    private readonly Action<int, int> _resetRoomMusic;
    private readonly Action _roomTileChanged;
    private readonly Func<long> _animationTick;
    private TokayEyeballSlotState _state;
    private readonly RoomEntityManager _entities;
    private CutsceneCommandRunner _runner;
    private NativeInteractionState? _native;
    private Player? _player;
    private ICollection<RoomEntitySpawn> _spawns = [];
    private bool _inputHeld;
    private int _pushCounter { get => _native?[0x7f] ?? 0; set => _native![0x7f] = value; }
    private Vector2 _pushInput;
    private bool _scriptHasEyeball;
    public bool NativeInitializationPending => !Finished && (_native?[0x44] ?? 0) == 0;

    public Node2D Node => this;
    public bool Finished => _state == TokayEyeballSlotState.Finished;
    public bool DisablesSword => SequenceActive;
    public bool DisablesItems => SequenceActive;
    public bool DisablesMovement => SequenceActive;
    public bool DisablesMenus => SequenceActive;
    public bool DisablesRingTransformations => SequenceActive;
    public bool DisablesScreenTransitions => SequenceActive;
    internal TokayEyeballSlotState State => _state;
    internal int Counter => _runner.Counter;
    internal int PushCounter => _pushCounter;
    private bool SequenceActive => _state is not (
        TokayEyeballSlotState.Waiting or TokayEyeballSlotState.Finished);

    internal TokayEyeballSlotRoomEntity(
        NpcRecord placement,
        TokayEntranceEyeDatabase database,
        OracleRoomData room,
        OracleSaveData save,
        InventoryState inventory,
        Action<int, string, Vector2> showText,
        Action<int> playSound,
        Action<int> beginScreenShake,
        Action<int, int> resetRoomMusic,
        Action roomTileChanged,
        Func<long> animationTick,
        RoomEntityManager entities)
    {
        _placement = placement;
        _database = database;
        _record = database.Slot;
        _room = room;
        _save = save;
        _inventory = inventory;
        _showText = showText;
        _playSound = playSound;
        _beginScreenShake = beginScreenShake;
        _resetRoomMusic = resetRoomMusic;
        _roomTileChanged = roomTileChanged;
        _animationTick = animationTick;
        _entities = entities;
        _runner = new(new TokayEyeballSlotScriptHost(this));
        TreeExiting += () => { _runner.Clear(); ReleaseInput(); };
        if (placement is not { Group: 1, Room: 0xba, Id: AgesInteractionId.Pirate, SubId: 0x04 })
            throw new ArgumentOutOfRangeException(nameof(placement));
        Name = "TokayEyeballSocket";
        Position = new Vector2(placement.X, placement.Y);
        Visible = false;
    }

    public void BindNativeInteractionSlot(int slot)
    {
        _native = new(_entities.RuntimeState, slot);
        _native.Clear();
        _native[0x40] = 1; _native[0x41] = _record.Id; _native[0x42] = _record.SubId;
        _native.Position = Position;
        _runner = new(new TokayEyeballSlotScriptHost(this), _native);
    }

    public void ReleaseNativeInteractionSlot()
    {
        _runner.Clear(); ReleaseInput();
        _native?.Clear(); _state = TokayEyeballSlotState.Finished;
    }

    private void InitializeNative()
    {
        if (_save.HasRoomFlag(_record.Group, _record.Room, (byte)_record.RoomFlag))
        { ReleaseNativeInteractionSlot(); return; }
        _native![0x44] = 3;
        _pushCounter = _record.PushDelay;
        _scriptHasEyeball = _inventory.HasTreasure(_record.Treasure);
    }

    public void UpdatePushAttempt(
        Vector2 linkPosition,
        Vector2I facing,
        Vector2 movementInput)
    {
        _pushInput = facing == Vector2I.Up ? movementInput : Vector2.Zero;
    }

    private void UpdateWaiting(Player player)
    {
        Vector2 delta = OracleObjectMath.ToPixelPosition(player.Position) - Position;
        // pirate.s resets on failed contact/centering, then still decrements.
        // objectCheckCenteredWithLink includes both endpoints of +/-$05.
        bool touching = !player.IsDying && player.TopDownAirZ is >= -7 and < 7 &&
            delta.X is >= -12 and < 12 && delta.Y is >= -12 and < 12;
        bool centered = Mathf.Abs(delta.X) <= 5 || Mathf.Abs(delta.Y) <= 5;
        bool pushing = InteractableTilePushGeometry.TryGetCardinalInput(_pushInput, out var direction) &&
            direction == Vector2I.Up;
        _pushInput = Vector2.Zero;
        if (!touching || !centered || !pushing ||
            Input.IsActionPressed("attack") || Input.IsActionPressed("item"))
            ResetPush();

        _pushCounter--;
        if (_pushCounter != 0)
            return;
        ResetPush();
        if (!_inventory.HasTreasure(_record.Treasure))
        {
            _showText(_placement.TextId, _placement.Message, Position);
            return;
        }
        if (!CollisionsEnabled(player))
            return;
        _state = TokayEyeballSlotState.BeginInsert;
    }

    private static bool CollisionsEnabled(Player player) =>
        !player.IsDying && !player.CutsceneControlled &&
        !player.BraceletLiftCollisionsDisabled && player.AcceptsRoomEntityContact;

    public bool TryInteract(Player player)
    {
        if (NativeInitializationPending || _state != TokayEyeballSlotState.Waiting || !CollisionsEnabled(player))
            return false;
        Vector2 point = OracleObjectMath.ToPixelPosition(player.Position) +
            player.FacingVector * NpcCharacter.AButtonPointOffset;
        Vector2 delta = point - Position;
        if (delta.X is < -6 or >= 6 || delta.Y is < -6 or >= 6)
            return false;
        // pirateSubid4Script selects this loop once, before waiting for A.
        if (_scriptHasEyeball)
            _state = TokayEyeballSlotState.BeginInsert;
        else
            _showText(_placement.TextId, _placement.Message, Position);
        return true;
    }

    public void UpdateFrame(
        RoomEntityFrame frame,
        ICollection<RoomEntitySpawn> spawns)
    {
        _player = frame.Player; _spawns = spawns;
        if (NativeInitializationPending) { InitializeNative(); return; }
        switch (_state)
        {
            case TokayEyeballSlotState.Waiting:
                UpdateWaiting(frame.Player);
                if (_state == TokayEyeballSlotState.BeginInsert)
                    BeginInsert();
                return;
            case TokayEyeballSlotState.Finished:
                return;

            case TokayEyeballSlotState.BeginInsert:
                BeginInsert();
                return;

            case TokayEyeballSlotState.EyeWait:
            case TokayEyeballSlotState.ShakeWait:
            case TokayEyeballSlotState.OpenWait:
                _runner.AdvanceFrame();
                return;

            default:
                throw new InvalidOperationException(
                    $"Unsupported Tokay eyeball socket state {_state} from " +
                    $"{_record.Source}.");
        }
    }

    public bool BlocksLink(Vector2 linkCenter)
    {
        if (NativeInitializationPending || _state != TokayEyeballSlotState.Waiting)
            return false;
        Vector2 delta = linkCenter - Position;
        return Mathf.Abs(delta.X) < CombinedLinkRadius &&
            Mathf.Abs(delta.Y) < CombinedLinkRadius;
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(
        ICollection<RoomEntitySpawn> spawns)
    {
        _ = spawns;
        if (NativeInitializationPending) InitializeNative();
        return ScreenTransitionPresentation.Hidden;
    }

    public void SetTransitionDrawOffset(Vector2 offset) { }

    private void BeginInsert()
    {
        _inputHeld = true;
        _entities.RuntimeState.SetWramByte(AgesWramAddress.wDisabledObjects, 0x81);
        _entities.RuntimeState.SetWramByte(AgesWramAddress.wMenuDisabled, 0x80);
        _player!.ClearNativeItemParents();
        _playSound(SoundId.SndCtrlStopMusic);
        _state = TokayEyeballSlotState.EyeWait;
        _runner.Start(_database.SocketCommands);
        _runner.AdvanceFrame();
    }

    internal bool ScriptBlocked => _entities.IsScriptTextActive() || _player?.IsDying == true;
    internal void WriteScriptRoomFlag(int flag) => _save.SetRoomFlag(_record.Group, _record.Room, checked((byte)flag));
    internal void PlayScriptSound(int sound) => _playSound(sound);
    internal void ResetScriptMusic() => _resetRoomMusic(_record.Group, _record.Room);
    internal bool RunScriptNative(string handler)
    {
        switch (handler)
        {
            case "SpawnInsertedEye": _spawns.Add(new TokayEntranceEyeSpawn(_database.InsertedEye)); break;
            case "ShakeScreen": _beginScreenShake(_record.ShakeFrames); _state = TokayEyeballSlotState.ShakeWait; break;
            case "OpenEntrance": OpenEntrance(_spawns); _state = TokayEyeballSlotState.OpenWait; break;
            case "ConsumeEyeball": _inventory.LoseTreasure(_record.Treasure); break;
            default: return false;
        }
        return true;
    }
    internal void CompleteScript() => ReleaseNativeInteractionSlot();
    internal void SetNativePosition(Vector2 position) { Position = position; _native!.Position = position; }
    internal void EnableScriptInput()
    {
        // scriptCmd_enableInput unconditionally clears both live bytes.
        _inputHeld = false;
        _entities.RuntimeState.SetWramByte(AgesWramAddress.wDisabledObjects, 0);
        _entities.RuntimeState.SetWramByte(AgesWramAddress.wMenuDisabled, 0);
    }
    internal void ReleaseInput()
    {
        if (!_inputHeld) return;
        _inputHeld = false;
        if (_entities.RuntimeState.ReadWramByte(AgesWramAddress.wDisabledObjects) == 0x81)
            _entities.RuntimeState.SetWramByte(AgesWramAddress.wDisabledObjects, 0);
        if (_entities.RuntimeState.ReadWramByte(AgesWramAddress.wMenuDisabled) == 0x80)
            _entities.RuntimeState.SetWramByte(AgesWramAddress.wMenuDisabled, 0);
    }

    private void OpenEntrance(ICollection<RoomEntitySpawn> spawns)
    {
        for (int index = 0; index < _record.OpenTiles.Length; index++)
        {
            int packed = _record.OpenPosition + index;
            Vector2 point = new(
                (packed & 0x0f) * OracleRoomData.MetatileSize + 8,
                (packed >> 4) * OracleRoomData.MetatileSize + 8);
            _room.SetPositionTileAndCollision(
                point,
                checked((byte)_record.OpenTiles[index]),
                collision: null,
                _animationTick());
        }
        _roomTileChanged();
        _playSound(SoundId.SndDoorClose);
        spawns.Add(new PuzzlePuffSpawn(
            new Vector2(_record.PuffX, _record.PuffY), Sound: SoundId.MusNone));
    }

    private void ResetPush() => _pushCounter = _record.PushDelay;
}

internal enum TokayEyeballSlotState
{
    Waiting,
    BeginInsert,
    EyeWait,
    ShakeWait,
    OpenWait,
    Finished
}
