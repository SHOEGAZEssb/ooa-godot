
namespace Oracles;

/// <summary>
/// Native ITEM_BRACELET ($16) parent/child constants imported from the
/// selected native disassembly build.
/// </summary>
internal sealed class BraceletDatabase
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Lazy<BraceletDatabase>> Packs = new(StringComparer.Ordinal);
    internal static BraceletDatabase For(string assetRoot) => Packs.GetOrAdd(assetRoot,
        static root => new Lazy<BraceletDatabase>(() => new BraceletDatabase(root))).Value;


    internal BraceletDatabaseRecord Data { get; }

    internal BraceletDatabase(
        string assetRoot)
    {
        GeneratedTable table = GeneratedTable.Load(
            assetRoot + "metadata/bracelet.tsv",
            new GeneratedTableSchema(
                "bracelet",
                GeneratedTableKeySemantics.Unique,
                [
                    "item", "pickup-sound", "throw-sound", "damage",
                    "radius-y", "radius-x", "collision-z-radius",
                    "gravity", "initial-speed-z",
                    "speed-raw", "toss-speed-raw", "push-speed-raw",
                    "push-frames", "power-glove-push-speed-raw",
                    "power-glove-push-frames", "heavy-property-mask",
                    "grab-pull-frames",
                    "lift-low-frames", "lift-mid-frames", "lift-high-frames",
                    "throw-frames", "lever-initial-frames", "lever-pull-frames", "lever-rest-frames",
                    "stump-blocked", "bouncing-tile", "source"
                ],
                ["item"],
                headerRequired: true));
        GeneratedTableRow row = table.SingleRow();
        Data = new BraceletDatabaseRecord(
            assetRoot,
            row.HexByte(0),
            row.HexByte(1),
            row.HexByte(2),
            row.UnsignedDecimal(3),
            row.UnsignedDecimal(4),
            row.UnsignedDecimal(5),
            row.UnsignedDecimal(6),
            row.UnsignedDecimal(7),
            row.Decimal(8),
            row.HexByte(9),
            row.HexByte(10),
            row.HexByte(11),
            row.UnsignedDecimal(12),
            row.HexByte(13),
            row.UnsignedDecimal(14),
            row.HexByte(15),
            row.UnsignedDecimal(16),
            row.UnsignedDecimal(17),
            row.UnsignedDecimal(18),
            row.UnsignedDecimal(19),
            row.UnsignedDecimal(20),
            row.UnsignedDecimal(21), row.UnsignedDecimal(22), row.UnsignedDecimal(23),
            row.UnsignedDecimal(24) != 0, row.Decimal(25), row.RequiredString(26));
        Validate(Data);
    }

    private static void Validate(BraceletDatabaseRecord record)
    {
        if (record.Item != TreasureId.Bracelet ||
            record.PickupSound != SoundId.SndPickup ||
            record.ThrowSound != SoundId.SndThrow ||
            record.Damage != 3 ||
            record.RadiusY != 6 || record.RadiusX != 6 ||
            record.CollisionZRadius != 7 ||
            record.Gravity != 0x1c || record.InitialSpeedZ != -0xf0 ||
            record.SpeedRaw != ObjectSpeed.Speed180 || record.TossSpeedRaw != 0x64 ||
            record.PushSpeedRaw != 0x14 || record.PushFrames != 0x20 ||
            record.PowerGlovePushSpeedRaw != (OracleAssetPack.GameFor(record.AssetRoot) == OracleGame.Ages ? 0x1e : 0x14) ||
            record.PowerGlovePushFrames != (OracleAssetPack.GameFor(record.AssetRoot) == OracleGame.Ages ? 0x15 : 0x20) ||
            record.HeavyPropertyMask != 0x20 ||
            record.GrabPullFrames != 11 ||
            record.LiftLowFrames != 7 ||
            record.LiftMidFrames != 4 ||
            record.LiftHighFrames != 2 ||
            record.ThrowFrames != 8 || record.LeverInitialFrames != 1 || record.LeverPullFrames != 40 || record.LeverRestFrames != 20)
        {
            throw new InvalidOperationException(
                $"Invalid ITEM_BRACELET record imported from {record.Source}.");
        }
        bool seasons = OracleAssetPack.GameFor(record.AssetRoot) == OracleGame.Seasons;
        if (record.StumpBlocked != seasons || record.BouncingTile != (seasons ? 0xd7 : -1))
            throw new InvalidOperationException($"Invalid native Bracelet stump/bouncing-tile branch from {record.Source}.");
    }
}

internal readonly record struct BraceletDatabaseRecord(string AssetRoot, int Item, int PickupSound, int ThrowSound, int Damage, int RadiusY, int RadiusX, int CollisionZRadius, int Gravity, int InitialSpeedZ, int SpeedRaw, int TossSpeedRaw, int PushSpeedRaw, int PushFrames, int PowerGlovePushSpeedRaw, int PowerGlovePushFrames, int HeavyPropertyMask, int GrabPullFrames, int LiftLowFrames, int LiftMidFrames, int LiftHighFrames, int ThrowFrames, int LeverInitialFrames, int LeverPullFrames, int LeverRestFrames, bool StumpBlocked, int BouncingTile, string Source);
