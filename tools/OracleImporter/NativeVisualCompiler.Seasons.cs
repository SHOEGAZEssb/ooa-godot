using F = Oracles.Importer.VisualField;

namespace Oracles.Importer;

internal static partial class NativeIndexCompiler
{
    private sealed partial class VisualCatalog
    {
        private void Seasons()
        {
            SeasonsCutscenes();
            SeasonsEffects();
            SeasonsHerosCave();
            SeasonsMetadata();
            SeasonsNpcs();
            SeasonsObjects();
            SeasonsOpening();
            SeasonsRod();
        }

        private void SeasonsCutscenes()
        {
            Table("cutscenes/family_child_animations", "animation\tencoded-data",
                F.Selector, F.EncodedAnimation);
            for (int i = 0; i < 24; i++)
                Row(Interaction(0x35), [i.ToString("x2")], [i]);
        }

        private void SeasonsEffects()
        {
            Table("objects/placed_parts", "id\tsprite\ttile-base\tpalette\tsource-grayscale-inverted\tradius-y\tradius-x\tdamage-quarters\thealth\tmode\tinitial-collision\tanimations-base64\tsource",
                F.Selector, F.Sprite, F.Tiles, F.Palette, F.Inverted, F.RadiusY, F.RadiusX,
                F.Damage, F.Health, F.EffectValue, F.EffectValue, F.EncodedAnimation, F.Source);
            foreach (int id in new[] { 0x23, 0x24, 0x26 })
                Row(Part((byte)id), [id.ToString("x2"), null, $"data/seasons/partData.s:part{id:x2};data/seasons/partAnimations.s:part{id:x2}Animations"], [new Pose(0, Format.Full)]);
            Row(Part(0x28), ["28", null, "data/seasons/partData.s:part28;data/seasons/partAnimations.s:part28Animations"], [new Pose(0, Format.Full), new Pose(1, Format.Full)]);
            Row(Part(0x2c), ["2c", null, "data/seasons/partData.s:part2c;data/seasons/partAnimations.s:part2cAnimations"], [new Pose(0, Format.Full), new Pose(1, Format.Full), new Pose(2, Format.Full), new Pose(3, Format.Full)]);

            Table("effects/aquamentus_projectile", "sprites\ttile-base\tpalette\tsource-grayscale-inverted\tanimations-base64",
                F.Sprite, F.Tiles, F.Palette, F.Inverted, F.EncodedAnimation);
            Row(Part(0x24), [null], [0]);

            Table("effects/beamos_beam", "animation-index`tsprite`ttile-base`tpalette`tradius-y`tradius-x`tdamage-quarters`tanimation`tsource",
                F.Selector, F.Sprite, F.Tiles, F.Palette, F.RadiusY, F.RadiusX, F.Damage,
                F.Animation, F.Source);
            Row(Part(0x29), ["0", null, "data/seasons/partAnimations.s:partAnimation573c7"], [0]);
            Row(Part(0x29), ["1", null, "data/seasons/partAnimations.s:partAnimation573cc"], [1]);
            Row(Part(0x29), ["2", null, "data/seasons/partAnimations.s:partAnimation573d1"], [2]);
            Row(Part(0x29), ["3", null, "data/seasons/partAnimations.s:partAnimation573d6"], [3]);
            Row(Part(0x29), ["4", null, "data/seasons/partAnimations.s:partAnimation574fb"], [4]);
            Row(Part(0x29), ["5", null, "data/seasons/partAnimations.s:partAnimation57500"], [5]);
            Row(Part(0x29), ["6", null, "data/seasons/partAnimations.s:partAnimation57505"], [6]);
            Row(Part(0x29), ["7", null, "data/seasons/partAnimations.s:partAnimation5750a"], [7]);

            Table("effects/brother_goriya_boomerang", "sprites\ttile-base\tpalette\tsource-grayscale-inverted\tanimations-base64",
                F.Sprite, F.Tiles, F.Palette, F.Inverted, F.EncodedAnimation);
            Row(Part(0x38), [null], [0]);

            Table("effects/moblin_house_bomb", "sprites\ttile-base\tpalette\tsource-grayscale-inverted\tanimations-base64\tradius-y\tradius-x",
                F.Sprite, F.Tiles, F.Palette, F.Inverted, F.EncodedAnimation, F.RadiusY, F.RadiusX);
            Row(Part(0x16), [null], [0]);

            Table("effects/burning_enemy", "sprite`ttile-base`tpalette`tframes`tgravity`tanimation`tsource",
                F.Sprite, F.Tiles, F.Palette, F.EffectValue, F.EffectValue, F.Animation, F.Source);
            Row(Part(0x12), [null, "object_code/common/parts/flame.s:partCode12;data/seasons/partAnimations.s:part12Animations/part4aOamDataPointers"], [new Pose(0, Format.Full)]);

            Table("effects/dodongo_fireball", "animation-index\tsprite\ttile-base\tpalette\tradius-y\tradius-x\tdamage-quarters\tanimation\tsource",
                F.Selector, F.Sprite, F.Tiles, F.Palette, F.RadiusY, F.RadiusX, F.Damage,
                F.Animation, F.Source);
            Row(Part(0x41), ["0", null, "dodongoFireball.s:partCode41"], [0]);
            Row(Part(0x41), ["1", null, "dodongoFireball.s:partCode41"], [1]);
            Row(Part(0x41), ["2", null, "dodongoFireball.s:partCode41"], [2]);
            Row(Part(0x41), ["3", null, "dodongoFireball.s:partCode41"], [3]);

            Table("effects/era_info", "subid`tsprite`ttile-base`tpalette`tanimation`tstart-y`tstart-x`tenter-step`ttarget-x`thold-updates`texit-step`texit-updates`tsource",
                F.Selector, F.Sprite, F.HexTiles, F.Palette, F.Animation, F.EffectValue, F.EffectValue,
                F.EffectValue, F.EffectValue, F.EffectValue, F.EffectValue, F.EffectValue, F.Source);
            Row(Interaction(0xe0), ["00", null, "data/seasons/interactionData.s:interactione0SubidData;object_code/common/interactions/eraOrSeasonInfo.s"], [0]);
            Row(Interaction(0xe0, 0x01), ["01", null, "data/seasons/interactionData.s:interactione0SubidData;object_code/common/interactions/eraOrSeasonInfo.s"], [0]);
            Row(Interaction(0xe0, 0x02), ["02", null, "data/seasons/interactionData.s:interactione0SubidData;object_code/common/interactions/eraOrSeasonInfo.s"], [0]);
            Row(Interaction(0xe0, 0x03), ["03", null, "data/seasons/interactionData.s:interactione0SubidData;object_code/common/interactions/eraOrSeasonInfo.s"], [0]);

            Table("effects/lynel_beam", "animation-index\tsprite\ttile-base\tpalette\tsource-grayscale-inverted\tanimation\tsource",
                F.Selector, F.Sprite, F.Tiles, F.Palette, F.Inverted, F.Animation, F.Source);
            Row(Part(0x1b), ["0", null, "data/seasons/partAnimations.s:partAnimation573c7"], [0]);
            Row(Part(0x1b), ["1", null, "data/seasons/partAnimations.s:partAnimation573cc"], [1]);
            Row(Part(0x1b), ["2", null, "data/seasons/partAnimations.s:partAnimation573d1"], [2]);
            Row(Part(0x1b), ["3", null, "data/seasons/partAnimations.s:partAnimation573d6"], [3]);

            Table("effects/moblin_cannon", "actor\tsprite\ttile-base\tpalette\tinverted\tradius-y\tradius-x\tdamage-quarters\tanimations-base64\tsource",
                F.Selector, F.Sprite, F.Tiles, F.Palette, F.Inverted, F.RadiusY, F.RadiusX,
                F.Damage, F.EncodedAnimation, F.Source);
            Row(Part(0x2d), ["part2d", null, "data/seasons/partAnimations.s:part2dAnimations"], Sequence(4));
            Row(Part(0x3f), ["part3f", null, "data/seasons/partAnimations.s:part3fAnimations"], [0, 1]);
            Row(Interaction(0x56), ["interaction56", null, "data/seasons/interactionAnimations.s:interaction56Animations"], [0]);

            Table("effects/mothula_flame", "animation-index\tsprite\ttile-base\tpalette\tradius-y\tradius-x\tdamage-quarters\tanimation\tsource",
                F.Selector, F.Sprite, F.Tiles, F.Palette, F.RadiusY, F.RadiusX, F.Damage,
                F.Animation, F.Source);
            Row(Part(0x42), ["0", null, "mothulaProjectile2.s:partCode42"], [0]);
            Row(Part(0x42), ["1", null, "mothulaProjectile2.s:partCode42"], [1]);

            // The final castle's physical parts use their original animation
            // pointers, while the dragon body uses separate BG maps.
            foreach (var (id, name, count) in new (byte, string, int)[]
                { (0x47,"onox_mace",5), (0x48,"onox_rocks",3), (0x49,"onox_wind",1), (0x4f,"din_crystal",1) })
            {
                Table("objects/" + name, "sprite\ttile-base\tpalette\tsource-grayscale-inverted\tanimations-base64\tsource",
                    F.Sprite, F.Tiles, F.Palette, F.Inverted, F.EncodedAnimation, F.Source);
                Row(Part(id), [null, $"data/seasons/partAnimations.s:part{id:x2}Animations"], Sequence(count));
            }

            Table("objects/dungeon_gleeok_flame_visual", "sprite\ttile-base\tpalette\tsource-grayscale-inverted\tanimations-base64\tsource",
                F.Sprite, F.Tiles, F.Palette, F.Inverted, F.EncodedAnimation, F.Source);
            Row(Part(0x43), [null, "data/seasons/partAnimations.s:part43Animations"], Sequence(4));

            Table("objects/dungeon_poe_flame_visual", "sprite\ttile-base\tpalette\tsource-grayscale-inverted\tanimations-base64\tsource",
                F.Sprite, F.Tiles, F.Palette, F.Inverted, F.EncodedAnimation, F.Source);
            Row(Part(0x3c), [null, "data/seasons/partAnimations.s:part3cAnimations"], Sequence(3));

            Table("effects/agunima_projectile", "animation-index\tsprite\ttile-base\tpalette\tradius-y\tradius-x\tdamage-quarters\tanimation\tsource",
                F.Selector, F.Sprite, F.Tiles, F.Palette, F.RadiusY, F.RadiusX, F.Damage,
                F.Animation, F.Source);
            for (int pose = 0; pose < 3; pose++)
                Row(Part(0x39), [pose.ToString(), null, "39.s:partCode39"], [pose]);

            Table("effects/snore", "tile-base`tpalette`tduration`tspeed-raw`tleft-angle`tright-angle`tsway`tanimation`tsource`tsprite",
                F.Tiles, F.Palette, F.EffectValue, F.EffectValue, F.EffectValue, F.EffectValue, F.EffectValue,
                F.Animation, F.Source, F.Sprite);
            Row(Interaction(0xa0), ["object_code/common/interactions/floatingImage.s:interactionCodea0", null], [0]);

            Table("effects/wizzrobe_projectile", "animation-index\tsprite\ttile-base\tpalette\tsource-grayscale-inverted\tanimation\tsource",
                F.Selector, F.Sprite, F.Tiles, F.Palette, F.Inverted, F.Animation, F.Source);
            Row(Part(0x1f), ["0", null, "data/seasons/partAnimations.s:partAnimation573c7"], [0]);
            Row(Part(0x1f), ["1", null, "data/seasons/partAnimations.s:partAnimation573cc"], [1]);
            Row(Part(0x1f), ["2", null, "data/seasons/partAnimations.s:partAnimation573d1"], [2]);
            Row(Part(0x1f), ["3", null, "data/seasons/partAnimations.s:partAnimation573d6"], [3]);

            Table("effects/zora_fire", "sprite`ttile-base`tpalette`tradius-y`tradius-x`tdamage-quarters`tspeed-raw`tanimation`tsource",
                F.Sprite, F.Tiles, F.Palette, F.RadiusY, F.RadiusX, F.Damage, F.EffectValue,
                F.Animation, F.Source);
            Row(Part(0x19), [null, "object_code/common/parts/fireProjectiles.s:partCode19"], [0]);
        }

