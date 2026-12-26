namespace Oracles;

public sealed partial class ValidationRoot
{
    private async System.Threading.Tasks.Task ValidateSeasonsSnakesRemainsRoute()
    {
        var root = StartSeasonsAfterImpa(false, persistSaveData: true);
        try
        {
            var session = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            session.Inventory.GiveTreasure(TreasureId.Sword, 1);
            session.Inventory.GiveTreasure(TreasureId.SeedSatchel, 1);
            session.Inventory.GiveTreasure(TreasureId.EmberSeeds, 0x20);
            session.Inventory.GiveTreasure(TreasureId.Bombs, 0x10);
            session.Inventory.GiveTreasure(TreasureId.HeartContainer, 4);
            // itemFromMaple.s permits a single Potion before entering this dungeon.
            session.Inventory.GiveTreasure(TreasureId.Potion, 1);
            // HEART_RING_L2 is a tier-1 Gasha reward in the shared ringTierTable.
            session.Inventory.GiveTreasure(TreasureId.RingBox, 1);
            session.Inventory.GrantAppraisedRingForDebug((int)RingId.HeartL2);
            FailIf(!session.Inventory.SetRingBoxSlotFromList(0, (int)RingId.HeartL2) ||
                !session.Inventory.EquipRingAt(0), "The entrance loadout must include the appraised Heart Ring.");
            session.Save.WriteField("wEssencesObtained", 1);
            session.Inventory.RefillHealth();
            session.Inventory.SelectSatchelSeeds(0);
            session.Inventory.EquipA(TreasureId.Sword);
            session.Inventory.EquipB(TreasureId.SeedSatchel);
            session.DebugTravel(0, 0x8d);
            session.Link.WarpTo(new(72, 56));
            var route = new SnakesRemainsRoute(session, app);
            route.CollectEntranceKeyAndCompass();
            route.CollectBraceletAndMap();
            route.CollectRupeesAndSecondKey();
            route.TakeExteriorStairsForTimedKey();
            route.CrossSideviewAndRollers();
            route.DefeatFacade();
            route.CollectBossKey();
            route.ClearPolsVoiceRoom();
            route.ReachDodongoAndCollectEssence();
            route.CloseText();
            app.Step(90, Vector2.Zero);
            await CaptureSeasonsOpeningScreen("snakes-remains-return", root.GetViewport());
            var resumed = route.SaveQuitAndReopen(root);
            FailIf(resumed.Inventory.Essences != 3 || !resumed.Inventory.HasTreasure(TreasureId.Bracelet) ||
                !resumed.Inventory.HasDungeonMap(2) || !resumed.Inventory.HasDungeonCompass(2) ||
                !resumed.Save.HasRoomFlag(4, 0x21, 0x80) || (resumed.Save.GetRoomFlags(4, 0x29) & 0xa0) != 0xa0,
                "The resumed Seasons file must retain both D2 defeats, the Heart Container, dungeon equipment and Gift of Time.");
        }
        finally { root.Free(); }
    }

    // this driver only sends directional and button input after the entrance.
    // The grid picks waypoints on the current room's real collision map.
    private sealed class SnakesRemainsRoute(SeasonsGameplaySession session, ApplicationValidationFixture app)
    {
        private static readonly Vector2I[] Directions = [Vector2I.Left, Vector2I.Up, Vector2I.Right, Vector2I.Down];
        private static readonly Vector2I NoWaypoint = new(int.MinValue, int.MinValue);
        private Vector2 Link => session.Link.Position;
        private readonly List<string> _entries = [];
        private string Location => $"room {session.Rooms.ActiveGroup}:{session.RoomId:x2}, Link {Link}, HP {session.Inventory.HealthQuarters}, text {session.Dialogue.SourceTextId:x4}, disabled ${session.DisabledObjects:x2}, tile ${session.Room.GetMetatile(Link):x2}";
        internal SeasonsGameplaySession SaveQuitAndReopen(FrontendValidationRoot root)
        {
            app.Step(1, Vector2.Zero, ["inventory", "map"], ["inventory", "map"]);
            WalkUntil(Vector2.Zero, () => session.Menus!.Inventory.SaveMenuOpen, "Save and Quit");
            foreach (string button in new[] { "move_down", "move_down", "attack" })
                app.Step(1, Vector2.Zero, [button], [button]);
            app.Step(31, Vector2.Zero);
            FailIf(root._frontendIntro?.Stage != FrontendIntroStage.Title, "Save and Quit must return to the title.");
            root.Step(1, false);
            root.Step(1, false, "inventory");
            root.Step(32, false);
            root.Step(1, false, "attack");
            root.Step(1, false);
            root.Step(1, false, "attack");
            for (int tick = 0; tick < 32 && root._seasonsGameplay is null; tick++) root.Step(1, false);
            return root._seasonsGameplay ?? throw new InvalidOperationException("The selected Seasons file did not reopen.");
        }

        internal void CollectEntranceKeyAndCompass()
        {
            Cross(Vector2.Up, 4, 0x39);
            CloseText();
            MoveTo(120, 88);
            Cross(Vector2.Left, 4, 0x38);
            MoveTo(120, 24);
            Cross(Vector2.Up, 4, 0x34);
            Fight<RopeCharacter>();
            for (int tick = 0; tick < 320 && !session.Entities.Entities<GroundTreasurePickup>()
                     .Any(key => key.State == PickupState.Waiting); tick++) app.StepLogicalUpdates(1, Vector2.Zero);
            MoveTo(120, 88);
            app.StepLogicalUpdates(12, Vector2.Zero);
            FailIf(session.Inventory.GetDungeonSmallKeys(2) != 1, "The four-Rope room must yield the first key.");
            MoveTo(120, 152);
            Cross(Vector2.Down, 4, 0x38);
            MoveTo(40, 88);
            Chest(0x42);
            MoveTo(216, 88);
            Cross(Vector2.Right, 4, 0x39);
            foreach (int x in new[] { 72, 168 })
            {
                MoveTo(x, 64);
                app.StepLogicalUpdates(12, Vector2.Up);
                app.StepLogicalUpdates(1, Vector2.Zero, ["item"], ["item"]);
                app.StepLogicalUpdates(50, Vector2.Zero);
            }
            FailIf(!session.Save.HasRoomFlag(4, 0x39, 0x80), "Both entrance torches must light from reachable floor.");
            MoveTo(120, 24);
            Cross(Vector2.Up, 4, 0x35);
            MoveTo(216, 136);
            Cross(Vector2.Right, 4, 0x36);
            Fight<RopeCharacter>();
            MoveTo(136, 88);
            app.StepLogicalUpdates(90, Vector2.Right);
            FailIf(session.Room.Layout[0x57] != ChestDatabase.ClosedTile,
                $"The released $59 block must reveal the Compass chest. Link {session.Link.Position}, enemies {session.Entities.RoomEnemyCount}.");
            MoveTo(120, 104);
            Chest(0x57);
            FailIf(!session.Inventory.HasDungeonCompass(2), "$4:36 must award the Compass for Snake's Remains.");
        }

