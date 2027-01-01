
namespace Oracles;

internal sealed class SmogWallDatabase
{
    private static readonly Lazy<SmogWallDatabase> LazyShared = new(() => new());
    internal static SmogWallDatabase Shared => LazyShared.Value;
    private readonly Vector2I[] _frontOffsets = new Vector2I[4];
    private readonly Vector2I[] _probeOffsets = new Vector2I[8];
    private readonly int[] _speeds = new int[5];
    internal ReadOnlySpan<Vector2I> FrontOffsets => _frontOffsets;
    internal ReadOnlySpan<Vector2I> ProbeOffsets => _probeOffsets;
    internal ReadOnlySpan<int> Speeds => _speeds;

    private SmogWallDatabase()
    {
        var table = GeneratedTable.Load(AgesGameContent.AssetRoot + "enemies/smog_wall.tsv",
            new GeneratedTableSchema("ENEMY_SMOG $7c wall movement", GeneratedTableKeySemantics.Unique,
                ["profile", "index", "value", "source"], ["profile", "index"], headerRequired: true));
        if (table.Rows.Count != 29) throw new InvalidOperationException("Smog wall tables require 29 bytes.");
        int cursor = 0;
        byte[] Read(string profile, int count)
        {
            var values = new byte[count];
            for (int i = 0; i < count; i++)
            {
                var row = table.Rows[cursor++];
                if (row.RequiredString(0) != profile || row.UnsignedDecimal(1) != i)
                    throw row.Invalid(0, $"ordered {profile} byte {i}");
                values[i] = (byte)row.HexByte(2);
            }
            return values;
        }
        void Vectors(string profile, Vector2I[] target)
        {
            var bytes = Read(profile, target.Length * 2);
            for (int i = 0; i < target.Length; i++)
                target[i] = new(unchecked((sbyte)bytes[i * 2 + 1]), unchecked((sbyte)bytes[i * 2]));
        }
        Vectors("front-offsets", _frontOffsets);
        Vectors("wall-probes", _probeOffsets);
        var speeds = Read("speeds", _speeds.Length);
        for (int i = 0; i < speeds.Length; i++) _speeds[i] = speeds[i];
    }
}
