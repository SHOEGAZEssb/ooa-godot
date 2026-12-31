namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateTokayDimitriScrollPhaseRom()
    {
        foreach (bool batched in new[] { false, true })
        {
            var save = OracleSaveData.CreateStandardGame(OracleGame.Ages);
            save.SetGlobalFlag(AgesGlobalFlag.PregameIntroDone);
            save.SetGlobalFlag(GlobalFlag.IntroDone);
            InitializeTransientSession(save);
            _inventory.GiveTreasure(TreasureId.Essence, 2);
            _saveData.SetRoomFlag(0, 0xba, 0x40);
            LoadValidationRoom(0, 0xba);
            _player.WarpTo(new(24, 4));
            UpdatePushingStateForValidation(_player, Vector2.Up);
            CheckRoomExit(_player);
            FailIf(!_transitions.ScrollActive || _rooms.CurrentRoom.Id != 0xaa,
                "Hungry Tokay phase fixture must enter the genuine north scroll.");
            var tokays = _entities.EntityAdapters<TokayNpcRoomEntity>()
                .Where(slot => slot.Npc.Record.SubId is 0x0f or 0x10)
                .OrderBy(slot => slot.Npc.Record.SubId).ToArray();
            FailIf(tokays.Length != 2, "Both source Tokay slots must be allocated.");
            var native = new SomariaRom(_saveData, _random.CaptureState(), _currentRoom, 0,
                (int)_player.Position.X, (int)_player.Position.Y);
            native.InitializeLinkGameplay();
            int[] addresses = tokays.Select(slot => 0xd040 + _entities.InteractionSlot(slot.Npc) * 256).ToArray();
            for (int i = 0; i < tokays.Length; i++)
            {
                int at = addresses[i];
                native[at] = 1;
                native[at + 1] = AgesInteractionId.Tokay;
                native[at + 2] = checked((byte)tokays[i].Npc.Record.SubId);
                native[at + 11] = checked((byte)tokays[i].Npc.Position.Y);
                native[at + 13] = checked((byte)tokays[i].Npc.Position.X);
            }

            int updates = 0;
            bool wasScrolling = true;
            void Visit()
            {
                // The native cutscene clears scroll mode after its object
                // pass; the terminal scroll still visits always-update actors.
                native[AgesWramAddress.wScrollMode] = wasScrolling ? (byte)8 : (byte)1;
                native.AdvanceInteractions(_entities.FrameCounter);
                wasScrolling = _transitions.ScrollActive;
                updates++;
                for (int i = 0; i < tokays.Length; i++)
                    FailIf(tokays[i].NativeEnabled != native[addresses[i]],
                        $"Tokay native scroll visit {updates}: actual enabled byte differs at slot {i}.");
                int secondAt = addresses[1];
                int pc = native.Word(secondAt + 0x18);
                int command = pc switch
                {
                    0x61db => 0, // tokayWithDimitri2Script
                    0x61e1 => 1, // jumpifmemoryset companion var3e
                    0x61e7 => 2, // direct ROM scriptjump
                    0x61eb => 4, // wait30 installed, next native byte is setangle
                    _ => throw new InvalidOperationException($"Unexpected native second Tokay script address 0x{pc:x4}.")
                };
                // The managed wait command retains its cursor until the
                // counter expires; the original cursor points past it.
                var script = tokays[1].Script!;
                FailIf(script.CurrentCommandIndex != command ||
                    script.NativeCounter1 != native[secondAt + 6] ||
                    tokays[1].Npc.CurrentAnimationCounter != native[secondAt + 0x20],
                    $"Tokay native scroll visit {updates}: PC 0x{pc:x4}, clone command {script.CurrentCommandIndex}, " +
                    $"wait {native[secondAt + 6]}/{script.NativeCounter1}, " +
                    $"animation {native[secondAt + 0x20]}/{tokays[1].Npc.CurrentAnimationCounter}.");
            }

            while (_transitions.ScrollActive && updates < 90)
                StepGameplayUpdates(1, Vector2.Zero, batched: batched, afterUpdate: Visit);
            for (int i = 0; i < 5 && !_dialogue.IsOpen; i++)
                StepGameplayUpdates(1, Vector2.Zero, batched: batched, afterUpdate: Visit);
            FailIf(!_dialogue.IsOpen || _transitions.ScrollActive ||
                _runtimeState.ReadField("wDisabledObjects") != 0x81,
                "First hungry Tokay must open its original textbox after scrolling.");
            // Preserve the second interpreter's current instruction during
            // the text gate, then compare the real peer-signal handoff.
            for (int i = 0; i < 3; i++)
                StepGameplayUpdates(1, Vector2.Zero, batched: batched, afterUpdate: Visit);
            _dialogue.Close();
            native[0xcba0] = 0;
            for (int i = 0; i < 3 && tokays[1].Script!.NativeCounter1 == 0; i++)
                StepGameplayUpdates(1, Vector2.Zero, batched: batched, afterUpdate: Visit);
            FailIf(tokays[1].Script!.NativeCounter1 != 30 ||
                _runtimeState.ReadField("wDisabledObjects") != native[0xcc8a] ||
                _runtimeState.ReadField("wMenuDisabled") != native[0xcc02],
                "Source peer-signal handoff must install wait30 and matching input masks.");
            _dialogue.Close();
        }
    }
}