        internal void CollectBraceletAndMap()
        {
            MoveTo(24, 136);
            Cross(Vector2.Left, 4, 0x35);
            MoveTo(120, 24);
            Cross(Vector2.Up, 4, 0x2f);
            MoveTo(120, 24);
            Cross(Vector2.Up, 4, 0x2b);
            FailIf(session.Inventory.GetDungeonSmallKeys(2) != 0, "Opening the north door of $4:2f must spend the earned key.");
            KnockBeetlesIntoPits();
            MoveTo(24, 88);
            Cross(Vector2.Left, 4, 0x2a);
            EquipB(TreasureId.Bombs);
            for (int attempt = 0; attempt < 10 && session.Inventory.Bombs > 0 && session.Entities.RoomEnemyCount > 0; attempt++)
            {
                var archer = session.Entities.Entities<ArrowMoblinCharacter>().FirstOrDefault(enemy => !enemy.IsDead && enemy.Health > 0);
                if (archer is null) { app.StepLogicalUpdates(45, Vector2.Zero); break; }
                int y = Math.Clamp((int)Math.Round(archer.Position.Y / 8) * 8, 24, 152);
                MoveTo(160, y);
                app.StepLogicalUpdates(1, Vector2.Left);
                app.StepLogicalUpdates(1, Vector2.Zero, ["item"], ["item"]);
                // follow the archer while cooking the bomb and lead its current patrol.
                for (int tick = 0; tick < 70; tick++)
                {
                    int lead = archer.State != ArrowMoblinState.Moving ? 0 : archer.Angle switch
                    {
                        ObjectAngle.Up => -24, ObjectAngle.Down => 24, _ => 0
                    };
                    float offset = Math.Clamp(archer.Position.Y + lead, 24, 152) - Link.Y;
                    app.StepLogicalUpdates(1, Math.Abs(offset) > 1 ? Vector2.Down * Math.Sign(offset) : Vector2.Zero);
                }
                app.StepLogicalUpdates(1, Vector2.Left, ["item"], ["item"]);
                app.StepLogicalUpdates(25, Vector2.Right);
                app.StepLogicalUpdates(75, Vector2.Zero);
            }
            for (int tick = 0; tick < 100 && session.Room.Layout[0x5b] != ChestDatabase.ClosedTile; tick++) app.StepLogicalUpdates(1, Vector2.Zero);
            FailIf(session.Room.Layout[0x5b] != ChestDatabase.ClosedTile,
                $"Defeating the archers across the pit must reveal the Bracelet, room {session.RoomId:x2}, count {session.Entities.RoomEnemyCount}, HP {session.Inventory.HealthQuarters}, bombs {session.Inventory.Bombs:x2}.");
            MoveTo(184, 104);
            Chest(0x5b);
            FailIf(!session.Inventory.HasTreasure(TreasureId.Bracelet), "The D2 chest must award the Power Bracelet.");
            RecoverWithHeartRing(new(184, 104), new(216, 104));
            MoveTo(216, 88);
            Cross(Vector2.Right, 4, 0x2b);
            EquipB(TreasureId.Bracelet);
            MoveTo(120, 72);
            for (int tick = 0; tick < 35 && (!session.Link.FacesTileWallForInteraction || session.Link.FacingVector != Vector2I.Up); tick++)
                app.StepLogicalUpdates(1, Vector2.Up);
            app.StepLogicalUpdates(1, Vector2.Zero, ["item"], ["item"]);
            for (int tick = 0; tick < 25 && !session.Link.IsCarryingObject; tick++) app.StepLogicalUpdates(1, Vector2.Down, ["item"]);
            app.StepLogicalUpdates(20, Vector2.Zero);
            FailIf(session.Room.Layout[0x37] == 0x10, "The Bracelet must clear the pot immediately below the Map chest.");
            if (session.Link.IsCarryingObject) app.StepLogicalUpdates(1, Vector2.Down, ["item"], ["item"]);
            app.StepLogicalUpdates(8, Vector2.Zero);
            Chest(0x27);
            FailIf(!session.Inventory.HasDungeonMap(2), "$4:2b must award the D2 map.");
        }

        internal void CollectRupeesAndSecondKey()
        {
            app.StepLogicalUpdates(24, Vector2.Down);
            MoveTo(120, 152);
            Cross(Vector2.Down, 4, 0x2f);
            Fight<EnemyCharacter>(dodgeContact: true);
            EquipB(TreasureId.Bombs);
            MoveTo(24, 88);
            Bomb(Vector2.Right);
            MoveTo(24, 88);
            Cross(Vector2.Left, 4, 0x2e);
            for (int row = 2; row <= 8; row++)
            {
                MoveTo(72, row * 16 + 8);
                MoveTo(152, row * 16 + 8);
            }
            FailIf(session.Inventory.Rupees < 30, "The rupee cache must fund the bomb merchant.");
            MoveTo(216, 88);
            Cross(Vector2.Right, 4, 0x2f);
            EquipB(TreasureId.Bracelet);
            MoveTo(120, 152);
            Cross(Vector2.Down, 4, 0x35);
            MoveTo(120, 152);
            Cross(Vector2.Down, 4, 0x39);
            // group4Map39EnemyObjectData supplies three guaranteed hearts under the southern pots.
            foreach (var (pot, facing) in new[] { (new Vector2I(24, 120), Vector2I.Left), (new Vector2I(40, 136), Vector2I.Left), (new Vector2I(216, 120), Vector2I.Right) })
            {
                var beside = pot - 16 * facing;
                MoveTo(beside.X, beside.Y);
                app.StepLogicalUpdates(12, facing);
                app.StepLogicalUpdates(1, Vector2.Zero, ["item"], ["item"]);
                app.StepLogicalUpdates(12, -facing, ["item"]);
                app.StepLogicalUpdates(22, Vector2.Zero);
                if (session.Link.IsCarryingObject) app.StepLogicalUpdates(1, -facing, ["item"], ["item"]);
                app.StepLogicalUpdates(16, Vector2.Zero);
                MoveTo(pot.X, pot.Y);
                app.StepLogicalUpdates(18, Vector2.Zero);
            }
            MoveTo(120, 24);
            Cross(Vector2.Up, 4, 0x35);
            MoveTo(120, 24);
            Cross(Vector2.Up, 4, 0x2f);
            MoveTo(216, 88);
            Cross(Vector2.Right, 4, 0x30);
            Fight<EnemyCharacter>();
            RecoverWithHeartRing(new(136, 88), new(152, 88));
            FailIf(session.Inventory.HealthQuarters != session.Inventory.MaxHealthQuarters,
                $"Recover with the equipped Heart Ring before exposing Link to the trap room: {Location}.");
            MoveTo(152, 88);
            app.StepLogicalUpdates(85, Vector2.Right);
            MoveTo(216, 40);
            Cross(Vector2.Right, 4, 0x31);
            // the chest is already present; avoid optional combat along the moving trap paths.
            MoveThroughTrapRoom(72, 88);
            Chest(0x44);
            // the chest alcove has a collision-safe walking lane. Recover
            // with the equipped ring before the next exposed trap passage.
            for (int lap = 0; lap < 70 && session.Inventory.HealthQuarters < session.Inventory.MaxHealthQuarters; lap++)
            {
                MoveThroughTrapRoom(72, 88);
                MoveThroughTrapRoom(72, 104);
            }
            FailIf(session.Inventory.GetDungeonSmallKeys(2) != 1, "The trap-room chest must supply the second key.");
        }

        internal void TakeExteriorStairsForTimedKey()
        {
            // Take the wider passage south of the chest instead of backtracking
            // through the upper lane alongside the wall-following blade traps.
            MoveThroughTrapRoom(72, 104);
            MoveThroughTrapRoom(120, 104);
            MoveThroughTrapRoom(120, 120);
            MoveThroughTrapRoom(200, 120);
            MoveThroughTrapRoom(200, 152);
            Cross(Vector2.Down, 4, 0x37);
            RecoverWithHeartRing(new(168, 24), new(184, 24));
            MoveTo(104, 24);
            PushRoller(Vector2.Left, 0, 64);
            MoveTo(88, 64);
            MoveTo(200, 72);
            RecoverWithHeartRing(new(184, 72), new(200, 72));
            MoveTo(192, 104);
            PushRoller(Vector2.Left, 1, 144);
            MoveTo(168, 152);
            RecoverWithHeartRing(new(184, 152), new(200, 152));
            Stair(216, 152, 0, 0x8e);
            MoveTo(8, 40);
            Cross(Vector2.Left, 0, 0x8d);
            Stair(136, 24, 4, 0x33);
            CloseText();
            BuyBombs();
            EquipB(TreasureId.Bombs);
            foreach (int x in new[] { 104, 120, 136 })
            {
                MoveTo(x, 72);
                app.StepLogicalUpdates(6, Vector2.Up);
                app.StepLogicalUpdates(1, Vector2.Zero, ["attack"], ["attack"]);
                app.StepLogicalUpdates(22, Vector2.Zero);
                MoveTo(x, 56);
            }
            MoveTo(120, 24);
            Cross(Vector2.Up, 4, 0x2d);
            foreach (var (x, y, retreat) in new[] {
                (184, 104, Vector2.Down), (136, 40, Vector2.Right), (104, 24, Vector2.Right),
                (24, 72, Vector2.Up), (24, 104, Vector2.Up), (88, 120, Vector2.Left) })
            {
                MoveTo(x, y);
                Bomb(retreat);
            }
            MoveTo(120, 104);
            Chest(0x57);
            FailIf(session.Inventory.GetDungeonSmallKeys(2) != 2, "The timed chest must supply the third earned key.");
            MoveTo(120, 152);
            Cross(Vector2.Down, 4, 0x33);
            MoveTo(120, 40);
            app.StepLogicalUpdates(8, Vector2.Down);
            app.StepLogicalUpdates(1, Vector2.Zero, ["attack"], ["attack"]);
            app.StepLogicalUpdates(24, Vector2.Zero);
            BuyBombs();
            Stair(24, 152, 0, 0x8d);
            MoveTo(152, 40);
            Cross(Vector2.Right, 0, 0x8e);
            Stair(40, 24, 4, 0x37);
            CloseText();
            EquipB(TreasureId.Bracelet);
            MoveTo(184, 152);
            PushRoller(Vector2.Left, 1, 144);
            MoveTo(168, 104);
            MoveTo(200, 104);
            MoveTo(200, 72);
            MoveTo(104, 64);
            PushRoller(Vector2.Left, 0, 64);
            MoveTo(88, 24);
            // Recover on the same cleared north passage before the next
            // trap crossing and the room of Ropes.
            RecoverWithHeartRing(new(168, 24), new(184, 24));
            MoveTo(200, 24);
            Cross(Vector2.Up, 4, 0x31);
        }

