
namespace Oracles;

/// <summary>
/// Typed ITEM_BOMB ($03) data imported from the selected clean-US disassembly.
/// The runtime owns state; presentation, motion, fuse, and explosion probes
/// remain source-derived records.
/// </summary>
public sealed class BombDatabase
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Lazy<BombDatabase>> Packs = new(StringComparer.Ordinal);
    internal static BombDatabase For(string assetRoot) => Packs.GetOrAdd(assetRoot,
        static root => new Lazy<BombDatabase>(() => new BombDatabase(root))).Value;

    internal BombRecord Data { get; }
    public string AssetRoot { get; }

    public BombDatabase(
        string assetRoot)
    {
        AssetRoot = assetRoot;
        GeneratedTable table = GeneratedTable.Load(
            assetRoot + "metadata/bomb.tsv",
            new GeneratedTableSchema(
                "bomb",
                GeneratedTableKeySemantics.Unique,
                [
                    "item", "treasure-id", "sprite", "tile-base", "palette",
                    "collision", "radius-y", "radius-x", "base-damage",
                    "explosion-sprite", "explosion-tile-base",
                    "explosion-oam-flags", "pickup-sound", "throw-sound",
                    "landing-sound", "explosion-sound", "gravity",
                    "initial-speed-z", "speed-raw", "toss-speed-raw",
                    "conveyor-speed-raw", "lift-low-frames",
                    "lift-mid-frames", "lift-high-frames", "throw-frames",
                    "edge-offsets", "bounce-speeds",
                    "break-probes",
                    "fuse-animation", "explosion-animation",
                    "creation-lift-low-frames", "hazard-group", "hazard-room", "hazard-signal", "source"
                ],
                ["item"],
                headerRequired: true));
        GeneratedTableRow row = table.SingleRow();
        Data = new BombRecord(
            AssetRoot,
            row.HexByte(0),
            row.HexByte(1),
            row.RequiredString(2),
            row.HexByte(3),
            row.HexByte(4),
            row.HexByte(5),
            row.UnsignedDecimal(6),
            row.UnsignedDecimal(7),
            row.UnsignedDecimal(8),
            row.RequiredString(9),
            row.HexByte(10),
            row.HexByte(11),
            row.HexByte(12),
            row.HexByte(13),
            row.HexByte(14),
            row.HexByte(15),
            row.UnsignedDecimal(16),
            row.Decimal(17),
            row.HexByte(18),
            row.HexByte(19),
            row.HexByte(20),
            row.UnsignedDecimal(21),
            row.UnsignedDecimal(22),
            row.UnsignedDecimal(23),
            row.UnsignedDecimal(24),
            Array.AsReadOnly(ParseEdgeOffsets(row.RequiredString(25), row)),
            new System.Collections.ObjectModel.ReadOnlyDictionary<int, int>(ParseBounceSpeeds(row.RequiredString(26), row)),
            Array.AsReadOnly(ParseBreakProbes(row.RequiredString(27), row)),
            row.RequiredString(28),
            row.RequiredString(29),
            row.UnsignedDecimal(30),
            row.HexByte(31),row.HexByte(32),row.HexWord(33),
            row.RequiredString(34));
        Validate(Data);
    }

    private static Vector2I[] ParseEdgeOffsets(
        string encoded,
        GeneratedTableRow row)
    {
        string[] entries = encoded.Split(';');
        if (entries.Length != 4)
            throw row.Invalid(25, "four direction-ordered Y/X offsets");
        var result = new Vector2I[entries.Length];
        for (int index = 0; index < entries.Length; index++)
        {
            int[] values = ParseDecimalTuple(entries[index], 2, row, 25);
            result[index] = new Vector2I(values[1], values[0]);
        }
        return result;
    }

    private static Dictionary<int, int> ParseBounceSpeeds(
        string encoded,
        GeneratedTableRow row)
    {
        var result = new Dictionary<int, int>();
        foreach (string entry in encoded.Split(';'))
        {
            string[] values = entry.Split(':');
            if (values.Length != 2 ||
                !int.TryParse(values[0], out int from) ||
                !int.TryParse(values[1], out int to) ||
                from is < 0 or > 0xff || to is < 0 or > 0xff ||
                !result.TryAdd(from, to))
            {
                throw row.Invalid(26, "unique decimal speed:reduced-speed pairs");
            }
        }
        return result;
    }

    private static BombBreakProbe[] ParseBreakProbes(
        string encoded,
        GeneratedTableRow row)
    {
        string[] entries = encoded.Split(';');
        if (entries.Length != 9)
            throw row.Invalid(27, "nine ordered Z/Y/X probes");
        var result = new BombBreakProbe[entries.Length];
        for (int index = 0; index < entries.Length; index++)
        {
            int[] values = ParseDecimalTuple(entries[index], 3, row, 27);
            result[index] = new BombBreakProbe(
                values[0], new Vector2I(values[2], values[1]));
        }
        return result;
    }

    private static int[] ParseDecimalTuple(
        string encoded,
        int count,
        GeneratedTableRow row,
        int column)
    {
        string[] entries = encoded.Split(',');
        if (entries.Length != count)
            throw row.Invalid(column, $"{count} comma-separated decimals");
        var result = new int[count];
        for (int index = 0; index < entries.Length; index++)
        {
            if (!int.TryParse(entries[index], out result[index]) ||
                result[index] is < -256 or > 255)
            {
                throw row.Invalid(column, $"{count} signed byte-like decimals");
            }
        }
        return result;
    }

    private static void Validate(BombRecord record)
    {
        AnimationDefinition fuse =
            OracleGraphicsCache.GetAnimationDefinition(record.FuseAnimation);
        AnimationDefinition explosion =
            OracleGraphicsCache.GetAnimationDefinition(
                record.ExplosionAnimation);
        if (record.Item != ItemId.Bomb ||
            record.TreasureId != TreasureId.Bombs ||
            record.Sprite != "spr_common_items" ||
            record.TileBase != 0x10 || record.Palette != 0x04 ||
            record.Collision != ObjectCollisionDatabase.For(record.AssetRoot).ItemType(ItemId.Bomb) ||
            record.RadiusY != 4 || record.RadiusX != 4 ||
            record.BaseDamage != 4 ||
            record.ExplosionSprite != "spr_common_sprites" ||
            record.ExplosionTileBase != 0x0c ||
            record.ExplosionOamFlags != 0x0a ||
            record.PickupSound != SoundId.SndPickup ||
            record.ThrowSound != SoundId.SndThrow ||
            record.LandingSound != SoundId.SndBombLand ||
            record.ExplosionSound != SoundId.SndExplosion ||
            record.Gravity != 0x1c || record.InitialSpeedZ != -0xf0 ||
            record.SpeedRaw != 0x3c || record.TossSpeedRaw != 0x64 ||
            record.ConveyorSpeedRaw != 0x14 ||
            record.CreationLiftLowFrames != 4 || record.LiftLowFrames != 7 ||
            record.LiftMidFrames != 4 ||
            record.LiftHighFrames != 2 || record.ThrowFrames != 8 ||
            record.EdgeOffsets.Count != 4 ||
            record.BounceSpeeds.Count != 25 ||
            record.BreakProbes.Count != 9 ||
            fuse.Frames.Length != 11 ||
            fuse.Frames[^1].Parameter != 1 ||
            explosion.Frames.Length != 7 ||
            explosion.Frames[0].Parameter != 6 ||
            explosion.Frames[^1].Parameter != 0xff)
        {
            throw new InvalidOperationException(
                $"Invalid ITEM_BOMB record imported from {record.Source}.");
        }
    }
}

