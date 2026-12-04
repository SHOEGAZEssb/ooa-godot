using Oracle.Core;

internal static class BreakableSwitchChecks
{
    internal static void Verify(string directory)
    {
        const Game game = Game.Ages;
        using var tilePack = Open("ages.orat");
        var tilesets = RoomTilesetCatalog.Read(tilePack, game);
        using var layouts = Open("ages.orly");
        var rooms = LayoutPack.Read(layouts, game);
        using var objectPack = Open("ages.orob");
        using var scriptsPack = Open("ages.orcx");
        var puzzle = new BreakableSwitchPuzzle(BreakableSwitchScripts.Read(scriptsPack), RoomObjectCatalog.Read(objectPack, game));
        using var artPack = Open("ages-breakable-switch.orca");
        var art = BreakableSwitchArtwork.Read(artPack);
        using var walkPack = Open("ages.orwk");
        var movement = GroundWalking.Read(walkPack, game);
        using var edgePack = Open("ages.orst");
        var edges = OverworldEdges.Read(edgePack, game);
        using var warpPack = Open("ages.orwp");
        var warps = WarpCatalog.Read(warpPack, game);
        using var swordPack = Open("ages-link-swing.orsw");
        var sword = LinkSwordArtwork.Read(swordPack, game);
        var placements = new (byte Room, byte Tile, byte Mask)[] { (0x5d, 0x23, 0x10), (0x5f, 0x33, 0x20), (0x61, 0x57, 0x40), (0x63, 0x77, 0x80) };
        foreach (var (index, tile, mask) in placements)
        {
            var address = new LayoutAddress(4, index);
            var expected = new BreakableSwitchPlacement(address, tile, mask);
            if (puzzle.Find(address) != expected)
                throw new InvalidDataException($"Native switch placement differs in {address}.");
            VerifyVisit(expected, final: false);
        }
        VerifyVisit(new(new(4, 0x63), 0x77, 0x80), final: true);

        void VerifyVisit(BreakableSwitchPlacement placement, bool final)
        {
            var room = placement.Room;
            var tileset = tilesets.AgesRoom(room.Group, room.Index);
            using var properties = Open($"ages-metatiles-{MetatileProperties.Key(tileset)}.ormt");
            var native = MetatileProperties.Read(properties, game, tileset);
            var (collision, terrain) = native.Compose(rooms.Get(tileset.Layout), true);
            var ground = new LogicalRoomGround(room, tileset.Tileset, collision, terrain);
            var origin = new WalkingPosition((ushort)(placement.Position.X - 0x1100), placement.Position.Y);
            var walk = new LogicalRoomWalk(movement, edges, warps, _ => null, ground, origin);
            walk.EnableGroundEffects(initialFacing: 1);
            walk.EnableSword(sword, initialFacing: 1);
            if (final)
                foreach (var (index, _, _) in placements.Where(other => other.Room != room.Index))
                    walk.SeedRoomFlags(new(room.Group, index), 0x40);
            ushort? opened = null;
            walk.EnableBreakableSwitches(puzzle, art, new OracleRandom(0x715a), line =>
            {
                opened = line;
                using var text = Open($"ages-room-script-{line:x4}.ordg");
                return NativeTextbox.Read(text, (byte)line);
            });

            if (walk.ChangedTiles[placement.Tile] != 0x0a || walk.Collisions[placement.Tile] != 0x0f || walk.SwitchBroken)
                throw new InvalidDataException($"Native solid switch base differs in {room}.");
            for (var tick = 1; tick <= 219; tick++)
            {
                walk.Tick(DPad.None, swordHeld: tick == 1);
                if (walk.Position != origin || walk.SwitchBroken != (tick >= 5) ||
                    walk.ControlsLocked != (tick >= 6) || (walk.SwitchText is not null) != (tick == 219) ||
                    (walk.ScreenShakeOffset.Y != 0) || (walk.ScreenShakeOffset.X != 0) != (tick is >= 37 and < 217))
                    throw new InvalidDataException($"Native switch sword or scene phase differs in {room} at {tick}: broken={walk.SwitchBroken}, lock={walk.ControlsLocked}, text={walk.SwitchText is not null}, shake={walk.ScreenShakeOffset}.");
            }
            if (opened != 0x1200 || walk.RoomFlags != 0)
                throw new InvalidDataException("A switch was persisted before closing its first message.");
            Dismiss(walk);
            walk.Tick(DPad.None);
            if (walk.RoomFlags != 0x40)
                throw new InvalidDataException("The switch room flag did not persist at the native post-dialogue update.");
            for (var tick = 2; tick <= (final ? 157 : 3); tick++)
            {
                walk.Tick(DPad.None);
                if (walk.ControlsLocked != (final || tick < 3) || (walk.SwitchText is not null) != (final && tick == 157))
                    throw new InvalidDataException($"Native switch handoff differs in {room} at +{tick}.");
            }
            if (final)
            {
                if (opened != 0x1201 || walk.HasStoryFlag(0x0f))
                    throw new InvalidDataException("The final switch text was not separate from the completion flag.");
                Dismiss(walk);
                walk.Tick(DPad.None);
                if (!walk.HasStoryFlag(0x0f) || walk.ControlsLocked)
                    throw new InvalidDataException("The final switch cutscene did not record completion and release input.");
            }

            var revisit = new LogicalRoomWalk(movement, edges, warps, _ => null, ground, origin);
            revisit.SeedRoomFlags(0x40);
            revisit.EnableBreakableSwitches(puzzle, art, new OracleRandom(0x715a), _ => throw new InvalidDataException("Saved switch replayed."));
            revisit.EnableSword(sword, initialFacing: 1);
            for (var tick = 1; tick <= 12; tick++)
                revisit.Tick(DPad.None, swordHeld: tick == 1);
            if (!revisit.SwitchBroken || revisit.ControlsLocked || revisit.Collisions[placement.Tile] != 0x0f)
                throw new InvalidDataException($"Native broken switch did not restore in {room}.");
        }

        static void Dismiss(LogicalRoomWalk walk)
        {
            var held = false;
            for (var tick = 0; tick < 700 && walk.SwitchText is { } box; tick++)
            {
                held = !held && box.AwaitsInput;
                walk.Tick(DPad.None, swordHeld: held);
            }
            if (walk.SwitchText is not null)
                throw new InvalidDataException("The native switch textbox never closed.");
        }

        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
    }
}
