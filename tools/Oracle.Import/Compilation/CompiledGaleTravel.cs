using Oracle.Core;

namespace Oracle.Import;

internal static class CompiledGaleTravel
{
    internal static byte[] Import(byte[] rom, Game game)
    {
        using var pack = new MemoryStream();
        pack.Write("ORGT\x01"u8);
        pack.WriteByte((byte)game);
        // getWarpTreeData selects bank 2 tables. Present Ages has a ninth empty padding row.
        switch (game)
        {
            case Game.Ages:
                pack.Write(rom.AsSpan(0xad03, 24)); // presentTreeWarps
                pack.Write(rom.AsSpan(0xad1e, 24)); // pastTreeWarps
                break;
            case Game.Seasons:
                pack.Write(rom.AsSpan(0xac4f, 24)); // treeWarps
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(game));
        }
        pack.Position = 0;
        _ = GaleTravelCatalog.Read(pack, game);
        return pack.ToArray();
    }
}
