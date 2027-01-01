namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedOctorokBodyContactRom() => CompareSharedEnemyBodyContactRom(EnemyId.Octorok);
    [Godot.IgnoreMember]
    private void ValidateSharedStalfosBodyContactRom() => CompareSharedEnemyBodyContactRom(EnemyId.Stalfos);
    [Godot.IgnoreMember]
    private void ValidateSharedArrowMoblinContactRom()
    {
        CompareSharedEnemyBodyContactRom(EnemyId.ArrowMoblin);
        CompareSharedEnemyBodyContactRom(EnemyId.MaskedMoblin);
        CompareSharedEnemyBodyContactRom(EnemyId.ArrowShroudedStalfos);
        // The shared contact path is exercised by Moblins in both games.
        // Arrow Darknut presently has an imported standalone owner only in Ages.
        CompareSharedEnemyBodyContactRom(EnemyId.ArrowDarknut, OracleGame.Ages);
    }
    [Godot.IgnoreMember]
    private void ValidateSharedDarknutMovementRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        foreach (int id in new[] { EnemyId.ArrowDarknut, EnemyId.SwordDarknut })
            WithGameplayCheckpoint(game, root =>
            {
                bool seasons = game == OracleGame.Seasons;
                if (seasons) root._seasonsGameplay!.DebugTravel(4, 0x38);
                else root.LoadDebugRoom(4, 0x70);
                var world = root._gameplaySession!.Entities;
                var rooms = root._gameplaySession.Rooms;
                var player = root._scene.Player;
                world.Clear();
                player.WarpTo(new(40, 40));
                player.Face(Vector2I.Down);
                if (seasons)
                {
                    player.Inventory.GiveTreasure(TreasureId.MagnetGloves, 0);
                    player.Inventory.EquipA(TreasureId.MagnetGloves);
                }
                // stage identical unobstructed approaches in each game's dungeon tileset.
                var room = rooms.CurrentRoom;
                byte floor = seasons ? (byte)0x04 : (byte)0xa0;
                for (int y = 1; y <= 6; y++)
                for (int x = 1; x <= 8; x++)
                    room.SetPositionTileAndCollision(new(x * 16 + 8, y * 16 + 8), floor, 0, 0);
                var native = SharedNativeEnemyReference(rooms, player, id);
                native.InitializeWalkingAnimation();
                native.LoadNativeRoomCollisions(room);
                const int slot = 0xd080;
                native[0xcd00] = native[0xcdd1] = 1;
                native[slot] = 1;
                native[slot + 1] = (byte)id;
                native[slot + 11] = 72;
                native[slot + 13] = 104;
                var rng = world.Random.CaptureState();
                native[0xff94] = rng.Rng1;
                native[0xff95] = rng.Rng2;
                if (seasons && id == EnemyId.SwordDarknut)
                {
                    // Seasons has the handler and enemy sheet but no standalone placement binding.
                    var swordsman = new SwordEnemyCharacter();
                    swordsman.Initialize(EnemyDefinitionDatabase.For(rooms.AssetRoot).Get(id, 0), room, new(104, 72), world.Random);
                    var source = new EnemyCombatSourceDescriptor(rooms.AssetRoot, id, 0,
                        ObjectCollisionDatabase.For(rooms.AssetRoot).EnemyMode(id), 0, 1, "swordEnemies.s:enemyCode48 fixture");
                    world.TryAllocateEnemy(_ => new SwordEnemyRoomEntity(swordsman, source, world.OnSoundRequested,
                        () => world.PartSlotAvailable, () => world.Random.Next().Value));
                }
                else FailIf(!world.TrySpawnEnemy(id, 0, new(104, 72), "Darknut movement fixture", out var error), error);
                var actor = world.Entities<EnemyCharacter>().Single();
                var app = new ApplicationValidationFixture(root);
                for (int tick = 0; tick < 16; tick++)
                {
                    bool held = seasons && tick is >= 2 and < 13;
                    int frame = world.FrameCounter + 1;
                    native.UpdateLinkItems(frame, held ? 1 : 0, beforeInteractions: () => native.AdvanceEnemies(frame));
                    app.Step(1, Vector2.Zero, held ? ["attack"] : [], held && tick == 2 ? ["attack"] : []);
                    Vector2 expected = new Vector2(native.Word(slot + 12), native.Word(slot + 10)) / 256;
                    FailIf(actor.Position != expected || seasons && (native[0xcc79] != 0) != held,
                        $"{game} Darknut ${id:x2} tick {tick}, position {actor.Position}/{expected}, held={held}.");
                }
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedArrowMoblinScentHoleRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, root =>
            {
                bool ages = game == OracleGame.Ages;
                if (ages) root.LoadDebugRoom(4, 0x70);
                else root._seasonsGameplay!.DebugTravel(4, 0x38);
                var session = root._gameplaySession!;
                var world = session.Entities;
                var rooms = session.Rooms;
                var room = rooms.CurrentRoom;
                var player = root._scene.Player;
                var tiles = TilePropertyDatabase.For(rooms.AssetRoot);
                byte floor = (byte)Enumerable.Range(0, 256).First(tile => room.GetCollision((byte)tile) == 0 &&
                    tiles.Type(room.ActiveCollisions, (byte)tile) == TerrainType.Normal &&
                    tiles.Hazard(room.ActiveCollisions, (byte)tile) == HazardType.None);
                byte hole = (byte)Enumerable.Range(0, 256).First(tile => room.GetCollision((byte)tile) is 0x10 or 0x1f &&
                    tiles.Hazard(room.ActiveCollisions, (byte)tile) == HazardType.Hole);
                // The original terrain table supplies the floor and hole. Both
                // implementations receive the same approach and live scent point.
                for (int y = 2; y <= 6; y++)
                for (int x = 2; x <= 8; x++)
                    room.SetPositionTileAndCollision(new(x * 16 + 8, y * 16 + 8), x == 5 ? hole : floor, x == 5 ? room.GetCollision(hole) : (byte)0, 0);
                player.WarpTo(new(40, 40));
                foreach (int id in ages ? new[] { EnemyId.ArrowMoblin, EnemyId.ArrowShroudedStalfos } : new[] { EnemyId.ArrowMoblin })
                {
                    world.Clear();
                    var at = new Vector2(112, 72);
                    var scent = new Vector2(56, 72);
                    var native = SharedNativeEnemyReference(rooms, player, id);
                    native.LoadNativeRoomCollisions(room);
                    const int slot = 0xd080;
                    native[0xcd00] = native[0xcdd1] = 1;
                    native[slot] = 1; native[slot + 1] = (byte)id;
                    native.Word(slot + 10, (int)at.Y * 256);
                    native.Word(slot + 12, (int)at.X * 256);
                    var rng = world.Random.CaptureState();
                    native[0xff94] = rng.Rng1; native[0xff95] = rng.Rng2;
                    FailIf(!world.TrySpawnEnemy(id, 0, at, "native scent approach fixture", out var error), error);
                    var adapter = (ArrowMoblinRoomEntity)world.EnemySlots.Resolve(0)!;
                    var actor = (ArrowMoblinCharacter)adapter.Node;
                    var spawns = new List<RoomEntitySpawn>();
                    bool entered = false, deleted = false;
                    for (int tick = 0; tick < 240; tick++)
                    {
                        if (tick != 0)
                        {
                            native[ages ? 0xccd9 : 0xccf0] = 1;
                            int scentAddress = ages ? 0xffb2 : 0xffb0;
                            native[scentAddress] = (byte)scent.Y; native[scentAddress + 1] = (byte)scent.X;
                        }
                        adapter.UpdateFrame(new(player, tick, false, tick == 0 ? null : scent), spawns);
                        native.AdvanceEnemies(tick);
                        deleted = native[slot] == 0;
                        string label = $"{game} ENEMY${id:x2} scent update {tick}";
                        FailIf(actor.IsDead != deleted, label + ": hazard retirement differs.");
                        if (deleted) break;
                        bool nativeHole = (native[slot + 0x3f] & 2) != 0;
                        entered |= nativeHole;
                        if (nativeHole && actor.Visible)
                        {
                            var physical=TasObjectSlots.CaptureSlot(session,player,true, "enemy", 0);
                            FailIf(!physical.fields.TryGetValue("visible_flags",out var draw) || Convert.ToInt32(draw)!=native[slot+0x1a],
                                label + $": hazard must retain actual draw flags {draw}/{native[slot+0x1a]}.");
                        }
                        FailIf(actor.Animation.RemainingUpdates != native[slot + 0x20] ||
                            actor.AnimationParameter != native[slot + 0x21],
                            label + $": animation {actor.AnimationIndex}:{actor.Animation.RemainingUpdates}/{native[slot+0x20]}, parameter {actor.AnimationParameter}/{native[slot+0x21]}.");
                        FailIf(actor.SpeedZ != unchecked((short)native.Word(slot + 0x14)), label + ": signed vertical velocity differs.");
                        if (tick == 0)
                        {
                            var physical = TasObjectSlots.CaptureSlot(session, player, true, "enemy", 0);
                            FailIf(physical.fields["speed_z"] is not int speedZ || speedZ != actor.SpeedZ,
                                label + ": TAS signed vertical velocity differs.");
                        }
                        FailIf(actor.Position != new Vector2(native.Word(slot + 12), native.Word(slot + 10)) / 256 ||
                            (int)actor.State != native[slot + 4] || actor.NativeSpeed != native[slot + 0x10] || actor.IsFallingIntoHole != nativeHole ||
                            (nativeHole ? actor.NativeHoleFallCounter : actor.Counter) != native[slot + 6],
                            label + $": native motion/state/hole timer differs: {actor.Position}/{native.Word(slot + 12)/256f},{native.Word(slot + 10)/256f}, state {actor.State}/{native[slot+4]}, hole {actor.IsFallingIntoHole}/{nativeHole}.");
                    }
                    FailIf(!entered || !deleted, $"{game} ENEMY${id:x2}: native scent route must enter and retire in the hole.");
                }
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedWhispBodyContactRom() => CompareSharedEnemyBodyContactRom(EnemyId.Whisp);
    [Godot.IgnoreMember]
    private void ValidateSharedRopeBodyContactRom() => CompareSharedEnemyBodyContactRom(EnemyId.Rope);
    [Godot.IgnoreMember]
    private void ValidateSharedLeeverBodyContactRom() => CompareSharedEnemyBodyContactRom(EnemyId.Leever);
    [Godot.IgnoreMember]
    private void ValidateSharedHardhatBodyContactRom()
    {
        CompareSharedEnemyBodyContactRom(EnemyId.HardhatBeetle);
        CompareSharedEnemyBodyContactRom(AgesEnemyId.HarmlessHardhatBeetle, OracleGame.Ages);
    }
    [Godot.IgnoreMember]
    private void ValidateSharedSpikedBeetleBodyContactRom() => CompareSharedEnemyBodyContactRom(EnemyId.SpikedBeetle);
    [Godot.IgnoreMember]
    private void ValidateSharedSwordEnemyContactRom()
    {
        CompareSharedEnemyBodyContactRom(EnemyId.SwordDarknut, OracleGame.Ages);
        foreach (int id in new[] { EnemyId.SwordShroudedStalfos, EnemyId.SwordMaskedMoblin })
            CompareSharedEnemyBodyContactRom(id);
        CompareSharedEnemyBladeContactRom();
    }

    private void CompareSharedEnemyBladeContactRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                bool ages = game == OracleGame.Ages;
                if (ages) root.LoadDebugRoom(4, 0x70);
                else root._seasonsGameplay!.DebugTravel(4, 0x38);
                var session = root._gameplaySession!;
                var world = session.Entities;
                var rooms = session.Rooms;
                var room = rooms.CurrentRoom;
                var player = root._scene.Player;
                world.Clear(); player.ClearNativeItemParents();
                player.Inventory.SetScriptedEquippedItems(0, 0);
                player.Inventory.SetScriptedActiveRing(0xff);
                player.Inventory.SetScriptedHealth(12);
                for (int y = 2; y <= 6; y++)
                for (int x = 2; x <= 8; x++)
                    room.SetPositionTileAndCollision(new(x * 16 + 8, y * 16 + 8), 0xa0, 0, 0);
                Vector2 origin = new(80, 56);
                player.WarpTo(origin + Vector2.Down * 25); player.Face(Vector2I.Up);
                const int body = 0xd080, part = 0xd0c0;
                var native = SharedNativeEnemyReference(rooms, player, EnemyId.SwordMaskedMoblin);
                native[0xcbca] = 0; native[0xcd00] = native[0xcdd1] = 1;
                native[0xd008] = ObjectDirection.Up;
                native.InitializeWalkingAnimation();
                native[body] = 1; native[body + 1] = EnemyId.SwordMaskedMoblin;
                native.Word(body + 10, (int)origin.Y * 256); native.Word(body + 12, (int)origin.X * 256);
                var rng = world.Random.CaptureState() with { Rng1 = 0x34, Rng2 = 0x12 };
                world.Random.RestoreState(rng); native[0xff94] = rng.Rng1; native[0xff95] = rng.Rng2;
                FailIf(!world.TrySpawnEnemy(EnemyId.SwordMaskedMoblin, 0, origin, "native sword blade contact fixture", out string error), error);
                var actor = world.Entities<SwordEnemyCharacter>().Single();
                var app = new ApplicationValidationFixture(root);
                void Advance()
                {
                    app.StepLogicalUpdates(1, Vector2.Zero, batched: batched);
                    native.UpdateCombatFrame(world.FrameCounter, 0);
                }
                Advance(); Advance();
                var blade = world.PartSlots.Resolve(0) as EnemySwordRoomEntity
                    ?? throw new InvalidOperationException("Expected real native sword blade allocation.");
                CompareEnemySwordPayload(native, world, blade, part, $"{game}: native blade contact setup");
                FailIf(!blade.CollisionEnabled || (native[part + 0x24] & 0x80) == 0,
                    $"{game}: the actual sword blade must admit contact before staging Link.");
                // Stage Link beyond the body, but inside the native blade hitbox.
                // Use both independently captured rectangles to exclude body collisions.
                Vector2 nativeBody = new(native[body + 0x0d], native[body + 0x0b]);
                Vector2 nativeBlade = new(native[part + 0x0d], native[part + 0x0b]);
                bool NativeOverlap(Vector2 point, Vector2 center, int address, bool includeEdge = false) =>
                    Math.Abs(point.X - center.X) < native[address + 0x27] + native[0xd027] + (includeEdge ? 1 : 0) &&
                    Math.Abs(point.Y - center.Y) < native[address + 0x26] + native[0xd026] + (includeEdge ? 1 : 0);
                Vector2 contact = Enumerable.Range(-14, 29)
                    .SelectMany(y => Enumerable.Range(-14, 29).Select(x => nativeBlade + new Vector2(x, y)))
                    .First(point => NativeOverlap(point, nativeBlade, part) && !NativeOverlap(point, nativeBody, body, includeEdge: true) &&
                        Player.EnemyCollisionOverlaps(point, blade.CollisionBounds) &&
                        !Player.EnemyCollisionOverlaps(point, actor.CollisionBounds));
                player.WarpTo(contact); player.Face(Vector2I.Up);
                native.Word(0xd00a, (int)contact.Y * 256); native.Word(0xd00c, (int)contact.X * 256);
                blade.HandleLinkContact(player);
                native.CheckEnemyAndPartCollisions();
                FailIf(native[0xd025] != native[part + 0x28] || native[0xd025] == 0 ||
                    unchecked((byte)player.PendingContactDamageRaw) != native[0xd025] ||
                    player.InvincibilityFrames != unchecked((sbyte)native[0xd02b]) ||
                    player.KnockbackFrames != native[0xd02d],
                    $"{game}: isolated native blade contact damage/recoil differs.");
                FailIf(blade.NativeReactionMask != native[part + 0x3e] || native[part + 0x3e] != 4 ||
                    player.NativeContactMask != native[0xd02a],
                    $"{game}: isolated native blade collision reaction mask differs.");
            });
    }

    private void CompareSharedEnemyBodyContactRom(int enemyId, OracleGame? selectedGame = null)
    {
        foreach (var game in selectedGame is { } selected ? new[] { selected } : new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                bool ages = game == OracleGame.Ages;
                if (ages) root.LoadDebugRoom(4, 0x70);
                else root._seasonsGameplay!.DebugTravel(4, 0x38);
                var session = root._gameplaySession!;
                var world = session.Entities;
                var rooms = session.Rooms;
                var room = rooms.CurrentRoom;
                var player = root._scene.Player;
                world.Clear(); player.ClearNativeItemParents();
                player.Inventory.EquipA(0); player.Inventory.EquipB(0);
                for (int y = 2; y <= 6; y++)
                for (int x = 2; x <= 8; x++)
                    room.SetPositionTileAndCollision(new(x * 16 + 8, y * 16 + 8), 0xa0, 0, 0);
                player.WarpTo(new(40, 72)); player.Face(Vector2I.Right);
                var native = SharedNativeEnemyReference(rooms, player, enemyId);
                native[0xcbca] = 0;
                native[0xcd00] = native[0xcdd1] = 1;
                native[0xd008] = ObjectDirection.Right;
                native.InitializeWalkingAnimation();
                native.SetNativeByte(ages ? 0xcc1b : 0xcc1a, 0x1a);
                var at = new Vector2(80, 72);
                FailIf(!world.TrySpawnEnemy(enemyId, 0, at, "native body contact fixture", out var error), error);
                var actor = world.Entities<EnemyCharacter>().Single();
                (int State, int Counter) Motion() => actor switch
                {
                    ArrowMoblinCharacter moblin => ((int)moblin.State, moblin.Counter),
                    OctorokCharacter octorok => ((int)octorok.State, octorok.Counter1),
                    StalfosCharacter stalfos => ((int)stalfos.State, stalfos.Counter1),
                    RopeCharacter rope => ((int)rope.State, rope.Counter),
                    LeeverCharacter leever => ((int)leever.State, leever.Counter),
                    HardhatBeetleCharacter beetle => (beetle.Initialized ? 8 : 0, 0),
                    SpikedBeetleCharacter spiked => ((int)spiked.State, spiked.Counter1),
                    WhispCharacter whisp => (whisp.TransformationState, whisp.Counter1),
                    SwordEnemyCharacter sword => ((int)sword.State, sword.Counter1),
                    _ => throw new InvalidOperationException("Unsupported body contact fixture.")
                };
                const int slot = 0xd080;
                native[slot] = 1; native[slot+1] = (byte)enemyId;
                native.Word(slot+10, (int)at.Y*256); native.Word(slot+12, (int)at.X*256);
                var rng = world.Random.CaptureState();
                native[0xff94] = rng.Rng1; native[0xff95] = rng.Rng2;
                var app = new ApplicationValidationFixture(root);
                void CompareAnimation(string phase)
                {
                    FailIf(
                    actor.Animation.RemainingUpdates != native[slot + 0x20] ||
                    actor.AnimationParameter != native[slot + 0x21] ||
                    !actor.InitializationPending && (actor is RopeCharacter ||
                        actor is ArrowMoblinCharacter && enemyId != EnemyId.ArrowDarknut) &&
                        actor.Animation.NativeAnimationPointer != native.Word(slot + 0x22),
                    $"{game} ${enemyId:x2} {phase}: animation {actor.AnimationIndex}:{actor.Animation.RemainingUpdates}/{native[slot+0x20]}, " +
                    $"parameter {actor.AnimationParameter}/{native[slot+0x21]}.");
                    if (!actor.InitializationPending && actor.Visible && enemyId is 0x09 or 0x0c or 0x0b or 0x10 or 0x14 or 0x19 or 0x20 or 0x21 or 0x22 or 0x30 or 0x31 or 0x3d or 0x49 or 0x4a or 0x4d or 0x5f)
                    {
                        var actualPalette=TasObjectSlots.CaptureSlot(session,player,true, "enemy", 0);
                        FailIf(!actualPalette.fields.TryGetValue("oam_flags",out var palette) || Convert.ToInt32(palette)!=native[slot+0x1c],
                            $"{game} ENEMY${enemyId:x2} {phase}: render palette {palette}/{native[slot+0x1c]:x2}.");
                        if (actor is (ArrowMoblinCharacter or RopeCharacter or SpikedBeetleCharacter or SwordEnemyCharacter) && !actor.IsFallingIntoHole && !actor.GaleCollisionDisabled)
                            FailIf(!actualPalette.fields.TryGetValue("visible_flags",out var draw) || Convert.ToInt32(draw)!=native[slot+0x1a],
                                $"Actual archer source draw flags {draw}/{native[slot+0x1a]:x2}.");
                    }
                    if (!actor.InitializationPending && actor is (RopeCharacter or LeeverCharacter or StalfosCharacter or SwordEnemyCharacter))
                    {
                        var physical = TasObjectSlots.CaptureSlot(session,player,true, "enemy", 0);
                        foreach(var (field,offset) in new (string,int)[]
                        {
                            ("collision_radius_y",0x26),("collision_radius_x",0x27),("damage",0x28),("collision_type",0x24)
                        })
                            FailIf(!physical.fields.TryGetValue(field,out var value) || Convert.ToInt32(value)!=native[slot+offset],
                                $"{game} ENEMY${enemyId:x2} {phase}: actual {field} {value}/{native[slot+offset]} differs.");
                    }
                    if (actor is RopeCharacter rope)
                        FailIf(rope.NativeState != native[slot+4] || rope.Counter != native[slot+6] ||
                            rope.Cooldown != native[slot+7] || rope.NativeDirection != native[slot+8] ||
                            rope.Angle != native[slot+9] || rope.SpeedRaw != native[slot+0x10] ||
                            rope.ZFixed != unchecked((short)native.Word(slot+14)) || rope.StunCounter != native[slot+0x2e],
                            $"{game} Rope {phase}: state {rope.NativeState}/{native[slot+4]}, direction {rope.NativeDirection}/{native[slot+8]}, speed {rope.SpeedRaw}/{native[slot+0x10]}.");
                }
                CompareAnimation("allocation");
                if (enemyId == EnemyId.Leever)
                {
                    world.DisableLinkCollisionsAndMenu();
                    native.SetNativeByte(rooms.RuntimeState.FieldAddress("wDisableLinkCollisionsAndMenu"), 1);
                }
                app.StepLogicalUpdates(1, Vector2.Zero, batched: batched);
                native.UpdateCombatFrame(world.FrameCounter, 0);
                CompareAnimation("state-zero");
                if (enemyId == EnemyId.Rope)
                {
                    app.StepLogicalUpdates(1, Vector2.Zero, batched: batched);
                    native.UpdateCombatFrame(world.FrameCounter, 0);
                }
                if (enemyId == EnemyId.Leever)
                {
                    for (int visit = 0; visit < 200 && !actor.CollisionEnabled; visit++)
                    {
                        app.StepLogicalUpdates(1, Vector2.Zero, batched: batched);
                        native.UpdateCombatFrame(world.FrameCounter, 0);
                        CompareAnimation($"emergence {visit}");
                    }
                    FailIf(!actor.CollisionEnabled || native[slot + 4] != 0x0a,
                        $"{game}: native Leever must have surfaced before bodily contact.");
                    world.EnableLinkCollisionsAndMenu();
                    native.SetNativeByte(rooms.RuntimeState.FieldAddress("wDisableLinkCollisionsAndMenu"), 0);
                }
                // Stage only the contact position after native state zero;
                // subsequent object walks and body collision are ordinary.
                Vector2 contact = actor.Position + Vector2.Up * 8;
                player.WarpTo(contact); player.Face(Vector2I.Right);
                native.Word(0xd00a, (int)(contact.Y*256));
                native.Word(0xd00c, (int)(contact.X*256));
                bool hit = false, consumed = false;
                int hpAddress = ages ? 0xc6aa : 0xc6a2;
                for (int update = 0; update < 5 && !consumed; update++)
                {
                    app.StepLogicalUpdates(1, Vector2.Zero, batched: batched);
                    native.UpdateCombatFrame(world.FrameCounter, 0);
                    CompareAnimation($"contact {update}");
                    bool pending = (native[slot+0x2a] & 0x80) != 0;
                    FailIf(actor.NativeHitPending != pending || actor.Health != native[slot+0x29] ||
                        Motion().State != native[slot+4] || Motion().Counter != native[slot+6] ||
                        actor.Position != new Vector2(native.Word(slot+12)/256f, native.Word(slot+10)/256f) ||
                        player.HealthQuarters != native.ReadNativeByte(hpAddress),
                        $"{game}: enemy ${enemyId:x2} body contact update {update}: hit {actor.NativeHitPending}/{pending}, " +
                        $"counter {Motion().Counter}/{native[slot+6]}, HP {player.HealthQuarters}/{native.ReadNativeByte(hpAddress)}.");
                    if (native[0xd02a] != 0 && enemyId is (EnemyId.Stalfos or AgesEnemyId.HarmlessHardhatBeetle))
                    {
                        var physical = TasObjectSlots.CaptureSlot(session,player,true, "special", 0);
                        FailIf(player.NativeContactMask != native[0xd02a] ||
                            !physical.fields.TryGetValue("var2a",out var mask) || Convert.ToInt32(mask) != native[0xd02a],
                            $"{game} ENEMY${enemyId:x2}: actual standard contact reaction flags differ.");
                    }
                    if (ages && enemyId == AgesEnemyId.HarmlessHardhatBeetle)
                        FailIf(player.InvincibilityFrames != unchecked((sbyte)native[0xd02b]) ||
                            player.KnockbackFrames != native[0xd02d] || actor.InvincibilityCounter != unchecked((sbyte)native[slot+0x2b]) ||
                            actor.KnockbackCounter != native[slot+0x2d],
                            "Harmless Hardhat contact must retain the original recoil and JUST_HIT without enemy damage.");
                    consumed = hit && !pending; hit |= pending;
                }
                FailIf(!hit || !consumed, $"{game}: native enemy ${enemyId:x2} contact must publish and consume JUST_HIT.");
            });
    }
}
