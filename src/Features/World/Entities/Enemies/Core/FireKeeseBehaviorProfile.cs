
namespace Oracles;

internal sealed class FireKeeseBehaviorProfile
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Lazy<FireKeeseBehaviorProfile>> Packs = new();
    internal static FireKeeseBehaviorProfile For(string pack) => Packs.GetOrAdd(pack,
        static root => new Lazy<FireKeeseBehaviorProfile>(() => new(root))).Value;

    internal IReadOnlyList<int> ZOffsets { get; }
    internal IReadOnlyList<int> GroundFlightSpeeds { get; } = [];
    internal IReadOnlyList<int> GroundFlightFrequencies { get; } = [];
    internal int OrbitFrames { get; }
    internal int InitialZ { get; }
    internal int OrbitSpeed { get; }
    internal int DiveFrames { get; }
    internal int DiveSpeed { get; }
    internal int RiseStep { get; }
    internal int CloseRange { get; }
    internal int RelightFrames { get; }
    internal int RelightMidpoint { get; }
    internal int TorchTile { get; }
    internal int ScanTiles { get; }
    internal int LayoutSize { get; }
    internal int RoomWidth { get; }
    internal int CenterX { get; }
    internal int CenterY { get; }
    internal int CorrectionSpeed { get; }
    internal int SeekSpeed { get; }
    internal int GroundHigh { get; }
    internal int GroundStep { get; }
    internal int LitDamage { get; }
    internal int UnlitDamage { get; }
    internal int AngleMask { get; }

    private FireKeeseBehaviorProfile(string pack)
    {
        var table = GeneratedTable.Load(pack + "metadata/fire_keese.tsv", new("Fire Keese motion",
            GeneratedTableKeySemantics.Unique, ["operand", "index", "byte", "source"], ["operand", "index"], headerRequired: true));
        var values = table.Rows.ToDictionary(row => (row.RequiredString(0), row.UnsignedDecimal(1)), row => row.HexByte(2));
        int Read(string name, int index = 0) => values.Remove((name, index), out int value) ? value :
            throw new InvalidOperationException($"{table.Path}: missing Fire Keese {name}[{index}].");

        OrbitFrames = Read(nameof(OrbitFrames));
        InitialZ = unchecked((sbyte)Read(nameof(InitialZ))) << 8;
        OrbitSpeed = Read(nameof(OrbitSpeed));
        DiveFrames = Read(nameof(DiveFrames));
        DiveSpeed = Read(nameof(DiveSpeed));
        RiseStep = Read(nameof(RiseStep));
        CloseRange = Read(nameof(CloseRange));
        RelightFrames = Read(nameof(RelightFrames));
        RelightMidpoint = Read(nameof(RelightMidpoint));
        TorchTile = Read(nameof(TorchTile));
        ScanTiles = Read(nameof(ScanTiles));
        LayoutSize = Read(nameof(LayoutSize));
        RoomWidth = Read(nameof(RoomWidth));
        CenterX = Read(nameof(CenterX));
        CenterY = Read(nameof(CenterY));
        CorrectionSpeed = Read(nameof(CorrectionSpeed));
        SeekSpeed = Read(nameof(SeekSpeed));
        GroundHigh = unchecked((sbyte)Read(nameof(GroundHigh)));
        GroundStep = Read(nameof(GroundStep));
        LitDamage = -unchecked((sbyte)Read(nameof(LitDamage))) / 2;
        UnlitDamage = -unchecked((sbyte)Read(nameof(UnlitDamage))) / 2;
        AngleMask = Read(nameof(AngleMask));
        ZOffsets = Array.AsReadOnly(Enumerable.Range(0, 6).Select(i => Read("DiveZ", i)).ToArray());
        if (OracleAssetPack.GameFor(pack) == OracleGame.Seasons)
        {
            GroundFlightSpeeds = Array.AsReadOnly(Enumerable.Range(0, 8).Select(i => Read(nameof(GroundFlightSpeeds), i)).ToArray());
            GroundFlightFrequencies = Array.AsReadOnly(Enumerable.Range(0, 8).Select(i => Read(nameof(GroundFlightFrequencies), i)).ToArray());
        }
        if (values.Count != 0) throw new InvalidOperationException($"{table.Path}: unexpected Fire Keese operands.");
    }
}
