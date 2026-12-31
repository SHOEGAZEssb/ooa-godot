
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidatePoeScrollPresentation()
    {
        byte overworldFlags = _saveData.GetRoomFlags(0, 0x7c);
        byte tombFlags = _saveData.GetRoomFlags(2, 0x2e);
        foreach (bool batched in new[] { false, true })
        for (int bits = 0; bits < 8; bits++)
        {
            bool progress = (bits & 1) != 0, tomb = (bits & 2) != 0, item = (bits & 4) != 0;
            _saveData.SetRoomFlag(0, 0x7c, 0x40, progress);
            _saveData.SetRoomFlag(0, 0x7c, 0x20, item);
            _saveData.SetRoomFlag(2, 0x2e, 0x40, tomb);
            // poe.s deletes variant $00 after either $40 flag, and $02 unless
            // both are set and the overworld item bit $20 remains clear.
            int expected = !progress && !tomb ? 0 : progress && tomb && !item ? 2 : -1;
            LoadValidationRoom(0, 0x7b);
            _player.WarpTo(new(156, 64));
            _transitions.BeginValidationScroll(_player, Vector2I.Right, 0x7c);
            var pending = _entities.EntityAdapters<PoeRoomEntity>().ToArray();
            FailIf(pending.Length != 2 || pending.Any(actor => !actor.NativeInitializationPending || actor.Npc.Visible) ||
                pending.Select(actor => _entities.InteractionSlot(actor.Npc)).Distinct().Count() != 2,
                "Both Poe variants must exist as separate state-zero allocations before scrolling dispatch.");
            _entities.DispatchScrollingObjects(_player);
            var actors = _entities.Entities<PoeCharacter>().ToArray();
            void Check()
            {
                FailIf(actors.Length != (expected < 0 ? 0 : 1) || actors.Any(actor =>
                    !actor.Visible || !actor.Active || actor.Record.Var03 != expected),
                    $"Poe $59 room 0:7c scroll visibility diverged for flags ${bits:x2}.");
                FailIf(_saveData.HasRoomFlag(0, 0x7c, 0x40) != progress ||
                    _saveData.HasRoomFlag(0, 0x7c, 0x20) != item ||
                    _saveData.HasRoomFlag(2, 0x2e, 0x40) != tomb || _dialogue.IsOpen,
                    "Poe preload advanced past checkabutton or changed persistent flags.");
            }
            Check();
            var frames = actors.Select(actor => actor.CurrentAnimationFrame).ToArray();
            for (int update = 0; _transitions.ScrollActive && update < 120; update += 2)
            {
                StepGameplayUpdates(2, Vector2.Zero, batched: batched);
                Check();
                FailIf(!actors.Select(actor => actor.CurrentAnimationFrame).SequenceEqual(frames),
                    "Poe animation advanced during scrolling or repeated state 0 at commit.");
            }
            FailIf(_transitions.ScrollActive, "Poe room 0:7c scroll did not finish.");
            StepGameplayUpdates(2, Vector2.Zero, batched: batched);
            Check();
            FailIf(_roomEvents.Get<PoeEvent>().HasState != (expected >= 0),
                "Poe room 0:7c script did not hand off after scrolling.");

            // departure must preserve the selected actor, including on a
            // repeated visit. Source state 1 freezes; room-event cancellation
            // must not act like interactionDelete at the start of the scroll.
            for (int visit = 0; visit < 2; visit++)
            {
                var outgoing = _entities.Entities<PoeCharacter>().ToArray();
                var outgoingFrames = outgoing.Select(actor => actor.CurrentAnimationFrame).ToArray();
                var outgoingPositions = outgoing.Select(actor => actor.Position).ToArray();
                var nativeFlags = outgoing.Select(actor => (byte)(actor.NativeDrawFlags ?? 0)).ToArray();
                _player.WarpTo(new(6, 64));
                var drawSource=_currentRoom;
                _transitions.BeginValidationScroll(_player, Vector2I.Left, 0x7b);
                var drawScroll=CreateDrawScroll(OracleGame.Ages,drawSource,_currentRoom,Vector2I.Left,new(6,64));
                void CheckOutgoing()
                {
                    for (int i = 0; i < outgoing.Length; i++)
                        if ((nativeFlags[i] & 0x80) != 0)
                            nativeFlags[i] = NativeScrollDrawFlags(OracleGame.Ages, 2, nativeFlags[i],
                                outgoingPositions[i], drawScroll.CameraOrigin);
                    FailIf(_entities.OutgoingEntities<PoeCharacter>().Count != (expected < 0 ? 0 : 1) ||
                        outgoing.Select((actor, i) => actor.Visible != ((nativeFlags[i] & 0x80) != 0) ||
                            actor.Active != (actor.Record.Var03 == expected)).Any(different => different) ||
                        !outgoing.Select(actor => actor.CurrentAnimationFrame).SequenceEqual(outgoingFrames) ||
                        !outgoing.Select(actor => actor.Position).SequenceEqual(outgoingPositions),
                        $"Outgoing Poe $59 disappeared or advanced before scroll completion, flags ${bits:x2}, visit {visit}.");
                    FailIf(_roomEvents.Get<PoeEvent>().HasState,
                        "Outgoing Poe retained its room script after destination handoff.");
                }
                CheckOutgoing();
                for (int update = 0; _transitions.ScrollActive && update < 120; update += 2)
                {
                    StepGameplayUpdates(2, Vector2.Zero, batched: batched,afterUpdate:()=> {if(drawScroll[0xcd04]!=2)drawScroll.Update();});
                    if (_transitions.ScrollActive)
                        CheckOutgoing();
                }
                FailIf(_transitions.ScrollActive || _entities.OutgoingEntities<PoeCharacter>().Count != 0,
                    "Outgoing Poe was not retired at scroll completion.");
                StepGameplayUpdates(2, Vector2.Zero, batched: batched);
                _player.WarpTo(new(156, 64));
                _transitions.BeginValidationScroll(_player, Vector2I.Right, 0x7c);
                for (int update = 0; _transitions.ScrollActive && update < 120; update += 2)
                    StepGameplayUpdates(2, Vector2.Zero, batched: batched);
                actors = _entities.Entities<PoeCharacter>().ToArray();
                Check();
                FailIf(_transitions.ScrollActive || _roomEvents.Get<PoeEvent>().HasState != (expected >= 0),
                    "Poe $59 did not restart correctly on scroll re-entry.");
            }

            // tomb's independent state-0 branch also uses the preload contract.
            LoadValidationRoom(0, 0x60);
            _entities.BeginScreenTransition(2, _world.LoadRoom(2, 0x2e), new(160, 0), _player);
            var tombActor = _entities.EntityAdapters<PoeRoomEntity>().Single();
            FailIf(!tombActor.NativeInitializationPending || tombActor.Npc.Visible, "Tomb Poe must begin as an invisible physical slot.");
            _entities.DispatchScrollingObjects(_player);
            var survivors = _entities.Entities<PoeCharacter>().ToArray();
            FailIf(survivors.Length != (progress && !tomb ? 1 : 0) || survivors.Any(actor => !actor.Active || !actor.Visible),
                $"Poe $59:$00:$01 room 2:2e preload diverged for flags ${bits:x2}.");
            // a direct room load cancels the pending preload; the next iteration
            // must select fresh actors using the new flags.
            LoadValidationRoom(0, 0x60);
        }
        _saveData.SetRoomFlag(0, 0x7c, 0x40, (overworldFlags & 0x40) != 0);
        _saveData.SetRoomFlag(0, 0x7c, 0x20, (overworldFlags & 0x20) != 0);
        _saveData.SetRoomFlag(2, 0x2e, 0x40, (tombFlags & 0x40) != 0);
    }
}