        private void SeasonsHerosCave()
        {
            Table("heros_cave/sword_visual", "id\tsubid\tsprite\ttile-base\tpalette\tdefault-animation\tappend-sprites\tsource-offset\tsource\tsource-inverted\tanimation",
                F.Selector, F.Selector, F.Sprite, F.Tiles, F.Palette, F.DefaultAnimation, F.AppendSprites,
                F.HexOffset, F.Source, F.Inverted, F.Animation);
            Row(Interaction(0xc6), ["c6", "00", null, "", "data/seasons/interactionData.s:$c6"], [0]);
        }

        private void SeasonsMetadata()
        {
            Table("metadata/facade", "attacks\tsprite\ttile-base\tpalette\thole-animation\tsource",
                F.EffectValue, F.Sprite, F.Tiles, F.Palette, F.Animation, F.Source);
            Row(Part(0x2e), [null, "facade.s:facade_attack_table;facadeHoleMaker.s:partCode2e"], [0]);

            Table("metadata/treasure_object_visuals", "graphic\tsprite\ttile-base\tpalette\tdefault-animation\tanimation\tsource-grayscale-inverted",
                F.Selector, F.Sprite, F.HexTiles, F.HexPalette, F.HexDefault, F.Animation, F.Inverted);
            foreach (byte graphic in new byte[]
            {
                0x00, 0x05, 0x06, 0x0d, 0x0e, 0x10, 0x11, 0x12, 0x13, 0x14, 0x15, 0x16,
                0x17, 0x18, 0x19, 0x1b, 0x1c, 0x1d, 0x1e, 0x20, 0x21, 0x22, 0x23, 0x24,
                0x25, 0x26, 0x28, 0x29, 0x2a, 0x2b, 0x2c, 0x2d, 0x2e, 0x2f, 0x31, 0x33,
                0x34, 0x35, 0x36, 0x37, 0x38, 0x39, 0x3a, 0x3b, 0x40, 0x41, 0x42, 0x43,
                0x44, 0x45, 0x46, 0x47, 0x54, 0x55, 0x56, 0x57, 0x58, 0x59, 0x5a, 0x5b,
                0x5c, 0x70, 0x71, 0x72, 0x73, 0x74, 0x75, 0x76, 0x77, 0x78, 0x79, 0x7a,
                0x7b
            })
                Row(Interaction(0x60, graphic), [graphic.ToString("x2"), graphic == 0x2f && _ages ? "gfx_capcom_nintendo" : null], [-1]);
        }