        internal void CrossSideviewAndRollers()
        {
            MoveThroughTrapRoom(216, 104);
            Cross(Vector2.Right, 4, 0x32);
            EquipB(TreasureId.Bombs);
            MoveTo(104, 88);
            app.StepLogicalUpdates(1, Vector2.Right);
            Bomb(Vector2.Left);
            FailIf(session.Room.Layout[0x57] == 0x1f, "$4:32 requires a bomb to open the route to the ladder.");
            Fight<RopeCharacter>();
            RecoverWithHeartRing(new(104, 88), new(152, 88));
            MoveTo(184, 88, enteringWarp: true);
            WalkSnakesRemainsSideview(session, app);
            // Recover on the open north corridor using the already-earned
            // Heart Ring before crossing the next occupied roller room.
            RecoverWithHeartRing(new(40, 24), new(56, 24));
            EquipB(TreasureId.Bracelet);
            MoveTo(72, 24);
            PushRoller(Vector2.Right, 0, 144);
            MoveTo(136, 40);
            MoveTo(136, 72);
            MoveTo(104, 72);
            MoveTo(104, 120);
            // the roller now opens the path to the southern enemies. Clear them
            // and recover on the crossing before attempting the chest.
            Fight<EnemyCharacter>();
            RecoverWithHeartRing(new(104, 120), new(152, 120));
            MoveTo(152, 120);
            MoveTo(184, 136);
            Chest(0x7b);
            MoveTo(104, 120);
            MoveTo(104, 72);
            MoveTo(184, 72);
            MoveTo(184, 40);
            MoveTo(216, 24);
            Cross(Vector2.Right, 4, 0x20);
            // The original route passes the two north-side roller tiles in
            // sequence, following the first roller's south edge while it moves.
            // Going to a waypoint on cracked floor and waiting for pathfinding
            // can collapse that floor before Link reaches the southern bank.
            MoveTo(56, 40);
            PushRoller(Vector2.Right, 0, 88, new(56, 40));
            MoveTo(72, 64);
            PushRoller(Vector2.Right, 0, 104, new(72, 64));
            var passageRoller = session.Entities.Entities<DungeonRollerRoomEntity>()[0];
            bool reachedPassage = false;
            for (int tick = 0; tick < 100 && Link.Y < 100; tick++)
            {
                FailIf(session.Link.IsDying || session.Link.IsFallingInHole,
                    $"The uninterrupted cracked-floor crossing failed: {Location}.");
                // Continue moving south even while taking the small horizontal
                // correction needed to reach the original safe column.
                Vector2 direction = new(Math.Abs(Link.X - 92) > 2 ? Math.Sign(92 - Link.X) : 0, 1);
                app.StepLogicalUpdates(1, direction);
                if (Link.Y >= 84 && passageRoller.Position.X > 72) reachedPassage = true;
            }
            FailIf(!reachedPassage || Link.Y < 100 || session.Room.GetMetatile(Link) != 0xa0,
                $"The first roller must open an actual continuous route across the cracked floor onto safe soil: {Location}, roller {passageRoller.Position}.");
            // Only pathfind after the source's ordinary floor at row $60.
            // Follow the narrow southern column then cross the clear row $80.
            MoveTo(88, 104);
            MoveTo(88, 136);
            MoveTo(136, 136);
            // The original room does not require defeating the Keese: the
            // published run leaves all four alive. Traverse instead of
            // attempting to chase flying enemies across the cracked floor.
            RecoverWithHeartRing(new(104, 136), new(136, 136));
            MoveTo(136, 120);
            PushRoller(Vector2.Right, 1, 168, new(136, 120));
            MoveTo(152, 96);
            PushRoller(Vector2.Right, 1, 184, new(152, 96));
            // Walk around the roller's north end before its 60-update
            // return clock expires. Keep moving across the cracked row.
            WalkUntil(Vector2.Up, () => Link.Y <= 72, "north end of second roller");
            MoveTo(184, 56);
            // a flying enemy can interrupt a lift. Retry the ordinary
            // bracelet action until the real passage collision is clear.
            for (int attempt = 0; attempt < 8 && session.Collision.Collides(new(216, 56)); attempt++)
            {
                MoveTo(200, 56);
                LiftPot(Vector2.Right);
            }
            FailIf(session.Collision.Collides(new(216, 56)), $"The eastern pot must be removed: {Location}.");
            MoveTo(216, 56);
            MoveTo(216, 152);
            MoveTo(200, 152);
            Cross(Vector2.Down, 4, 0x21);
        }

        internal void DefeatFacade()
        {
            EquipB(TreasureId.Bombs);
            // walking the empty north wall refills the equipped Heart Ring before waking Facade.
            RecoverWithHeartRing(new(40, 32), new(200, 32));
            var facade = session.Entities.Entities<FacadeCharacter>().Single();
            MoveTo(120, 64);
            MoveTo(120, 96);
            int corner = 0;
            Vector2[] corners = [new(192, 136), new(48, 136), new(48, 56), new(192, 56)];
            for (int attempt = 0; attempt < 12 && facade.Health > 0; attempt++)
            {
                for (int tick = 0; tick < 1200 && !(facade.State == 10 && facade.Counter >= 72); tick++)
                {
                    // summoned beetles persist between openings. Use the equipped
                    // sword on reachable threats instead of walking into them.
                    var beetle = session.Entities.Entities<BeetleCharacter>()
                        .Where(actor => !actor.IsDead && actor.CollisionEnabled && InReach(actor.Position - Link))
                        .OrderBy(actor => actor.Position.DistanceSquaredTo(Link)).FirstOrDefault();
                    if (beetle is not null)
                    {
                        app.StepLogicalUpdates(1, Cardinal(beetle.Position - Link));
                        app.StepLogicalUpdates(1, Vector2.Zero, ["attack"], ["attack"]);
                    }
                    else
                    {
                        // replan at every update so a new Facade hole or falling
                        // rock does not invalidate a previously safe corner route.
                        if (Link.DistanceTo(corners[corner]) < 3) corner = (corner + 1) % corners.Length;
                        Vector2I target = facade.State == 9 ? new(120, 96) : (Vector2I)corners[corner];
                        var waypoint = NextWaypoint(point => point == target, avoidEnemies: true,
                            allowNoPath: true, avoidUnsafeFallback: true, avoidFacadeHazards: true);
                        if (waypoint == NoWaypoint && facade.State != 9) corner = (corner + 1) % corners.Length;
                        app.StepLogicalUpdates(1, waypoint == NoWaypoint || Link.DistanceTo(waypoint) <= 1
                            ? Vector2.Zero : WaypointDirection(waypoint - Link));
                    }
                    FailIf(session.Link.IsDying, $"Link died waiting for Facade after {attempt} bombs. Facade HP {facade.Health}, state {facade.State}, attack {facade.Attack}, Link {session.Link.Position}.");
                }
                MoveTo(120, 96);
                app.StepLogicalUpdates(1, Vector2.Up);
                app.StepLogicalUpdates(1, Vector2.Zero, ["item"], ["item"]);
                app.StepLogicalUpdates(30, Vector2.Zero);
                app.StepLogicalUpdates(1, Vector2.Zero, ["item"], ["item"]);
                app.StepLogicalUpdates(46, Vector2.Down);
                app.StepLogicalUpdates(50, Vector2.Right);
            }
            FailIf(facade.Health != 0, $"The earned bomb stock must defeat Facade. Link {session.Link.Position}, HP {session.Inventory.HealthQuarters}, Facade HP {facade.Health}, bombs {session.Inventory.Bombs:x2}.");
            for (int tick = 0; tick < 600 && !session.Save.HasRoomFlag(4, 0x21, 0x80); tick++)
                app.StepLogicalUpdates(1, Vector2.Zero);
        }

