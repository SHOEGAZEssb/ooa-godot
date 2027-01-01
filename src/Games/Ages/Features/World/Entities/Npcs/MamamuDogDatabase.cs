using System.Globalization;
using System.Text;

namespace Oracles;

internal sealed class MamamuDogDatabase
{
    private static readonly Lazy<MamamuDogDatabase> LazyShared = new(() => new());
    internal static MamamuDogDatabase Shared => LazyShared.Value;
    private readonly int[] _counters;
    private readonly string[] _animations;
    private readonly int[] _roamingMap0;
    internal ReadOnlySpan<int> Counters => _counters;
    internal ReadOnlySpan<string> Animations => _animations;
    internal ReadOnlySpan<int> RoamingMap0 => _roamingMap0;
    internal string RoamingText { get; }

    private MamamuDogDatabase()
    {
        var table = GeneratedTable.Load(AgesGameContent.AssetRoot + "cutscenes/mamamu_dog.tsv",
            new GeneratedTableSchema("Mamamu indoor dog", GeneratedTableKeySemantics.Unique,
                ["key", "value"], ["key"], headerRequired: true));
        var rows = table.Rows.ToDictionary(row => row.RequiredString(0), row => row.RequiredString(1));
        if (rows.Count != 7 || !rows.ContainsKey("counters") || !rows.ContainsKey("roaming-map0") || !rows.ContainsKey("roaming-text") || Enumerable.Range(0, 4).Any(i => !rows.ContainsKey($"animation-{i}")))
            throw new InvalidOperationException("mamamuDog.s:$54 metadata requires counters, roaming waypoints and four animations.");
        _counters = rows["counters"].Split(',').Select(value => int.Parse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture)).ToArray();
        if (_counters.Length != 8 || _counters.Any(value => value is < 1 or > 255))
            throw new InvalidOperationException("mamamuDog_randomCounterValues requires eight nonzero bytes.");
        _animations = Enumerable.Range(0, 4).Select(i => rows[$"animation-{i}"]).ToArray();
        _roamingMap0 = rows["roaming-map0"].Split(',').Select(value => int.Parse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture)).ToArray();
        if (_roamingMap0.Length != 14)
            throw new InvalidOperationException("mamamuDog.s:$54:$01 map0 requires seven YX points.");
        RoamingText=Encoding.UTF8.GetString(Convert.FromBase64String(rows["roaming-text"]));
    }
}
