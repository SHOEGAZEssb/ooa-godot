
namespace Oracles;

/// <summary>
/// Native INTERAC_ESSENCE $7f state 1-7 and
/// mainScripts.essenceScript_essenceGetCutscene for imported dungeons.
/// </summary>
internal sealed class DungeonEssenceEvent(
    RoomSession rooms, Player player, InventoryState inventory,
    OracleSoundEngine sound, RoomTransitionController transitions, DialogueBox dialogue,
    Action<DungeonEssence> showDialogue) : IRoomEvent
{

    private readonly NativeScriptInputControl _input = new(rooms.RuntimeState);
    private DungeonEssence? _essence;
    private DungeonEssenceEventPhase _phase;
    private int _counter;
    private CutsceneCommandRunner? _script;
    private OracleRoomData? _darkenedRoom;

    public bool HasState => _phase != DungeonEssenceEventPhase.Inactive;
    public bool BlocksGameplay => HasState && _input.LinkDisabled;
    internal int Counter => _phase == DungeonEssenceEventPhase.Script ? _script!.NativeCounter1 : _counter;
    internal bool TracksEssence => _essence is not null;

    internal void Begin(DungeonEssence essence, Player triggeringPlayer)
    {
        if (HasState || !ReferenceEquals(triggeringPlayer, player))
            return;
        _essence = essence;
        _phase = DungeonEssenceEventPhase.AwaitingHeldPose;
        essence.BindNativeScriptState(() => ReadNativeScriptState(essence));
        // essence.s state1 keeps ordinary Link behind the shared masks.
        player.ClearNativeItemParents();
        _input.SetDisabledObjects(0x81);_input.SetLinkCollisionsAndMenuDisabled(0x81);
        player.Face(Vector2I.Up);
        _darkenedRoom=rooms.CurrentRoom;
        transitions.BeginNativeRoomDarkening(-16); // darkenRoom: target $f0.
        sound.PlaySound(SoundId.SndDropEssence);
        sound.PlaySound(SoundId.SndCtrlSlowFadeOut);
    }

    // The motion owner ends at state 5. The shared interpreter owns
    // state6's actual 8-bit wait counter and this event owns state7.
    private (int? State, int? Counter) ReadNativeScriptState(DungeonEssence essence)
    {
        if (!ReferenceEquals(_essence, essence)) return (null, null);
        return _phase switch
        {
            DungeonEssenceEventPhase.AwaitingHeldPose or DungeonEssenceEventPhase.Dialogue => (5, null),
            DungeonEssenceEventPhase.Script => (6, _script!.NativeCounter1),
            DungeonEssenceEventPhase.WarpDelay => (7, _counter),
            _ => (null, null)
        };
    }

    public void UpdateFrame()
    {
        switch (_phase)
        {
            case DungeonEssenceEventPhase.Inactive:
                return;

            case DungeonEssenceEventPhase.AwaitingHeldPose:
                if (_essence?.ReadyForDialogue != true)
                    return;
                // essence.s keeps disabledObjects=$81 through the exit warp;
                // its script never clears that mask. WarpTo resets state04.
                player.RequestGetItemState(0x01);
                showDialogue(_essence);
                rooms.SaveData.SetRoomFlag(
                    _essence.Group,
                    _essence.Room,
                    OracleSaveData.RoomFlagItem);
                inventory.GiveTreasure(
                    TreasureId.Essence,
                    _essence.EssenceIndex);
                // TREASURE_ESSENCE's collection row requests
                // MUS_GET_ESSENCE while TX_000e is open. The later native
                // script deliberately replaces it with MUS_ESSENCE.
                sound.PlaySound(SoundId.MusGetEssence);
                _phase = DungeonEssenceEventPhase.Dialogue;
                return;

            case DungeonEssenceEventPhase.Dialogue:
                if (dialogue.IsOpen)
                    return;
                // native state5 only installs the script and clears its
                // counters. State6 starts executing it on the next update.
                _counter = 0;
                _script = new(new EssenceScriptHost(_essence!, sound));
                _script.Start(CutsceneCommandCatalog.Load(rooms.AssetRoot + "cutscenes/essence_get_commands.tsv"));
                _phase = DungeonEssenceEventPhase.Script;
                return;

            case DungeonEssenceEventPhase.Script:
                _script!.AdvanceFrame();
                if (_script.Active) return;
                // state6's scriptend falls through state7 on this visit,
                // immediately decrementing the freshly installed 30 to 29.
                _counter = 29;
                _phase = DungeonEssenceEventPhase.WarpDelay;
                return;

            case DungeonEssenceEventPhase.WarpDelay:
                if (--_counter != 0)
                    return;
                Finish();
                return;
        }
    }

    private sealed class EssenceScriptHost(DungeonEssence essence, OracleSoundEngine sound) : CutsceneCommandHost
    {
        public override bool ScriptExecutionBlocked => false;
        public override void PlaySound(int cue) => sound.PlaySound(cue);
        public override void ScriptEnded() { }
        public override void RunNativeHandler(string handler)
        {
            switch (handler)
            {
                case "StartSwirl": essence.StartEnergySwirl(); break;
                case "StopSwirl": essence.StopEnergySwirl(); break;
                default: throw UnsupportedCommand(handler);
            }
        }
    }

    internal void AdvancePaletteBeforeObjects()
    {if(_darkenedRoom is not null)transitions.AdvanceNativeRoomColorFade(_darkenedRoom);}

    public void Cancel()
    {
        _input.Cancel();
        if (_essence is not null &&
            GodotObject.IsInstanceValid(_essence))
        {
            _essence.StopEnergySwirl();
            player.CancelGetItemState();
            _essence.ReleasePlayerPose();
        }
        _essence = null;
        _script?.Clear();
        _script = null;
        _phase = DungeonEssenceEventPhase.Inactive;
        _counter = 0;
        if(_darkenedRoom is not null)
        {
            transitions.CancelNativeRoomColorFade(_darkenedRoom);
            if(ReferenceEquals(_darkenedRoom,rooms.CurrentRoom))_darkenedRoom.SetTemporaryBackgroundPaletteOffset(0);
            _darkenedRoom=null;
        }
    }

    private void Finish()
    {
        _input.Relinquish(); // the source keeps both masks through the exit warp.
        sound.ClearActiveMusic();
        transitions.ApplyWarpWithDelayedFadeOut(
            player,
            _essence?.ExitWarp ?? throw new InvalidOperationException(
                "The essence get event has no active essence."),
            // essence.s state 7 clears wActiveMusic; checkPlayRoomMusic
            // returns while it is zero until the destination script resumes music.
            suppressDestinationMusic: true);
        StaticObjectState.Clear(rooms.RuntimeState); // essence.s state7, after warp/music publication.
        // state7's last decrement is zero. applyWarpTransition2 selects
        // cutscene03, which does not visit objects while the palette fades.
        // Leave the actual terminal state/counter on the still-allocated
        // source object until the room loader retires that object.
        int terminalCounter = _counter;
        _essence!.BindNativeScriptState(() => (7, terminalCounter));
        _script?.Clear();
        _script = null;
        // the two-hand pose survives the source-room fade and Player.WarpTo
        // clears it when the destination loads. The source interaction itself
        // is freed there, so retaining it would leave CancelAll holding a
        // disposed Godot object on the next ordinary room change.
        _essence = null;
        _phase = DungeonEssenceEventPhase.Inactive;
    }

}

internal enum DungeonEssenceEventPhase
{
    Inactive,
    AwaitingHeldPose,
    Dialogue,
    Script,
    WarpDelay
}