        internal void CollectBossKey()
        {
            // recover on the cleared north wall before entering the remaining combat rooms.
            RecoverWithHeartRing(new(40, 32), new(200, 32));
            MoveTo(216, 72);
            Cross(Vector2.Right, 4, 0x22);
            MoveTo(216, 88);
            Cross(Vector2.Right, 4, 0x23);
            MoveTo(24, 88);
            app.StepLogicalUpdates(60, Vector2.Right);
            FailIf(session.Room.Layout[0x52] != 0xa0 || session.Inventory.GetDungeonSmallKeys(2) != 0,
                "The last earned key must open the Spark room's block.");
            // The Spark room's east lane is ordinary floor. Remove the
            // Stalfos and recover on that lane before the five-Rope ambush.
            Fight<StalfosCharacter>(dodgeContact: true);
            RecoverWithHeartRing(new(176, 104), new(208, 104));
            MoveTo(216, 88);
            Cross(Vector2.Right, 4, 0x24);
            Fight<RopeCharacter>(dodgeContact: true);
            MoveTo(104, 88);
            app.StepLogicalUpdates(54, Vector2.Down);
            MoveTo(104, 152);
            Cross(Vector2.Down, 4, 0x27);
            MoveTo(104, 24);
            // defend the landing so a Keese cannot knock Link off a moving platform.
            var bats = session.Entities.Entities<KeeseCharacter>().ToArray();
            for (int tick = 0; tick < 9000 && bats.Any(bat => bat.Health > 0); tick++)
            {
                var bat = bats.FirstOrDefault(bat => bat.Health > 0 && InReach(bat.Position - Link));
                if (bat is null)
                    app.StepLogicalUpdates(1, Vector2.Zero);
                else
                {
                    app.StepLogicalUpdates(1, Cardinal(bat.Position - Link));
                    app.StepLogicalUpdates(1, Vector2.Zero, ["attack"], ["attack"]);
                    app.StepLogicalUpdates(10, Vector2.Zero);
                }
            }
            MoveTo(104, 24);
            var platforms = session.Entities.Entities<MovingPlatformRoomEntity>().OrderBy(p => p.Script).ToArray();
            WalkUntil(Vector2.Zero, () => Math.Abs(platforms[0].Position.X - 104) < 4, "north platform");
            WalkUntil(Vector2.Down, () => session.Link.Position.Y >= 45, "upper platform");
            WalkUntil(Vector2.Zero, () => platforms[0].Position.X <= 68 && Math.Abs(platforms[1].Position.Y - Link.Y) < 8, "west platform transfer");
            Board(platforms[1], Vector2.Left);
            WalkUntil(Vector2.Left, () => session.Link.Position.X <= 40, "west deck center");
            WalkUntil(Vector2.Zero, () => platforms[1].Position.Y >= 123 && platforms[2].Position.X <= 69, "south platform transfer");
            Board(platforms[2], Vector2.Right);
            app.StepLogicalUpdates(12, Vector2.Right);
            WalkUntil(Vector2.Up, () => session.Link.Position.Y <= 115, "north edge of the south platform");
            WalkUntil(Vector2.Zero, () => Math.Abs(platforms[3].Position.X - session.Link.Position.X) < 4, "east platform transfer");
            Board(platforms[3], Vector2.Up);
            WalkUntil(Vector2.Up, () => Link.Y <= 105, "east deck center");
            WalkUntil(Vector2.Zero, () => platforms[3].Position.X >= 158, "east bank");
            WalkUntil(Vector2.Right, () => session.Link.Position.X >= 190, "east landing");
            MoveTo(216, 24);
            Cross(Vector2.Up, 4, 0x24);
            MoveTo(216, 120);
            Chest(0x6d);
            FailIf(!session.Inventory.HasDungeonBossKey(2), "The east ledge must yield Dodongo's Boss Key.");
            RecoverWithHeartRing(new(216, 120), new(216, 152));
            MoveTo(216, 152);
            Cross(Vector2.Down, 4, 0x27);
            MoveTo(184, 104);
            platforms = session.Entities.Entities<MovingPlatformRoomEntity>().OrderBy(p => p.Script).ToArray();
            WalkUntil(Vector2.Zero, () => platforms[3].Position.X >= 158, "return platform");
            Board(platforms[3], Vector2.Left);
            WalkUntil(Vector2.Zero, () => Math.Abs(platforms[2].Position.X - session.Link.Position.X) < 4, "south return platform");
            Board(platforms[2], Vector2.Down);
            WalkUntil(Vector2.Down, () => session.Link.Position.Y >= 123, "south return deck");
            WalkUntil(Vector2.Zero, () => platforms[2].Position.X <= 67, "west return platform");
            Board(platforms[1], Vector2.Left);
            WalkUntil(Vector2.Zero, () => platforms[1].Position.Y <= 51, "north return platform");
            Board(platforms[0], Vector2.Right);
            WalkUntil(Vector2.Zero, () => Math.Abs(session.Link.Position.X - 104) < 3, "north landing");
            WalkUntil(Vector2.Up, () => session.Link.Position.Y <= 25, "north bank");
            MoveTo(104, 24);
            Cross(Vector2.Up, 4, 0x24);
            Fight<RopeCharacter>(dodgeContact: true);
            RecoverWithHeartRing(new(56, 88), new(72, 88));
            MoveTo(24, 88);
            Cross(Vector2.Left, 4, 0x23);
            // The cleared key room is the recovery point. Deal with the Stalfos
            // here, rather than pacing directly on the Sparks' patrol.
            Fight<StalfosCharacter>();
            MoveTo(24, 88);
            Cross(Vector2.Left, 4, 0x22);
        }

        internal void ClearPolsVoiceRoom()
        {
            // Clear the bat and arrow crossfire before using both hands on pots and bombs.
            Fight<EnemyCharacter>();
            RecoverWithHeartRing(new(176, 88), new(208, 88));
            EquipB(TreasureId.Bracelet);
            MoveTo(184, 120);
            LiftPot(Vector2.Down);
            EquipB(TreasureId.Bombs);
            MoveTo(184, 152);
            app.StepLogicalUpdates(6, Vector2.Down);
            Bomb(Vector2.Up);
            MoveTo(184, 152);
            Cross(Vector2.Down, 4, 0x25);
            var voices = session.Entities.Entities<PolsVoiceCharacter>();
            // Four fenced Pols Voices require bombs; use the existing supply
            // before crossing the active central fireball shooter's room.
            if (session.Inventory.HealthQuarters <= 8)
                RecoverWithHeartRing(new(184, 40), new(216, 40));
            StockBombs(4);
            foreach (int x in new[] { 168, 72 })
            {
                for (int attempt = 0; attempt < 12 && voices.Any(e => e.Health > 0 && Math.Abs(e.Position.X - x) <= 24); attempt++)
                {
                    if (session.Inventory.Bombs == 0) StockBombs(2);
                    // enemyCode50 suppresses shots while Link is within its
                    // native Manhattan-distance gate. Stay in the walkable
                    // central banks (x104/136, y72..104) next to the shooter
                    // rather than repeatedly crossing its projectile field.
                    int bank = x > 120 ? 104 : 136;
                    MoveTo(bank, 88);
                    if (session.Inventory.HealthQuarters <= 12)
                        RecoverWithHeartRing(new(bank, 72), new(bank, 104));
                    var target = voices.First(e => e.Health > 0 && Math.Abs(e.Position.X - x) <= 24);
                    int y = Math.Clamp((int)Math.Round(target.Position.Y / 8) * 8, 72, 104);
                    MoveTo(bank, y);
                    var aim = bank > x ? Vector2.Left : Vector2.Right;
                    app.StepLogicalUpdates(1, aim);
                    app.StepLogicalUpdates(1, Vector2.Zero, ["item"], ["item"]);
                    app.StepLogicalUpdates(26, Vector2.Zero);
                    app.StepLogicalUpdates(1, aim, ["item"], ["item"]);
                    int dodge = y < 88 ? 1 : -1;
                    for (int tick = 0; tick < 120 && session.Entities.Entities<BombEffect>().Any(bomb => !bomb.Finished); tick++)
                    {
                        if (Link.Y <= 72) dodge = 1;
                        else if (Link.Y >= 104) dodge = -1;
                        app.StepLogicalUpdates(1, new Vector2(Math.Abs(Link.X - bank) > 2 ? Math.Sign(bank - Link.X) : 0, dodge));
                        FailIf(session.Link.IsDying, $"Link died on Pols Voice throw {attempt}. Bombs {session.Inventory.Bombs:x2}, targets {string.Join(", ", voices.Where(v => v.Health > 0).Select(v => $"{v.Position}/{v.Health}"))}.");
                    }
                }
            }
            FailIf(voices.Any(enemy => enemy.Health > 0), $"Bombs must clear the four Pols Voice. Bombs {session.Inventory.Bombs:x2}, HP {session.Inventory.HealthQuarters}, survivors {string.Join(", ", voices.Where(v => v.Health > 0).Select(v => $"{v.Position}/{v.Health}"))}.");
            RecoverWithHeartRing(new(200, 136), new(216, 136));
            StockBombs();
            MoveTo(216, 88);
            Cross(Vector2.Right, 4, 0x26);
        }

