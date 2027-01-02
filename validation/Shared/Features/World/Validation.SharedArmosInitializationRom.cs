namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedSparkFairyAllocationRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, root =>
            {
                var session = root._gameplaySession!;
                var world = session.Entities;
                var rooms = session.Rooms;
                var player = root._scene.Player;
                world.Clear();
                player.WarpTo(new(120,72));
                var reference = SharedNativeEnemyReference(rooms, player, EnemyId.Spark);
                // Declared original terminal transformation boundary, the
                // source enemy stateA observes related puff parameter $ff
                // and calls ecom_spawnProjectile/getFreePartSlot.
                const int enemy = 0xd080, puff = 0xd240, fairy = 0xd0c0;
                reference[enemy] = 1; reference[enemy+1] = EnemyId.Spark;
                reference[enemy+4] = 0x0a;
                reference[enemy+0x0b] = 40; reference[enemy+0x0d] = 72;
                reference.Word(enemy+0x18,puff);
                reference[puff] = 1; reference[puff+0x21] = 0xff;
                reference.AdvanceEnemies(world.FrameCounter);
                FailIf(reference[enemy] != 0 || reference[fairy] == 0 || reference[fairy+1] != 1,
                    $"{game}: source Spark stateA must allocate fairy before deletion.");
                // The live gameplay transformation calls this same checked
                // allocator (existing full gameplay test covers its timing).
                world.TryCreateSparkFairy(new Vector2(72,40),0);
                var actual = TasObjectSlots.CaptureSlot(session,player,true, "part", 0);
                FailIf(!actual.fields.TryGetValue("enabled",out var enabled) || Convert.ToInt32(enabled) != reference[fairy],
                    $"{game}: source Spark fairy enabled differs.");
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedArmosInitializationRom()
    {
        foreach (bool blue in new[] { false, true })
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, root =>
            {
                if (game == OracleGame.Ages) root.LoadDebugRoom(4, 0x56);
                else root._seasonsGameplay!.DebugTravel(4, 0x34);
                var session = root._gameplaySession!;
                var world = session.Entities;
                var rooms = session.Rooms;
                var link = root._scene.Player;
                var room = rooms.CurrentRoom;
                var memory = rooms.RuntimeState;
                world.Clear();
                world.DisableLinkCollisionsAndMenu();

                // Selected-game fixture: a single tile transformed by the shared
                // native spawner, independently of story placements.
                const byte statueTile = 0x26;
                byte floorTile = game == OracleGame.Ages ? (byte)0xa0 : (byte)0x04;
                Vector2 center = new(72, 72);
                for (int y = 0; y < room.HeightInTiles; y++)
                for (int x = 0; x < room.WidthInTiles; x++)
                {
                    Vector2 p = new(x * 16 + 8, y * 16 + 8);
                    if (room.GetMetatile(p) == statueTile || p.DistanceTo(center) <= 32)
                        room.SetPositionTileAndCollision(p, floorTile, 0, 0);
                }
                room.SetPositionTileAndCollision(center, statueTile, 15, 0);
                link.WarpTo(new(120, 24));
                world.Spawn<ArmosSpawnerRoomEntity>(new ArmosSpawnerSpawn(statueTile, floorTile, blue));
                var native = SharedNativeEnemyReference(rooms, link, EnemyId.Armos);
                const int spawner = 0xd080, child = 0xd180;
                native[spawner] = 1; native[spawner + 1] = EnemyId.Armos;
                native[spawner + 2] = blue ? (byte)1 : (byte)0;
                native[spawner + 0x0b] = statueTile; native[spawner + 0x0d] = floorTile;
                native.SetNativeByte(memory.FieldAddress("wActiveGroup"), (byte)rooms.ActiveGroup);
                native[0xcd00] = 1;
                var seed = world.Random.CaptureState();
                native[0xff94] = seed.Rng1; native[0xff95] = seed.Rng2;

                bool linkContactFixture = false;
                void Step()
                {
                    int frame = world.IncrementNativeFrameCounter();
                    if (linkContactFixture)
                    {
                        // Run the two real Link dispatchers before the enemy
                        // pass; they clear the previous harmless contact signal.
                        link.AdvanceApplicationUpdate();
                        native.UpdateLinkItems(frame, 0);
                    }
                    native.PublishEnemyTarget();
                    native.AdvanceEnemies(frame);
                    using var pass = world.RunObjectPass(FixedUpdateClock.UpdateDelta, link);
                    while (pass.MoveNext()) { }
                    native.CheckEnemyAndPartCollisions();
                    world.ResolvePostObjectCollisions(link);
                    var rng = world.Random.CaptureState();
                    FailIf(rng.Rng1 != native[0xff94] || rng.Rng2 != native[0xff95],
                        $"{game}: shared Armos native RNG differs after visit {frame}.");
                }

                Step();
                var spawnerSlot = TasObjectSlots.CaptureSlot(session, link, true, "enemy", 0);
                FailIf(!spawnerSlot.fields.TryGetValue("subid", out var subId) || Convert.ToInt32(subId) != native[spawner + 2] ||
                    native[spawner + 4] != 1 || world.Entities<ArmosSpawnerRoomEntity>().Single().State != 1,
                    $"{game}: spawner state zero must initialize before scanning tiles.");
                Step();
                var actor = world.Entities<ArmosCharacter>().Single();
                var childSlot = TasObjectSlots.CaptureSlot(session, link, true, "enemy", 1);
                FailIf(!childSlot.fields.TryGetValue("enabled", out var enabled) || Convert.ToInt32(enabled) != native[child],
                    $"Armos actual spawned body enabled differs: {enabled}/{native[child]}.");
                FailIf(native[spawner] != 0 || native[child + 1] != EnemyId.Armos ||
                    native[child + 2] != (blue ? 0x81 : 0x80) || native[child + 4] != 8 ||
                    actor.State != ArmosState.Waiting || actor.Health != native[child + 0x29] ||
                    world.Random.Calls != seed.Calls + 2 || actor.NativeStandardRandom != native[child + 0x3d],
                    $"{game}: later-slot child state zero must consume its own native initialization draw and publish health.");

                memory.SetField("wDisabledObjects", 0x84);
                native.SetNativeByte(memory.FieldAddress("wDisabledObjects"), 0x84);
                Step();
                FailIf(actor.State != ArmosState.Waiting || native[child + 4] != 8,
                    $"{game}: initialized Armos must wait under the restricted enemy pass.");
                memory.SetField("wDisabledObjects", 0);
                native.SetNativeByte(memory.FieldAddress("wDisabledObjects"), 0);
                // Touch the actual statue, rather than forcing its script trigger.
                // The native Podoboo mask accepts Link only, regardless of flicker.
                memory.SetField("wcca2", 0);
                native.SetNativeByte(memory.FieldAddress("wcca2"), 0);
                world.EnableLinkCollisionsAndMenu();
                native.SetNativeByte(memory.FieldAddress("wDisableLinkCollisionsAndMenu"), 0);
                native.SetNativeByte(memory.FieldAddress("wMenuDisabled"), 0);
                native[0xcbca] = 0;
                native[0xcdd1] = 1;
                Vector2 touch = center + Vector2.Right * (blue ? 24 : 10);
                link.WarpTo(touch);
                native.Word(0xd00a, (int)touch.Y * 256);
                native.Word(0xd00c, (int)touch.X * 256);
                int health = link.Inventory.HealthQuarters;
                linkContactFixture = true;
                Step();
                if (blue)
                    FailIf(actor.State != ArmosState.Activating || native[child + 4] != 9 || native[child + 0x31] != 0x44,
                        $"{game}: blue Armos from 24 pixels, state {actor.State}/{native[child+4]}, starting tile {native[child+0x31]:x2}.");
                else FailIf(actor.State != ArmosState.Waiting || !actor.NativeHitPending ||
                    native[child + 0x2a] != 0x80 || native[0xd02b] != 0 ||
                    !link.NativeContactSignal || native[0xd02a] == 0 || link.NativeContactMask != native[0xd02a] ||
                    link.Inventory.HealthQuarters != health,
                    $"{game}: statue contact must latch a harmless Link hit before activation.");
                for (int visit = 0; visit < 68; visit++)
                {
                    if (visit == 8)
                    {
                        link.WarpTo(new(120, 24));
                        native.Word(0xd00a, 24 * 256);
                        native.Word(0xd00c, 120 * 256);
                    }
                    if (visit == 62)
                    {
                        // Surround the activated statue with solid terrain. A
                        // blocked movement must reselect its native direction.
                        foreach (Vector2 offset in new[] { Vector2.Up, Vector2.Down, Vector2.Left, Vector2.Right })
                            room.SetPositionTileAndCollision(center + offset * 16, statueTile, 15, 0);
                        native.CopyRoom(room);
                    }
                    Step();
                    FailIf(actor.NativeHitPending != ((native[child + 0x2a] & 0x80) != 0) ||
                        link.NativeContactSignal != (native[0xd02a] != 0) ||
                        link.Inventory.HealthQuarters != health,
                        $"{game}: statue contact latch/health differs on visit {visit + 1}.");
                    FailIf((int)actor.State != native[child + 4] || actor.Counter != native[child + 6] ||
                        actor.Position != new Vector2(native.Word(child + 0x0c), native.Word(child + 0x0a)) / 256,
                        $"{game}: shared Armos visit {visit + 1} state/counter/position differs from the original.");
                    if (actor.Visible && actor.State is ArmosState.Flickering or ArmosState.ChoosingDirection or ArmosState.Moving)
                    {
                        var slot = TasObjectSlots.CaptureSlot(session, link, true, "enemy", 1);
                        foreach (var (field,offset) in new (string,int)[] { ("visible_flags",0x1a), ("oam_flags",0x1c) })
                            FailIf(!slot.fields.TryGetValue(field,out var value) || Convert.ToInt32(value) != native[child+offset],
                                $"{game}: shared Armos actual render {field} differs on visit {visit + 1}.");
                    }
                }
                FailIf(!actor.CollisionEnabled || actor.ActiveCollisionMode != native[child + 0x25] ||
                    room.GetMetatile(center) != floorTile || native[0xcf00 + room.GetPackedPosition(center)] != floorTile,
                    $"{game}: Armos must activate using its own ROM's collision mode and tile replacement.");
                // stage the post-collision timer and check both halves of the native flash cycle.
                actor.InvincibilityCounter = native[child + 0x2b] = 9;
                for (int visit = 0; visit < 10; visit++)
                {
                    Step();
                    FailIf(actor.InvincibilityCounter != native[child + 0x2b] ||
                        actor.NativeRenderOamFlags(EnemyId.Armos, 0) != native[child + 0x1c],
                        $"{game}: Armos blue={blue} flash on visit {visit + 1} differs from ROM.");
                }
                if (game == OracleGame.Seasons)
                {
                    // The L2 Boomerang uses the native $2b damage-and-stun row,
                    // even when an activated red Armos resists ordinary swords.
                    var boomerang = new BoomerangItem(memory, room, actor.Position, ObjectAngle.Right,
                        0, () => 2, world.OnSoundRequested, (_, _) => { }, subId: 1, breakTile: _ => { });
                    try
                    {
                        boomerang.UpdateFrame(link.Position, link.Position, 0);
                        native.CheckDeclaredItemCollision(boomerang.CollisionType, boomerang.Damage,
                            boomerang.Position, boomerang.ZHigh, (byte)(boomerang.CollisionBounds.Size.X / 2), ItemId.Boomerang);
                        var response = ((IBoomerangCollisionRoomEntity)world.EnemySlots.Resolve(1)!).ApplyBoomerangCollision(boomerang, []);
                        FailIf(!response.Contact || !response.Returns || actor.Health != native[child + 0x29] ||
                            actor.InvincibilityCounter != native[child + 0x2b] || actor.StunCounter != native[child + 0x2e] || actor.NativeHitPending,
                            $"{game}: native $2b boomerang status differs for blue={blue}.");
                        for (int visit = 0; visit < 242; visit++)
                        {
                            if (visit == 0)
                            {
                                link.WarpTo(actor.Position.Floor());
                                native.Word(0xd00a,(int)link.Position.Y*256);native.Word(0xd00c,(int)link.Position.X*256);
                            }
                            if (visit == 2)
                            {
                                link.WarpTo(new(120,24));native.Word(0xd00a,24*256);native.Word(0xd00c,120*256);
                            }
                            Step();
                            if(visit<2)FailIf(link.NativeContactSignal||native[0xd02a]!=0||link.Inventory.HealthQuarters!=health,
                                "The source stun counter suppresses Link contact while the Armos is still visible.");
                            FailIf(actor.StunCounter != native[child + 0x2e] || actor.InvincibilityCounter != native[child + 0x2b] ||
                                (int)actor.State != native[child + 4] || actor.Position != new Vector2(native.Word(child + 0x0c), native.Word(child + 0x0a)) / 256,
                                $"{game}: native $2b stun visit {visit + 1} differs for blue={blue}.");
                        }
                    }
                    finally { boomerang.Free(); }
                }
                // Isolate the source enemyDie boundary after real activation.
                // The native child's health is exhausted on the next visit.
                if (game == OracleGame.Seasons && !blue)
                {
                    var finishingBoomerang = new BoomerangItem(memory, room, actor.Position, ObjectAngle.Right,
                        0, () => 2, world.OnSoundRequested, (_, _) => { }, subId: 1, breakTile: _ => { });
                    try
                    {
                        finishingBoomerang.UpdateFrame(link.Position, link.Position, 0);
                        native.CheckDeclaredItemCollision(finishingBoomerang.CollisionType, finishingBoomerang.Damage,
                            finishingBoomerang.Position, 0, (byte)(finishingBoomerang.CollisionBounds.Size.X / 2), ItemId.Boomerang);
                        var response=((IBoomerangCollisionRoomEntity)world.EnemySlots.Resolve(1)!).ApplyBoomerangCollision(finishingBoomerang,[]);
                        FailIf(!response.Contact||actor.Health!=0||native[child+0x29]!=0||actor.IsDead,
                            "The lethal L2 Boomerang must defer native enemyDie until the next enemy dispatch.");
                    }
                    finally {finishingBoomerang.Free();}
                }
                else
                {
                    actor.Health = 0; actor.KillFromParent();
                    native[child + 0x29] = 0;
                }
                Step();
                if (blue)
                    FailIf(native[0xcfd0] != 0x44 || memory.ReadWramByte(0xcfd0) != native[0xcfd0],
                        $"{game}: blue Armos must write its starting position at death.");
                var death = TasObjectSlots.CaptureSlot(session, link, true, "part", 0);
                FailIf(native[child] != 0 || native[0xd0c1] != 2 ||
                    !death.fields.TryGetValue("enabled", out var deathEnabled) || Convert.ToInt32(deathEnabled) != native[0xd0c0],
                    $"{game}: spawned Armos death must copy the actual source ENEMY enabled byte.");
            });
    }
}
