namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedEnemyConveyorRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                if (game == OracleGame.Ages) root.LoadDebugRoom(4, 0x91);
                else root._seasonsGameplay!.DebugTravel(4, 0x50);
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var world = session.Entities;
                var player = root._scene.Player;
                var room = rooms.CurrentRoom;
                var tiles = TilePropertyDatabase.For(rooms.AssetRoot);
                var position = new Vector2(104, 72);
                byte floor = (byte)Enumerable.Range(1, 255).First(v =>
                    room.GetCollision((byte)v) == 0 &&
                    tiles.Type(room.ActiveCollisions, (byte)v) == TerrainType.Normal &&
                    tiles.Hazard(room.ActiveCollisions, (byte)v) == HazardType.None &&
                    tiles.EnemyConveyorAngle(room.ActiveCollisions, (byte)v) is null);
                foreach (bool scrolling in new[] { false, true })
                foreach (int angle in new[] { 0, 8, 16, 24 })
                {
                    world.Clear();
                    player.WarpTo(new(40,40));
                    player.Face(Vector2I.Up);
                    player.Inventory.EquipA(0); player.Inventory.EquipB(0);
                    byte tile = (byte)Enumerable.Range(1, 255).Single(v =>
                        tiles.EnemyConveyorAngle(room.ActiveCollisions, (byte)v) == angle);
                    // Isolated passable dungeon fixture retains actual conveyor
                    // identity, with ordinary native collision bytes around it.
                    for (int dy = -16; dy <= 16; dy += 16)
                    for (int dx = -16; dx <= 16; dx += 16)
                        room.SetPositionTileAndCollision(position + new Vector2(dx, dy), floor, 0, 0);
                    room.SetPositionTileAndCollision(position, tile, 0, 0);
                    var native = SharedNativeEnemyReference(rooms, player, EnemyId.ArmMimic);
                    var seed = world.Random.CaptureState();
                    native[0xff94] = seed.Rng1; native[0xff95] = seed.Rng2;
                    if (scrolling) native.BeginScroll();
                    native[0xd080] = 3; native[0xd081] = EnemyId.ArmMimic;
                    native.Word(0xd08a, (int)position.Y * 256);
                    native.Word(0xd08c, (int)position.X * 256);
                    var source = new RoomObjectRecord(rooms.ActiveGroup, room.Id, 0, RoomObjectKind.FixedEnemy,
                        EnemyId.ArmMimic, 0, 0, 1, (byte)position.Y, (byte)position.X,
                        room.GetPackedPosition(position), 0xff) { SourceOverride = "Native enemy conveyor" };
                    foreach (var actor in world.PlaceRoomObject(source, room, scrolling
                        ? EnemyPlacementContext.Scrolling(Vector2I.Up) : EnemyPlacementContext.Unrestricted))
                        world.AddEntity(actor);
                    var mimic = (ArmMimicCharacter)world.EnemySlots.Resolve(0)!.Node;
                    var fixture = new ApplicationValidationFixture(root);
                    for (int visit = 1; visit <= 6; visit++)
                    {
                        if (scrolling)
                        {
                            // Run the production preload handler just once, like the
                            // first incoming restricted object pass. Later visits freeze.
                            if (visit == 1) mimic.PrepareForScreenTransition();
                        }
                        else fixture.StepLogicalUpdates(1, Vector2.Zero, batched: batched);
                        native.SetNativeByte(rooms.RuntimeState.FieldAddress("wLinkAngle"), 0xff);
                        native[0xd008] = (byte)OracleObjectMath.StrictCardinalDirectionIndex(player.FacingVector);
                        native.AdvanceEnemies(world.FrameCounter);
                        Vector2 expected = new(native.Word(0xd08c) / 256f, native.Word(0xd08a) / 256f);
                        Vector2 displacement = (Vector2)OracleObjectMath.StrictCardinalVector(angle) * ((scrolling ? 1 : visit) * 0.5f);
                        FailIf(expected != position + displacement || mimic.NativeLogicalPosition != expected ||
                            mimic.Health != native[0xd0a9],
                            $"{game}: native conveyor angle {angle}, scroll={scrolling}, visit {visit}, expected {expected}, clone {mimic.NativeLogicalPosition}.");
                    }
                    if (!scrolling && angle == 8)
                    {
                        // Sword collision runs after the enemy's object visit,
                        // leaving JUST_HIT for the subsequent status dispatch.
                        var nativeContact = new LinkCollisionRom(bankedStack: true, game: game);
                        for (int offset = 0; offset < 64; offset++) nativeContact[0xd080 + offset] = native[0xd080 + offset];
                        nativeContact[0xd0a4] |= 0x80;
                        nativeContact[0xd600] = 3; nativeContact[0xd601] = 5; nativeContact[0xd604] = 1;
                        nativeContact[0xd60b] = nativeContact[0xd08b];
                        nativeContact[0xd60d] = (byte)(nativeContact[0xd08d] - 4);
                        nativeContact[0xd60f] = 0xfe; nativeContact[0xd624] = 0x84;
                        nativeContact[0xd626] = 6; nativeContact[0xd627] = 9; nativeContact[0xd628] = 0xfe;
                        Vector2 sword = new(nativeContact[0xd60d], nativeContact[0xd60b]);
                        int health = mimic.Health;
                        world.ApplySwordHit(new Rect2(sword - new Vector2(9, 6), new Vector2(18, 12)),
                            sword, 2, EnemyKnockbackStrength.Low, itemZ: -2);
                        FailIf(mimic.Health != health || mimic.NativeHitPending,
                            $"{game}: native collision must wait until after enemy dispatch.");
                        nativeContact.Call(game == OracleGame.Ages ? 0x41d1 : 0x41b9, bank: 7);
                        for (int offset = 0x29; offset <= 0x2d; offset++) native[0xd080 + offset] = nativeContact[0xd080 + offset];
                        world.ResolvePostObjectCollisions(player);
                        FailIf(native[0xd0a9] >= health || !mimic.NativeHitPending ||
                            mimic.Health != native[0xd0a9] || mimic.InvincibilityCounter != native[0xd0ab] ||
                            mimic.KnockbackCounter != native[0xd0ad],
                            $"{game}: native sword hit health {mimic.Health}/{native[0xd0a9]}, " +
                            $"invincibility {mimic.InvincibilityCounter}/{native[0xd0ab]}, recoil {mimic.KnockbackCounter}/{native[0xd0ad]}.");
                        mimic.UpdateFrame(0xff, player.FacingVector);
                        native.AdvanceEnemies(world.FrameCounter);
                        Vector2 expected = new(native.Word(0xd08c) / 256f, native.Word(0xd08a) / 256f);
                        FailIf(mimic.NativeHitPending || mimic.NativeLogicalPosition != expected ||
                            mimic.KnockbackCounter != native[0xd0ad],
                            $"{game}: next JUST_HIT visit must retain native position {expected}, clone {mimic.NativeLogicalPosition}.");
                    }
                }
            });
    }
}