        internal void ReachDodongoAndCollectEssence()
        {
            Spin(Vector2.Right, Vector2.Down, 0x28);
            var platforms = session.Entities.Entities<MovingPlatformRoomEntity>().OrderBy(p => p.Script).ToArray();
            void CrossPit()
            {
                MoveTo(120, 40);
                foreach (var next in platforms)
                {
                    WalkUntil(Vector2.Zero, () => Math.Abs(next.Position.X - Link.X) < 5,
                        $"platform {next.Script:x2} alongside Link");
                    WalkUntil(Vector2.Down, () => Link.Y >= next.Position.Y - 3,
                        $"platform {next.Script:x2} deck");
                }
                WalkUntil(Vector2.Down, () => Link.Y >= 112, "southern bank");
            }
            CrossPit();
            Fight<RopeCharacter>();
            if (Link.Y < 48) CrossPit();
            RecoverWithHeartRing(new(56, 152), new(168, 152));
            Equip(TreasureId.Bracelet, "attack");
            MoveTo(216, 152);
            LiftPot(Vector2.Up, "attack");
            MoveTo(216, 120);
            Cross(Vector2.Right, 4, 0x29);
            FightDodongo();
            // the central spikes remain active after Dodongo dies. Approach the heart from the side.
            if (Link.Y < 120)
            {
                int aisle = Link.X < 120 ? 64 : 176;
                MoveTo(aisle, Mathf.RoundToInt(Link.Y / 8) * 8);
                MoveTo(aisle, 136);
            }
            MoveTo(120, 136, stop: () => session.Dialogue.IsOpen);
            FailIf(!session.Save.HasRoomFlag(4, 0x29, OracleSaveData.RoomFlagItem), "Dodongo must yield the Heart Container.");
            CloseText();
            MoveTo(120, 144);
            LeaveSnakesRemainsAfterDodongo(session, app);
        }

        internal void Cross(Vector2 direction, int group, int room)
        {
            _entries.Add($"{session.RoomId:x2}/{session.Inventory.HealthQuarters}");
            var start = Link;
            for (int tick = 0; tick < 350 && !session.Transitions.IsTransitioning; tick++)
            {
                var correction = direction.X == 0 ? new Vector2(start.X - Link.X, 0) : new Vector2(0, start.Y - Link.Y);
                app.StepLogicalUpdates(1, correction.Length() > 2 ? Cardinal(correction) : direction);
            }
            for (int tick = 0; tick < 180 && session.Transitions.IsTransitioning; tick++) app.StepLogicalUpdates(1, Vector2.Zero);
            FailIf(session.Rooms.ActiveGroup != group || session.RoomId != room || session.Transitions.IsTransitioning,
                $"Could not walk {direction} to {group}:{room:x2}: {Location}. Room/health history {string.Join(", ", _entries)}.");
        }

        internal void CloseText()
        {
            // The dungeon arrival title can open on the visit that releases
            // the object mask. Drain the actual text and mask together.
            for (int tick = 0; tick < 120; tick++)
            {
                if (session.Dialogue.IsOpen) session.Dialogue.Close();
                app.StepLogicalUpdates(1, Vector2.Zero);
                if (!session.Dialogue.IsOpen && session.DisabledObjects == 0) return;
            }
            FailIf(session.Dialogue.IsOpen || session.DisabledObjects != 0,
                $"Text owner did not release: {Location}.");
        }

        internal void Stair(int x, int y, int group, int room)
        {
            MoveTo(x, y, enteringWarp: true);
            for (int tick = 0; tick < 240 &&
                 (session.Rooms.ActiveGroup != group || session.RoomId != room || session.Transitions.IsTransitioning); tick++)
                app.StepLogicalUpdates(1, Vector2.Zero);
            FailIf(session.Rooms.ActiveGroup != group || session.RoomId != room || session.Transitions.IsTransitioning,
                $"The stair must lead to {group}:{room:x2}. {Location}.");
        }

        internal void WalkUntil(Vector2 direction, Func<bool> arrived, string destination)
        {
            for (int tick = 0; tick < 650 && !arrived(); tick++) app.StepLogicalUpdates(1, direction);
            FailIf(!arrived(), $"Could not reach {destination}. {Location}.");
        }

        internal void Board(MovingPlatformRoomEntity platform, Vector2 direction)
        {
            var start = Link;
            var decks = session.Entities.Entities<MovingPlatformRoomEntity>();
            string Decks() => string.Join(", ", decks.Select(deck => $"{deck.Script}:{deck.Position}/{deck.LinkRiding}"));
            string initial = Decks();
            for (int tick = 0; tick < 54 && !platform.LinkRiding && !session.Link.IsFallingInHole; tick++)
                app.StepLogicalUpdates(1, direction);
            FailIf(!platform.LinkRiding, $"Could not board {platform.Script} from {start} ({initial}). {Location}, falling {session.Link.IsFallingInHole}, decks {Decks()}.");
        }

        internal void Spin(Vector2 approach, Vector2 exit, int destination)
        {
            var spinner = session.Entities.Entities<DungeonSpinnerRoomEntity>().Single();
            WalkUntil(approach, () => spinner.Phase == SpinnerPhase.Turning, "spinner");
            WalkUntil(Vector2.Zero, () => spinner.Phase == SpinnerPhase.Waiting, "spinner release");
            Cross(exit, 4, destination);
        }

        internal void Chest(int packed)
        {
            for (int attempt = 0; attempt < 4 && session.Room.Layout[packed] != ChestDatabase.OpenedTile; attempt++)
            {
                app.StepLogicalUpdates(15, Vector2.Up);
                app.StepLogicalUpdates(1, Vector2.Zero, ["attack"], ["attack"]);
                app.StepLogicalUpdates(45, Vector2.Zero);
            }
            FailIf(session.Room.Layout[packed] != ChestDatabase.OpenedTile, $"Chest ${packed:x2} did not open: {Location}.");
            CloseText();
        }

        internal void EquipB(int item) => Equip(item, "item");

        internal void Equip(int item, string button)
        {
            int Equipped() => button == "item" ? session.Inventory.EquippedB : session.Inventory.EquippedA;
            if (Equipped() == item) return;
            void Press(string button)
            {
                app.StepLogicalUpdates(1, Vector2.Zero, [button], [button]);
                app.StepLogicalUpdates(1, Vector2.Zero);
            }
            Press("inventory");
            app.StepLogicalUpdates(32, Vector2.Zero);
            FailIf(!session.InventoryScreen.Visible, $"Inventory must open to equip item ${item:x2}: {Location}.");
            for (int step = 0; step < InventoryState.InventoryCapacity &&
                 session.Inventory.StorageItemAt(session.InventoryScreen.Cursor) != item; step++) Press("move_right");
            FailIf(session.Inventory.StorageItemAt(session.InventoryScreen.Cursor) != item, $"No stored item ${item:x2}.");
            Press(button);
            Press("inventory");
            app.StepLogicalUpdates(32, Vector2.Zero);
            FailIf(session.InventoryScreen.Visible || Equipped() != item,
                $"Item ${item:x2} must be equipped on {button} when the inventory closes.");
        }

        internal void PushRoller(Vector2 direction, int index, int target, Vector2I? retryApproach = null)
        {
            var roller = session.Entities.Entities<DungeonRollerRoomEntity>()[index];
            bool Pending() => Math.Sign(direction.X) * (roller.Position.X - target) < 0;
            for (int attempt = 0; attempt < (retryApproach.HasValue ? 8 : 1) && Pending(); attempt++)
            {
                if (attempt != 0 && retryApproach is { } approach)
                {
                    app.StepLogicalUpdates(1, Vector2.Zero);
                    RecoverWithHeartRing(new(40, 24), new(56, 24));
                    MoveTo(approach.X, approach.Y);
                }
                app.StepLogicalUpdates(14, direction);
                for (int tick = 0; tick < 420 && Pending(); tick++)
                {
                    app.StepLogicalUpdates(1, direction, ["item"], tick == 0 ? ["item"] : []);
                    if (retryApproach.HasValue && roller.State == 1 &&
                        Math.Abs(Link.Y - roller.Position.Y) > 30) break;
                }
            }
            FailIf(Math.Sign(direction.X) * (roller.Position.X - target) < 0,
                $"Could not push roller to {target}. {Location}, roller {roller.Position}, state {roller.State}, wait {roller.PushWait}, grip {session.Memory.ReadField("wBraceletGrabbingNothing"):x2}.");
            app.StepLogicalUpdates(1, Vector2.Zero);
        }

