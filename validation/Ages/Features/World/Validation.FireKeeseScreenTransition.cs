using System.Reflection;

namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateFireKeeseScreenTransition()
    {
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var drawOffset = typeof(FireKeeseCharacter).GetProperty("AnimationDrawOffset", flags)!;
        var slots = _entities.EnemySlots;
        Vector2 DrawPosition(FireKeeseCharacter bat) => bat.Position + (Vector2)drawOffset.GetValue(bat)!;
        string State(FireKeeseCharacter bat, bool includeVisibility = true) =>
            $"{bat.Position}/{DrawPosition(bat)}/{bat.ZFixed}/{bat.State}/{bat.Counter}/{bat.Angle}/{bat.Speed}/{bat.AnimationIndex}/{bat.AnimationFrame}/{(includeVisibility && bat.Visible)}";
        void Step(int count = 1, Action? observe = null)
        {
            Application.StepLogicalUpdates(count, Vector2.Zero, batched: count > 1, afterUpdate: observe);
        }

        // enemyData.s: group4Map85/8d/8eEnemyObjectData contain respectively
        // obj_RandomEnemy $44/$24/$44 $39 $00 (two/one/two Fire Keese).
        foreach (var route in new[] {
            (Source: 0x84, Target: 0x85, Direction: Vector2I.Right, Count: 2),
            (Source: 0x91, Target: 0x8d, Direction: Vector2I.Up, Count: 1),
            (Source: 0x8d, Target: 0x8e, Direction: Vector2I.Right, Count: 2) })
        {
            var random = CaptureOracleRandomForValidation();
            string[] Run(bool batched)
            {
                RestoreOracleRandomForValidation(random);
                _saveData.SetRoomFlag(4, route.Source, 0xff, false);
                _saveData.SetRoomFlag(4, route.Target, 0xff, false);
                LoadValidationRoom(4, route.Source);
                Vector2 entrance = Enumerable.Range(0, 176)
                    .Select(i => new Vector2((i & 15) * 16 + 8, (i >> 4) * 16 + 8))
                    .Where(p => p.X < _currentRoom.Width && !_currentRoom.IsSolid(p) &&
                        _currentRoom.GetTerrainInfo(p).Hazard == HazardType.None)
                    .OrderByDescending(p => p.Dot(route.Direction)).First();
                _player.WarpTo(entrance);
                Step();
                FailIf(!_rooms.TryGetNeighbor(route.Direction, out int neighbor) || neighbor != route.Target,
                    $"Fire Keese fixture lost dungeon-layout neighbor 4:{route.Source:x2} -> 4:{route.Target:x2}.");
                var outgoing = _entities.Entities<FireKeeseCharacter>().ToArray();
                string[] outgoingState = outgoing.Select(bat => State(bat, false)).ToArray();
                byte[] outgoingFlags = outgoing.Select(bat => bat.Visible ? (byte)0xc1 : (byte)0).ToArray();
                var outgoingSlots = slots.OccupiedSlots().ToArray();
                var drawSource=_currentRoom;
                _transitions.SetCutsceneCameraOrigin(DrawScrollBoundaryCamera(drawSource,route.Direction,entrance));
                _transitions.CutsceneCameraFrozen=true;
                _transitions.BeginValidationScroll(_player, route.Direction, route.Target);
                _transitions.CutsceneCameraFrozen=false;
                var drawScroll=CreateDrawScroll(OracleGame.Ages,drawSource,_currentRoom,route.Direction,entrance);
                // Incoming uploads can suspend the initial enemy visit.
                Application.StepLogicalUpdates(1, Vector2.Zero);
                drawScroll.Update();
                var incomingSlots = slots.OccupiedSlots().Where(pair => !outgoingSlots.Any(old => old.Entity==pair.Entity)).ToArray();
                int[] expectedSlots = Enumerable.Range(0,16).Except(outgoingSlots.Select(pair=>pair.Index))
                    .Take(incomingSlots.Length).ToArray();
                FailIf(outgoingSlots.Any(pair=>slots.IndexOf(pair.Entity)!=pair.Index) ||
                    !incomingSlots.Select(pair=>pair.Index).Order().SequenceEqual(expectedSlots),
                    "Scrolling must retain outgoing ENEMY slots and allocate incoming enemies in the first available native slots.");
                var bats = _entities.Entities<FireKeeseCharacter>().ToArray();
                FailIf(bats.Length != route.Count, $"4:{route.Target:x2} lost its source Fire Keese count.");

                // bank0._updateEnemiesIfStateIsZero dispatches state/substate 0
                // during wScrollMode & $0e. fireKeese_state_uninitialized sets
                // zh=-$1c, counter1=$08, SPEED_80, animation $01, state $0b,
                // then objectSetVisiblec1; no XY movement occurs in state 0.
                foreach (var bat in bats)
                    FailIf(!bat.Visible || bat.State != 0x0b || bat.ZFixed != -0x1c00 ||
                        bat.Counter != 8 || bat.Speed != 20 || bat.AnimationIndex != 1,
                        $"4:{route.Target:x2} Fire Keese $39:$00 appeared before flight initialization: {State(bat)}.");
                string[] frozen = bats.Select(bat => State(bat)).ToArray();
                var calls = _random.Calls;
                foreach (var adapter in _entities.EntityAdapters<FireKeeseRoomEntity>())
                    adapter.PrepareForScreenTransition(new List<RoomEntitySpawn>());
                FailIf(_random.Calls != calls || !bats.Select(bat => State(bat)).SequenceEqual(frozen),
                    "Repeated Fire Keese preload consumed RNG or advanced flight.");

                int total = _transitions.ScrollTotalFrames - 1;
                void CheckFrozen()
                {
                    if(drawScroll[0xcd04]!=2)drawScroll.Update();
                    FailIf(!bats.Select(bat => State(bat)).SequenceEqual(frozen),
                        $"4:{route.Target:x2} Fire Keese changed logical/drawn position, animation or counters during scrolling.");
                    if (_transitions.ScrollActive)
                    {
                        for (int i = 0; i < outgoing.Length; i++)
                            if ((outgoingFlags[i] & 0x80) != 0)
                                outgoingFlags[i] = NativeScrollDrawFlags(OracleGame.Ages, 2, outgoingFlags[i],
                                    outgoing[i].Position, drawScroll.CameraOrigin);
                        FailIf(!outgoing.Select(bat => State(bat, false)).SequenceEqual(outgoingState) ||
                            outgoing.Select((bat, i) => bat.Visible != ((outgoingFlags[i] & 0x80) != 0)).Any(different => different),
                            "Outgoing Fire Keese lifetime, motion or native draw visibility differs while scrolling.");
                    }
                }
                Application.StepLogicalUpdates(total, Vector2.Zero, batched: batched, afterUpdate: CheckFrozen);
                FailIf(_transitions.ScrollActive || bats.Any(b => b.TransitionDrawOffset != Vector2.Zero),
                    "Fire Keese scroll did not finish with cleared presentation offsets.");
                FailIf(outgoingSlots.Any(pair=>slots.IndexOf(pair.Entity)>=0 || slots.IsReserved(pair.Index)) ||
                    incomingSlots.Any(pair=>slots.IndexOf(pair.Entity)!=pair.Index),
                    "Scroll completion must release outgoing ENEMY slots without renumbering incoming enemies.");

                Vector2[] before = bats.Select(DrawPosition).ToArray();
                Step(1);
                for (int i = 0; i < bats.Length; i++)
                    FailIf(bats[i].State is not (0x0b or 0x0c) || bats[i].ZFixed != -0x1c00 ||
                        bats[i].Counter is not (7 or 90) || before[i].DistanceTo(DrawPosition(bats[i])) > 2,
                        $"4:{route.Target:x2} Fire Keese reinitialized/teleported on the first resumed update.");
                if (batched) Step(7); else for (int i = 0; i < 7; i++) Step(1);
                return bats.Select(bat => State(bat)).Append(_random.Calls.ToString()).ToArray();
            }
            FailIf(!Run(false).SequenceEqual(Run(true)),
                $"4:{route.Target:x2} Fire Keese scroll/re-entry differs between individual and batched gameplay updates.");
        }

        LoadValidationRoom(4, 0x91);
        FailIf(_entities.Entities<FireKeeseCharacter>().Count != 0 ||
            _entities.OutgoingEntities<FireKeeseCharacter>().Count != 0,
            "Room exit retained incoming/outgoing Fire Keese.");
        GD.Print("Validated Fire Keese state-0 scroll presentation, frozen flight, first resumed update, re-entry and batched gameplay updates in 4:85/8d/8e.");
    }
}