        private void SeasonsNpcs()
        {
            Table("npcs/animations", "id\tindex\tframes\tsource",
                F.Selector, F.Selector, F.Animation, F.Source);
            AnimationSet(Interaction(0x24), 13);
            AnimationSet(Interaction(0x25), 9);
            AnimationSet(Interaction(0x26), 3);
            AnimationSet(Interaction(0x27), 10, 8, 9);
            AnimationSet(Interaction(0x28), 6);
            AnimationSet(Interaction(0x29), 13);
            AnimationSet(Interaction(0x2a), 4);
            AnimationSet(Interaction(0x2b), 6);
            AnimationSet(Interaction(0x2c), 5);
            AnimationSet(Interaction(0x2d), 5);
            AnimationSet(Interaction(0x2e), 2);
            AnimationSet(Interaction(0x30), 10, 7, 8, 9);
            AnimationSet(Interaction(0x31), 8);
            AnimationSet(Interaction(0x32), 13);
            AnimationSet(Interaction(0x33), 5);
            AnimationSet(Interaction(0x35), 24);
            AnimationSet(Interaction(0x36), 5);
            AnimationSet(Interaction(0x37), 5);
            AnimationSet(Interaction(0x38), 13);
            AnimationSet(Interaction(0x39), 13);
            AnimationSet(Interaction(0x3b), 10, 7, 9);
            AnimationSet(Interaction(0x3c), 5);
            AnimationSet(Interaction(0x3d), 5);
            AnimationSet(Interaction(0x3e), 10);
            AnimationSet(Interaction(0x3f), 7);
            AnimationSet(Interaction(0x40), 13);
            AnimationSet(Interaction(0x41), 5);
            AnimationSet(Interaction(0xa4), 13);
            AnimationSet(Interaction(0x42), 13);
            AnimationSet(Interaction(0x44), 9);
            AnimationSet(Interaction(0x45), 5);
            AnimationSet(Interaction(0x46), 13);
            AnimationSet(Interaction(0x47), 11);
            AnimationSet(Interaction(0x4b), 3);
            AnimationSet(Interaction(0x4c), 10);
            AnimationSet(Interaction(0x4e), 14);
            AnimationSet(Interaction(0x50), 1);
            AnimationSet(Interaction(0x52), 4);
            AnimationSet(Interaction(0x53), 10, 7, 8, 9);
            AnimationSet(Interaction(0x57), 6);
            AnimationSet(Interaction(0x58), 8);
            AnimationSet(Interaction(0x5d), 1);
            AnimationSet(Interaction(0x67), 1);
            AnimationSet(Interaction(0x68), 1);
            AnimationSet(Interaction(0x69), 3);
            AnimationSet(Interaction(0x6a), 10, 7, 8, 9);
            AnimationSet(Interaction(0x6b), 3);
            AnimationSet(Interaction(0x6c), 8);
            AnimationSet(Interaction(0x6d), 4);
            AnimationSet(Interaction(0x6e), 1);
            AnimationSet(Interaction(0x6f), 2);
            AnimationSet(Interaction(0x70), 13);
            AnimationSet(Interaction(0x71), 1);
            AnimationSet(Interaction(0x72), 5);
            AnimationSet(Interaction(0x76), 4);
            AnimationSet(Interaction(0x80), 13);
            AnimationSet(Interaction(0x81), 11);
            AnimationSet(Interaction(0x82), 10);
            AnimationSet(Interaction(0x83), 1);
            AnimationSet(Interaction(0x84), 2);
            AnimationSet(Interaction(0x59), 1);
            AnimationSet(Interaction(0x87), 5);
            AnimationSet(Interaction(0x89), 9, 8);
            AnimationSet(Interaction(0x8a), 13);
            AnimationSet(Interaction(0x8b), 13);
            AnimationSet(Interaction(0x8c), 2);
            AnimationSet(Interaction(0x8d), 5);
            AnimationSet(Interaction(0x8e), 3);
            AnimationSet(Interaction(0x8f), 13);
            AnimationSet(Interaction(0x92), 4);
            AnimationSet(Interaction(0x93), 3);
            AnimationSet(Interaction(0x95), 9);
            AnimationSet(Interaction(0x96), 13);
            AnimationSet(Interaction(0x97), 1);
            AnimationSet(Interaction(0x9a), 2);
            AnimationSet(Interaction(0x98), 4);
            AnimationSet(Interaction(0x99), 13);
            Row(Interaction(0x9c), ["9c", "00", "data/seasons/interactionAnimations.s"], [0]);
            Row(Interaction(0x9c), ["9c", "01", "data/seasons/interactionAnimations.s"], [1]);
            Row(Interaction(0x9c), ["9c", "02", "data/seasons/interactionAnimations.s"], [new Pose(2, Format.ThroughLoop)]);
            AnimationSet(Interaction(0x9d), 5);
            AnimationSet(Interaction(0xa5), 9);
            AnimationSet(Interaction(0xb1), 13);
            AnimationSet(Interaction(0xb8), 13);
            AnimationSet(Interaction(0xba), 5);
            AnimationSet(Interaction(0xbc), 5);
            AnimationSet(Interaction(0xbd), 5);
            AnimationSet(Interaction(0xbe), 5);
            AnimationSet(Interaction(0xc2), 5);
            AnimationSet(Interaction(0xc8), 13);
            AnimationSet(Interaction(0xc9), 1);
            AnimationSet(Interaction(0xca), 13);
            AnimationSet(Interaction(0xcd), 5);
            Row(Interaction(0xd6), ["d6", "00", "data/seasons/interactionAnimations.s"], [0]);
            Row(Interaction(0xd6), ["d6", "01", "data/seasons/interactionAnimations.s"], [new Pose(1, Format.ThroughLoop)]);
            Row(Interaction(0xd6), ["d6", "02", "data/seasons/interactionAnimations.s"], [2]);
            Row(Interaction(0xd6), ["d6", "03", "data/seasons/interactionAnimations.s"], [new Pose(3, Format.ThroughLoop)]);
            Row(Interaction(0xd6), ["d6", "04", "data/seasons/interactionAnimations.s"], [4]);
            AnimationSet(Interaction(0xd8), 13);
            AnimationSet(Interaction(0xdb), 5);
            AnimationSet(Interaction(0xe1), 1);
            AnimationSet(Interaction(0xe3), 2);
            AnimationSet(Interaction(0xe5), 2);
            AnimationSet(Interaction(0xe6), 3);

            Table("npcs/bubble_visual", "sprite\ttile-base\tpalette\tinverted\tanimations-base64\tsource",
                F.Sprite, F.Tiles, F.Palette, F.Inverted, F.EncodedAnimation, F.Source);
            Row(Interaction(0x8e), [null, "data/seasons/partData.s:PART$32"], [1, 2, new Pose(2, Table: "part32")]);

            Table("npcs/maku_bubble_visual", "sprites\ttile-base\tpalette\tanimations-base64\tsource",
                F.Sprite, F.Tiles, F.Palette, F.EncodedAnimation, F.Source);
            Row(Enemy(0x56), ["spr_maku_tree_2,spr_maku_tree_3", "data/seasons/enemyAnimations.s:enemy56Animations;enemyData.s:$56"], [0, 1]);

            Table("npcs/visuals", "id\tsubid\tsprite\ttile-base\tpalette\tdefault-animation\tappend-sprites\tsource-offset\tsource\tsource-inverted",
                F.Selector, F.Selector, F.Sprite, F.Tiles, F.Palette, F.DefaultAnimation, F.AppendSprites,
                F.HexOffset, F.Source, F.Inverted);
            ActorSet(0x24, 1);
            ActorSet(0x25, 1);
            ActorSet(0x26, 1);
            ActorSet(0x27, 1);
            ActorSet(0x28, 1);
            ActorSet(0x29, 1);
            ActorSet(0x2a, 10);
            ActorSet(0x2b, 1);
            ActorSet(0x2c, 1);
            ActorSet(0x2d, 1);
            ActorSet(0x2e, 1);
            ActorSet(0x30, "spr_subrosian_2", 1);
            ActorSet(0x31, "spr_subrosian_2", 1);
            ActorSet(0x32, "spr_subrosian_2", 1);
            ActorSet(0x33, 1);
            ActorSet(0x35, 8);
            ActorSet(0x36, 1);
            ActorSet(0x37, 1);
            ActorSet(0x38, 1);
            ActorSet(0x39, 1);
            ActorSet(0x3b, 8);
            ActorSet(0x3c, 1);
            ActorSet(0x3d, 1);
            ActorSet(0x3e, 4);
            ActorSet(0x3f, 1);
            ActorSet(0x40, 1);
            ActorSet(0x41, 1);
            ActorSet(0xa4, 1);
            ActorSet(0x42, "spr_subrosian_2", 1);
            ActorSet(0x44, 10);
            ActorSet(0x45, 1);
            ActorSet(0x46, 1);
            ActorSet(0x47, 20);
            ActorSet(0x4b, 3);
            ActorSet(0x4c, 14);
            ActorSet(0x4e, 6);
            ActorSet(0x4e, "spr_din_2", [0x06]);
            ActorSet(0x4e, [0x07, 0x08, 0x09, 0x0a]);
            ActorSet(0x50, 9);
            ActorSet(0x52, 1);
            ActorSet(0x53, "spr_subrosian_2", 1);
            ActorSet(0x57, 1);
            ActorSet(0x58, 1);
            ActorSet(0x5d, [0x06, 0x07, 0x08]);
            ActorSet(0x67, 1);
            ActorSet(0x68, 1);
            ActorSet(0x69, [0x01, 0x02, 0x03]);
            ActorSet(0x6a, "spr_subrosian_2", 3);
            ActorSet(0x6a, [0x03]);
            ActorSet(0x6b, 2);
            ActorSet(0x6c, "spr_subrosian_2", 1);
            ActorSet(0x6d, "spr_subrosian_2", 1);
            ActorSet(0x6e, 1);
            ActorSet(0x6f, 1);
            ActorSet(0x70, 1);
            ActorSet(0x71, [0x00, 0x01]);
            ActorSet(0x72, 1);
            ActorSet(0x76, 3);
            ActorSet(0x80, 1);
            ActorSet(0x81, 15);
            ActorSet(0x82, 1);
            ActorSet(0x83, 1);
            ActorSet(0x59, 2);
            ActorSet(0x84, [0x00, 0x01, 0x03, 0x04, 0x07, 0x08]);
            ActorSet(0x87, "spr_maku_tree_2,spr_maku_tree_3", 1);
            ActorSet(0x89, 1);
            ActorSet(0x8a, 1);
            ActorSet(0x8b, 1);
            ActorSet(0x8c, 1);
            ActorSet(0x8d, 1);
            ActorSet(0x8e, 3);
            ActorSet(0x8f, 1);
            ActorSet(0x92, 4);
            ActorSet(0x93, 1);
            for (byte sub = 0; sub <= 2; sub++)
                Row(new(VisualDomain.UnclampedInteraction, 0x95, sub),
                    ["95", sub.ToString("x2"), "spr_kingmoblin_1", "spr_kingmoblin_2,spr_kingmoblin_3,spr_kingmoblin_4", "data/seasons/interactionData.s:$95"]);
            ActorSet(0x95, [0x03, 0x04, 0x05]);
            ActorSet(0x96, 1);
            ActorSet(0x97, 1);
            ActorSet(0x9a, 2);
            ActorSet(0x98, 1);
            ActorSet(0x99, 1);
            ActorSet(0x9c, 1);
            ActorSet(0x9d, 1);
            ActorSet(0xa5, "spr_din_2", 7);
            ActorSet(0xa5, [0x07]);
            ActorSet(0xa5, "spr_din_2", [0x08]);
            ActorSet(0xb1, 1);
            ActorSet(0xb8, 1);
            ActorSet(0xba, 1);
            ActorSet(0xbc, 1);
            ActorSet(0xbd, 1);
            ActorSet(0xbe, 1);
            ActorSet(0xc2, 1);
            ActorSet(0xc8, "spr_subrosian_2", 1);
            ActorSet(0xc9, 1);
            ActorSet(0xca, 1);
            ActorSet(0xcd, 1);
            ActorSet(0xd6, 1);
            ActorSet(0xd8, 1);
            ActorSet(0xdb, 3);
            ActorSet(0xe1, 2);
            ActorSet(0xe3, 1);
            ActorSet(0xe5, 1);
            ActorSet(0xe6, [0x01, 0x02, 0x03]);
        }

