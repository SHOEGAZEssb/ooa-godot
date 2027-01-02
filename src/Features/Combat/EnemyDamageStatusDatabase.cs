namespace Oracles;

// code/collisionEffects.s:applyDamageToEnemyOrPart reads four bytes per ENEMYDMG row.
internal readonly record struct EnemyDamageStatus(byte Flags, sbyte InvincibilityCounter, byte KnockbackCounter, byte StunCounter);

internal sealed class EnemyDamageStatusDatabase
{
    internal static EnemyDamageStatusDatabase Shared { get; } = new();
    internal EnemyDamageStatus BoomerangStun { get; }
    internal EnemyDamageStatus BoomerangDeflection { get; }
    internal EnemyDamageStatus Ember { get; }
    internal EnemyDamageStatus Pegasus { get; }
    internal EnemyDamageStatus MagicBoomerang { get; }

    private EnemyDamageStatusDatabase()
    {
        var table = GeneratedTable.Load(OracleAssetPack.CommonRoot + "metadata/enemy_damage_status.tsv",
            new GeneratedTableSchema("Enemy damage status", GeneratedTableKeySemantics.Unique,
                ["damage-type", "flags", "invincibility", "knockback", "stun", "source"],
                ["damage-type"], headerRequired: true));
        if (table.Rows.Count != 5)
            throw new InvalidOperationException($"{table.Path}: expected ENEMYDMG $24/$28/$2c/$38/$3c.");

        EnemyDamageStatus Read(int index, int type, int flags)
        {
            var row = table.Rows[index];
            var status = new EnemyDamageStatus((byte)row.HexByte(1), unchecked((sbyte)row.HexByte(2)),
                (byte)row.HexByte(3), (byte)row.HexByte(4));
            if (row.HexByte(0) != type || status.Flags != flags || status.KnockbackCounter != 0)
                throw row.Invalid(0, $"ENEMYDMG ${type:x2} with flags ${flags:x2} and no knockback");
            _ = row.RequiredString(5);
            return status;
        }

        BoomerangStun = Read(0, 0x24, 0x29);
        BoomerangDeflection = Read(1, 0x28, 0x60);
        Ember = Read(2, 0x2c, 0xe8);
        Pegasus = Read(3, 0x38, 0x29);
        MagicBoomerang = Read(4, 0x3c, 0xa9);
        if (BoomerangDeflection.StunCounter != 0)
            throw new InvalidOperationException($"{table.Path}: ENEMYDMG $28 deflection must not stun.");
    }
}
