using Oracle.Core;

internal static class FloorPartArtworkChecks
{
    internal static void Verify(string directory)
    {
        const Game game = Game.Ages;
        var bytes = File.ReadAllBytes(Path.Combine(directory, "ages-floor-parts.orba"));
        var artwork = FloorPartArtwork.Read(new MemoryStream(bytes), game);
        using var tilesetBytes = Open("ages.orat");
        var tilesets = RoomTilesetCatalog.Read(tilesetBytes, game);
        var room = tilesets.AgesRoom(4, 9);
        if (artwork.BlockTileset != TilesetAtlas.Key(room.Tileset))
            throw new InvalidDataException("The block sprite does not identify its original tileset.");
        using var proofBytes = Open("ages-maku-push.orpb");
        var proof = MakuPushCapture.Read(proofBytes);
        if (!artwork.BlockRgba.SequenceEqual(proof.ActorsRgba[0]) ||
            !artwork.RevealPuffRgba.SelectMany(frame => frame).SequenceEqual(proof.RevealPuffRgba.SelectMany(frame => frame)))
            throw new InvalidDataException("Shared floor parts differ from the original native pixels.");

        using var atlasBytes = Open($"ages-atlas-{artwork.BlockTileset}.orta");
        var atlas = TilesetAtlas.Read(atlasBytes, game, room.Tileset);
        if (!atlas.RenderMetatileRgb(0x45).SequenceEqual(proof.PatchesRgb[2]))
            throw new InvalidDataException("The shared atlas does not match the revealed stair tile.");

        Reject(bytes, Game.Seasons);
        Reject(bytes[..^1], game);
        Reject([.. bytes, 0], game);

        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
    }

    private static void Reject(byte[] bytes, Game game)
    {
        try
        {
            FloorPartArtwork.Read(new MemoryStream(bytes), game);
        }
        catch (Exception error) when (error is InvalidDataException or EndOfStreamException)
        {
            return;
        }
        throw new InvalidDataException("Malformed or mismatched floor part artwork was accepted.");
    }
}
