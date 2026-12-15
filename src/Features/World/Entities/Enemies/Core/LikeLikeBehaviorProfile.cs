using System.Collections.Concurrent;

namespace Oracles;

internal sealed class LikeLikeBehaviorProfile(
    IReadOnlyList<EnemyBehaviorValue> state,
    IReadOnlyList<EnemyBehaviorValue> release,
    IReadOnlyList<EnemyBehaviorValue> collisions,
    IReadOnlyList<EnemyBehaviorValue> activeCollisions,
    IReadOnlyList<EnemyBehaviorValue> linkDamage,
    IReadOnlyList<EnemyBehaviorValue> enemyDamage,
    string shieldText)
{
    private static readonly ConcurrentDictionary<string, Lazy<LikeLikeBehaviorProfile>> Packs = new(StringComparer.Ordinal);
    internal static LikeLikeBehaviorProfile For(string root) =>
        Packs.GetOrAdd(root, static key => new Lazy<LikeLikeBehaviorProfile>(() => Load(key))).Value;

    private static LikeLikeBehaviorProfile Load(string root)
    {
        var groups = EnemyBehaviorTables.ReadGroups(root + "metadata/like_like_behavior.tsv", out _);
        EnemyBehaviorValue[] Values(string table, int count) =>
            EnemyBehaviorTables.TakeValues(groups, "like-like", table, count);
        var text = GeneratedTable.Load(root + "objects/like_like_text.tsv",
            new GeneratedTableSchema("Like Like shield loss", GeneratedTableKeySemantics.Unique,
                ["text-id", "text-base64", "source"], ["text-id"], headerRequired: true));
        if (text.Rows.Count != 1 || text.Rows[0].HexWord(0) != 0x510b)
            throw new InvalidOperationException($"{root}likelike_stateB requires TX_510b.");
        _ = text.Rows[0].RequiredString(2);
        var profile = new LikeLikeBehaviorProfile(Values("state-profile", 8), Values("link-release", 1),
            Values("collision-effects", 32), Values("active-collisions", 32),
            Values("linkdmg_2c", 4), Values("enemydmg_1c", 4), text.Rows[0].Base64Utf8(1));
        if (groups.Count != 0 || profile.ShieldLostText != text.Rows[0].HexWord(0))
            throw new InvalidOperationException($"{root}ENEMY $24 has unexpected behavior tables or shield text.");
        return profile;
    }

    internal string ShieldText => shieldText;
    internal int SpeedRaw => state[0].Value;
    internal int AngleMask => state[1].Value;
    internal int DurationMask => state[2].Value;
    internal int DurationBase => state[3].Value;
    internal int HoldFrames => state[4].Value;
    internal int ShieldEscapePresses => state[5].Value;
    internal int CooldownFrames => state[6].Value;
    internal int ShieldLostText => state[7].Value;
    // native signed counter byte: $94 advances towards zero, not down from148.
    internal int ReleaseInvincibility => unchecked((sbyte)release[0].Value);
    internal IReadOnlyList<EnemyBehaviorValue> CollisionEffects => collisions;
    internal IReadOnlyList<EnemyBehaviorValue> ActiveCollisions => activeCollisions;
    internal IReadOnlyList<EnemyBehaviorValue> LinkDamage => linkDamage;
    internal IReadOnlyList<EnemyBehaviorValue> EnemyDamage => enemyDamage;
}
