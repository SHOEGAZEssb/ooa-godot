using System;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadSpecialEnemies()
    {
        var rows = new StringBuilder(EnemyHeader);
        int start = _symbols["enemyCode24"];
        int B(int offset) => _rom[start + offset];
        void Like(string profile, string source, params int[] data)
        {
            for (int i = 0; i < data.Length; i++)
                rows.Append($"like-like\t{profile}\t{i}\t{data[i]}\t0\t{source}+{i:x2}\n");
        }
        Like("state-profile", EnemySource + "likelike.s:enemyCode24", B(0x85), Operand("likelike_state9", 5),
            Operand("likelike_state9", 4), B(0xde), B(0x3a), B(0x10e), B(0x106), Word(start + 0x11e));
        Like("link-release", "object_code/common/specialObjects/link.s:linkState0d/@substate4", Operand("linkState0d@substate4", 4));
        int mode = Operand("enemyData", 0x24 * 4 + 1);
        Like("collision-effects", $"data/{_game}/objectCollisionTable.s:objectCollisionTable+$0440",
            Enumerable.Range(0, CollisionTypeCount).Select(i => CollisionEffect(mode, i)).ToArray());
        Like("active-collisions", $"data/{_game}/enemyActiveCollisions.s:enemyActiveCollisions+$0090",
            Enumerable.Range(0, CollisionTypeCount).Select(i => CollisionBit("enemyActiveCollisions", 0x24, i)).ToArray());
        Like("linkdmg_2c", DamageSource + "LINKDMG_2c", Array.ConvertAll(Bytes("applyDamageToLink@damageTypeTable", 4, 0x2c), b => (int)b));
        Like("enemydmg_1c", DamageSource + "ENEMYDMG_1c", Array.ConvertAll(Bytes(DamageTable, 4, 0x1c), b => (int)b));
        Table("metadata/like_like_behavior", rows.ToString());
        if (!_ages) return;

        rows.Clear().Append("# table\tindex\tvalue\tsource\n");
        const string boss = "object_code/ages/enemies/octogon.s:", depth = "object_code/ages/parts/octogonDepthCharge.s",
            bubble = "object_code/ages/parts/octogonBubble.s";
        void Octogon(string profile, string source, params int[] data)
        {
            for (int i = 0; i < data.Length; i++)
                rows.Append($"{profile}\t{i}\t{data[i]}\t{source}\n");
        }
        void Stream(string profile, string source, string symbol, int count) =>
            Octogon(profile, source, Array.ConvertAll(Bytes(symbol, count), b => (int)b));
        Stream("targets", boss + "@targetPositionList", "octogon_loadTargetPosition@targetPositionList", 96);
        Stream("body-offsets", boss + "@offsetData", "enemyCode7d@offsetData", 8);
        Stream("projectile-offsets", boss + "@positionOffsets", "octogon_initializeProjectile@positionOffsets", 8);
        Stream("shell", boss + "@data", "octogon_subid2@data", 16);
        Stream("compensation", boss + "@linkCompensationIndices", "octogon_fixPositionAboveWater@linkCompensationIndices", 9);
        Stream("surface-positions", boss + "octogon_fixPositionAboveWater@data", "octogon_fixPositionAboveWater@data", 36);
        start = _symbols["enemyCode7d"];
        // the alignment check writes C but reads B, which still holds bank $0f.
        int alignmentRadius = start / 0x4000;
        Octogon("state", boss + "state-entry-operands", B(0xf1), B(0xf8), B(0xfb), B(0x170), B(0x173),
            B(0x32a), B(0x380), B(0x1ec), B(0x2ae), B(0x2b2), B(0x2db), B(0x4f6), B(0x4ce), B(0x4aa),
            B(0x30), B(0x31f), alignmentRadius, B(0x623), B(0x629), B(0x630), B(0x635), B(0x641), B(0x648));
        Stream("depth-positions", depth + ":@positionCandidates", "octogonDepthCharge_subid0@positionCandidates", 8);
        Stream("bubble-z", bubble + ":@zPositions", "partCode55@zPositions", 4);
        start = _symbols["partCode48"];
        Octogon("part-state", depth + ";" + bubble + ":state-entry-operands", B(0x2d), Operand("partCode55", 0x39),
            Operand("partCode55", 0x3d), B(0x9e), B(0x7c), B(0x81), B(0x54), B(0x27), B(0x92), B(0xd4), B(0xe6));
        foreach (int id in new[] { 0x4e, 0x67 })
            Octogon($"effects-{id:x2}", $"data/ages/objectCollisionTable.s:mode${id:x2}",
                Enumerable.Range(0, CollisionTypeCount).Select(i => CollisionEffect(id, i)).ToArray());
        Octogon("active", "data/ages/enemyActiveCollisions.s:enemy$7d",
            Enumerable.Range(0, CollisionTypeCount).Select(i => CollisionBit("enemyActiveCollisions", 0x7d, i)).ToArray());
        Table("metadata/octogon_behavior", rows.ToString());
    }
}