        internal void FightDodongo()
        {
            var boss = session.Entities.Entities<DodongoCharacter>().Single();
            // The Heart Ring is part of the entrance loadout. Dodge and walk
            // to heal on real floor rather than injecting health between lives.
            Vector2I[] safeCorners = [new(40, 40), new(200, 40), new(200, 136), new(40, 136)];
            int corner = 0;
            int attempts = 0;
            for (int lives = 4; lives > 0;)
            {
                FailIf(++attempts > 12, $"Dodongo must lose all four lives within twelve ordinary attempts. {Location}.");
                bool recovering = false;
                for (int tick = 0; tick < 15000 && boss.State != 13; tick++)
                {
                    FailIf(session.Link.IsDying, $"Link died facing Dodongo with {lives} lives. {Location}.");
                    Vector2 front = OracleObjectMath.StrictCardinalVector(boss.Angle);
                    Vector2 toLink = Link - boss.Position;
                    int health = session.Inventory.HealthQuarters;
                    if (health <= session.Inventory.MaxHealthQuarters / 2) recovering = true;
                    if (health == session.Inventory.MaxHealthQuarters) recovering = false;
                    var projectiles = session.Entities.Entities<DodongoFireballRoomEntity>().Where(shot => !shot.Finished && shot.Visible).ToArray();
                    if (!recovering && boss.State == 11 && toLink.Dot(front) is >= 24 and <= 40 &&
                        Math.Abs(toLink.Cross(front)) < 7 && projectiles.All(shot => shot.Position.DistanceSquaredTo(Link) > 24 * 24))
                    {
                        app.StepLogicalUpdates(1, -front);
                        app.StepLogicalUpdates(1, Vector2.Zero, ["item"], ["item"]);
                        app.StepLogicalUpdates(22, Vector2.Zero);
                        app.StepLogicalUpdates(1, -front, ["item"], ["item"]);
                        app.StepLogicalUpdates(15, Vector2.Zero);
                        continue;
                    }
                    var target = (Vector2I)((boss.Position + front * 32) / 8).Round() * 8;
                    bool approach = !recovering && boss.State is 10 or 11 && target.X is >= 24 and <= 216 &&
                        target.Y is >= 24 and <= 152 && !session.Collision.Collides(target) && session.Room.GetMetatile(target) != 0x60;
                    if (!approach)
                    {
                        if (Link.DistanceTo(safeCorners[corner]) < 3 || boss.Position.DistanceTo(safeCorners[corner]) < 44)
                            corner = (corner + 1) % safeCorners.Length;
                        target = safeCorners[corner];
                    }
                    var waypoint = NextWaypoint(point => point == target, avoidEnemies: true, avoidSpikes: true,
                        allowNoPath: true, avoidUnsafeFallback: true, enemyClearance: 28);
                    Vector2 movement = waypoint == NoWaypoint || Link.DistanceTo(waypoint) <= 1
                        ? Vector2.Zero : WaypointDirection(waypoint - Link);
                    // A projectile or charge can invalidate a previously safe
                    // route. Choose the safest adjacent floor when threatened.
                    var threatPositions = projectiles.Select(shot => shot.Position).Append(boss.Position).ToArray();
                    float Clearance(Vector2 point) => threatPositions.Min(threat => threat.DistanceSquaredTo(point));
                    if (waypoint == NoWaypoint || Clearance(Link + movement * 8) < 18 * 18)
                    {
                        movement = Directions.Select(direction => (Direction: direction, Point: Link + (Vector2)direction * 8))
                            .Where(candidate => !session.Collision.Collides(candidate.Point) &&
                                session.Room.GetTerrainInfo(candidate.Point).Hazard == HazardType.None &&
                                session.Room.GetMetatile(candidate.Point) != 0x60)
                            .OrderByDescending(candidate => Clearance(candidate.Point)).Select(candidate => (Vector2)candidate.Direction)
                            .FirstOrDefault();
                    }
                    app.StepLogicalUpdates(1, movement);
                }
                FailIf(boss.State != 13, $"Dodongo must swallow a bomb with {lives} lives. {Location}, boss {boss.Position}, bombs {session.Inventory.Bombs:x2}.");
                for (int tick = 0; tick < 100 && boss.State == 13; tick++)
                {
                    var approach = Cardinal(boss.Position - Link);
                    app.StepLogicalUpdates(1, approach);
                    app.StepLogicalUpdates(1, approach, ["attack"], ["attack"]);
                }
                FailIf(boss.State != 2, $"Link must lift swollen Dodongo. {Location}, boss {boss.Position}.");
                app.StepLogicalUpdates(24, Vector2.Zero);
                // A projectile can interrupt the carry or the throw. Retry
                // the real fight without skipping a successful spike impact.
                if (TryThrowDodongoOnSpikes(session, app, boss, lives)) lives--;
            }
            WalkUntil(Vector2.Zero, () => session.Save.HasRoomFlag(4, 0x29, 0x80), "Dodongo's dungeon-clear flag");
            app.StepLogicalUpdates(90, Vector2.Zero);
        }

        internal void Bomb(Vector2 retreat)
        {
            app.StepLogicalUpdates(1, Vector2.Zero, ["item"], ["item"]);
            app.StepLogicalUpdates(30, Vector2.Zero);
            app.StepLogicalUpdates(1, Vector2.Zero, ["item"], ["item"]);
            app.StepLogicalUpdates(25, retreat);
            app.StepLogicalUpdates(80, Vector2.Zero);
        }

        internal void LiftPot(Vector2 facing, string button = "item")
        {
            app.StepLogicalUpdates(12, facing);
            app.StepLogicalUpdates(1, Vector2.Zero, [button], [button]);
            app.StepLogicalUpdates(14, -facing, [button]);
            app.StepLogicalUpdates(22, Vector2.Zero);
            if (session.Link.IsCarryingObject) app.StepLogicalUpdates(1, -facing, [button], [button]);
            app.StepLogicalUpdates(16, Vector2.Zero);
        }

        internal void RecoverWithHeartRing(Vector2I first, Vector2I second)
        {
            for (int lap = 0; lap < 70 && session.Inventory.HealthQuarters < session.Inventory.MaxHealthQuarters; lap++)
            {
                MoveTo(first.X, first.Y);
                MoveTo(second.X, second.Y);
            }
        }

        internal void StockBombs(int? desired = null)
        {
            int target = Math.Min(desired ?? session.Inventory.MaxBombs, session.Inventory.MaxBombs);
            for (int pass = 0; pass < 5 && session.Inventory.Bombs < target; pass++)
            {
                // The corner bushes are renewable. Start at the nearest
                // live bush, not the opposite flank past the active shooter.
                var bushes = session.Entities.Entities<RespawnableBushRoomEntity>()
                    .Where(actor => actor.CollisionEnabled).OrderBy(actor => actor.Position.DistanceSquaredTo(Link)).ToArray();
                foreach (var bush in bushes)
                {
                    if (session.Inventory.Bombs >= target) return;
                    if (!bush.CollisionEnabled) continue;
                    int x = (int)bush.Position.X, y = (int)bush.Position.Y;
                    Vector2 aim = y == 24 ? Vector2.Up : Vector2.Down;
                    int bank = y == 24 ? 40 : 136;
                    MoveTo(x, bank);
                    if (session.Inventory.HealthQuarters <= 8)
                        RecoverWithHeartRing(new(x < 120 ? 24 : 200, bank), new(x < 120 ? 40 : 216, bank));
                    MoveTo(x, bank);
                    app.StepLogicalUpdates(4, aim);
                    app.StepLogicalUpdates(1, Vector2.Zero, ["attack"], ["attack"]);
                    app.StepLogicalUpdates(24, Vector2.Zero);
                    if (bush.CollisionEnabled) continue;
                    MoveTo(x, y);
                    // Cross the drop again rather than stand still under fire.
                    MoveTo(x, bank);
                    MoveTo(x, y);
                    if (session.Inventory.Bombs >= target) return;
                }
            }
            FailIf(session.Inventory.Bombs < Math.Min(target, desired ?? 4),
                $"The corner bushes must supply bombs. {Location}, bombs {session.Inventory.Bombs}, bushes {string.Join(", ", session.Entities.Entities<RespawnableBushRoomEntity>().Select(b => $"{b.Position}/{b.State}"))}.");
        }

        internal void BuyBombs()
        {
            if (session.Inventory.Bombs == session.Save.ReadField("wMaxBombs")) return;
            MoveTo(24, 72);
            app.StepLogicalUpdates(3, Vector2.Up);
            app.StepLogicalUpdates(1, Vector2.Zero, ["attack"], ["attack"]);
            FailIf(session.Dialogue.SourceTextId != 0x450d, $"The bomb merchant must offer a refill. {Location}.");
            session.Dialogue.SubmitChoiceForValidation(0);
            app.StepLogicalUpdates(1, Vector2.Zero);
            FailIf(session.Dialogue.SourceTextId != 0x4505, $"The merchant must sell Link bombs. {Location}.");
            CloseText();
        }

