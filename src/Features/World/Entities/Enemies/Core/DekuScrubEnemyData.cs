namespace Oracles;

internal sealed class DekuScrubEnemyData
{
    internal readonly int[] Aim, Fire, Height;
    private readonly int[] _diagonal, _cardinal;
    private readonly Dictionary<int, string> _texts;
    internal readonly int Distance, EmergeFrames, HideFrames, Speed, LaunchFrames, StrikeSound;
    internal readonly int RadiusX, RadiusY, Damage;
    internal readonly Texture2D Projectile;

    internal DekuScrubEnemyData(string root)
    {
        var groups = EnemyBehaviorTables.ReadGroups(OracleAssetPack.CommonRoot + "metadata/deku_scrub.tsv", out _);
        int[] Values(string name, int count) => EnemyBehaviorTables.TakeValues(groups, "deku-scrub", name, count)
            .Select(v => v.Value).ToArray();
        Aim = Values("aim", 32);
        Fire = Values("fire", 5);
        Height = Values("height", 4);
        _diagonal = Values("diagonal", 8);
        _cardinal = Values("cardinal", 12);
        var emerge = Values("emerge", 2);
        Distance = emerge[0];
        EmergeFrames = emerge[1];
        HideFrames = Values("hide", 1)[0];
        var shot = Values("shot", 3);
        Speed = shot[0];
        LaunchFrames = shot[1];
        StrikeSound = shot[2];
        if (groups.Count != 0) throw new InvalidOperationException("Unclaimed ENEMY $27 tables.");

        _texts = GeneratedTable.Load(root + "objects/deku_scrub_texts.tsv", new("ENEMY $27 dialogue",
            GeneratedTableKeySemantics.Unique, ["text-id", "utf8-base64"], ["text-id"], headerRequired: true))
            .Rows.ToDictionary(row => row.HexWord(0), row => row.Base64Utf8(1));
        var row = GeneratedTable.Load(root + "effects/deku_scrub_projectile.tsv", new("PART $1e",
            GeneratedTableKeySemantics.Unique, ["sprite", "tile-base", "palette", "radius-y", "radius-x",
                "damage-quarters", "animation"], ["sprite"], headerRequired: true)).SingleRow();
        RadiusY = row.UnsignedDecimal(3);
        RadiusX = row.UnsignedDecimal(4);
        Damage = row.UnsignedDecimal(5);
        var image = OracleGraphicsCache.LoadImage(root + $"gfx/{row.RequiredString(0)}.png");
        var pose = OracleGraphicsCache.GetAnimationDefinition(row.RequiredString(6)).Frames.Single();
        var scrub = EnemyDefinitionDatabase.For(root).Get(EnemyId.DekuScrub);
        Projectile = OracleOamCompositor.BuildOamTexture(image, pose.EncodedOam, row.UnsignedDecimal(1),
            row.UnsignedDecimal(2), sourceGrayscaleInverted: scrub.SourceGrayscaleInverted);
    }

    internal string Text(int id) => _texts.TryGetValue(id, out var text) ? text :
        throw new InvalidOperationException($"ENEMY $27 missing TX_{id:x4}.");

    internal int Reflect(int angle, Vector2I facing)
    {
        int direction = facing == Vector2I.Up ? (int)Facing.Up : facing == Vector2I.Right ? (int)Facing.Right :
            facing == Vector2I.Down ? (int)Facing.Down : (int)Facing.Left;
        const int diagonal = ObjectAngle.Right / 2;
        return (angle & diagonal) != 0
            ? _diagonal[(angle - ObjectAngle.Right - diagonal) / 2 + direction]
            : _cardinal[(angle - ObjectAngle.Right) / 2 + direction];
    }
}
