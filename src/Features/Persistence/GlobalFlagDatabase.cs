
namespace Oracles;

/// <summary>Requires a complete, duplicate-free flag catalog for the selected game.</summary>
public sealed class GlobalFlagDatabase
{
    public string AssetRoot { get; }

    private const string Prefix = "GLOBALFLAG_";
    private readonly string[] _names = new string[OracleSaveData.GlobalFlagCount];

    public GlobalFlagDatabase(string assetRoot)
    {
        AssetRoot = assetRoot;

        GeneratedTable table = GeneratedTable.Load(
            AssetRoot + "metadata/global_flags.tsv",
            new GeneratedTableSchema(
                "global flags",
                GeneratedTableKeySemantics.Unique,
                ["flag", "name"],
                ["flag"]));
        int count = 0;
        foreach (GeneratedTableRow row in table.Rows)
        {
            int flag = row.HexByte(0);
            if (flag >= _names.Length || _names[flag] is not null)
                throw new InvalidOperationException($"Invalid or duplicate global flag ${flag:x2}.");
            _names[flag] = row.RequiredString(1);
            count++;
        }

        if (count != OracleSaveData.GlobalFlagCount || Array.Exists(_names, name => name is null))
            throw new InvalidOperationException(
                $"Expected {OracleSaveData.GlobalFlagCount} imported global flags, loaded {count}.");
    }

    public string GetName(int flag)
    {
        if (flag < 0 || flag >= _names.Length)
            throw new ArgumentOutOfRangeException(nameof(flag));
        return _names[flag];
    }

    internal int GetId(string name)
    {
        int id = Array.IndexOf(_names, name);
        return id >= 0 ? id : throw new NotSupportedException($"{AssetRoot}: native global flag '{name}' is not imported.");
    }

    /// <summary>Strips only the leading GLOBALFLAG_ prefix.</summary>
    public string GetShortName(int flag)
    {
        string name = GetName(flag);
        return name.StartsWith(Prefix, StringComparison.Ordinal) ? name[Prefix.Length..] : name;
    }
}