        private void SeasonsObjects()
        {
            Table("objects/common_enemies", "id`tsubid`tsprites`ttile-base`tpalette`tsource-grayscale-inverted`tradius-y`tradius-x`tdamage-quarters`thealth`tanimations-base64`traw-damage",
                F.Selector, F.Selector, F.Sprite, F.Tiles, F.Palette, F.Inverted, F.RadiusY,
                F.RadiusX, F.Damage, F.Health, F.EncodedAnimation, F.RawDamage);
            EnemySet(0x10, 2, 0x00, 0x01, 0x02, 0x03);
            EnemySet(0x51, 1, 0x01, 0x02, 0x03);
            EnemySet(0x2d, 2, 0x00);
            EnemySet(0x16, 8, 0x00);
            EnemySet(0x0a, 4, 0x00);
            LeeverAnimations(0x00, 0x01);
            EnemySet(0x0c, 4, 0x00, 0x01, 0x02);
            EnemySet(0x20, 4, 0x00, 0x01);
            EnemySet(0x22, 4, 0x00, 0x01);
            EnemySet(0x17, 2, 0x00, 0x01, 0x02);
            EnemySet(0x34, [0x00, 0x01], null, [new Pose(0, Format.AtLabel), 1, 2, new Pose(3, Format.AtLabel), 4, 5]);
            EnemySet(0x43, 3, 0x00);
            EnemySet(0x08, 2, 0x00);
            EnemySet(0x0e, 3, 0x00, 0x01, 0x02, 0x03, 0x04, 0x05);
            EnemySet(0x2b, 1, 0x03, 0x04);
            EnemySet(0x28, 2, 0x00);
            EnemySet(0x29, 4, 0x00, 0x01);
            EnemySet(0x14, 2, 0x00);
            EnemySet(0x18, 3, 0x00);
            EnemySet(0x1a, 1, 0x00);
            EnemySet(0x1b, 1, 0x00, 0x01, 0x03);
            EnemySet(0x1d, 1, 0x00);
            EnemySet(0x12, 1, 0x00, 0x01);
            EnemySet(0x15, 1, 0x00);
            EnemySet(0x1c, 6, 0x00, 0x01);
            EnemySet(0x21, 4, 0x00, 0x01);
            EnemySet(0x3c, 6, 0x00);
            EnemySet(0x74, [0x00], "spr_syger_1,spr_syger_2,spr_syger_3", Sequence(6));
            EnemySet(0x75, 3, 0x00, 0x01);
            EnemySet(0x77, [0x00, 0x01], "spr_frypolar_1,spr_frypolar_2", [0]);
            EnemySet(0x7f, [0x00, 0x01, 0x02, 0x03, 0x04], "spr_medusahead_1,spr_medusahead_2,spr_medusahead_3", Sequence(5));
            EnemySet(0x02, [0x00, 0x01, 0x02], "spr_onox_1,spr_onox_2,spr_onox_4", Sequence(6));
            EnemySet(0x05, [0x00, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09], "spr_dragononox_1,spr_dragononox_2", Sequence(16));
            EnemySet(0x06, [0x00, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09], "spr_gleeok_1,spr_gleeok_2", Sequence(5));
            EnemySet(0x76, [0x00, 0x01], "spr_poe_sisters_1,spr_poe_sisters_2", Sequence(6));
            EnemySet(0x7e, [0x00, 0x01], "spr_poe_sisters_1,spr_poe_sisters_2", Sequence(6));
            EnemySet(0x4b, 2, 0x00, 0x01);
            EnemySet(0x7d, [0x00, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06], "spr_manhandla_1,spr_manhandla_2", Sequence(15));
            EnemySet(0x7c, [0x00, 0x01, 0x02], "spr_digdogger_1,spr_digdogger_2,spr_digdogger_3", Sequence(10));
            EnemySet(0x55, 5, 0x00);
            EnemySet(0x52, 2, 0x00, 0x01, 0x02, 0x03);
            EnemySet(0x1e, 7, 0x00);
            EnemySet(0x24, 2, 0x00, 0x01, 0x02, 0x03);
            EnemySet(0x33, 2, 0x00);
            EnemySet(0x37, 1, 0x00);
            EnemySet(0x39, 4, 0x00, 0x01);
            EnemySet(0x38, 1, 0x00);
            EnemySet(0x4a, 4, 0x00, 0x01);
            EnemySet(0x0d, 8, 0x00, 0x01);
            EnemySet(0x40, 5, 0x00, 0x01, 0x02);
            EnemySet(0x49, 4, 0x00, 0x01);
            EnemySet(0x48, 4, 0x00, 0x01);
            EnemySet(0x25, 2, 0x00);
            EnemySet(0x27, 8, 0x00, 0x01);
            EnemySet(0x19, 1, 0x00);
            EnemySet(0x3e, 2, 0x00, 0x01);
            EnemySet(0x4e, 4, 0x00);
            EnemySet(0x4f, 10, 0x00, 0x01, 0x02, 0x03);
            EnemySet(0x53, 2, 0x00, 0x02);
            EnemySet(0x72, [0x00], "spr_omuai_1,spr_omuai_2", Sequence(7));
            EnemySet(0x0f, 5, 0x01, 0x02, 0x03);
            EnemySet(0x73, [0x00], "spr_agahnim_1,spr_agahnim_2,spr_agahnim_3", Sequence(16));
            EnemySet(0x7b, [0x00, 0x01, 0x02, 0x03], "spr_gohma_1,spr_gohma_2,spr_gohma_3", Sequence(18));
            EnemySet(0x46, [0x00, 0x01, 0x02, 0x03], "spr_gohma_2,spr_gohma_3", Sequence(1));
            EnemySet(0x7a, [0x00], "spr_mothula_1,spr_mothula_2,spr_mothula_child", Sequence(9));
            EnemySet(0x47, 8, 0x00);
            EnemySet(0x30, 3, 0x00, 0x01);
            EnemySet(0x3a, 1, 0x00);
            EnemySet(0x45, [0x00, 0x01, 0x02, 0x03, 0x04], null, [new Pose(0, Format.AtLabel), 1, 2, 3, 4, 5, 6, 7, 8, 9]);
            EnemySet(0x35, [0x00, 0x01, 0x02, 0x03], null, [new Pose(0, Format.AtLabel), new Pose(1, Format.AtLabel), 2, 3, new Pose(4, Format.SecondLabel), new Pose(5, Format.SecondLabel), new Pose(6, Format.AtLabel), new Pose(7, Format.AtLabel)]);
            // Facade keeps animating while hidden after its terminal $ff parameter.
            // Retain the native contiguous stream, including its following loop.
            EnemySet(0x71, [0x00, 0x01], null, [0, 1, new Pose(2, Format.ThroughLoop)]);
            EnemySet(0x13, 1, 0x00);
            EnemySet(0x23, 2, 0x00);
            EnemySet(0x4d, 1, 0x00);
            EnemySet(0x2a, 1, 0x02, 0x03);
            EnemySet(0x79, [0x00], "spr_king_dodongo_1,spr_king_dodongo_2,spr_king_dodongo_3,spr_king_dodongo_4,spr_king_dodongo_5", [0, 1, new Pose(2, Format.AtLabel), new Pose(3, Format.AtLabel), 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15]);
            EnemySet(0x54, 9, 0x00);
            EnemySet(0x5f, 1, 0x00);
            EnemySet(0x31, 2, 0x00, 0x01, 0x02, 0x03);
            EnemySet(0x70, 5, 0x00, 0x01);
            EnemySet(0x07, [0x00], "spr_kingmoblin_2,spr_kingmoblin_3,spr_kingmoblin_4,spr_kingmoblin_5", Sequence(6));
            EnemySet(0x78, [0x00, 0x01, 0x02, 0x03], "spr_aquamentus_1,spr_aquamentus_2,spr_aquamentus_3,spr_aquamentus_4,spr_aquamentus_5", Sequence(9));
            EnemySet(0x2c, 2, 0x00, 0x01);
            EnemySet(0x2e, 2, 0x00);
            EnemySet(0x2f, 9, 0x00);

            Table("objects/dungeon_side_platform_visual", "sprite\ttile-base\tpalette\tsource-grayscale-inverted\tanimations-base64\tsource",
                F.Sprite, F.Tiles, F.Palette, F.Inverted, F.EncodedAnimation, F.Source);
            Row(Interaction(0xa1), [null, "data/seasons/interactionAnimations.s:interactiona1Animations"], Sequence(4, encoding: Format.AtLabel));

            Table("objects/dungeon_conveyor_visual", "sprite\ttile-base\tpalette\tsource-grayscale-inverted\tanimations-base64\tsource",
                F.Sprite, F.Tiles, F.Palette, F.Inverted, F.EncodedAnimation, F.Source);
            Row(Interaction(0xa2), [null, "data/seasons/interactionAnimations.s:interactiona2Animations"], Sequence(2));

            Table("objects/dungeon_rites_flame_visual", "sprite\ttile-base\tpalette\tsource-grayscale-inverted\tanimations-base64\tsource",
                F.Sprite, F.Tiles, F.Palette, F.Inverted, F.EncodedAnimation, F.Source);
            Row(Interaction(0xb0, 3), [null, "data/seasons/interactionAnimations.s:interactionb0Animations"], [2]);

            Table("objects/dungeon_cloaked_witch_visual", "sprite\ttile-base\tpalette\tsource-grayscale-inverted\tanimations-base64\tsource",
                F.Sprite, F.Tiles, F.Palette, F.Inverted, F.EncodedAnimation, F.Source);
            Row(Interaction(0xbf), [null, "data/seasons/interactionAnimations.s:interactionbfAnimations"], [0, 1, 2]);

            Table("objects/dungeon_rites_witches_visual", "sprite\ttile-base\tpalette\tsource-grayscale-inverted\tanimations-base64\tsource",
                F.Sprite, F.Tiles, F.Palette, F.Inverted, F.EncodedAnimation, F.Source);
            Row(Interaction(0xb4), ["spr_twinrova_4", "data/seasons/interactionAnimations.s:interactionb4Animations"], [5, 6]);

            Table("objects/dungeon_magnet_spinner_visual", "sprite\ttile-base\tpalette\tsource-grayscale-inverted\tanimations-base64\tsource",
                F.Sprite, F.Tiles, F.Palette, F.Inverted, F.EncodedAnimation, F.Source);
            Row(Interaction(0x7b), [null, "data/seasons/interactionAnimations.s:interaction7bAnimations"], [0]);

            Table("objects/dungeon_magnet_ball_visual", "sprite\ttile-base\tpalette\tsource-grayscale-inverted\tanimations-base64\tsource",
                F.Sprite, F.Tiles, F.Palette, F.Inverted, F.EncodedAnimation, F.Source);
            Row(Interaction(0x64), [null, "data/seasons/interactionAnimations.s:interaction64Animations"], [0]);

            Table("objects/dungeon_slingshot_eye_statue_visual", "sprite\ttile-base\tpalette\tsource-grayscale-inverted\tanimations-base64\tsource",
                F.Sprite, F.Tiles, F.Palette, F.Inverted, F.EncodedAnimation, F.Source);
            Row(Part(0x0d), [null, "data/seasons/partAnimations.s:part0dAnimations"], [0]);

            Table("objects/dungeon_trampoline_visual", "sprite\ttile-base\tpalette\tsource-grayscale-inverted\tanimations-base64\tsource",
                F.Sprite, F.Tiles, F.Palette, F.Inverted, F.EncodedAnimation, F.Source);
            Row(Interaction(0x7c), [null, "data/seasons/interactionAnimations.s:interaction7cAnimations"], [new Pose(0, Format.IgnoreLoop)]);

            Table("objects/maple_egg", "sprite\ttile-base\tpalette\tanimations-base64\tsource",
                F.Sprite, F.Tiles, F.Palette, F.EncodedAnimation, F.Source);
            Row(Interaction(0x17, 0x2f), [null, "data/seasons/interactionData.s:$94;ghastlyDoll.s"], Sequence(4));

            Table("objects/moblin_flag_decoration", "sprite\ttile-base\tpalette\tsource-grayscale-inverted\tanimation\tsource",
                F.Sprite, F.Tiles, F.Palette, F.Inverted, F.Animation, F.Source);
            Row(Interaction(0x71, 0x14), [null, "object_code/seasons/interactions/74.s:@subidC;interaction74SubidData"], [new Pose(6, Table: "interaction74")]);

            Table("objects/octoroks", "id`tsubid`tsprite`ttile-base`tpalette`tradius-y`tradius-x`tdamage-quarters`thealth`tspeed-raw`tcounter-mask`tup-animation`tright-animation`tdown-animation`tleft-animation`traw-damage",
                F.Selector, F.Selector, F.Sprite, F.Tiles, F.Palette, F.RadiusY, F.RadiusX,
                F.Damage, F.Health, F.EffectValue, F.EffectValue, F.Animation, F.Animation, F.Animation,
                F.Animation, F.RawDamage);
            EnemySet(0x09, [0x00, 0x01, 0x02, 0x03], null, [0], [1], [2], [3]);

            Table("objects/part_orb_visual", "sprite\ttile-base\tpalette\tinverted\tanimation-base64\tsource",
                F.Sprite, F.Tiles, F.Palette, F.Inverted, F.EncodedAnimation, F.Source);
            Row(Part(0x03), [null, "data/seasons/partAnimations.s:part03Animations;objectGfxHeaderTable+53"], [0]);

            Table("objects/root_dungeon_essence_visuals", "key\tsprites\ttile-base\tpalette\tsource-grayscale-inverted\tanimations-base64",
                F.Selector, F.Sprite, F.Tiles, F.Palette, F.Inverted, F.EncodedAnimation);
            Row(Interaction(0x17, 0x1e), ["essence-0", null], [2]);
            Row(Interaction(0x17, 0x1f), ["essence-1", null], [2]);
            Row(Interaction(0x17, 0x20), ["essence-2", null], [3]);
            Row(Interaction(0x17, 0x21), ["essence-3", null], [2]);
            Row(Interaction(0x17, 0x22), ["essence-4", null], [2]);
            Row(Interaction(0x17, 0x23), ["essence-5", null], [3]);
            Row(Interaction(0x17, 0x24), ["essence-6", null], [3]);
            Row(Interaction(0x17, 0x25), ["essence-7", null], [2]);
            Row(Interaction(0x7f, 0x01), ["pedestal", null], [0]);
            Row(Interaction(0x47, 0x18), ["glow", null], [new Pose(1, Table: "interaction69")]);
            Row(Interaction(0x4f, 0x03), ["energy-bead", null], [6, 7, 8, 9, 6, 7, 8, 9, 17, 18, 19, 20, 17, 18, 19, 20]);
            Row(Interaction(0x48), ["maku-leaf", null], [0]);
            Row(Interaction(0x81, 0x11), ["leaf-sparkle", null], [new Pose(3, Table: "interaction4a")]);

            Table("objects/stalfos", "id\tsubid\tsprite\ttile-base\tpalette\tradius-y\tradius-x\tdamage-quarters\thealth\tspeed-raw\twalk-animation\tjump-animation",
                F.Selector, F.Selector, F.Sprite, F.Tiles, F.Palette, F.RadiusY, F.RadiusX,
                F.Damage, F.Health, F.EffectValue, F.Animation, F.Animation);
            EnemySet(0x31, [0x00, 0x01, 0x02, 0x03], null, [0], [1]);

            Table("objects/dungeon_frypolar_fire_visual", "sprite\ttile-base\tpalette\tsource-grayscale-inverted\tanimations-base64\tsource",
                F.Sprite, F.Tiles, F.Palette, F.Inverted, F.EncodedAnimation, F.Source);
            Row(Part(0x3d), [null, "data/seasons/partAnimations.s:part3dAnimations"], [0, 1, 2]);

            Table("objects/dungeon_frypolar_ice_visual", "sprite\ttile-base\tpalette\tsource-grayscale-inverted\tanimations-base64\tsource",
                F.Sprite, F.Tiles, F.Palette, F.Inverted, F.EncodedAnimation, F.Source);
            Row(Part(0x3e), [null, "data/seasons/partAnimations.s:part3eAnimations"], [0, 1, 2, 3]);

            Table("objects/dungeon_medusa_beam_visual", "sprite\ttile-base\tpalette\tsource-grayscale-inverted\tanimations-base64\tsource",
                F.Sprite, F.Tiles, F.Palette, F.Inverted, F.EncodedAnimation, F.Source);
            Row(Part(0x44), [null, "data/seasons/partAnimations.s:part44Animations"], [0, 1]);

            Table("objects/dungeon_medusa_stone_visual", "sprite\ttile-base\tpalette\tsource-grayscale-inverted\tanimations-base64\tsource",
                F.Sprite, F.Tiles, F.Palette, F.Inverted, F.EncodedAnimation, F.Source);
            Row(Part(0x45), [null, "data/seasons/partAnimations.s:part45Animations"], [0, 1, 2, 3, 4]);

            Table("objects/dungeon_medusa_projectile_visual", "sprite\ttile-base\tpalette\tsource-grayscale-inverted\tanimations-base64\tsource",
                F.Sprite, F.Tiles, F.Palette, F.Inverted, F.EncodedAnimation, F.Source);
            Row(Part(0x46), [null, "data/seasons/partAnimations.s:part46Animations"], [0]);

            Table("effects/keese_fire", "sprite\ttile-base\tpalette\tframes\tradius\tdamage-quarters\tlink-invincibility\tlink-knockback\tshield-invincibility\tshield-knockback\tshield-sound\tanimation\tsource",
                F.Sprite, F.Tiles, F.Palette, F.EffectValue, F.EffectValue, F.Damage, F.EffectValue,
                F.EffectValue, F.EffectValue, F.EffectValue, F.EffectValue, F.Animation, F.Source);
            Row(Part(0x20), [null, "object_code/common/parts/fire.s:partCode20;collisionEffects.s:LINKDMG_00+LINKDMG_28+ENEMYDMG_34"], [new Pose(0, Format.Full)]);

            Table("effects/spiked_ball", "animation-index\tsprite\ttile-base\tpalette\tradius-y\tradius-x\tdamage-quarters\tanimation\tsource",
                F.Selector, F.Sprite, F.Tiles, F.Palette, F.RadiusY, F.RadiusX, F.Damage, F.Animation, F.Source);
            Row(Part(0x2a), ["0", null, "data/seasons/partAnimations.s:partAnimation573c7"], [new Pose(0, Format.Full | Format.IgnoreLoop)]);
            Row(Part(0x2a), ["1", null, "data/seasons/partAnimations.s:partAnimation573cc"], [new Pose(1, Format.Full | Format.IgnoreLoop)]);

            Table("effects/vire_projectile", "animation-index\tsprite\ttile-base\tpalette\tsource-grayscale-inverted\tanimation\tsource",
                F.Selector, F.Sprite, F.Tiles, F.Palette, F.Inverted, F.Animation, F.Source);
            Row(Part(0x3a), ["0", null, "data/seasons/partAnimations.s:partAnimation57477;part3aAnimations+00"], [new Pose(0, Format.Full | Format.IgnoreLoop)]);
            Row(Part(0x3a), ["1", null, "data/seasons/partAnimations.s:partAnimation57493;part3aAnimations+02"], [new Pose(1, Format.Full | Format.IgnoreLoop)]);

            Table("effects/stalfos_bone", "sprite\ttile-base\tpalette\tradius-y\tradius-x\tdamage-quarters\tspeed-raw\tanimation\tsource",
                F.Sprite, F.Tiles, F.Palette, F.RadiusY, F.RadiusX, F.Damage, F.EffectValue, F.Animation, F.Source);
            Row(Part(0x1c), [null, "object_code/common/parts/stalfosBone.s:partCode1c;data/seasons/partData.s:part1c"], [0]);

            Table("objects/vasu_shop_animations", "interaction-id\tanimation\tencoded-animation",
                F.Selector, F.Selector, F.Animation);
            AnimationSet(Interaction(0x89), 9, 8);
            AnimationSet(Interaction(0xe5), 1);
        }

