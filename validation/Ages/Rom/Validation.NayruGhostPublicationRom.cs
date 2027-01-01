
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateNayruGhostAdmissionRom()
    {
        ReinitializeGameplayForValidation(); _saveData.SetGlobalFlag(GlobalFlag.IntroDone,false);
        LoadNayruIntroValidationRoom();
        var owner = _roomEvents.Get<NayruIntroEvent>();
        var context = (ICutsceneCommandHost)owner;
        context.RunNativeHandler("SetupNayruPossessionScene");
        context.RunNativeHandler("SpawnGhostVeran");
        var ghost = owner.ActorRegistry["GhostVeran"];
        int slot = _entities.InteractionSlot(ghost), address = 0xd040+slot*0x100;
        var native = new SomariaRom(_saveData,_random.CaptureState(),_currentRoom,0,120,112);
        native.InitializeLinkGameplay();
        native[address] = 1; native[address+1] = 0x3e; native[address+2] = 0;
        native.Word(address+0xa,(int)(ghost.Position.Y*256));
        native.Word(address+0xc,(int)(ghost.Position.X*256));
        native.AdvanceInteractions();
        var captured = TasObjectSlots.CaptureSlot(_gameplaySession!,_player,true, "interaction", slot);
        FailIf(native[address] != 0x81 || native[address+4] != 1 ||
            captured.occupied != true || !captured.fields.ContainsKey("enabled") ||
            Convert.ToInt32(captured.fields["enabled"]) != native[address] ||
            !captured.fields.TryGetValue("state", out var state) || Convert.ToInt32(state) != native[address+4],
            "Ghost Veran actual state-zero admission must publish the native always-update bit.");
        owner.Cancel(); _entities.Clear();
    }

    [Godot.IgnoreMember]
    private void ValidateNayruGhostPublicationRom()
    {
        foreach (bool batched in new[] { false, true })
        {
            ReinitializeGameplayForValidation(); _saveData.SetGlobalFlag(GlobalFlag.IntroDone, false);
            LoadNayruIntroValidationRoom();
            var owner = _roomEvents.Get<NayruIntroEvent>();
            // the isolated source substate is after the singing scene, not
            // part of the gathering controller's live animal scripts.
            ((ICutsceneCommandHost)owner).RunNativeHandler("SetupNayruPossessionScene");
            foreach (var note in _entities.EntityAdapters<FloatingMusicNoteRoomEntity>().ToArray())
                _entities.RetireEntity(note);
            F1Set(owner, "_nayruStage", NayruStage.Script);
            var source = new NayruIntroEventDatabase().Commands[0].Source;
            owner.CommandRunner.Start([new CutsceneWaitFramesCommand(source, 1000)]);
            var actor = owner.ActorRegistry.Spawn("GhostVeran", "GhostVeran", new(88.25f, 48.5f));
            _player.WarpTo(new(120, 112)); _player.BeginCutsceneControl(owner: owner);
            _runtimeState.SetWramByte(AgesWramAddress.wDisabledObjects, 1);
            _runtimeState.SetWramByte(AgesWramAddress.wWarpsDisabled, 1);
            _runtimeState.SetWramByte(0xcfd0, 0x17); _runtimeState.SetWramByte(0xcfd2, 0);
            var native = new SomariaRom(_saveData, _random.CaptureState(), _currentRoom, 0, 120, 112);
            native.InitializeLinkGameplay(); native[0xcc8a] = 1; native[0xcc6e] = 1;
            int at = 0xd040 + _entities.InteractionSlot(actor) * 256;
            native[at] = 0x81; native[at + 1] = 0x3e; native[at + 4] = 1; native[at + 5] = 7;
            native.Word(at + 10, 0x3080); native.Word(at + 12, 0x5840);
            native[0xcfd0] = 0x17; native[0xcfd2] = 0;
            // declared substate7 boundary: the actual native handler installs
            // part2 and executes setcoords/wait30 in this same slot.
            owner.GhostScript.Start(actor); native.AdvanceInteractions();
            FailIf(owner.GhostScript.PrecisePosition != new Vector2(120.25f, 36.5f) || native[at + 5] != 8,
                "Ghost part2 entry must retain incoming low coordinate bytes and fall through substate8.");
            int visits = 0, upward = 0, downward = 0;
            bool heldUp = false, heldDown = false;
            void Seed() { for (int i = 0; i < 4; i++) { byte value = (byte)(0xa5 + i); native[0xcec0 + i] = value; _runtimeState.SetWramByte(0xcec0 + i, value); } }
            void Step(int count) => StepGameplayUpdates(count, Vector2.Zero, batched: batched, afterUpdate: () =>
            {
                int y = native.Word(at + 10); native.AdvanceInteractions(); visits++;
                if (native[at] != 0 && native.Word(at + 10) != y)
                { if (native[at + 9] == 0) upward++; else downward++; }
                Vector2 nativePosition = new(native.Word(at + 12) / 256f, native.Word(at + 10) / 256f);
                FailIf(owner.GhostScript.Active != (native[at] != 0),
                    $"Ghost Veran $3e:$00 part2 visit {visits}: active {owner.GhostScript.Active}/ROM {native[at] != 0}.");
                FailIf(native[at] != 0 && owner.GhostScript.PrecisePosition != nativePosition,
                    $"Ghost Veran $3e:$00 part2 visit {visits}: coordinates {owner.GhostScript.PrecisePosition}/ROM {nativePosition}.");
                for (int i = 0; i < 4; i++)
                    FailIf(_runtimeState.ReadWramByte(0xcec0 + i) != native[0xcec0 + i],
                        $"Ghost Veran $3e:$00 part2 visit {visits}: movement byte ${0xcec0 + i:x4} differs.");
                FailIf(_runtimeState.ReadWramByte(0xcfd0) != native[0xcfd0],
                    $"Ghost Veran $3e:$00 part2 visit {visits}: phase ${_runtimeState.ReadWramByte(0xcfd0):x2}/ROM ${native[0xcfd0]:x2}.");
                Seed();
            });
            Seed();
            while (owner.GhostScript.Active && visits < 260)
            {
                if (owner.GhostScript.Runner.CurrentCommand is CutsceneMemoryGateCommand)
                { _runtimeState.SetWramByte(0xcfd2, 0xff); native[0xcfd2] = 0xff; }
                bool hold = !heldUp && upward == 3 || !heldDown && downward == 3;
                if (hold)
                {
                    if (downward != 0) heldDown = true; else heldUp = true;
                    _dialogue.ShowMessage("Ghost movement waits for text.", _player.Position.Y); native[0xcba0] = 1;
                    int before = upward + downward; Step(3);
                    FailIf(upward + downward != before, "Ghost scripted movement must freeze during native active text.");
                    _dialogue.Close(); native[0xcba0] = 0;
                }
                Step(1);
            }
            FailIf(owner.GhostScript.Active || upward != 0x44 || downward != 0x22 || !heldUp || !heldDown ||
                _runtimeState.ReadWramByte(0xcfd0) != 0x1a || actor.Active,
                "Ghost part2 must complete68 quarter-speed up and34 half-speed down movements, both text holds, phase1a and deletion.");
            owner.Cancel(); _entities.Clear();
        }
    }
}