        internal void MoveTo(int x, int y, bool enteringWarp = false, Func<bool>? stop = null)
        {
            var goal = new Vector2I(x, y);
            Vector2I waypoint = default;
            bool movingRollers = session.Entities.Entities<DungeonRollerRoomEntity>().Any();
            // a roller can cross a previously safe waypoint during a 16-tick burst.
            int stepBudget = movingRollers ? 1 : 16;
            for (int attempt = 0; attempt < (movingRollers ? 1920 : 120); attempt++)
            {
                FailIf(session.Link.IsDying, $"Link died while approaching {goal}: {Location}.");
                if (enteringWarp && session.Transitions.IsTransitioning) return;
                if (Link.DistanceTo(goal) <= 2 || stop?.Invoke() == true) return;
                waypoint = NextWaypoint(point => point == goal, avoidEnemies: true, allowNoPath: true);
                if (waypoint == NoWaypoint)
                {
                    // A knockback can temporarily put Link over a pit or
                    // isolated moving platform. Let native recovery finish.
                    app.StepLogicalUpdates(movingRollers ? 1 : 8, Vector2.Zero);
                    continue;
                }
                for (int tick = 0; tick < stepBudget && Link.DistanceTo(waypoint) > 1; tick++)
                    app.StepLogicalUpdates(1, WaypointDirection(waypoint - Link));
            }
            throw new InvalidOperationException($"Could not walk to {goal} via {waypoint}: {Location}. Room/health history {string.Join(", ", _entries)}. Rollers {string.Join(", ", session.Entities.Entities<DungeonRollerRoomEntity>().Select(r => $"{r.Position}/{r.State}/{r.ReturnWait}"))}. Text open={session.Dialogue.IsOpen}, immobile={session.Memory.ReadField("wLinkImmobilized"):x2}, force={session.Memory.ReadField("wLinkForceState"):x2}, scroll={session.Memory.ReadField("wScrollMode"):x2}, palette={session.Memory.ReadField("wPaletteThread_mode"):x2}, normal={session.Link.NativeNormalStateForInteraction}.");
        }

        // A circulating blade trap can cross a previously safe waypoint
        // during a multi-update input burst. Replan each update, and wait
        // or retreat instead of discarding the hazard constraint.
        private void MoveThroughTrapRoom(int x, int y)
        {
            var goal = new Vector2I(x, y);
            const int clearance = 28;
            int room = session.RoomId;
            int health = session.Inventory.HealthQuarters;
            var hits = new List<string>();
            bool Inside(Vector2 point) => point.X >= 16 && point.Y >= 16 &&
                point.X <= session.Room.Width - 16 && point.Y <= session.Room.Height - 16;
            for (int tick = 0; tick < 2400; tick++)
            {
                if (session.Inventory.HealthQuarters != health)
                {
                    health = session.Inventory.HealthQuarters;
                    hits.Add($"{tick}:{Link}/HP{health} traps={string.Join(';', session.Entities.Entities<GiantBladeTrapCharacter>().Select(t => $"{t.Position}/{t.Angle}/{t.State}"))}");
                }
                FailIf(session.Link.IsDying, $"Link died while navigating traps toward {goal}: {Location}; hits {string.Join(", ", hits)}.");
                FailIf(session.RoomId != room || session.Transitions.IsTransitioning,
                    $"Trap navigation must stay in room {room:x2}: {Location}.");
                if (Link.DistanceTo(goal) <= 2) return;
                // Cross the threshold before engaging enemies, otherwise a
                // retreat/attack on the entrance can send Link back a room.
                if (Link.X < 16)
                {
                    app.StepLogicalUpdates(1, Vector2.Right);
                    continue;
                }
                var traps = session.Entities.Entities<GiantBladeTrapCharacter>()
                    .Where(actor => actor.CollisionEnabled).Select(actor => actor.Position).ToArray();
                var keese = session.Entities.Entities<KeeseCharacter>()
                    .Where(actor => actor.CollisionEnabled && !actor.IsDead && InReach(actor.Position - Link))
                    .OrderBy(actor => actor.Position.DistanceSquaredTo(Link)).FirstOrDefault();
                // do not chase bats onto the trap routes. Attack only a bat
                // already in reach while the moving traps are safely distant.
                if (keese is not null && Inside(Link + Cardinal(keese.Position - Link) * 8) && traps.All(trap => trap.DistanceSquaredTo(Link) > clearance * clearance))
                {
                    app.StepLogicalUpdates(1, Cardinal(keese.Position - Link));
                    app.StepLogicalUpdates(1, Vector2.Zero, ["attack"], ["attack"]);
                    continue;
                }
                var waypoint = NextWaypoint(point => point == goal, avoidEnemies: true, allowNoPath: true,
                    avoidUnsafeFallback: true, enemyClearance: clearance, stayInsideRoom: true, trapNavigation: true);
                if (waypoint != NoWaypoint)
                {
                    app.StepLogicalUpdates(1, WaypointDirection(waypoint - Link));
                    continue;
                }

                var threats = session.Entities.Entities<EnemyCharacter>()
                    .Where(actor => actor.CollisionEnabled && !actor.IsDead).Select(actor => actor.Position).ToArray();
                float Distance(Vector2 point) => threats.Length == 0 ? float.PositiveInfinity :
                    threats.Min(actor => actor.DistanceSquaredTo(point));
                float here = Distance(Link);
                var escape = Directions.Select(direction => (Direction: direction, Point: Link + (Vector2)direction * 8))
                    .Where(candidate => Inside(candidate.Point) && !session.Collision.Collides(candidate.Point) &&
                        session.Room.GetTerrainInfo(candidate.Point).Hazard == HazardType.None &&
                        Distance(candidate.Point) > here)
                    .OrderByDescending(candidate => Distance(candidate.Point))
                    .FirstOrDefault();
                app.StepLogicalUpdates(1, here < clearance * clearance ? (Vector2)escape.Direction : Vector2.Zero);
            }
            throw new InvalidOperationException($"Could not navigate the moving traps toward {goal}: {Location}.");
        }

        private Vector2I NextWaypoint(Func<Vector2I, bool> destination, bool avoidEnemies = false, Vector2I? fallback = null,
            bool avoidSpikes = false, bool allowNoPath = false, bool avoidUnsafeFallback = false, int enemyClearance = 20,
            bool avoidFacadeHazards = false, bool stayInsideRoom = false, bool trapNavigation = false)
        {
            var enemies = avoidEnemies ? session.Entities.Entities<EnemyCharacter>()
                .Where(e => e.CollisionEnabled && !e.IsDead).Select(e => (e.Position, Clearance: trapNavigation && e is not GiantBladeTrapCharacter ? 12 : enemyClearance)).ToArray() : [];
            Vector2[] hazards = avoidFacadeHazards
                ? session.Entities.Entities<VolcanoRock>().Where(rock => rock.Visible && !rock.Finished && rock.State >= 3).Select(rock => rock.Position)
                    .Concat(session.Entities.Entities<FacadeHoleRoomEntity>().Where(hole => hole.Visible && !hole.Finished).Select(hole => hole.Position)).ToArray()
                : [];
            var rollers = session.Entities.Entities<DungeonRollerRoomEntity>()
                .Where(roller => roller.Visible).Select(roller => roller.CollisionBounds).ToArray();
            bool ApproachesRoller(Vector2 point, Vector2 next) => rollers.Any(bounds =>
                Player.EnemyCollisionOverlaps(next, bounds) &&
                next.DistanceSquaredTo(bounds.GetCenter()) < point.DistanceSquaredTo(bounds.GetCenter()));
            Vector2I start = (Vector2I)(Link / 8).Round() * 8;
            if (session.Collision.Collides(start))
            {
                var nearest = start;
                start = (from x in new[] { -8, 0, 8 } from y in new[] { -8, 0, 8 } select nearest + new Vector2I(x, y))
                    .Where(point => !session.Collision.Collides(point))
                    .OrderBy(point => Link.DistanceSquaredTo(point)).FirstOrDefault(nearest);
            }
            var parents = new Dictionary<Vector2I, Vector2I> { [start] = start };
            var queue = new Queue<Vector2I>();
            queue.Enqueue(start);
            while (queue.TryDequeue(out var point))
            {
                if (destination(point))
                {
                    while (parents[point] != start) point = parents[point];
                    return point;
                }
                foreach (var direction in Directions)
                {
                    var next = point + direction * 8;
                    if (next.X < 8 || next.Y < 8 || next.X > session.Room.Width - 8 || next.Y > session.Room.Height - 8 ||
                        stayInsideRoom && (next.X < 16 || next.Y < 16 || next.X > session.Room.Width - 16 || next.Y > session.Room.Height - 16) ||
                        parents.ContainsKey(next) || session.Collision.Collides(next) || session.Collision.Collides(point + direction * 4) ||
                        ApproachesRoller(point, next) || ApproachesRoller(point, point + direction * 4) ||
                        hazards.Any(hazard => hazard.DistanceSquaredTo(next) < 20 * 20 && hazard.DistanceSquaredTo(next) < hazard.DistanceSquaredTo(point)) ||
                        session.Room.GetTerrainInfo(next).Hazard != HazardType.None || avoidSpikes && session.Room.GetMetatile(next) == 0x60 ||
                        enemies.Any(enemy => enemy.Position.DistanceSquaredTo(next) < enemy.Clearance * enemy.Clearance &&
                            enemy.Position.DistanceSquaredTo(next) < enemy.Position.DistanceSquaredTo(point))) continue;
                    parents.Add(next, point);
                    queue.Enqueue(next);
                }
            }
            if (avoidEnemies && !avoidUnsafeFallback) return NextWaypoint(destination, fallback: fallback, avoidSpikes: avoidSpikes, allowNoPath: allowNoPath, avoidFacadeHazards: avoidFacadeHazards);
            if (fallback is { } alternative) return NextWaypoint(point => point == alternative, allowNoPath: allowNoPath);
            if (allowNoPath) return NoWaypoint;
            throw new InvalidOperationException($"No walkable path from {Location}. Reachable row endpoints: {string.Join(", ", parents.Keys.GroupBy(p => p.Y).OrderBy(row => row.Key).Select(row => $"{row.Key}={row.Min(p => p.X)}..{row.Max(p => p.X)}"))}.");
        }

