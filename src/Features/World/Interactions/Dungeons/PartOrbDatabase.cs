
namespace Oracles;

internal sealed class PartOrbDatabase
{
    public string AssetRoot { get; }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Lazy<PartOrbDatabase>> Packs = new(StringComparer.Ordinal);
    internal static PartOrbDatabase For(string assetRoot) => Packs.GetOrAdd(assetRoot,
        static root => new Lazy<PartOrbDatabase>(() => new PartOrbDatabase(root))).Value;

    private readonly int[] _lockouts = new int[32];
    private Dictionary<int, MovingOrbMotion>? _movement;
    private DungeonInteractionVisual? _visual;
    internal DungeonInteractionVisual Visual => _visual ??= LoadVisual();
    internal int Speed => Movement(0).Speed;
    internal int Right => Movement(0).Right;
    internal int Left => Movement(0).Left;
    internal MovingOrbMotion Movement(int subid) => (_movement ??= LoadMovement()).TryGetValue(subid, out var motion)
        ? motion : throw new InvalidOperationException($"PART_MOVING_ORB $0b: unsupported subid {subid:x2}.");
    internal byte BackgroundTile { get; }
    internal byte TileCollision { get; }
    internal int SubidMask { get; }
    internal int RadiusY { get; }
    internal int RadiusX { get; }
    private PartOrbDatabase(string assetRoot)
    {
        AssetRoot = assetRoot;

        var table = GeneratedTable.Load(AssetRoot + "objects/part_orb_collisions.tsv",
            new GeneratedTableSchema("PART_ORB collision responses", GeneratedTableKeySemantics.Unique,
                ["item", "enabled", "effect", "lockout", "source"], ["item"], headerRequired: true));
        if (table.Rows.Count != 32) throw new InvalidOperationException("Incomplete PART_ORB collision row.");
        for (int i = 0; i < 32; i++)
        {
            var row = table.Rows[i];
            int effect = row.HexByte(2), lockout = row.HexByte(3);
            if (row.HexByte(0) != i || effect is not (0 or 0x20 or 0x26) || lockout != (effect == 0x26 ? 28 : 0))
                throw row.Invalid(0, "ordered source orb collision responses");
            _lockouts[i] = row.Decimal(1, 0, 1) == 1 ? lockout : -1;
        }
        var init = GeneratedTable.Load(AssetRoot + "objects/part_orb_initialization.tsv",
            new GeneratedTableSchema("PART_ORB initialization", GeneratedTableKeySemantics.Unique,
                ["id", "background-tile", "tile-collision", "subid-mask", "radius-y", "radius-x", "source"], ["id"], headerRequired: true)).SingleRow();
        if (init.HexByte(0) != 3) throw init.Invalid(0, "stationary PART_ORB $03");
        BackgroundTile = (byte)init.HexByte(1); TileCollision = (byte)init.HexByte(2);
        SubidMask = init.HexByte(3); RadiusY = init.HexByte(4); RadiusX = init.HexByte(5);
    }
    internal int HitLockout(int collision) => collision is >= 0 and < 32 ? _lockouts[collision] : -1;
    private Dictionary<int, MovingOrbMotion> LoadMovement()
    {
        var table = GeneratedTable.Load(AssetRoot + "objects/moving_orb_script.tsv",
            new GeneratedTableSchema("moving orb script", GeneratedTableKeySemantics.Unique,
                ["subid", "speed", "initial-direction", "right", "left", "wait", "source"], ["subid"], headerRequired: true));
        var result = new Dictionary<int, MovingOrbMotion>();
        foreach (var row in table.Rows)
        {
            if (row.HexByte(2) != 0) throw row.Invalid(2, "DIR_UP");
            result.Add(row.HexByte(0), new(row.HexByte(1), row.HexByte(3), row.HexByte(4), row.HexByte(5)));
        }
        return result;
    }
    private DungeonInteractionVisual LoadVisual()
    {
        // Ages already imports the native PART$03 visual in its dungeon
        // visual table. Reuse that selected-ROM record instead of requiring
        // the Seasons-only standalone table or duplicating the asset.
        if (OracleAssetPack.GameFor(AssetRoot) == OracleGame.Ages)
            return new DungeonInteractionVisualDatabase(AssetRoot).Visual("grotto-orb");

        var row = GeneratedTable.Load(AssetRoot + "objects/part_orb_visual.tsv", new("PART$03 visual", GeneratedTableKeySemantics.Ordered,
            ["sprite","tile-base","palette","inverted","animation-base64","source"], headerRequired:true)).SingleRow();
        _ = row.RequiredString(5);
        return new(AssetRoot,"orb",[row.RequiredString(0)],row.UnsignedDecimal(1),row.UnsignedDecimal(2),row.Boolean01(3),[row.Base64Utf8(4)]);
    }
}

internal readonly record struct MovingOrbMotion(int Speed, int Right, int Left, int Wait);
