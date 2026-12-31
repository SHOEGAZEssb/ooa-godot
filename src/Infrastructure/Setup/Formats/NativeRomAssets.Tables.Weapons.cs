using System;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadWeapons()
    {
        int Attr(int item, int column) => Operand("itemAttributes", item * 4 + column);
        int Display(int item, int column) => Operand("itemData", item * 3 + column);
        int LinkPose(int mode) => Pointer(_symbols["specialObject00AnimationDataPointers"], mode);
        int oamBank = _symbols[_ages ? "oamData4c000" : "oamData48000"];
        string Oam(int id, int index)
        {
            int p = oamBank + (Word(_symbols[$"item{id:x2}OamDataPointers"] + 2 * index) & BankMask);
            int count = _rom[p++];
            if (count is 0 or > 8) throw new System.IO.InvalidDataException($"Invalid ITEM ${id:x2} OAM {index:x2}.");
            return string.Join(';', Enumerable.Range(0, count).Select(i =>
            {
                int cell = p + i * 4;
                return $"{_rom[cell]},{_rom[cell + 1]},{_rom[cell + 2]},{_rom[cell + 3]}";
            }));
        }
        string Frames(int id, int animation = 0, int count = 0, System.Collections.Generic.ICollection<int>? cursors = null)
        {
            int p = Pointer(_symbols[$"item{id:x2}Animations"], animation);
            var sequence = new StringBuilder();
            for (int i = 0; i < 64; i++, p += 3)
            {
                int duration = _rom[p], pose = _rom[p + 1], flags = _rom[p + 2];
                if (duration == 255)
                {
                    int loop = i + (1 + (sbyte)pose) / 3;
                    return sequence.Append($"~{loop}").ToString();
                }
                if (i > 0) sequence.Append('|');
                sequence.Append($"{duration},{flags}@{Oam(id, pose / 2)}");
                // itemNextAnimationFrame publishes HL after the three source bytes.
                cursors?.Add((p & BankMask) + 0x4000 + 3);
                if (i + 1 == count || id == 0x1a && (flags & 128) != 0) return sequence.ToString();
                if (id is 0x21 or 0x22 or 0x24 && flags == 255)
                    return id == 0x21 ? sequence.ToString() : sequence.Append($"~{i}").ToString();
            }
            throw new System.IO.InvalidDataException($"Unterminated ITEM ${id:x2} animation {animation:x2}.");
        }
        string Pairs(string symbol, int count, int width = 2, bool signed = true)
        {
            var fields = new StringBuilder();
            for (int index = 0; index < count; index++)
            {
                if (index > 0) fields.Append(';');
                for (int c = 0; c < width; c++)
                {
                    if (c > 0) fields.Append(signed ? ',' : ':');
                    int b = Operand(symbol, index * width + c);
                    fields.Append(signed ? (sbyte)b : b);
                }
            }
            return fields.ToString();
        }

        var rows = new StringBuilder("# direction\toffset-y\toffset-x\tsprite\ttile-base\tpalette\tradius-y\tradius-x\tdamage\tspeed-raw\tsound\toam\n");
        for (int d = 0; d < 4; d++)
        {
            const string initial = "itemCode27@initialOffsetsTable";
            int y = (sbyte)Operand(initial, d * 3), x = (sbyte)Operand(initial, d * 3 + 1);
            int r = Attr(0x27, 1);
            rows.Append($"{d}\t{y}\t{x}\tspr_common_sprites\t{Display(0x27, 1)}\t{Display(0x27, 2) & 7}\t{r >> 4}\t{r & 15}\t{256 - Attr(0x27, 2)}\t{Operand("itemCode27", 0x17):x2}\t{Operand("itemCode27", 0x28):x2}\t{Oam(0x27, d)}\n");
        }
        Table("metadata/sword_beam", rows.ToString());

        rows.Clear().Append("# subid`tspeed-raw`toutward-updates`tcatch-updates`tnear-radius`tcatch-radius`tsound`tcollision`tradius-y`tradius-x`tdamage`toam-flags`tbreak-source`tanimation`tsource\n");
        const string boomerang = "itemCode06";
        int Boomerang(int ages, int seasons) => Operand(boomerang, _ages ? ages : seasons);
        for (int level = 0; level < (_ages ? 1 : 2); level++)
        {
            int speed = level == 0 ? Boomerang(0x1c, 0x1e) : Operand(boomerang, 0x31);
            int outward = level == 0 ? Boomerang(0x20, 0x1d) : Operand(boomerang, 0x30);
            int collision = level == 0 ? Attr(6, 0) : Operand(boomerang, 0x28);
            int flags = level == 0 ? Display(6, 2) : Operand(boomerang, 0x2c);
            int breaker = level == 0 ? -1 : Operand(boomerang, 0x104);
            int r = Attr(6, 1);
            rows.Append($"{level}\t{speed}\t{outward}\t{Boomerang(0xb8, 0xd2)}\t{Boomerang(0x9a, 0xb4)}\t{Boomerang(0xab, 0xc5)}\t{Boomerang(0xda, 0xf7):x2}\t{collision:x2}\t{r >> 4}\t{r & 15}\t{Attr(6, 2):x2}\t{flags:x2}\t{breaker}\t{Frames(6, count: 4)}\tobject_code/common/items/boomerang.s;data/itemAnimations.s:itemAnimation1e7c5\n");
        }
        Table("metadata/boomerang", rows.ToString());

        int creation = LinkPose(0x12), lever = LinkPose(0x13), pull = LinkPose(0x14), lift = LinkPose(0x15);
        string liftTiming = $"{_rom[lift] + _rom[creation]}\t{_rom[creation + 3]}\t{_rom[creation + 6]}\t{_rom[LinkPose(0x16)]}";
        string weight = $"{Operand("itemWeights", 0)}\t{Operand("itemWeights", 1) - 256}\t{Operand("itemWeights", 2):x2}\t{Operand("itemWeights", 3):x2}";
        int parent = _symbols["parentItemCode_bombchu"];
        string sounds = $"{_rom[parent + (_ages ? 0x17e : 0x16b)]:x2}\t{_rom[parent + (_ages ? 0x259 : 0x23f)]:x2}";
        int push = _symbols["interactionCode14"] + (_ages ? 0x35 : 0x3b);
        int glove = _ages ? push + 16 : push;
        // the heavy property only gates the Ages power glove branch.
        int heavyProperty = _ages ? 1 << (_rom[push + 12] >> 3 & 7) : 1 << 5;
        int radius = Operand("itemCode16", 0x2d);
        int bounceTile = _ages ? -1 : Operand("itemCode16", 0x98);
        Table("metadata/bracelet", "# item\tpickup-sound\tthrow-sound\tdamage\tradius-y\tradius-x\tcollision-z-radius\tgravity\tinitial-speed-z\tspeed-raw\ttoss-speed-raw\tpush-speed-raw\tpush-frames\tpower-glove-push-speed-raw\tpower-glove-push-frames\theavy-property-mask\tgrab-pull-frames\tlift-low-frames\tlift-mid-frames\tlift-high-frames\tthrow-frames\tlever-initial-frames\tlever-pull-frames\tlever-rest-frames\tstump-blocked\tbouncing-tile\tsource\n" +
            $"16\t{sounds}\t{256 - Attr(0x16, 2)}\t{radius}\t{radius}\t{Operand("_checkCollisionWithHAndD", 13)}\t{weight}\t" +
            $"{_rom[push + 1]:x2}\t{_rom[push]}\t{_rom[glove + 1]:x2}\t{_rom[glove]}\t{heavyProperty:x2}\t{_rom[pull] + _rom[pull + 3]}\t{liftTiming}\t" +
            $"{_rom[lever]}\t{_rom[lever + 3]}\t{_rom[lever + 6]}\t{(_ages ? 0 : 1)}\t{bounceTile}\t" + "object_code/common/itemParents/bombsBraceletParent.s:parentItemCode_bracelet;object_code/common/items/bracelet.s" + "\n");

        int hazard = _symbols["bombUpdateThrowingVerticallyAndCheckDelete"];
        int bomb = _symbols["itemCode03"];
        int bombRadius = Attr(3, 1);
        Table("metadata/bomb", "# item\ttreasure-id\tsprite\ttile-base\tpalette\tcollision\tradius-y\tradius-x\tbase-damage\texplosion-sprite\texplosion-tile-base\texplosion-oam-flags\tpickup-sound\tthrow-sound\tlanding-sound\texplosion-sound\tgravity\tinitial-speed-z\tspeed-raw\ttoss-speed-raw\tconveyor-speed-raw\tlift-low-frames\tlift-mid-frames\tlift-high-frames\tthrow-frames\tedge-offsets\tbounce-speeds\tbreak-probes\tfuse-animation\texplosion-animation\tcreation-lift-low-frames\thazard-group\thazard-room\thazard-signal\tsource\n" +
            $"03\t03\tspr_common_items\t{Display(3, 1):x2}\t{Display(3, 2):x2}\t{Attr(3, 0):x2}\t{bombRadius >> 4}\t{bombRadius & 15}\t{256 - Attr(3, 2)}\t" +
            $"spr_common_sprites\t{_rom[bomb + 0x107]:x2}\t{_rom[bomb + 0x103]:x2}\t{sounds}\t{Operand("bombUpdateThrowingLaterally", 0xe7):x2}\t{_rom[bomb + 0x139]:x2}\t" +
            $"{weight}\t{_rom[push + 1]:x2}\t{liftTiming}\t{Pairs("bombEdgeOffsets", 4)}\t{Pairs("bounceSpeedReductionMapping", 25, signed: false)}\t{Pairs("explosionTryToBreakNextTile@data", 9, 3)}\t" +
            $"{Frames(3, count: 11)}\t{Frames(3, 1, 7)}\t{_rom[creation]}\t{_rom[hazard + 30]:x2}\t{_rom[hazard + 29]:x2}\t{Word(hazard + 46):x4}\t" +
            $"object_code/common/items/bombs.s:itemCode03;data/{_game}/itemData.s;data/{_game}/specialObjectAnimationData.s:animationData{creation:x}\n");

        int seed = _symbols["itemCode20"];
        int satchel = _symbols["itemCode24@satchelPositionOffsets"];
        int effects = _symbols["seedItemState1@data"];
        int speedZ = (short)Word(seed + 0x1a);
        int gravity = _rom[seed + (_ages ? 0xd3 : 0xa7)];
        int landSound = _rom[seed + (_ages ? 0xdc : 0xb0)];
        int bounces = _ages ? _rom[seed + 0x29] : 0;
        // the outdoors test rotates bit zero in Ages and decrements the full byte in Seasons.
        int outdoors = Operand("galeSeedTryToWarpLink", 18) == 0x0f ? 1 : 0xff;
        rows.Clear().Append("# parent-item`tseed-item`ttreasure-id`tsprite`ttile-base`tpalette`tcollision`tradius-y`tradius-x`tdamage`tinitial-z`tspeed-z`tgravity`tspeed-raw`tup-y`tup-x`tright-y`tright-x`tdown-y`tdown-x`tleft-y`tleft-x`tlink-frames`tflame-sprite`tflame-tile-base`tflame-oam-flags`tflame-counter`tlanding-sound`tflame-sound`tanimation`tcollision-effect-tile-base`tcollision-effect-oam-flags`tcollision-effect-counter`tcollision-effect-sound`teffect-animation`tinitial-bounces`tgale-outdoors-mask`tsource\n");
        foreach (int id in new[] { 0x20, 0x21, 0x24, 0x22, 0x23 })
        {
            int at = effects + (id - 0x20) * 4;
            int land = id switch { 0x21 => effects + 28, 0x23 => effects + 20, _ => at };
            int z = (sbyte)(id == 0x23 ? _rom[seed + (_ages ? 0x39 : 0x31)] : _rom[satchel + 2]);
            int speed = id == 0x23 ? 0 : _rom[seed + (_ages ? 0x47 : 0x39)];
            int r = Attr(id, 1);
            rows.Append($"19\t{id:x2}\t{id:x2}\tspr_common_items\t{Display(id, 1):x2}\t{Display(id, 2):x2}\t{Attr(id, 0):x2}\t{r >> 4}\t{r & 15}\t{Attr(id, 2):x2}\t{z}\t{speedZ}\t{gravity}\t{speed:x2}\t");
            for (int d = 0; d < 4; d++)
            for (int axis = 0; axis < 2; axis++)
                rows.Append(id == 0x23 ? 0 : (sbyte)_rom[satchel + d * 3 + axis]).Append('\t');
            int wait = id == 0x22 ? 0 : _rom[LinkPose(0x21)];
            string flight = Frames(id);
            string landed = id == 0x21 ? Frames(id, 1) : flight;
            int alias = id switch { 0x20 => id, 0x23 => 0x26, _ => 0x24 };
            int oam = id is 0x22 or 0x24 ? 0x26 : id;
            rows.Append($"{wait}\tspr_common_sprites\t{_rom[land + 1]:x2}\t{_rom[land]:x2}\t{_rom[land + 2]}\t{landSound:x2}\t{_rom[land + 3]:x2}\t{flight}\t");
            rows.Append($"{_rom[at + 1]:x2}\t{_rom[at]:x2}\t{_rom[at + 2]}\t{_rom[at + 3]:x2}\t{landed}\t{bounces}\t{outdoors:x2}\t");
            rows.Append($"object_code/common/items/seeds.s:itemCode{id:x2}/seedItemState1@data;data/{_game}/itemData.s;data/{_game}/itemAttributes.s;data/itemAnimations.s:item{alias:x2}Animations/item{oam:x2}OamDataPointers\n");
        }
        Table("metadata/seed_satchel", rows.ToString());

        int pegasus = _symbols["parentItemCode_satchel@pegasusSeeds"];
        int speeds = _symbols["updateLinkSpeed_withParam@speedTable"];
        int step = _rom[_symbols["specialObjectCode_link"] + (_ages ? 0x1320 : 0x1260)];
        Table("metadata/pegasus_seed", "# item`tcounter`tnormal-speed`tgrass-speed`tstairs-speed`tdust-tile`tdust-flags`tstep-sound`tinitial-animation`tcloud1`tcloud2`tcloud3`tsource\n" +
            $"22\t{_rom[pegasus + 8]:x2}{_rom[pegasus + 11]:x2}\t{_rom[speeds + 7]:x2}\t{_rom[speeds + 5]:x2}\t{_rom[speeds + 6]:x2}\t{Display(0x1a, 1):x2}\t{Display(0x1a, 2):x2}\t{step:x2}\t" +
            string.Join('\t', Enumerable.Range(0, 4).Select(i => Frames(0x1a, i))) + "\t" + "object_code/common/itemParents/seedsParent.s;code/bank0.s:decPegasusSeedCounter;object_code/common/specialObjects/link.s:updateLinkSpeed_withParam;object_code/common/items/dust.s;data/itemAnimations.s:item1aAnimations" + "\n");

        var dustCursors = new StringBuilder("# animation\tframe\tcursor\n");
        for (int animation = 0; animation < 4; animation++)
        {
            var cursors = new System.Collections.Generic.List<int>();
            _ = Frames(0x1a, animation, cursors: cursors);
            for (int frame = 0; frame < cursors.Count; frame++)
                dustCursors.Append(animation).Append('\t').Append(frame).Append('\t')
                    .Append(cursors[frame].ToString("x4")).Append('\n');
        }
        Table("metadata/pegasus_dust_animation_cursors", dustCursors.ToString());

        int[] Starts(int mode, int phases)
        {
            int p = LinkPose(mode);
            int[] starts = new int[phases + 1];
            // the spin returns to its first pose for the last phase.
            for (int i = 0; i < phases; i++)
                starts[i + 1] = starts[i] + _rom[p + (mode == 0x28 ? i % 8 : i) * 3];
            return starts;
        }
        int[] swing = Starts(0x22, 4), spin = Starts(0x28, 9), dig = Starts(0x1a, 3);
        int[] cart = Enumerable.Range(0, 4).Select(i => (_rom[LinkPose(0x26) + i * 3 + 2] & 7) >> 1).ToArray();
        int projectile = PartMode(0x1a), ringProjectile = PartMode(0x18);
        Table("metadata/link_item_constants", "# sword-swing-frames`tsword-tile-hit-frame`tsword-restart-frame`tsword-charge-counter`tsword-poke-frames`tsword-spin-frames`tshovel-action-frames`tshovel-dig-frame`tshovel-second-pose-frame`tswing-phase-starts`tspin-phase-starts`tshield-sound`tshield-collision-effect`tshield-link-response`tshield-projectile-response`tprojectile-collision-mode`tring-projectile-collision-mode`tminecart-swing-arc-phases`tminecart-sword-swing-frames`tsource\n" +
            $"{swing[^1]}\t{swing[2]}\t{swing[1]}\t{Operand("parentItemCode_sword", 0xa9)}\t{Starts(0x1f, 2)[^1]}\t{spin[^1]}\t{dig[^1]}\t{dig[1]}\t{dig[2]}\t" +
            $"{string.Join(',', swing[..^1])}\t{string.Join(',', spin[..^1])}\t{Operand("parentItemCode_shield", 0x15):x2}\t{CollisionEffect(projectile, 1):x2}\t" +
            $"{Operand("collisionEffect1f", 2):x2}\t{Operand("collisionEffect1f", 1):x2}\t{projectile:x2}\t{ringProjectile:x2}\t{string.Join(',', cart)}\t{Starts(0x26, 3)[^1]}\t" +
            $"data/{_game}/specialObjectAnimationData.s:LINK_ANIM_MODE_22/23/26/DIG_2;object_code/common/itemParents/swordParent.s;code/collisionEffects.s:collisionEffect1f\n");

        if (!_ages)
        {
            const int sling = 0x13;
            Table("metadata/slingshot", "# item\tframes\tangles\toffsets\tweapon-oam\tsource\n" +
                $"{sling:x2}\t{_rom[LinkPose(0x21)]}\t{string.Join(',', Bytes("itemCode24@slingshotAngleTable", 3))}\t" +
                $"{string.Join(',', Bytes("itemCode24@satchelPositionOffsets", 12))}\t" +
                string.Join('|', Enumerable.Range(0, 4).Select(i => Oam(sling, i))) + "\tseeds.s:@slingshot;itemAnimations.s:item13OamDataPointers\n");
            return;
        }
        string TileLists(string symbol)
        {
            return string.Join(';', Enumerable.Range(0, 6).Select(table =>
            {
                int p = Pointer(_symbols[symbol], table);
                var list = new StringBuilder($"{table}:");
                for (int i = 0; i < 64; i++)
                {
                    int tile = _rom[p++];
                    if (tile == 0) return list.ToString();
                    if (i > 0) list.Append(',');
                    list.Append(tile);
                }
                throw new System.IO.InvalidDataException($"Unterminated {symbol} list {table}.");
            }));
        }
        int shooter = _symbols["parentItemCode_slingshot"];
        Table("metadata/seed_shooter", "# item\tspeed-raw\taim-lockout\tpost-shot-wait\tsound\toffsets\tnon-bounce-tiles\titem-passable-tiles\tweapon-sprite\tweapon-vram-tile-base\tweapon-palette\tweapon-source-grayscale-inverted\tweapon-oam\tsource\n" +
            $"0f\t{_rom[seed + 0x64]:x2}\t{_rom[shooter + 0xa8]}\t{_rom[shooter + 0x59]}\t{_rom[shooter + 0x5b]:x2}\t" +
            $"{Pairs("itemCode24@shooterPositionOffsets", 8)}\t{TileLists("seedsDontBounceTilesTable")}\t{TileLists("itemPassableTilesTable")}\t" +
            $"spr_seed_shooter\t{Display(0x0f, 1):x2}\t{Display(0x0f, 2) & 7:x2}\t0\t" +
            string.Join('|', Enumerable.Range(0, 8).Select(i => Oam(0x0f, i))) + "\t" + "object_code/common/itemParents/seedsParent.s:parentItemCode_shooter;object_code/ages/items/seedShooter.s:itemCode0fPost;object_code/common/items/seeds.s:@shooterPositionOffsets/seedItemUpdateBouncing;data/ages/tile_properties/seedsDontBounce.s;data/itemAnimations.s:item0fAnimations;gfx/ages/spr_seed_shooter.properties" + "\n");
    }
}
