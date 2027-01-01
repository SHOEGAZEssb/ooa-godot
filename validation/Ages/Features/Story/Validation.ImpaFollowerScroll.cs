using System.Reflection;

namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateImpaFollowerScroll()
    {
        foreach (bool batched in new[] { false, true })
        {
            ReinitializeGameplayForValidation();
            LoadValidationRoom(0, 0x6a);
            var owner = _roomEvents.Get<ImpaIntroEvent>();
            NpcRecord record = owner.Actor!.Record;
            owner.Cancel();
            _entities.Clear();
            _saveData.SetRoomFlag(0, 0x6a, 0x40);
            // stage the completed encounter's native following handoff. All
            // movement and scrolling below use the actual collision/update loop.
            var followerNpc = NpcCharacter.CreateFromRecord(record, _currentRoom.AssetRoot);
            var followerEntity = new ImpaEncounterRoomEntity(followerNpc, owner);
            _entities.AddEntity(followerEntity);
            owner.Actor = followerNpc;
            followerEntity.UpdateFrame(new RoomEntityFrame(_player, _entities.FrameCounter, false, null), []);
            owner.Actor.SetSpritePalette(owner.Database.PossessedPalette);
            _player.WarpTo(new Vector2(0x48, 0x48));
            _player.Face(Vector2I.Up);
            typeof(ImpaIntroEvent).GetMethod("BeginFollowing", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(owner, null);
            FailIf(_collision.Collides(_player.Position) || !owner.Actor.Visible,
                "Impa follower fixture must start in room $00:$6a's clear north/south corridor.");

            var flagNative = new DialogueRom(_saveData);
            flagNative.AddNpc(1, 0x31, 0, (int)followerNpc.Position.X, (int)followerNpc.Position.Y);
            flagNative[0xd144] = 1;
            flagNative[0xd008] = (byte)OracleObjectMath.StrictCardinalDirectionIndex(_player.FacingVector);
            flagNative[0xd00b] = (byte)_player.Position.Y; flagNative[0xd00d] = (byte)_player.Position.X;
            flagNative.BeginImpaNativeFollowing(1, completeAnimation: true);
            FailIf(flagNative[0xd140] != 0x83 || flagNative[0xd145] != 1 ||
                flagNative[0xcce7] != 0x40 || flagNative[0xcce8] != 0xd1,
                "The original Impa handoff must reserve its physical slot and admit always-update.");
            void CompareNativeEnabled()
            {
                int slot = _entities.InteractionSlot(followerNpc);
                var actual = TasObjectSlots.CaptureSlot(_gameplaySession!, _player, true, "interaction", slot);
                FailIf(!actual.fields.TryGetValue("enabled", out var enabled) ||
                    enabled is not int observed || observed != flagNative[0xd140],
                    "Impa's retained physical enabled byte must agree with the original handoff.");
            }
            CompareNativeEnabled();

            var path = (LinkWalkPath)typeof(ImpaIntroEvent).GetField("_linkPath", BindingFlags.Instance | BindingFlags.NonPublic)!
                .GetValue(owner)!;
            // The complete source handoff initialized the path and the
            // actual animation latches in this same physical slot.
            var native = flagNative;
            native.UpdateLinkFollower(_player);
            void CompareFollower(string phase, Vector2I scrollDirection = default)
            {
                native[0xcc30] = (byte)_currentRoom.Id;
                native[0xd00b] = unchecked((byte)(int)_player.PrecisePosition.Y);
                native[0xd00d] = unchecked((byte)(int)_player.PrecisePosition.X);
                native.AdvanceImpaNativeFollowerAnimation(1);
                if (scrollDirection != Vector2I.Zero)
                    native.UpdateLinkFollower(_player, scrollDirection);
                // screenTransitionState6 resets the path before the shared
                // following-link update in updateAllObjects' final tail.
                var expected = native.UpdateLinkFollower(_player);
                var position = owner.PreciseActorPosition;
                var pixels = new Vector2((byte)(int)Mathf.Floor(position.X), (byte)(int)Mathf.Floor(position.Y));
                FailIf(path.Index != expected.Index || pixels != expected.Position,
                    $"Impa {phase}: path {path.Index}/{expected.Index}, position {position}/{expected.Position}, Link {_player.Position}.");
                int slot = _entities.InteractionSlot(followerNpc);
                var actual = TasObjectSlots.CaptureSlot(_gameplaySession!, _player, true, "interaction", slot);
                foreach (var (field, address) in new[] { ("direction", 0xd148), ("var37", 0xd177), ("var38", 0xd178), ("var39", 0xd179) })
                    FailIf(!actual.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != native[address],
                        $"Impa {phase}: actual follower {field} {value}/{native[address]}.");
                FailIf(owner.NativeFollowerAnimationState?.AnimationDirection != native[0xd179],
                    $"Impa {phase}: actual retained animation direction differs.");
            }

            var start = _player.Position;
            _player.Face(Vector2I.Right);
            StepGameplayUpdates(4, Vector2.Zero, batched: batched, afterUpdate: () => CompareFollower("turn and idle"));
            FailIf(_player.Position != start || path.Index != 1, "Turning in place must consume exactly one path entry.");

            int followerSlot = _entities.InteractionSlot(owner.Actor);
            foreach (var (movement, destination) in new[] { (Vector2.Up, 0x5a), (Vector2.Down, 0x6a), (Vector2.Up, 0x5a) })
            {
                NpcCharacter outgoing = owner.Actor;
                bool transferred = false;
                bool arrived = false;
                int updates = 0;
                void Observe()
                {
                    updates++;
                    NpcCharacter actor = owner.Actor!;
                    FailIf(!actor.Visible || !actor.IsVisibleInTree(),
                        $"Impa $31:$00 vanished on update {updates} toward room $00:${destination:x2}.");
                    var resetDirection = !_transitions.ScrollActive && transferred && !arrived
                        ? (Vector2I)movement : Vector2I.Zero;
                    CompareNativeEnabled();
                    CompareFollower($"toward ${destination:x2} update {updates}", resetDirection);
                    if (!_transitions.ScrollActive) arrived = transferred;
                    FailIf(actor != outgoing || _entities.InteractionSlot(actor) != followerSlot,
                        "Impa must retain the same physical interaction and presentation node throughout scrolling.");
                    if (transferred || !_transitions.ScrollActive || _currentRoom.Id != destination) return;
                    transferred = true;
                    FailIf(_entities.OutgoingEntities<NpcCharacter>().Any(npc => ReferenceEquals(npc, actor)),
                        "The retained follower must be in the destination list only.");
                }
                for (int limit = 0; !transferred && limit < 120; limit += 4)
                    StepGameplayUpdates(4, movement, batched: batched, afterUpdate: Observe);
                FailIf(!transferred || !_transitions.ScrollActive,
                    $"Impa follower did not reach room $00:${destination:x2} through ordinary movement: Link={_player.Position}, room=${_currentRoom.Id:x2}, scroll={_transitions.ScrollActive}, disabled=${_runtimeState.ReadWramByte(AgesWramAddress.wDisabledObjects):x2}.");
                for (int limit = 0; _transitions.ScrollActive && limit < 80; limit += 4)
                    StepGameplayUpdates(4, Vector2.Zero, batched: batched, afterUpdate: Observe);
                FailIf(!arrived || _transitions.IsTransitioning || _currentRoom.Id != destination ||
                    _entities.Entities<NpcCharacter>().Count(npc => npc.Active && npc.Record.Id == 0x31) != 1,
                    $"Impa follower did not finish scrolling into room $00:${destination:x2} with one active actor.");
                var entry = _player.Position;
                StepGameplayUpdates(4, movement, batched: batched, afterUpdate: Observe);
                FailIf(_player.Position == entry, $"Link did not resume movement in ${destination:x2}.");
            }
        }
        GD.Print("Validated Impa follower visibility, animation and draw-position continuity through repeated collision-driven scrolling with split/batched updates.");
    }
}
