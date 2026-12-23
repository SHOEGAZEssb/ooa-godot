namespace Oracles;

public sealed partial class ValidationRoot
{
    private void ValidateSeasonsSnakesRemainsPassage()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var session = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            // The passage is reached after Hero's Cave. Match that loadout
            // rather than walking under the bats unarmed from the intro.
            session.Inventory.GiveTreasure(TreasureId.Sword, 1);
            session.Inventory.EquipA(TreasureId.Sword);
            session.DebugTravel(4, 0x32);
            session.Link.WarpTo(new(184, 84));
            WalkSnakesRemainsSideview(session, app);
        }
        finally { root.Free(); }
    }

    private static void WalkSnakesRemainsSideview(SeasonsGameplaySession session, ApplicationValidationFixture app)
    {
        void Walk(Vector2 direction, Func<bool> arrived, string destination, Func<Vector2>? steer = null)
        {
            for (int tick = 0; tick < 360 && !arrived() && !session.Link.IsDying; tick++)
            {
                var link = session.Link;
                var movement = steer?.Invoke() ?? direction;
                var bat = movement != Vector2.Zero && !link.IsAttacking
                    ? session.Entities.Entities<KeeseCharacter>()
                        .Where(actor => actor.Visible && !actor.IsDead &&
                            Math.Abs(actor.Position.X - link.Position.X) <= 21 &&
                            Math.Abs(actor.Position.Y - link.Position.Y) <= 8)
                        .MinBy(actor => actor.Position.DistanceSquaredTo(link.Position))
                    : null;
                if (bat is null)
                {
                    app.Step(1, movement);
                    continue;
                }
                float horizontal = bat.Position.X - link.Position.X;
                app.Step(1, horizontal < 0 ? Vector2.Left : Vector2.Right);
                app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
            }
            FailIf(!arrived(), $"Snake's Remains passage to {destination}: {session.Rooms.ActiveGroup}:{session.RoomId:x2}, Link {session.Link.Position}, HP {session.Inventory.HealthQuarters}, tile ${session.Room.GetMetatile(session.Link.Position):x2}.");
        }
        void FinishTransition() => Walk(Vector2.Zero, () => !session.Transitions.IsTransitioning, "transition handoff");
        Walk(Vector2.Zero, () => session.Rooms.ActiveGroup == 6, "$6:1e");
        FinishTransition();
        FailIf(session.RoomId != 0x1e || !session.Link.World.SideScrolling, "$4:32 must descend into $6:1e.");
        Walk(Vector2.Down, () => session.Link.Position.Y >= 55, "east ladder base");
        Walk(Vector2.Left, () => session.Link.Position.X <= 26, "ladder beside the Thwomp pit");
        Walk(Vector2.Up, () => session.Link.Position.Y <= 89, "top of the Thwomp pit");
        Walk(Vector2.Left, () => session.RoomId == 0x1d, "west passage");
        FinishTransition();
        Walk(Vector2.Left, () => session.Link.Position.X <= 106, "lower west ladder");
        Walk(Vector2.Up, () => session.Link.Position.Y <= 105, "middle ledge");
        Walk(Vector2.Left, () => session.Link.Position.X <= 74, "upper west ladder");
        Walk(Vector2.Up, () => session.Link.Position.Y <= 73, "west ledge");
        Walk(Vector2.Left, () => session.Link.Position.X <= 41, "west ladder");
        // Reacquire the actual west ladder after enemy knockback. Holding Up
        // forever beside it cannot recover a valid on-foot route.
        Walk(Vector2.Up, () => session.Rooms.ActiveGroup == 4, "$4:1f",
            () => session.Link.Position.X > 44 ? Vector2.Left :
                session.Link.Position.X < 36 ? Vector2.Right : Vector2.Up);
        FinishTransition();
        FailIf(session.RoomId != 0x1f || session.Link.World.SideScrolling ||
            session.Memory.ReadField("wEnteredWarpPosition") != 0x11,
            "The west ladder must return to the $11 stair in top-down $4:1f.");
    }

    private void ValidateSeasonsSnakesRemainsThwompsRom()
    {
        foreach (bool small in new[] { true, false })
        {
            var root = StartSeasonsAfterImpa(false);
            try
            {
                var s = root._seasonsGameplay!;
                var app = new ApplicationValidationFixture(root);
                s.DebugTravel(6, small ? 0x1d : 0x1e);
                var slots = s.Entities.EnemySlots.OccupiedSlots().Where(e => e.Entity.Node is ThwompCharacter).ToArray();
                FailIf(slots.Length != (small ? 4 : 1) || (s.Room.TilesetFlags & (int)TilesetFlags.Sidescroll) == 0, "The D2 side-view room must construct the native Thwomp family.");
                var reference = (ThwompCharacter)slots[0].Entity.Node;
                s.Link.WarpTo(new(reference.Position.X, 120));
                s.Link.BeginCutsceneControl();
                int id = small ? EnemyId.Thwimp : EnemyId.Thwomp;
                var native = SharedNativeEnemyReference(s.Rooms, s.Link, id);
                native.LoadDungeon(2);
                foreach (var (entity, slot) in slots)
                {
                    int at = 0xd080 + 256 * slot;
                    native[at] = 0x11; native[at + 1] = (byte)id;
                    native.Word(at + 10, (int)(entity.Node.Position.Y * 256));
                    native.Word(at + 12, (int)(entity.Node.Position.X * 256));
                }
                bool landed = false, returned = false;
                for (int tick = 0; tick < 550; tick++)
                {
                    var rng = s.Random.CaptureState();
                    native[0xff94] = rng.Rng1;
                    native[0xff95] = rng.Rng2;
                    native[0xffae] = native[0xd00b] = (byte)s.Link.Position.Y;
                    native[0xffaf] = native[0xd00d] = (byte)s.Link.Position.X;
                    native[0xd026] = 6;
                    app.Step(1, Vector2.Zero);
                    native.AdvanceEnemies(s.FrameCounter);
                    foreach (var (entity, slot) in slots)
                    {
                        var actor = (ThwompCharacter)entity.Node;
                        int at = 0xd080 + 256 * slot;
                        int state = actor.State switch
                        {
                            ThwompState.Cooldown => small ? 8 : 11,
                            ThwompState.Waiting => small ? 9 : 8,
                            ThwompState.Falling => small ? 10 : 9,
                            ThwompState.Resting => small ? 11 : 10,
                            ThwompState.Rising => small ? 12 : 10,
                            _ => 0
                        };
                        FailIf(state != native[at + 4] || actor.Position.Y != native.Word(at + 10) / 256f ||
                            actor.Animation.RemainingUpdates != native[at + 0x20],
                            $"ENEMY ${id:x2} slot {slot} tick {tick}: state {state}/{native[at + 4]}, y {actor.Position.Y}/{native.Word(at + 10) / 256f}, animation counter {actor.Animation.RemainingUpdates}/{native[at + 0x20]}.");
                    }
                    landed |= reference.State == ThwompState.Resting;
                    returned |= landed && reference.State == ThwompState.Cooldown;
                    if (returned && reference.State == ThwompState.Waiting) break;
                }
                FailIf(!landed || !returned, $"ENEMY ${id:x2} must fall, land, rise and return to its original height.");
            }
            finally { root.Free(); }
        }
    }
}
