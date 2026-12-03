using Oracle.Core;
using System.Buffers.Binary;
using System.Security.Cryptography;

internal static class PressureRevealChecks
{
    internal static void Verify(string directory)
    {
        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
        using var entryPack = Open("ages.orad");
        var entries = RoomEntryCatalog.Read(entryPack, Game.Ages);
        var room = entries.PastMakuInterior(8);
        var rule = entries.PressureRevealIn(8) ?? throw new InvalidDataException("The switch/chest record is absent.");
        Require(rule is { Room: 8, Switch: { Tile: 0x17, PressedTile: 0x0d }, Reveal: { Tile: 0x57, RevealTile: 0xf1 } },
            "Original pressure switch and chest layout differs.");
        using var layouts = Open("ages.orly");
        var layout = LayoutPack.Read(layouts, Game.Ages).Get(room.Layout);
        using var collisions = Open($"ages-collision-{room.Variant}.orcl");
        using var terrain = Open($"ages-terrain-{room.Variant}.ortr");
        using var walking = Open("ages.orwk");
        using var artwork = Open("ages-pressure-chest.orpc");
        var proof = PressureRevealArtwork.Read(artwork);
        Require(Hash(proof.Trace) == "24625a1a9951ed79217b75844061681303ff243f4c60a3c93c9cbb3cd8f7849d" &&
            Hash(proof.Switch.Concat(proof.RevealedTile).ToArray()) ==
                "95b7f16ee7d3d6ce36a6d203730f6a3e431848e717a94876929610e5c9a53823",
            "The original pressure reveal capture differs.");
        using var stairCapture = Open("ages-maku-push.orpb");
        Require(Hash(MakuPushCapture.Read(stairCapture).RevealPuffRgba.SelectMany(frame => frame).ToArray()) ==
            "520e4d56180c2d3c903e5ee4849e66f1da3122bcb869876d00d9806bc87f4f40",
            "The original common tile-reveal puff differs.");
        var state = new RoomTileState(RoomCollision.Read(collisions, Game.Ages, room));
        var ground = new PushBlockGround(GroundWalking.Read(walking, Game.Ages), state, 8,
            new WalkingPosition(0x7800, 0xa600), 0, entries.FloorBlocksIn(layout).ToArray(),
            RoomTerrain.Read(terrain, Game.Ages, room));
        var button = new PressureSwitch(state, rule.Switch);
        var chest = new TriggeredTileReveal(state, rule.Reveal);
        Span<byte> actual = stackalloc byte[PressureRevealArtwork.RecordSize];
        ReadOnlySpan<byte> indices = [0x87, 0x77, 0x4b, 0x3b, 0x4c, 0x4d, 0x17, 0x57];
        for (var tick = 0; tick < PressureRevealArtwork.Frames; tick++)
        {
            var native = proof.Trace.AsSpan(tick * actual.Length, actual.Length);
            ground.Tick((DPad)native[0]);
            chest.Tick(button.Trigger);
            button.Observe(ground.Position, 6, 6, grounded: !ground.Pit.ControlsLocked);
            actual[0] = native[0];
            BinaryPrimitives.WriteUInt16LittleEndian(actual[1..], ground.Position.Y);
            BinaryPrimitives.WriteUInt16LittleEndian(actual[3..], ground.Position.X);
            var mover = ground.BlockSprite ?? default;
            BinaryPrimitives.WriteUInt16LittleEndian(actual[5..], mover.Y);
            BinaryPrimitives.WriteUInt16LittleEndian(actual[7..], mover.X);
            for (var index = 0; index < indices.Length; index++)
            {
                var cell = indices[index];
                actual[9 + index] = state.MetatileOr(cell, layout.TileAt(cell & 15, cell >> 4));
                actual[17 + index] = state.Collisions[cell];
            }
            actual[25] = button.Trigger;
            actual[26] = (byte)(chest.PuffFrame is not null ? 1 : 0);
            actual[27] = (byte)ground.Vitality.Health;
            Require(actual.SequenceEqual(native),
                $"Pressure reveal update {tick + 1}: {Convert.ToHexString(actual)} vs native {Convert.ToHexString(native)}.");
        }
        Require(button.Pressed && chest.Revealed, "The original puzzle did not reveal its chest.");
    }

    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static void Require(bool matches, string problem)
    {
        if (!matches)
            throw new InvalidOperationException(problem);
    }
}