internal sealed record BombRecord(
    string AssetRoot,
    int Item,
    int TreasureId,
    string Sprite,
    int TileBase,
    int Palette,
    int Collision,
    int RadiusY,
    int RadiusX,
    int BaseDamage,
    string ExplosionSprite,
    int ExplosionTileBase,
    int ExplosionOamFlags,
    int PickupSound,
    int ThrowSound,
    int LandingSound,
    int ExplosionSound,
    int Gravity,
    int InitialSpeedZ,
    int SpeedRaw,
    int TossSpeedRaw,
    int ConveyorSpeedRaw,
    int LiftLowFrames,
    int LiftMidFrames,
    int LiftHighFrames,
    int ThrowFrames,
    IReadOnlyList<Vector2I> EdgeOffsets,
    IReadOnlyDictionary<int, int> BounceSpeeds,
    IReadOnlyList<BombBreakProbe> BreakProbes,
    string FuseAnimation,
    string ExplosionAnimation,
    int CreationLiftLowFrames,
    int HazardGroup,
    int HazardRoom,
    int HazardSignal,
    string Source)
{
    private readonly Lazy<ItemCliffDatabase> _passability = new(() => ItemCliffDatabase.For(AssetRoot));
    internal int ExplosionPalette => ExplosionOamFlags & 0x07;

    internal Vector2I EdgeOffset(Vector2I direction) =>
        EdgeOffsets[OracleObjectMath.StrictCardinalDirectionIndex(direction)];

    internal int ReducedBounceSpeed(int speed) =>
        BounceSpeeds.TryGetValue(speed, out int reduced)
            ? reduced
            : throw new InvalidOperationException(
                $"{Source} has no bounce reduction for speed ${speed:x2}.");

    internal bool CanPassSolidTile(OracleRoomData room, Vector2 point)
    {
        return _passability.Value.CanPassWithoutElevation(room.ActiveCollisions,room.GetMetatile(point));
    }

}

internal readonly record struct BombBreakProbe(
    int NecessaryZ,
    Vector2I Offset);
