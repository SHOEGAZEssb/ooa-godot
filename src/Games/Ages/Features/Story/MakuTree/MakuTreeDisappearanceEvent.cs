
namespace Oracles;

/// <summary>Runs the one-shot Maku Tree disappearance in room $0:$38.</summary>
internal sealed class MakuTreeDisappearanceEvent : RoomCutsceneCommandHost, IRoomEntryEvent,
    ICutsceneCommandHost, IUpdatesDuringDialogueRoomEvent
{
    private const string MakuTreeActor = "MakuTree";
    private const string PaletteFadeDoneGate = "palette-fade-done";
    private const string CutsceneTriggerBinding = "wCutsceneTrigger";
    private const string CutsceneStateBinding = "wTmpcfc0.genericCutscene.state";
    private readonly RoomEventContext _context;
    private readonly MakuTreeCutsceneDatabase _database = new();
    private readonly MakuTreeCutsceneRecord _record;
    private readonly NativeScriptInputControl _input;
    private CutsceneCommandRunner _runner;
    private MakuTreeRoomEntity? _treeEntity;
    private MakuFlowerRoomEntity? _flower;
    private bool _initializationPending;
    private OracleRoomData? _eventRoom;
    private NpcCharacter? _makuTree;
    private int _paletteCycleIndex;
    private int _paletteHeader;
    private bool _paletteCycling;
    private bool _finishPending;

    public MakuTreeDisappearanceEvent(RoomEventContext context)
    {
        _context = context;
        _record = _database.Record;
        _runner = new CutsceneCommandRunner(this);
        _input = new(context.Entities.RuntimeState);
    }

    public bool HasState => _initializationPending || _runner.Active || _finishPending;
    public bool BlocksGameplay => false;
    public bool MenusDisabled => HasState;
    public bool OwnsGameLogic => _paletteCycling || _finishPending;
    public bool RequiresRoomEventUpdate => false;
    internal int PaletteHeader => _paletteHeader;
    internal int Counter => _runner.Counter;
    internal int CurrentCommandIndex =>
        _runner.CurrentCommand?.Source.CommandIndex ?? -1;
    internal MakuTreeCutsceneDatabase Database => _database;
    internal bool Completed =>
        _context.Rooms.SaveData.HasGlobalFlag(AgesGlobalFlag.MakuTreeDisappeared);

    public bool Matches(int group, OracleRoomData room) =>
        group == _record.Group && room.Id == _record.Room;

    public void Start(OracleRoomData room)
    {
        _runner.Clear();
        _finishPending = false;
        _makuTree = _context.RequireNpc(
            _record.Group,
            _record.Room,
            _record.InteractionId,
            _record.SubId,
            "INTERAC_MAKU_TREE");

        if (Completed)
            ClearEventRoomPalette(); // the full-white reload retires the old room's override.

        _eventRoom = room;
        _initializationPending = true;
        _paletteCycleIndex = 0;
        _paletteCycling = false;
        _treeEntity = new MakuTreeRoomEntity(_makuTree, _context, _record, this);
        _context.Entities.ReplaceEventOwnedNpc(_makuTree, _treeEntity);
    }

    internal void InitializeTreeSlot(MakuTreeRoomEntity tree)
    {
        _initializationPending = false;
        if (Completed)
        {
            // makuTree.s:@state01 deletes on the first physical visit, not room parsing.
            tree.Delete();
            return;
        }
        _runner = new CutsceneCommandRunner(this, tree.Npc.NativeState);
        tree.WriteByte(0x42, 1); // makuTree.s: state00 reroutes to subid $01.
        tree.WriteByte(0x40, 0x81);
        tree.SetHighTextIndex(0x05);
        _paletteCycleIndex = 0;
        _paletteHeader = _record.InitialPaletteHeader;
        _paletteCycling = false;
        _eventRoom!.SetTemporaryBackgroundPalette(
            _database.BackgroundPalettes, _paletteHeader);
        _context.RoomView.QueueRedraw();
        tree.Npc.AppendScriptGraphics(_record.ExtraSprite);
        tree.Npc.SetScriptAnimation(_record.Animation0);
        // RoomEntityManager runs before the interaction script in this port.
        // Freeze its generic animation path so this event can reproduce the
        // original interactionRunScript -> interactionAnimate ordering.
        tree.Npc.SetAnimationRate(0.0f);
        tree.Npc.SetFixedDrawPriority(ObjectDrawPriority.FixedLowPriorityZIndex); // makuTree.s: objectSetVisible83
        _flower = _context.Entities.TryAllocateInteraction(() => new MakuFlowerRoomEntity(
            _context, new MakuTreeAdviceDatabase(), tree.Npc, () => tree.ReadByte(0x7b), () => tree.ReadByte(0x42)));
        _runner.Start(_database.Commands);
        _runner.AdvanceFrame();
        _context.SimulatedInput.Install([
            new(_record.InputIdleFrames, 0), new(_record.InputRightFrames, 0x10),
            new(_record.InputStopFrames, 0), new(_record.InputUpFrames, 0x40),
            new(_record.InputTailFrames, 0), new(0xffff, 0)], this);
        _context.Player.Face(Vector2I.Up);
        AdvanceTreeSlot();
    }

    public void UpdateFrame() { }
    public void UpdateDuringDialogueFrame() { }

    internal void AdvanceTreeSlot()
    {
        if (_runner.Active) _runner.AdvanceFrame();
        _makuTree?.AdvanceAnimationUpdates(1);
    }

    internal void AdvanceBeforeObjects()
    {
        // makuTreeDisappearingCutsceneHandler runs before updateAllObjects.
        if (_finishPending)
        {
            Finish();
            return;
        }

        if (_paletteCycling && (_context.Entities.FrameCounter & 0x07) == 0)
        {
            _paletteCycleIndex = (_paletteCycleIndex + 1) & 0x03;
            _paletteHeader = _paletteCycleIndex;
            _eventRoom!.SetTemporaryBackgroundPalette(
                _database.BackgroundPalettes, _paletteHeader);
            _context.RoomView.QueueRedraw();
        }
    }

    public void Cancel()
    {
        _context.SimulatedInput.Cancel(this);
        _input.Cancel();
        _initializationPending = false;
        ClearEventRoomPalette();
        if (_flower is not null) _context.Entities.RetireEntity(_flower);
        _flower = null;
        _treeEntity = null;
        if (GodotObject.IsInstanceValid(_makuTree))
            _makuTree!.SetAnimationRate(1.0f);
        _makuTree = null;
        _runner.Clear();
        _paletteCycling = false;
        _finishPending = false;

    }

    private void Finish()
    {
        _finishPending = false;
        _paletteCycling = false;
        // the cutscene handler starts the transition's endless fade effect on
        // the same update that it sets GLOBALFLAG_0c and the hardcoded warp.
        // It does not reload the tileset palette first, so PALH_8f must remain
        // on the unswapped room until the fade reaches white and reloads it.
        _context.Sound.PlaySound(SoundId.SndFadeOut);
        _input.SetMenuEnabled(_context.Player, true);
        _context.SimulatedInput.SetEnabled(0);
        _context.Entities.RuntimeState.SetField("wLinkStateParameter", 0);
        _input.SetDisabledObjects(1);
        // makuTreeDisappearingCutsceneHandler sets GLOBALFLAG_0c and room bit
        // 0. The preceding typed native command has already reproduced the
        // interaction script's incMakuTreeState call.
        _context.Rooms.SaveData.SetGlobalFlag(AgesGlobalFlag.MakuTreeDisappeared);
        // the cutscene handler sets bit 0 in room 0:38. For overworld rooms,
        // getAdjustedRoomGroup interprets ROOMFLAG_LAYOUTSWAP by loading the
        // corresponding group+2 tileset and layout on re-entry.
        _context.Rooms.SetLayoutSwapped(_record.Group, _record.Room);

        Warp warp = new Warp(
            _record.Group,
            _record.Room,
            -1,
            0,
            _record.SourceTransition,
            _record.DestinationGroup,
            _record.DestinationRoom,
            _record.DestinationPosition,
            _record.DestinationParameter,
            _record.DestinationTransition, NativeFadeDelay: 4);
        // wWarpTransition2=$83 takes the delayed (divisor 4) white fade path.
        _context.Transitions.ApplyNativeCutsceneWarp(_context.Player, warp);
    }

    public override RoomEventContext Context => _context;
    public override void SetInputEnabled(bool enabled) =>
        throw UnsupportedCommand($"set input enabled={enabled}");
    public override void SetGlobalFlag(int flag) =>
        throw UnsupportedCommand($"set global flag ${flag:x2}");
    bool ICutsceneCommandHost.HasActorBinding(CutsceneActorId actor) =>
        actor.Value == "MakuTree";

    void ICutsceneCommandHost.SetMenuEnabled(bool enabled)
    {
        if (enabled)
        {
            throw new InvalidOperationException(
                "makuTree_subid01Script_body cannot enable the menu.");
        }

        _input.SetMenuEnabled(_context.Player, false);
    }

    bool ICutsceneCommandHost.GateOpen(string gate)
    {
        if (gate != PaletteFadeDoneGate)
            throw new InvalidOperationException($"Unknown Maku Tree script gate '{gate}'.");

        // checkpalettefadedone reads the live palette-thread state.
        return _context.Transitions.NativePaletteThreadMode == 0;
    }

    void ICutsceneCommandHost.ShowText(int textId, string message)
    {
        string expected = textId switch
        {
            0x0564 => _record.IntroText,
            0x0540 => _record.AhhText,
            0x0541 => _record.HelpText,
            _ => throw new InvalidOperationException(
                $"Maku Tree command stream requested unknown TX_{textId:x4}.")
        };
        if (message != expected)
        {
            throw new InvalidOperationException(
                $"Maku Tree TX_{textId:x4} text diverges from imported metadata.");
        }
        _context.ShowDialogue(message, _record.TextboxPosition, sourceTextId: textId);
    }

    void ICutsceneCommandHost.SetActorAnimation(
        string actor,
        int animation,
        string encodedAnimation)
    {
        _treeEntity!.WriteByte(0x7b, animation); // makuTree_setAnimation stores the flower's parent mode.
        RequireMakuTree(actor).SetScriptAnimation(encodedAnimation);
    }

    public override void InitializeActorCollisionRadii(string actor) =>
        RequireMakuTree(actor).InitializeCollisionRadii();

    void ICutsceneCommandHost.SetActorCollisionRadii(
        string actor,
        int radiusY,
        int radiusX) =>
        RequireMakuTree(actor).SetCollisionRadii(radiusY, radiusX);

    void ICutsceneCommandHost.SetActorButtonSensitive(string actor)
    {
        // makeabuttonsensitive registers the interaction with the original
        // engine's talk-object list. This event owns dialogue dispatch here,
        // but actor validation keeps malformed imported records from passing.
        RequireMakuTree(actor).SetScriptButtonSensitive(true);
        RequireMakuTree(actor).RegisterScriptButton(replace: true);
    }

    void ICutsceneCommandHost.SetActorVisible(string actor, bool visible) =>
        RequireMakuTree(actor).SetScriptVisible(visible);

    internal void BeginDisappearance() => _paletteCycling = true;

    void ICutsceneCommandHost.WriteMemory(string binding, int value)
    {
        switch (binding, value)
        {
            case (CutsceneTriggerBinding, 0x07):
                _context.Entities.RuntimeState.SetField("wCutsceneTrigger", 0x07);
                break;
            case (CutsceneStateBinding, 0x01):
                _finishPending = true;
                _context.Entities.RuntimeState.SetWramByte(0xcfc0, 1);
                break;
            default:
                throw new InvalidOperationException(
                    $"Maku Tree script cannot write '{binding}'=${value:x2}.");
        }
    }

    void ICutsceneCommandHost.RunNativeHandler(string handler)
    {
        if (handler != "incMakuTreeState")
            throw new InvalidOperationException($"Unknown Maku Tree native handler '{handler}'.");

        _context.Rooms.SaveData.SetMakuTreeState(
            Math.Min(_context.Rooms.SaveData.MakuTreeState + 1, 0xff));
    }

    void ICutsceneCommandHost.ScriptEnded()
    {
        if (!_finishPending)
        {
            throw new InvalidOperationException(
                "Maku Tree script ended without scheduling cutscene-handler state 1.");
        }
    }

    private NpcCharacter RequireMakuTree(string actor)
    {
        if (actor != MakuTreeActor || _makuTree is null)
            throw new InvalidOperationException($"Unknown Maku Tree command actor '{actor}'.");
        return _makuTree;
    }

    private void ClearEventRoomPalette()
    {
        _eventRoom?.ClearTemporaryBackgroundPalette(_context.AnimationTick());
        _eventRoom = null;
    }
}
