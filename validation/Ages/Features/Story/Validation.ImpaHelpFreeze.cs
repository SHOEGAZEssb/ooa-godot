
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateImpaHelpFreeze()
    {
        foreach (bool batched in new[] { false, true })
        {
            ReinitializeGameplayForValidation();
            _saveData.SetGlobalFlag(GlobalFlag.IntroDone, false);
            var impa = _roomEvents.Get<ImpaIntroEvent>();
            for (int attempt = 0; attempt < 2; attempt++)
            {
                LoadValidationRoom(0, 0x7a);
                var help = _entities.EntityAdapters<NativeLogicOnlyRoomEntity>().Single(entity =>
                    entity.Npc.Record.Id == 0x6b && entity.Npc.Record.SubId == 0);
                FailIf(_entities.InteractionSlots.RequireIndex(help) != 2 || help.ReadByte(0x40) != 1 ||
                    help.ReadByte(0x41) != 0x6b || help.ReadByte(0x42) != 0 || help.ReadByte(0x44) != 0,
                    "Placed $6b:$00 must own D240 in state zero before its first native visit.");
                // approach through this clear north-facing corridor; reach the
                // trigger by movement, preserving Link's ordinary state01.
                _player.WarpTo(new Vector2(0x48, 8));
                _runtimeState.SetWramByte(AgesWramAddress.wActiveTilePos, 0x04);
                _runtimeState.SetWramByte(AgesWramAddress.wActiveTileIndex, _currentRoom.GetMetatile(new(72, 13)));
                StepGameplayUpdates(1, Vector2.Zero, batched: batched);
                FailIf(_player.Position != new Vector2(0x48, 8) || _dialogue.IsOpen ||
                    help.ReadByte(0x44) != 1 || help.ReadByte(0x45) != 0,
                    "Idle Link advanced into the help trigger or the controller did not reach native state 1.");
                StepGameplayUpdates(1, Vector2.Up, ["move_up"], batched: batched);
                FailIf(_dialogue.IsOpen || impa.DisablesLink,
                    "INTERAC $6b:$00 triggered at Y=$07 instead of below it.");
                StepGameplayUpdates(1, Vector2.Up, ["move_up"], batched: batched);
                FailIf(!_dialogue.IsOpen || !impa.DisablesLink || !impa.MenusDisabled ||
                    _player.CutsceneControlled || !_player.NativeNormalStateForInteraction ||
                    help.ReadByte(0x45) != 1 || help.ReadByte(0x46) != 30,
                    $"Impa help: attempt={attempt}, Y={_player.Position.Y}, text={_dialogue.IsOpen}, disabled={impa.DisablesLink}, menu={impa.MenusDisabled}, control={_player.CutsceneControlled}, waiting={impa.HelpWaitingAtEdge}.");
                // Run the real original help trigger and its normal-Link early return.
                var native = new LinkCollisionRom(bankedStack: true, game: OracleGame.Ages);
                native[0xcc30] = 0x7a;
                native[0xd240] = 1; native[0xd241] = 0x6b; native[0xd244] = 1;
                native[_runtimeState.FieldAddress("wScrollMode")] = 1;
                native[0xd00b] = 6; native[0xc481] = 0x40;
                native.Call(0x4e26, bank: 0x0a, objectPage: 0xd2);
                int disabled = _runtimeState.FieldAddress("wDisabledObjects");
                FailIf(native[disabled] != 1 || _runtimeState.ReadWramByte(disabled) != native[disabled],
                    "Help must publish the original Link-only disabled-object mask, not a separate presentation freeze.");
                var before = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["special"][0];
                var poseFields = new (string Name,int Offset)[] { ("angle",9),("speed",0x10),("visible_flags",0x1a),
                    ("collision_type",0x24),("var33",0x33) };
                native[0xd000] = 1; native[0xd004] = 1;
                foreach (var (name,offset) in poseFields)
                {
                    FailIf(!before.fields.TryGetValue(name,out var value), $"Help entry lacked actual Link {name} publication.");
                    native[0xd000+offset] = Convert.ToByte(value);
                }
                native.Call(0x54dd, bank: 5, objectPage: 0xd0);
                StepGameplayUpdates(2, Vector2.Right, ["inventory"], ["inventory"], batched: batched);
                var frozen = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["special"][0];
                foreach (var (name,offset) in poseFields)
                    FailIf(!frozen.fields.TryGetValue(name,out var value) || Convert.ToInt32(value) != native[0xd000+offset],
                        $"Help freeze failed to retain the original Link {name} register.");
                FailIf(_player.Position != new Vector2(0x48, 6) || _player.FacingVector != Vector2I.Up ||
                    _inventoryMenu.IsActive || impa.Counter != 30 || help.ReadByte(0x46) != 30,
                    "Help text allowed Link/menu input or advanced its post-text counter.");
                _dialogue.Close();
                if (attempt == 0)
                {
                    LoadValidationRoom(0, 0x47);
                    FailIf(impa.DisablesLink || impa.MenusDisabled || _player.CutsceneControlled || _runtimeState.ReadWramByte(disabled) != 0,
                        "Cancelling help retained the Link/menu freeze.");
                    continue;
                }
                StepGameplayUpdates(29, Vector2.Right, batched: batched);
                FailIf(impa.Counter != 1 || help.ReadByte(0x46) != 1 || !impa.DisablesLink || _player.Position != new Vector2(0x48, 6),
                    "Help freeze did not survive the 29th post-text update.");
                StepGameplayUpdates(1, Vector2.Right, batched: batched);
                FailIf(impa.DisablesLink || _player.NativeCutsceneControlled || impa.Counter != 8 ||
                    _runtimeState.ReadWramByte(disabled) != 0 ||
                    !_saveData.HasRoomFlag(0, 0x7a, 0x40) || _entities.InteractionSlots.Resolve(2) is not null,
                    "Help completion lost its flag or confused simulated input with native cutscene Link.");
                // The original controller installs BTN_UP, enabling the
                // ordinary Link state01 handler again. Execute that handler
                // independently with the original room terrain/collision.
                var original = new BraceletRom(_currentRoom, _player.PrecisePosition, ObjectDirection.Up, _inventory.ActiveRing);
                original.LoadSave(_saveData);
                original.InitializeLinkOamVariables();
                original.InitializeWalkingAnimation();
                original[0xcd00] = 1;
                original.SetNativeByte(disabled, 0);
                original.UpdateLinkItems(_entities.FrameCounter + 1, 0x40);
                StepGameplayUpdates(1, Vector2.Zero, batched: batched);
                var placed = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["special"][0].fields;
                foreach (var (name,offset) in poseFields)
                    FailIf(!placed.TryGetValue(name,out var value) || value is null || Convert.ToInt32(value)!=original[0xd000+offset],
                        $"Actual help input and scroll placement lost physical {name}: {value}/{original[0xd000+offset]:x2}.");
                FailIf(!_transitions.ScrollActive || _currentRoom.Id != 0x6a,
                    "Help's simulated Up did not hand off through the actual gameplay loop.");
                FailIf(_player.NativeCutsceneControlled || impa.FakeOctoroks.Count != 0,
                    "initializeRoom ran Impa's state 0 before the next object pass.");
            }
        }
        GD.Print("Validated help trigger, Link-only freeze, menu gate, cancellation, repeat and simulated-input handoff.");
    }
}