        private void SeasonsOpening()
        {
            Table("opening/actors", "id\tsubid\tsprite\ttile-base\tpalette\tdefault-animation\tappend-sprites\tsource-offset\tsource\tsource-inverted\tnative-oam-flags",
                F.Selector, F.Selector, F.Sprite, F.Tiles, F.Palette, F.DefaultAnimation, F.AppendSprites,
                F.HexOffset, F.Source, F.Inverted, F.NativeFlags);
            ActorSet(0x4e, 6);
            ActorSet(0x4e, "spr_din_2", [0x06]);
            ActorSet(0x4e, [0x07, 0x08, 0x09, 0x0a]);
            ActorSet(0x4f, "spr_din_crystal", 1);
            ActorSet(0x4f, [0x01, 0x02, 0x03, 0x04, 0x05]);
            ActorSet(0x9d, 1);
            ActorSet(0x9f, 2);
            ActorSet(0xa5, "spr_din_2", 7);
            ActorSet(0xa5, [0x07]);
            ActorSet(0xa5, "spr_din_2", [0x08]);
            Row(Interaction(0x77), ["77", "00", "spr_templefall", "", "data/seasons/interactionData.s:$77"]);
            ActorSet(0x86, 1);
            ActorSet(0x88, 1);
            ActorSet(0x05, 1);
            ActorSet(0x08, 1);
            ActorSet(0x84, 11);
            Row(Part(0x27), ["27", "00", null, "", "data/seasons/partData.s:PART_LIGHTNING"]);

            Table("opening/animations", "id\tindex\tframes\tsource",
                F.Selector, F.Selector, F.Animation, F.Source);
            AnimationSet(Interaction(0x4e), 14);
            AnimationSet(Interaction(0x4f), 25);
            AnimationSet(Interaction(0x9d), 5);
            AnimationSet(Interaction(0x9f), 1);
            AnimationSet(Interaction(0xa5), 9);
            AnimationSet(Interaction(0x77), 2);
            AnimationSet(Interaction(0x86), 1);
            AnimationSet(Interaction(0x88), 2);
            AnimationSet(Interaction(0x05), 1);
            AnimationSet(Interaction(0x08), 1);
            AnimationSet(Interaction(0x84), 5);
            Row(default, ["27", "00", "data/seasons/partAnimations.s:partAnimation574dd"], [new Pose(0, Table: "part27")]);
        }