        private static Vector2 Cardinal(Vector2 delta) => Math.Abs(delta.X) > Math.Abs(delta.Y)
            ? new(Math.Sign(delta.X), 0) : new(0, Math.Sign(delta.Y));

        private static Vector2 WaypointDirection(Vector2 delta)
        {
            if (Math.Abs(delta.X) > 1 && Math.Abs(delta.Y) > 1)
                return Math.Abs(delta.X) < Math.Abs(delta.Y) ? new(Math.Sign(delta.X), 0) : new(0, Math.Sign(delta.Y));
            return Cardinal(delta);
        }

        internal void Fight<T>(bool dodgeContact = false, int nearbyRange = 0) where T : EnemyCharacter
        {
            for (int attempt = 0; attempt < 400; attempt++)
            {
                FailIf(session.Link.IsDying, $"Link died during the {typeof(T).Name} fight: {Location}. Room/health history {string.Join(", ", _entries)}.");
                var enemies = session.Entities.Entities<T>().Where(actor => !actor.IsDead && actor.Health > 0 &&
                    (nearbyRange == 0 || actor.Position.DistanceSquaredTo(Link) <= nearbyRange * nearbyRange))
                    .OrderBy(actor => actor.Position.DistanceSquaredTo(Link)).ToArray();
                var target = enemies.FirstOrDefault();
                if (target is null)
                {
                    app.StepLogicalUpdates(36, Vector2.Zero);
                    foreach (var drop in session.Entities.Entities<ItemDropEffect>().Where(drop => drop.SubId == ItemDropDatabase.Heart).ToArray())
                    {
                        var spot = (Vector2I)(drop.Position / 8).Round() * 8;
                        // Do not chase an optional heart onto an active trap's
                        // patrol line. The equipped Heart Ring recovers health
                        // on safe floor instead of gambling on a drop.
                        var traps = session.Entities.Entities<EnemyCharacter>().Where(enemy =>
                            enemy is BladeTrapCharacter or GiantBladeTrapCharacter && enemy.CollisionEnabled && !enemy.IsDead).ToArray();
                        if (!session.Collision.Collides(spot) && session.Room.GetTerrainInfo(spot).Hazard == HazardType.None &&
                            (nearbyRange == 0 || Link.DistanceTo(spot) <= nearbyRange) &&
                            (traps.Length == 0 || Link.DistanceTo(spot) <= 24 && traps.All(trap => trap.Position.DistanceTo(spot) >= 32)))
                            MoveTo(spot.X, spot.Y);
                    }
                    return;
                }
                var offset = target.Position - Link;
                if (dodgeContact && offset.LengthSquared() < 12 * 12)
                {
                    // Retreat from overlapping contact rather than swinging
                    // a sword whose child is already past the enemy.
                    var escape = Directions.Select(direction => (Direction: direction, Point: Link + (Vector2)direction * 8))
                        .Where(candidate => candidate.Point.X >= 16 && candidate.Point.Y >= 16 &&
                            candidate.Point.X <= session.Room.Width - 16 && candidate.Point.Y <= session.Room.Height - 16 &&
                            !session.Collision.Collides(candidate.Point) &&
                            session.Room.GetTerrainInfo(candidate.Point).Hazard == HazardType.None &&
                            candidate.Point.DistanceSquaredTo(target.Position) > offset.LengthSquared())
                        .OrderByDescending(candidate => enemies.Min(enemy => enemy.Position.DistanceSquaredTo(candidate.Point)))
                        .FirstOrDefault();
                    if (escape.Direction != Vector2I.Zero)
                    {
                        app.StepLogicalUpdates(4, escape.Direction);
                        continue;
                    }
                }
                if (InReach(offset))
                {
                    app.StepLogicalUpdates(1, Cardinal(offset));
                    app.StepLogicalUpdates(1, Vector2.Zero, ["attack"], ["attack"]);
                    app.StepLogicalUpdates(10, dodgeContact ? -Cardinal(offset) : Vector2.Zero);
                    continue;
                }
                var waypoint = NextWaypoint(point => InReach(target.Position - point), allowNoPath: true);
                if (waypoint == NoWaypoint)
                {
                    // a flying enemy can temporarily be over unreachable terrain.
                    // Prefer another reachable enemy, or let its real movement continue.
                    waypoint = NextWaypoint(point => enemies.Any(actor => InReach(actor.Position - point)), allowNoPath: true);
                    if (waypoint == NoWaypoint)
                    {
                        app.StepLogicalUpdates(4, Vector2.Zero);
                        continue;
                    }
                    if (Link.DistanceTo(waypoint) <= 1)
                    {
                        var reachable = enemies.First(actor => InReach(actor.Position - waypoint));
                        app.StepLogicalUpdates(1, Cardinal(reachable.Position - Link));
                        continue;
                    }
                }
                if (Link.DistanceTo(waypoint) <= 1) app.StepLogicalUpdates(1, Cardinal(offset));
                for (int tick = 0; tick < 9 && Link.DistanceTo(waypoint) > 1; tick++)
                    app.StepLogicalUpdates(1, Cardinal(waypoint - Link));
            }
            throw new InvalidOperationException($"Could not defeat {typeof(T).Name}: {Location}, enemies {string.Join(", ", session.Entities.Entities<T>().Select(enemy => $"{enemy.Position}/{enemy.Health}"))}.");
        }

        private static bool InReach(Vector2 delta) => delta.Abs().Length() <= 21 && Math.Min(Math.Abs(delta.X), Math.Abs(delta.Y)) <= 9;

        internal void KnockBeetlesIntoPits()
        {
            MoveTo(112, 120);
            var history = new Queue<string>();
            var pits = new List<Vector2>();
            for (int y = 8; y < session.Room.Height; y += 16)
                for (int x = 8; x < session.Room.Width; x += 16)
                    if (session.Room.GetTerrainInfo(new(x, y)).Hazard == HazardType.Hole)
                        pits.Add(new(x, y));
            for (int attempt = 0; attempt < 400; attempt++)
            {
                FailIf(session.Link.IsDying, $"Link died during the Hardhat Beetle fight: {Location}. Approaches {string.Join("; ", history)}.");
                var beetle = session.Entities.Entities<HardhatBeetleCharacter>().Where(enemy => !enemy.IsDead && !enemy.IsFallingIntoHole)
                    .OrderBy(enemy => Link.DistanceSquaredTo(enemy.Position)).FirstOrDefault();
                if (beetle is null) { app.StepLogicalUpdates(45, Vector2.Zero); return; }
                Vector2 target = beetle.Position;
                var pit = pits.MinBy(point => target.DistanceSquaredTo(point));
                var towardsPit = Cardinal(pit - target);
                var offset = target - Link;
                if (attempt % 4 == 0)
                {
                    if (history.Count >= 12) history.Dequeue();
                    history.Enqueue($"{Link}/{target}/{beetle.KnockbackCounter}/{session.Inventory.HealthQuarters}");
                }
                if (InReach(offset) && Cardinal(offset) == towardsPit)
                {
                    app.StepLogicalUpdates(1, Cardinal(offset));
                    app.StepLogicalUpdates(1, Vector2.Zero, ["attack"], ["attack"]);
                    app.StepLogicalUpdates(14, Vector2.Zero);
                    continue;
                }
                var waypoint = NextWaypoint(point =>
                {
                    Vector2 aim = target - point;
                    return Cardinal(aim) == towardsPit && aim.Length() is >= 13 and <= 24 &&
                        Math.Min(Math.Abs(aim.X), Math.Abs(aim.Y)) < 12;
                }, avoidEnemies: true, fallback: new(112, 120));
                for (int tick = 0; tick < 6; tick++)
                    app.StepLogicalUpdates(1, Link.DistanceTo(waypoint) > 1 ? WaypointDirection(waypoint - Link) : Vector2.Zero);
            }
            throw new InvalidOperationException($"Could not knock the Hardhat Beetles into the pits: {Location}.");
        }
    }
}
