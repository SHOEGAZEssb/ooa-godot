using Oracle.Core;
using System.Buffers.Binary;
using System.Security.Cryptography;

internal static class LogicalNpcDialogueChecks
{
    internal static void Verify(string directory)
    {
        const Game game = Game.Ages;
        var address = new LayoutAddress(1, 0x38);
        using var entryBytes = Open("ages.orad");
        var entries = RoomEntryCatalog.Read(entryBytes, game);
        var npc = entries.NpcTalkIn(address.Group, address.Index).Single();
        using var tileBytes = Open("ages.orat");
        var selected = RoomTilesetCatalog.Read(tileBytes, game).AgesRoom(address.Group, address.Index);
        using var layoutBytes = Open("ages.orly");
        var layout = LayoutPack.Read(layoutBytes, game).Get(selected.Layout);
        using var properties = Open($"ages-metatiles-{MetatileProperties.Key(selected)}.ormt");
        var (collision, terrain) = MetatileProperties.Read(properties, game, selected).Compose(layout, false);
        var ground = new LogicalRoomGround(address, selected.Tileset, collision, terrain);
        using var walkBytes = Open("ages.orwk");
        var walking = GroundWalking.Read(walkBytes, game);
        using var edgeBytes = Open("ages.orst");
        var edges = OverworldEdges.Read(edgeBytes, game);
        using var warpBytes = Open("ages.orwp");
        var warps = WarpCatalog.Read(warpBytes, game);
        using var surfaceBytes = Open("ages.orws");
        var surfaces = WarpSurfaces.Read(surfaceBytes, game);
        var identity = $"ages-npc-{npc.ArtworkKey}";
        using var artBytes = Open($"{identity}.orna");
        var art = NpcIdleArtwork.Read(artBytes, npc);
        Require(art.Poses.Count == 2, "The imported actor resource did not resolve from its logical identity.");
        using var trace = Open("ages-saved-sprout-route.ornt");
        using var capture = new MemoryStream();
        trace.CopyTo(capture);
        var bytes = capture.ToArray();
        Require(bytes.Length == 5 + 9 * 88 && bytes.AsSpan(0, 5).SequenceEqual("ORNT\x01"u8) &&
            Convert.ToHexString(SHA256.HashData(bytes.AsSpan(5))).ToLowerInvariant() ==
                "dbd3bf533e6ee1d7687d394575390b08b9e64ed8377f81fe6e720fc626a6faa0",
            "The original saved Sprout approach capture changed.");

        var hidden = Begin(hasFlag: false);
        Require(hidden.Npcs.Count == 0, "The unsaved room incorrectly admitted the saved actor.");
        var walk = Begin(hasFlag: true);
        Require(walk.Npcs.Single().Placement == npc, "The saved actor was not admitted through the shared room engine.");
        for (var tick = 0; tick < 86; tick++)
        {
            var row = bytes.AsSpan(5 + tick * 9, 9);
            walk.Tick((DPad)(row[0] & 0xf0), (row[0] & 1) != 0 ? ItemButtons.A : ItemButtons.None);
            Compare(row, tick + 1);
        }

        // Exercise the real textbox rather than forcing the native trace's test-only close.
        var textTicks = 0;
        var parked = walk.Position;
        while (walk.NpcText is { } box && textTicks < 100)
        {
            walk.Tick(DPad.None, box.AwaitsInput ? ItemButtons.B : ItemButtons.None);
            Require(walk.Position == parked, "The modal conversation let Link move.");
            textTicks++;
        }
        Require(textTicks == 59 && walk.NpcText is null, $"The original dialogue must close after 59 ticks, got {textTicks}.");
        walk.Tick(DPad.None);
        Compare(bytes.AsSpan(5 + 86 * 9, 9), 87);
        walk.Tick(DPad.None, ItemButtons.A);
        Compare(bytes.AsSpan(5 + 87 * 9, 9), 88);
        return;

        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));

        LogicalRoomWalk Begin(bool hasFlag)
        {
            using var text = Open($"{identity}.ordg");
            var dialogue = new NpcDialogue(npc, NativeTextbox.Read(text, (byte)npc.Text));
            var runner = new LogicalRoomWalk(walking, edges, warps, _ => null, ground, new(0x283e, 0x58be));
            runner.EnableGroundEffects(initialFacing: 2);
            runner.EnableTileDoorways(surfaces, _ => new(layout, selected.CollisionIndex));
            runner.EnableNpcs(_ => [dialogue], flag => hasFlag && flag == 0x12);
            return runner;
        }

        void Compare(ReadOnlySpan<byte> row, int tick)
        {
            var position = new WalkingPosition(BinaryPrimitives.ReadUInt16LittleEndian(row[3..]),
                BinaryPrimitives.ReadUInt16LittleEndian(row[1..]));
            Require(walk.Position == position && walk.Facing == row[7] && (walk.NpcText is not null) == (row[8] != 0),
                $"Generic NPC route differs at native tick {tick}: {walk.Position} expected {position}, " +
                $"facing {walk.Facing}/{row[7]}, text {walk.NpcText is not null}/{row[8] != 0}.");
        }
    }

    private static void Require(bool matches, string problem)
    {
        if (!matches)
            throw new InvalidDataException(problem);
    }
}
