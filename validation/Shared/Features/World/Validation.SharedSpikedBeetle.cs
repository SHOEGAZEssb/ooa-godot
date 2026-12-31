namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedSpikedBeetleRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) => CheckSpikedBeetle(root, game, batched));
    }

    [Godot.IgnoreMember]
    private void ValidateSharedSpikedBeetleWallRecoilRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                if (game == OracleGame.Ages) root.LoadDebugRoom(4, 0x70);
                else root._seasonsGameplay!.DebugTravel(4, 0x34);
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var world = session.Entities;
                var link = root._scene.Player;
                world.Clear();
                var room = rooms.CurrentRoom;
                byte floor = game == OracleGame.Ages ? (byte)0x3a : (byte)0x04;
                for (int y = 40; y <= 120; y += 16)
                for (int x = 24; x <= 152; x += 16)
                    room.SetPositionTileAndCollision(new(x, y), floor, 0, 0);

                link.WarpTo(new(40, 72));
                var enemy = new SpikedBeetleCharacter();
                try
                {
                    var definition = EnemyDefinitionDatabase.For(rooms.AssetRoot).Get(EnemyId.SpikedBeetle, 0);
                    enemy.Initialize(definition, room, new(120, 72), world.Random, session.Sound.PlaySound);
                    var native = SharedNativeEnemyReference(rooms, link, EnemyId.SpikedBeetle);
                    const int slot = 0xd080;
                    native[slot] = 1; native[slot+1] = EnemyId.SpikedBeetle;
                    native.Word(slot+0x0c, 120*256); native.Word(slot+0x0a, 72*256);
                    var seed = world.Random.CaptureState();
                    native[0xff94] = seed.Rng1; native[0xff95] = seed.Rng2;
                    for (int i = 0; i < 50 && enemy.Speed != 0x3c; i++)
                    {
                        enemy.UpdateFrame(link.Position);
                        native.AdvanceEnemies(world.FrameCounter+i);
                        FailIf(enemy.Speed != native[slot+0x10] ||
                            enemy.Position != new Vector2(native.Word(slot+0x0c), native.Word(slot+0x0a))/256,
                            $"{game}: charge fixture diverged at {i}: speed {enemy.Speed}/{native[slot+0x10]}, position {enemy.Position*256}/{native.Word(slot+0x0c)},{native.Word(slot+0x0a)}.");
                    }
                    FailIf(enemy.Speed != 0x3c || enemy.State != SpikedBeetleState.Charging,
                        $"{game}: recoil fixture must reach native maximum charge speed.");

                    // one blocked Y endpoint: the native routine slides left by $60
                    // before applying the $c3 X component. Stored speed makes the
                    // partial movement return zero, ending recoil on this visit.
                    var position = new Vector2(33355, 39608-64*256)/256;
                    room.SetPositionTileAndCollision(new(136,104), floor, 0x0f, 0);
                    enemy.Position = position;
                    native.Word(slot+0x0c, 33355); native.Word(slot+0x0a, 39608-64*256);
                    native.CopyRoom(room);
                    enemy.ApplySwordKnockback(new(154,44), EnemyKnockbackStrength.Low);
                    int walls = EnemyAdjacentWallResolver.Shared.Probe(position, 18, p => room.IsSolid(p)).Bitset;
                    FailIf(enemy.KnockbackAngle != 18 || walls != 0x04,
                        $"{game}: expected angle 18 and one blocked Y endpoint: angle {enemy.KnockbackAngle}, walls ${walls:x2}.");
                    native[slot+0x2b] = (byte)enemy.InvincibilityCounter;
                    native[slot+0x2c] = 18;
                    native[slot+0x2d] = (byte)enemy.KnockbackCounter;
                    enemy.UpdateFrame(link.Position);
                    native.AdvanceEnemies(world.FrameCounter+51);
                    FailIf(enemy.Position != new Vector2(33064,39608-64*256)/256 ||
                        enemy.Position != new Vector2(native.Word(slot+0x0c), native.Word(slot+0x0a))/256 ||
                        enemy.KnockbackCounter != native[slot+0x2d] || enemy.KnockbackCounter != 0,
                        $"{game}: native wall recoil differs: position {enemy.Position*256}/{native.Word(slot+0x0c)},{native.Word(slot+0x0a)}, counter {enemy.KnockbackCounter}/{native[slot+0x2d]}.");
                }
                finally { enemy.Free(); }
            });
    }

    private static void CheckSpikedBeetle(FrontendValidationRoot root, OracleGame game, bool batched)
    {
        if (game == OracleGame.Ages) root.LoadDebugRoom(0, 0x43);
        else root._seasonsGameplay!.LoadRoom(0x58, season: 1);
        var session = root._gameplaySession!;
        var rooms = session.Rooms;
        var entities = session.Entities;
        var link = root._scene.Player;
        var room = rooms.CurrentRoom;
        var app = new ApplicationValidationFixture(root);
        entities.Clear();
        EnemyPlacementReservations.BeginRoomParse(rooms.RuntimeState);
        var start = SharedKeeseCombatOrigin(link);
        link.WarpTo(start);
        link.Face(Vector2I.Right);
        link.Inventory.GiveTreasure(TreasureId.Shield, 1);
        link.Inventory.EquipA(TreasureId.Shield);
        link.Inventory.EquipB(0);
        int health = link.Inventory.HealthQuarters;

        // feed one fixed placement to both loaders on a clear approach. Each
        // selects its own enemy properties, animation stream and collision row.
        const int distance = 32;
        var point = start + Vector2.Right * distance;
        byte x = (byte)point.X, y = (byte)point.Y;
        string context = $"{game} ENEMY $14:$00, batched={batched}";
        var source = new RoomObjectRecord(rooms.ActiveGroup, room.Id, 0, RoomObjectKind.FixedEnemy,
            EnemyId.SpikedBeetle, 0, 0, 1, y, x, room.GetPackedPosition(point), 0xff) { SourceOverride = context };
        var seed = entities.Random.CaptureState();
        var native = SharedNativeEnemyReference(rooms, link, EnemyId.SpikedBeetle);
        native[0xff94] = seed.Rng1;
        native[0xff95] = seed.Rng2;
        native.ParseObjectStream([0xf7, 0, EnemyId.SpikedBeetle, 0, y, x, 0xff]);
        foreach (var actor in entities.PlaceRoomObject(source, room, EnemyPlacementContext.Unrestricted))
            entities.AddEntity(actor);
        var beetle = entities.Entities<SpikedBeetleCharacter>().Single();
        var target = entities.EntityAdapters<SpikedBeetleRoomEntity>().Single();
        FailIf(beetle.Record.AssetRoot != rooms.AssetRoot || !beetle.InitializationPending ||
            entities.Random.Calls != seed.Calls || entities.RoomEnemyCount != native[0xcdd1],
            $"{context}: selected pack, initialization timing or room count differs.");

        int tick = 0;
        app.Step(12, Vector2.Zero, batched: batched, afterUpdate: () =>
        {
            tick++;
            native.AdvanceEnemies(entities.FrameCounter);
            var expected = new Vector2(native.Word(0xd08c) / 256f, native.Word(0xd08a) / 256f);
            var rng = entities.Random.CaptureState();
            FailIf(beetle.Position != expected || (int)beetle.State != native[0xd084] ||
                beetle.Counter1 != native[0xd086] || beetle.Counter2 != native[0xd087] ||
                beetle.Angle != native[0xd089] || beetle.Speed != native[0xd090] ||
                rng.Rng1 != native[0xff94] || rng.Rng2 != native[0xff95] || rng.Calls - seed.Calls != native.RandomCalls,
                $"{context} update {tick}: position {beetle.Position}/{expected}, state {(int)beetle.State}/{native[0xd084]}, " +
                $"timers {beetle.Counter1}/{native[0xd086]}, {beetle.Counter2}/{native[0xd087]}, " +
                $"angle {beetle.Angle}/{native[0xd089]}, speed {beetle.Speed}/{native[0xd090]}, " +
                $"RNG calls {rng.Calls - seed.Calls}/{native.RandomCalls}.");
            if (tick == 1)
                FailIf(beetle.Record.RadiusY != native[0xd0a6] || beetle.Record.RadiusX != native[0xd0a7] ||
                    target.DimitriCollisionMode != (native[0xd0a5] & 0x7f) ||
                    beetle.Record.RawDamage != native[0xd0a8] || beetle.Health != native[0xd0a9] ||
                    beetle.Record.Palette != (native[0xd09b] & 7) || !beetle.CurrentAnimationTexture.GetImage().GetUsedRect().HasArea(),
                    $"{context}: native combat properties, palette or visible animation differ.");
        });
        FailIf(beetle.State != SpikedBeetleState.Charging || beetle.Position.X >= point.X,
            $"{context}: expected a leftward charge before contact.");

        // use real shield input in the port. The native reference below starts
        // at the corresponding JUST_HIT boundary in enemyCode14.
        for (int i = 0; i < 32 && !beetle.FlipHitPending; i++)
        {
            app.Step(1, Vector2.Right, held: ["attack"], pressed: i == 0 ? ["attack"] : [], batched: batched);
            native.AdvanceEnemies(entities.FrameCounter);
        }
        FailIf(!beetle.FlipHitPending || beetle.FlippedCollision || link.Inventory.HealthQuarters != health,
            $"{context}: a shield must defer the flip without hurting Link.");
        const byte justHitByWoodenShield = 0x81;
        native[0xd0aa] = justHitByWoodenShield;
        app.Step(1, Vector2.Zero, batched: batched);
        native.AdvanceEnemies(entities.FrameCounter);
        FailIf(!beetle.FlippedCollision || beetle.FlipHitPending || beetle.State != SpikedBeetleState.Flipped ||
            (int)beetle.State != native[0xd084] || beetle.Counter1 != native[0xd086] ||
            target.DimitriCollisionMode != native[0xd0a5] ||
            beetle.AnimationIndex != 1 || !beetle.CurrentAnimationTexture.GetImage().GetUsedRect().HasArea(),
            $"{context}: flipped mode ${target.DimitriCollisionMode:x2}/${native[0xd0a5]:x2}, " +
            $"state {(int)beetle.State}/{native[0xd084]}, timer {beetle.Counter1}/{native[0xd086]}, animation {beetle.AnimationIndex}.");

        var physical = TasObjectSlots.Capture(session, link, true).Slots["enemy"][0];
        FailIf(physical.fields["collision_mode"] is not int mode || mode != native[0xd0a5],
            $"{context}: TAS flipped collision mode differs.");

        // The shield fixture above deliberately compared the flip dispatch
        // rather than the pre-contact walk. Anchor both fixtures at that
        // same real flipped pose, then exercise the descending Z boundary.
        native.Word(0xd08c, Mathf.FloorToInt(beetle.Position.X * 256));
        native.Word(0xd08a, Mathf.FloorToInt(beetle.Position.Y * 256));
        native[0xd0ac] = (byte)beetle.KnockbackAngle;
        native[0xd0ad] = (byte)beetle.KnockbackCounter;
        link.WarpTo(start);
        native.Word(0xd00c, Mathf.FloorToInt(start.X * 256));
        native.Word(0xd00a, Mathf.FloorToInt(start.Y * 256));
        bool crossed = false;
        int previousZ = beetle.ZHigh;
        for (int visit = 0; visit < 48 && !crossed; visit++)
        {
            int beforeZ = beetle.ZHigh;
            // item $05 sword collision uses zh=-2, Y radius 6, X radius 9.
            // The chosen stationary child overlaps the beetle horizontally;
            // only the native signed Z boundary should admit damage.
            Vector2 item = OracleObjectMath.ToPixelPosition(beetle.Position);
            var hitbox = new Rect2(item - new Vector2(9, 6), new Vector2(18, 12));
            bool descendingCandidate = beforeZ < -9 && beforeZ >= -12 && beforeZ > previousZ;
            previousZ = beforeZ;
            if (descendingCandidate)
            {
                entities.ApplySwordHit(hitbox, item, 2, EnemyKnockbackStrength.Low, itemZ: -2);
                FailIf(beetle.Health != 2, $"{context}: sword may not hit before enemy dispatch.");
            }
            beetle.UpdateFrame(link.Position);
            native.AdvanceEnemies(entities.FrameCounter);
            FailIf(beetle.ZHigh != unchecked((sbyte)native[0xd08f]),
                $"{context}: original rebound height must match before the melee collision pass.");
            if (beforeZ < -9 && beetle.ZHigh >= -9)
            {
                FailIf(!descendingCandidate, $"{context}: descending fixture must arm the sword before the enemy pass.");
                crossed = true;
                // Isolate the actual native collision walk from the earlier
                // shield/AI fixture's unrelated physical objects. Both
                // fixtures use the same live species mode and measured Z.
                var nativeContact = new LinkCollisionRom(bankedStack: true, game: game);
                for (int offset = 0; offset < 64; offset++) nativeContact[0xd080 + offset] = native[0xd080 + offset];
                nativeContact[0xd0a4] = (byte)(nativeContact[0xd0a4] | 0x80);
                nativeContact[0xd0aa] = 0;
                nativeContact[0xd0ab] = 0;
                nativeContact[0xd600] = 3; nativeContact[0xd601] = 5; nativeContact[0xd604] = 1;
                nativeContact[0xd60b] = nativeContact[0xd08b]; nativeContact[0xd60d] = nativeContact[0xd08d];
                nativeContact[0xd60f] = 0xfe; nativeContact[0xd624] = 0x84;
                nativeContact[0xd626] = 6; nativeContact[0xd627] = 9; nativeContact[0xd628] = 0xfe;
                byte afterZ = nativeContact[0xd08f];
                nativeContact[0xd08f] = unchecked((byte)beforeZ);
                nativeContact.Call(game == OracleGame.Ages ? 0x41d1 : 0x41b9, bank: 7);
                FailIf(nativeContact[0xd0a9] != 2, $"{context}: original collision must reject the pre-dispatch height.");
                nativeContact[0xd08f] = afterZ;
                nativeContact.Call(game == OracleGame.Ages ? 0x41d1 : 0x41b9, bank: 7);
                // Copy the original collision routine's writes into its
                // original enemy state machine for the following visit.
                for (int offset = 0x29; offset <= 0x2d; offset++)
                    native[0xd080 + offset] = nativeContact[0xd080 + offset];
                entities.ResolvePostObjectCollisions(link);
                FailIf(native[0xd0a9] != 0 || !beetle.NativeHitPending || beetle.Health != native[0xd0a9] ||
                    beetle.InvincibilityCounter != native[0xd0ab] || beetle.KnockbackCounter != native[0xd0ad],
                    $"{context}: sword must hit on the first update that the descending flipped enemy enters the actual Z range: health {beetle.Health}/{native[0xd0a9]}, hit {beetle.NativeHitPending}/{native[0xd0aa]:x2}, invincibility {beetle.InvincibilityCounter}/{native[0xd0ab]}, knockback {beetle.KnockbackCounter}/{native[0xd0ad]}, native mode {native[0xd0a5]:x2}, Z {beetle.ZHigh}/{unchecked((sbyte)native[0xd08f])}.");
                int z = beetle.ZHigh;
                beetle.UpdateFrame(link.Position);
                native.AdvanceEnemies(entities.FrameCounter);
                FailIf(beetle.NativeHitPending || beetle.ZHigh != z || beetle.ZHigh != unchecked((sbyte)native[0xd08f]),
                    $"{context}: JUST_HIT must consume the native status branch before rebound continues.");
            }
            else
            {
                entities.ResolvePostObjectCollisions(link);
                if (beetle.Health != 2) throw new InvalidOperationException($"{context}: test sword was admitted before the descending fixture.");
            }
        }
        FailIf(!crossed, $"{context}: expected a descending rebound to cross sword collision height.");
    }
}
