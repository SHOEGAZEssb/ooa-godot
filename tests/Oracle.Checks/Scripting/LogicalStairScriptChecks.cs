using Oracle.Core;

internal static class LogicalStairScriptChecks
{
    internal static void Verify(string directory)
    {
        const Game game = Game.Ages;
        var address = new LayoutAddress(4, 9);
        using var entryPack = Open("ages.orad");
        using var tilesetPack = Open("ages.orat");
        using var layoutPack = Open("ages.orly");
        using var objectPack = Open("ages.orob");
        using var scriptPack = Open("ages.orsc");
        using var walkPack = Open("ages.orwk");
        using var edgePack = Open("ages.orst");
        using var warpPack = Open("ages.orwp");
        using var motionPack = Open("ages.orfl");
        using var proofPack = Open("ages-maku-push.orpb");
        using var surfacePack = Open("ages.orws");
        using var rupeePack = Open("ages.orur");
        var entries = RoomEntryCatalog.Read(entryPack, game);
        var tilesets = RoomTilesetCatalog.Read(tilesetPack, game);
        var layouts = LayoutPack.Read(layoutPack, game);
        var selected = tilesets.AgesRoom(address.Group, address.Index);
        var layout = layouts.Get(selected.Layout);
        var objects = RoomObjectCatalog.Read(objectPack, game);
        var records = objects.Select(address.Group, address.Index).ToArray();
        var scripts = DungeonScriptCatalog.Read(scriptPack, game);
        var binding = objects.InitialFloorBlockTrigger(address, layout, scripts: scripts, dungeon: selected.DungeonIndex);
        Require(binding is { Placement.Tile: 0x2a, Placement.ReleaseThreshold: 1, Target: FloorBlockTriggerTarget.RoomScript },
            "The original block trigger and its following script were not linked from native objects.");
        var stairs = scripts.Admit(records, selected.DungeonIndex).Single();
        Require(stairs is { Interaction: 0x20, Subtype: 1, Tile: 0x1a }, "The imported stair script did not retain its object position.");
        Require(objects.BlockStairIn(address, layout, scripts, selected.DungeonIndex) is
            { Rule: { Block: 0x2a, Stair: 0x1a, RevealedTile: 0x45 }, Script.Tile: 0x1a },
            "The route adapter did not derive the native target tile and metatile from the same script.");
        Require(objects.BlockStairIn(address, layout, scripts, 0xff) is null,
            "An unrecognized dungeon must not infer the original stair behavior.");

        var walking = GroundWalking.Read(walkPack, game);
        var warps = WarpCatalog.Read(warpPack, game);
        var edges = OverworldEdges.Read(edgePack, game);
        var motion = ActorMotion.Read(motionPack, game);
        var proof = MakuPushCapture.Read(proofPack);
        var entry = entries.MakuPushRoom();
        using var collisionPack = Open($"ages-collision-{entry.Variant}.orcl");
        using var terrainPack = Open($"ages-terrain-{entry.Variant}.ortr");
        using var propertyPack = Open($"ages-metatiles-{MetatileProperties.Key(selected)}.ormt");
        var collision = RoomCollision.Read(collisionPack, game, entry);
        var terrain = RoomTerrain.Read(terrainPack, game, entry);
        var warpSurfaces = WarpSurfaces.Read(surfacePack, game);
        var properties = MetatileProperties.Read(propertyPack, game, selected);
        var ground = new LogicalRoomGround(address, selected.Tileset, collision, terrain) { DungeonIndex = selected.DungeonIndex };
        var destination = new LayoutAddress((byte)(proof.ArrivalRoom >> 8), (byte)proof.ArrivalRoom);
        var sideSelection = tilesets.AgesRoom(destination.Group, destination.Index);
        var sideRoom = entries.MakuRupeeRoom();
        using var sidePropertiesPack = Open($"ages-metatiles-{MetatileProperties.Key(sideSelection)}.ormt");
        using var sideCollisionPack = Open($"ages-collision-{sideRoom.Variant}.orcl");
        using var sideTerrainPack = Open($"ages-terrain-{sideRoom.Variant}.ortr");
        var (sideCollision, sideTerrain) = MetatileProperties.Read(sidePropertiesPack, game, sideSelection)
            .Compose(layouts.Get(sideSelection.Layout), largeLogicalGroup: true);
        Require(sideCollision.Tiles.SequenceEqual(RoomCollision.Read(sideCollisionPack, game, sideRoom).Tiles) &&
            sideTerrain.Types.SequenceEqual(RoomTerrain.Read(sideTerrainPack, game, sideRoom).Types),
            "Native side-room atlas properties lost the original ladder classes or collisions.");
        var sideGround = new LogicalRoomGround(destination, sideSelection.Tileset, sideCollision, sideTerrain)
        {
            DungeonIndex = sideSelection.DungeonIndex,
        };
        var sideObjects = objects.Select(destination.Group, destination.Index).ToArray();
        var treasures = RupeeTreasureCatalog.Read(rupeePack);
        var pickup = scripts.RupeePickup(sideObjects, sideGround.DungeonIndex, treasures);
        Require(pickup is { Treasure.Amount: 30, Treasure.Text: 5, Treasure.Graphics: 0x2b } &&
            pickup.Value.Position == new WalkingPosition(0x8800, 0x4800), "Native script or Rupee subtype data do not resolve.");
        Require(scripts.RupeePickup(sideObjects, 1, treasures) is null && !scripts.Admit(records, dungeon: 1).Any(),
            "Dungeon-specific scripts were mistaken for the same interaction in another dungeon.");
        const int Source = 0x2a, Destination = 0x2b, Stair = 0x1a;

        for (var scenario = 0; scenario < proof.Traces.Count; scenario++)
        {
            var walk = new LogicalRoomWalk(walking, edges, warps, _ => null, ground, new(0x9600, 0x2800));
            walk.EnableGroundEffects(initialFacing: 1);
            walk.EnableTileDoorways(warpSurfaces, _ => new RoomMetatileMap(layout, selected.CollisionIndex));
            walk.EnableSideViewStairs(room => room == destination ? sideGround : null);
            using var rewardText = Open("ages-maku-rupee.ordg");
            var text = NativeTextbox.Read(rewardText, pickup!.Value.Treasure.Text);
            walk.EnableSideViewRewards(room => room.Address == destination ? new(pickup.Value, text) : null);
            walk.EnableFloorBlocks(_ => new(entries.FloorBlocksIn(layout).ToArray(),
                objects.BlockGatesIn(address).Select(gate => (int)gate.Tile).ToHashSet(), binding));
            walk.EnableEnemies((_, edge, defeated) => RoomEnemyActors.Admit(address, records, motion, collision,
                new OracleRandom(0x715a), edge, defeated), default, ScreenEdge.Right);
            walk.EnableRewards((_, tiles) => new(scripts, records, tiles, properties, selected.DungeonIndex));

            var trace = proof.Traces[scenario];
            for (var tick = 0; tick < trace.Length; tick++)
            {
                var expected = trace[tick];
                walk.Tick(expected.Keys);
                Require(walk.Position == expected.Link && walk.MovingBlock?.Position == expected.Block &&
                    Tile(Source) == expected.Source && Tile(Destination) == expected.Destination && Tile(Stair) == expected.Stair &&
                    walk.Collisions[Source] == expected.SourceCollision && walk.Collisions[Destination] == expected.DestinationCollision &&
                    walk.Collisions[Stair] == expected.StairCollision && walk.RoomEnemyCount == expected.EnemyGate &&
                    (walk.RoomFlags & 0x80) == (expected.RoomFlags & 0x80) && walk.RewardPuffs.Any() == expected.Puff,
                    $"Native stair script mismatch scenario {scenario} update {tick + 1}: Link {walk.Position}, " +
                    $"block {walk.MovingBlock?.Position}, tiles {Tile(Source):x2}/{Tile(Destination):x2}/{Tile(Stair):x2}, " +
                    $"gate {walk.RoomEnemyCount}, flags {walk.RoomFlags:x2}, puff {walk.RewardPuffs.Any()}; expected {expected}.");
            }

            if (scenario == 0)
            {
                Require(walk.EnteringSideView && walk.Room.Address == address, "The original stair tile did not request its side-view warp.");
                walk.Tick(DPad.Up);
                Require(walk.EnteringSideView && !walk.InSideView, "The stair skipped the original handoff update.");
                walk.Tick(DPad.Up);
                Require(walk.InSideView && walk.Room.Address == destination && walk.Position == proof.ArrivalPosition &&
                    walk.Facing == proof.ArrivalFacing, "The original landing was not resolved from the warp tables.");

                Step(DPad.Down, 18);
                Require(walk.Position == new WalkingPosition(0x2800, 0x1a00), "The generic visit did not use side-view ladder movement.");
                Step(DPad.Down, 95);
                Step(DPad.Right, 64);
                Step(DPad.Up, 48);
                Step(DPad.Right, 19);
                Require(!text.IsOpen && walk.Rupees == 0, "Rupees were awarded before the original contact.");
                Step(DPad.Right, 1);
                var contact = walk.Position;
                Require(text.IsOpen && walk.Rupees == 30 && walk.RoomFlags == 0x20 && contact == new WalkingPosition(0x7c00, 0x4900),
                    "The imported ground pickup failed at the native contact.");
                for (var tick = 0; tick < 224; tick++)
                {
                    Require(text.IsOpen && text.AwaitsInput == (tick is 127 or 222),
                        $"The original reward textbox gate differs at update {tick}.");
                    walk.Tick(DPad.Left, text.AwaitsInput ? ItemButtons.A : ItemButtons.None);
                    Require(walk.Position == contact, "Movement leaked through the native reward textbox.");
                }
                Require(!text.IsOpen && walk.SideViewReward?.TextTicks == 224 && walk.Rupees == 30,
                    "The original reward textbox did not finish on the expected tick.");
                Step(DPad.Left, 20);
                Step(DPad.Down, 48);
                Step(DPad.Left, 64);
                Step(DPad.Up, 115);
                Require(!walk.LeavingSideView && walk.Position == new WalkingPosition(0x2800, 0x0600),
                    "The ladder triggered the native return too early.");
                Step(DPad.Up, 1);
                Require(walk.LeavingSideView && walk.Position == new WalkingPosition(0x2800, 0x0600),
                    "The original upward exit did not start at the clamped ladder edge.");
                for (var tick = 1; tick <= 17; tick++)
                {
                    walk.Tick(DPad.Right);
                    Require(walk.InSideView && walk.Position == new WalkingPosition(0x2800,
                        unchecked((ushort)(0x0600 - Math.Clamp(tick - 1, 0, 15) * 0x100))),
                        $"The original side-room walk-off differs at update {tick}.");
                }
                walk.Tick(DPad.None);
                Require(!walk.InSideView && walk.Room.Address == address && walk.Position == new WalkingPosition(0xa800, 0x1800) &&
                    walk.Facing == 1 && walk.PersistentRevealVisible && Tile(Stair) == 0x45 &&
                    Tile(Source) == 0x19 && Tile(Destination) == 0xa2 && !walk.RewardPuffs.Any() && walk.Rupees == 30 &&
                    walk.RoomFlagsAt(destination) == 0x20,
                    "The return didn't restore the native stair flag, fresh block state and arrival location.");
                walk.Tick(DPad.None);
                Require(!walk.EnteringSideView, "The original return suppresses the entered stair until Link leaves it.");
                var wallet = new RupeeWallet();
                var firstVisit = new GroundRupeeReward(pickup.Value.Position, pickup.Value.Treasure.Amount, initialFlags: 0, wallet);
                firstVisit.Tick(pickup.Value.Position);
                firstVisit.Tick(pickup.Value.Position);
                var revisit = new GroundRupeeReward(pickup.Value.Position, pickup.Value.Treasure.Amount,
                    walk.RoomFlagsAt(destination), wallet);
                revisit.Tick(pickup.Value.Position);
                revisit.Tick(pickup.Value.Position);
                Require(wallet.Balance == 30 && !revisit.TreasureVisible && !revisit.TextRequested,
                    "The saved item flag did not prevent another Rupee award on re-admission.");
            }

            void Step(DPad input, int ticks)
            {
                for (var tick = 0; tick < ticks; tick++)
                    walk.Tick(input);
            }

            byte Tile(int index) => walk.ChangedTiles.GetValueOrDefault(index, layout.TileAt(index & 15, index >> 4));
        }

        // A cleared save exits the original script immediately instead of replaying the reveal.
        Require(stairs.Tick(enemyCount: 0, roomFlags: 0x80).Count == 0 && stairs.Complete,
            "The saved room flag did not stop the original staircase script.");
        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
    }

    private static void Require(bool matches, string problem)
    {
        if (!matches)
            throw new InvalidDataException(problem);
    }
}
