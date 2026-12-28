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

            var path = (LinkWalkPath)typeof(ImpaIntroEvent).GetField("_linkPath", BindingFlags.Instance | BindingFlags.NonPublic)!
                .GetValue(owner)!;
            var native = new DialogueRom(_saveData);
            native[0xcce6] = 0x80; // wLinkPathIndex requests resetFollowingLinkPath
            native[0xcce7] = 0x40; // INTERACTION
            native[0xcce8] = 0xd1; // slot 1
            native.UpdateLinkFollower(_player);
            void CompareFollower(string phase, Vector2I scrollDirection = default)
            {
                if (scrollDirection != Vector2I.Zero)
                    native.UpdateLinkFollower(_player, scrollDirection);
                // screenTransitionState6 resets the path before the shared
                // following-link update in updateAllObjects' final tail.
                var expected = native.UpdateLinkFollower(_player);
                var position = owner.PreciseActorPosition;
                var pixels = new Vector2((byte)(int)Mathf.Floor(position.X), (byte)(int)Mathf.Floor(position.Y));
                FailIf(path.Index != expected.Index || pixels != expected.Position,
                    $"Impa {phase}: path {path.Index}/{expected.Index}, position {position}/{expected.Position}, Link {_player.Position}.");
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
