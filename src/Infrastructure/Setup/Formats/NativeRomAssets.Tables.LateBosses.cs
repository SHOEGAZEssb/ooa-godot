using System;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadLateBosses()
    {
        if (!_ages) return;
        const string header = "# profile\tindex\tvalue\tsource\n";
        const string part = "object_code/common/parts/commonCode.s:partCommon_anglePositionOffsets";
        var rows = new StringBuilder(header);
        void Profile(string key, string source, params int[] values)
        {
            for (int i = 0; i < values.Length; i++)
                rows.Append($"{key}\t{i}\t{values[i]}\t{source}\n");
        }
        void Data(string key, string source, string symbol, int count) =>
            Profile(key, source, Array.ConvertAll(Bytes(symbol, count), b => (int)b));
        void Collisions(int[] modes, int[] ids)
        {
            foreach (int mode in modes)
                Profile($"effects-{mode:x2}", $"data/ages/objectCollisionTable.s:mode${mode:x2}",
                    Enumerable.Range(0, CollisionTypeCount).Select(i => CollisionEffect(mode, i)).ToArray());
            foreach (int id in ids)
                Profile($"active-{id:x2}", $"data/ages/enemyActiveCollisions.s:enemy${id:x2}",
                    Enumerable.Range(0, CollisionTypeCount).Select(i => CollisionBit("enemyActiveCollisions", id, i)).ToArray());
        }
        const string angler = "object_code/ages/enemies/anglerFish.s:";
        int Fish(int offset) => Operand("enemyCode76", offset);
        int Bounce(int offset) => unchecked((short)(Fish(offset) | (Fish(offset + 3) << 8)));
        Profile("state", angler + "state-operands", Fish(0xd1), Fish(0xe0), Fish(0xe4), Fish(0xe9), Fish(0xeb),
            Fish(0xf5), Bounce(0x108), Fish(0x103), Fish(0x17e), Fish(0x189), Bounce(0x196), Fish(0x212), Fish(0x218), Fish(0x21a));
        Data("antenna-offsets", angler + "@positionOffsets", "anglerFish_antenna@positionOffsets", 12);
        Collisions([0x64, 0x47, 0x24], [0x76, 0x26]);
        Table("enemies/angler_fish", rows.ToString());
        Table("enemies/angler_fish_antenna", "# sprite\ttile-base\tpalette\tanimation\tsource\n" +
            $"spr_common_sprites\t{Fish(0x202)}\t{Fish(0x206) & 7}\t{Fish(0x20a)}\t{angler}anglerFish_antenna/@state8;gfxHeaders.s:GFXH_COMMON_SPRITES\n");

        const string blue = "object_code/ages/enemies/blueStalfos.s:";
        const string ball = "object_code/ages/parts/blueStalfosProjectile.s:";
        int Bat(int offset) => Operand("enemyCode77", offset);
        int Ball(int offset) => Operand("partCode3d", offset);
        rows.Clear().Append(header);
        Profile("state", blue + "guarded-state-operands", Bat(0x42), Bat(0x9a), Bat(0x99), Bat(0xa5), Bat(0xa9),
            Bat(0xb2), Bat(0xbb), Bat(0xbf), Bat(0xdc), Bat(0xf2), Bat(0x10b), Bat(0x111), Bat(0x117), Bat(0x120),
            Bat(0x130), Bat(0x153), Bat(0x179), Bat(0x192), Bat(0x188), Bat(0x1de), Bat(0x1e1), Bat(0x1e5),
            Bat(0x1ec), Bat(0x22e), Bat(0x246));
        Data("quadrants", blue + "@quadrantList", "blueStalfos_main_moveToQuadrant@quadrantList", 16);
        Data("sickle-boxes", blue + "@positionAndHitboxTable", "blueStalfos_subid2@positionAndHitboxTable", 36);
        Data("targets", blue + "@targetPositions", "blueStalfos_main_moveToQuadrant@targetPositions", 8);
        Data("baby-speeds", blue + "@speedTable", "blueStalfos_main_state12@speedTable", 4);
        Profile("part-state", ball + "guarded-state-operands", Ball(0x4a), Ball(0x4f), Ball(0x54), Ball(0x6a),
            Ball(0x86), Ball(0x8b), Ball(0x119), Ball(0x120), Ball(0x136), Ball(0x144), Ball(0x103),
            -unchecked((sbyte)Ball(0x107)), Ball(0x10b));
        Data("part-pattern", ball + "@ballPatterns", "blueStalfosProjectile_subid0@ballPatterns", 1);
        Data("part-angles", ball + "@angleVals", "blueStalfosProjectile_explode@angleVals", 7);
        Data("part-boundary-offsets", part, "partCommon_anglePositionOffsets", 16);
        Collisions([0x48, 0x65, 0x66, 0x77, 4], [0x77]);
        Table("enemies/blue_stalfos", rows.ToString());

        const string plasma = "object_code/ages/enemies/plasmarine.s:";
        int Jelly(int offset) => Operand("enemyCode7e", offset);
        int Shot(int offset) => Operand("partCode43", offset);
        rows.Clear().Append(header);
        Profile("state", plasma + "state-operands", Jelly(0x3e), Jelly(0x45), Jelly(0x49), Jelly(0x4d), Jelly(0x50),
            Jelly(0x9a), Jelly(0xea), Jelly(0xf0), Jelly(0x107), Jelly(0x11a), Jelly(0x1d5));
        Data("projectile-counts", plasma + "@numProjectilesToFire", "plasmarine_stateC@numProjectilesToFire", 7);
        Collisions([0x4f, 0x68], [0x7e]);
        Profile("part-state", "object_code/ages/parts/plasmarineProjectile.s", Shot(0x6a), Shot(0x6c), Shot(0x70),
            Shot(0x7a), Shot(0x7d), Shot(0x2d), Shot(0x3b), Shot(0x54));
        Data("part-boundary-offsets", part, "partCommon_anglePositionOffsets", 16);
        Table("enemies/plasmarine", rows.ToString());

        rows.Clear().Append(header);
        foreach (string key in new[] { "ramrockArm_subid0And1XPositions", "ramrockArm_subid4And5XPositions", "ramrockArm_subid4And5Angles" })
            Data(key, "object_code/ages/enemies/ramrockArms.s:" + key, key, 2);
        Collisions([0x0c, 0x0e, 4, 6], [5, 7]);
        Data("part-front-offsets", part, "partCommon_anglePositionOffsets", 16);
        Table("enemies/ramrock", rows.ToString());

        rows.Clear().Append(header);
        void Wall(string key, string label, string symbol, int length)
        {
            for (int i = 0; i < length; i++)
                rows.Append($"{key}\t{i}\t{Operand(symbol, i):x2}\tobject_code/ages/enemies/smog.s:{label}+{i:x2}\n");
        }
        Wall("front-offsets", "smog_positionOffsets", "smog_positionOffsets", 8);
        Wall("wall-probes", "@offsetTable", "smog_updateAdjacentWallsBitset@offsetTable", 16);
        Wall("speeds", "@subidSpeedTable", "smog_state_uninitialized@subidSpeedTable", 5);
        Table("enemies/smog_wall", rows.ToString());

        rows.Clear().Append("# subid\tphase\trandom0\trandom1\trandom2\trandom3\tsource\n");
        for (int id = 0; id <= 4; id++)
        for (int phase = 0; phase < (id < 2 ? 1 : 4); phase++)
        {
            // rst_addAToHl uses an unsigned index, including intro underflow at subids $00 and $01.
            int cursor = _symbols["smog_setCounterToFireProjectile@table"] + unchecked((byte)(id - 2));
            cursor += _rom[cursor] + phase;
            cursor += _rom[cursor];
            rows.Append($"{id:x2}\t{phase}");
            for (int random = 0; random < 4; random++) rows.Append($"\t{_rom[cursor + random]:x2}");
            rows.Append($"\tclean-US-ROM:0f:{(cursor & BankMask) + BankSize:x4};smog_setCounterToFireProjectile\n");
        }
        Table("enemies/smog_fire_timers", rows.ToString());

        rows.Clear().Append("# direction\ty\tx\tsource\n");
        byte[] offsets = Bytes("partCommon_anglePositionOffsets", 16);
        for (int i = 0; i < offsets.Length; i += 2)
            rows.Append($"{i / 2}\t{offsets[i]:x2}\t{offsets[i + 1]:x2}\t{part}+{i:x2}\n");
        Table("effects/smog_projectile_offsets", rows.ToString());
    }
}