        private void SeasonsRod()
        {
            Table("objects/magnet_gloves", "poses-base64\tsource", F.EncodedAnimation, F.Source);
            Row(Item(0x08), ["data/itemAnimations.s:ITEM_MAGNET_GLOVES"], Sequence(8, encoding: Format.Full | Format.AtLabel));

            Table("rod/weapon_poses", "index\tanimation\tsource",
                F.Selector, F.Animation, F.Source);
            Row(Item(0x07), ["0", "data/itemAnimations.s:ITEM_ROD_OF_SEASONS/0"], [new Pose(0, Format.Full | Format.AtLabel)]);
            Row(Item(0x07), ["1", "data/itemAnimations.s:ITEM_ROD_OF_SEASONS/1"], [new Pose(1, Format.Full | Format.AtLabel)]);
            Row(Item(0x07), ["2", "data/itemAnimations.s:ITEM_ROD_OF_SEASONS/2"], [new Pose(2, Format.Full | Format.AtLabel)]);
            Row(Item(0x07), ["3", "data/itemAnimations.s:ITEM_ROD_OF_SEASONS/3"], [new Pose(3, Format.Full | Format.AtLabel)]);
            Row(Item(0x07), ["4", "data/itemAnimations.s:ITEM_ROD_OF_SEASONS/4"], [new Pose(4, Format.Full | Format.AtLabel)]);
            Row(Item(0x07), ["5", "data/itemAnimations.s:ITEM_ROD_OF_SEASONS/5"], [new Pose(5, Format.Full | Format.AtLabel)]);
            Row(Item(0x07), ["6", "data/itemAnimations.s:ITEM_ROD_OF_SEASONS/6"], [new Pose(6, Format.Full | Format.AtLabel)]);
            Row(Item(0x07), ["7", "data/itemAnimations.s:ITEM_ROD_OF_SEASONS/7"], [new Pose(7, Format.Full | Format.AtLabel)]);
        }
    }
}
