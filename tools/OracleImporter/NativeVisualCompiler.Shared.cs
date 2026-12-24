using F = Oracles.Importer.VisualField;

namespace Oracles.Importer;

internal static partial class NativeIndexCompiler
{
    private sealed partial class VisualCatalog
    {
        private void Shared()
        {
            SharedCutscenes();
            SharedEffects();
            SharedMetadata();
            SharedObjects();
        }

        private void SharedCutscenes()
        {
            Table("cutscenes/family_npc_animations", "animation\tencoded-data",
                F.Selector, F.EncodedAnimation);
            Row(Interaction(0x28), ["02"], [2]);
            Row(Interaction(0x28), ["03"], [3]);
        }

        private void SharedEffects()
        {
            Table("effects/deku_scrub_projectile", "sprite\ttile-base\tpalette\tradius-y\tradius-x\tdamage-quarters\tanimation",
                F.Sprite, F.Tiles, F.Palette, F.RadiusY, F.RadiusX, F.Damage, F.Animation);
            Row(Part(0x1e), [null], [0]);

            Table("effects/boss_death_explosion", "tile-base\tpalette\tanimation",
                F.Tiles, F.Palette, F.Animation);
            Row(Part(0x04), [], [new Pose(0, Format.BeforeEnd)]);

            Table("effects/boss_shadow", "sprite\ttile-base\tpalette\tanimation-0\tanimation-1\tanimation-2\tanimation-3",
                F.Sprite, F.Tiles, F.Palette, F.StaticOam, F.StaticOam, F.StaticOam, F.StaticOam);
            Row(Part(0x07), [null], [0], [1], [2], [3]);

            Table("effects/enemy_arrow", "sprite`ttile-base`tpalette`tdamage-quarters`tspeed-raw`tup-animation`tright-animation`tdown-animation`tleft-animation`tbounce-animation",
                F.Sprite, F.Tiles, F.Palette, F.Damage, F.EffectValue, F.Animation, F.Animation,
                F.Animation, F.Animation, F.Animation);
            Row(Part(0x1a), [null], [0], [1], [2], [3], [4]);

            Table("effects/enemy_death_puff", "tile-base\tpalette-a\tpalette-b\tnormal-animation\thigh-knockback-animation",
                F.Tiles, F.Palette, F.EffectValue, F.Animation, F.Animation);
            Row(Part(0x02), [], [new Pose(0, Format.BeforeEnd)], [new Pose(1, Format.BeforeEnd)]);

            Table("effects/exclamation_mark", "sprite`ttile-base`tpalette`tanimation`tsource",
                F.Sprite, F.Tiles, F.Palette, F.Animation, F.Source);
            Row(Interaction(0x9f), [null, "data/" + Game + "/interactionData.s:interaction9fSubidData;interactionAnimations.s:interaction9fAnimations"], [0]);

            Table("effects/fall_down_hole", "tile-base\tpalette\tspeed-raw\tanimation",
                F.Tiles, F.Palette, F.EffectValue, F.Animation);
            Row(Interaction(0x0f), [], [0]);

            Table("effects/grass_debris", "interaction-id\tsprite\ttile-base\tpalette\tunderwater-palette\tsound\tanimation",
                F.Selector, F.Sprite, F.Tiles, F.Palette, F.EffectValue, F.EffectValue, F.Animation);
            Row(Interaction(0x00), ["00", null], [0]);
            Row(Interaction(0x01), ["01", null], [0]);

            Table("effects/great_fairy_heart", "sprite\ttile-base\tpalette\tinverted\tanimation\tsource",
                F.Sprite, F.Tiles, F.Palette, F.Inverted, F.Animation, F.Source);
            Row(Part(0x30), [null, "partData.s:PART_GREAT_FAIRY_HEART"], [0]);

            Table("effects/kill_enemy_puff", "tile-base\tpalette\tanimation",
                F.Tiles, F.Palette, F.Animation);
            Row(Interaction(0x08), [], [new Pose(0, Format.BeforeEnd)]);

            Table("effects/knockback_dust", "tile-base\tpalette\tanimation",
                F.Tiles, F.Palette, F.Animation);
            Row(Interaction(0x0f, 0x01), [], [1]);

            Table("effects/moblin_boomerang", "sprites\ttile-base\tpalette\tsource-grayscale-inverted\tanimations-base64",
                F.Sprite, F.Tiles, F.Palette, F.Inverted, F.EncodedAnimation);
            Row(Part(0x21), [null], [0]);

            Table("effects/music_note", "tile-base`tpalette`tduration`tspeed-raw`tleft-angle`tright-angle`tsway`tanimation`tsource",
                F.Tiles, F.Palette, F.EffectValue, F.EffectValue, F.EffectValue, F.EffectValue, F.EffectValue,
                F.Animation, F.Source);
            Row(Interaction(0xa0, 0x01), ["object_code/common/interactions/floatingImage.s:interactionCodea0"], [0]);

            Table("effects/octorok_projectile", "sprite`ttile-base`tpalette`tradius-y`tradius-x`tdamage-quarters`tspeed-raw`tnormal-animation`tbounce-animation",
                F.Sprite, F.Tiles, F.Palette, F.RadiusY, F.RadiusX, F.Damage, F.EffectValue,
                F.Animation, F.Animation);
            Row(Part(0x18), [null], [0], [0]);

            Table("effects/puzzle_puff", "tile-base\tpalette\tanimation",
                F.Tiles, F.Palette, F.Animation);
            Row(Interaction(0x05), [], [0]);

            Table("effects/rock_debris", "interaction-id\tsprite\ttile-base\tpalette\tsound\tanimation",
                F.Selector, F.Sprite, F.Tiles, F.Palette, F.EffectValue, F.Animation);
            Row(Interaction(0x06), ["06", null], [0]);
            Row(Interaction(0x0c), ["0c", null], [0]);

            Table("effects/shovel_debris", "direction\ttile-base\tpalette\tspeed-raw\tinitial-speed-z\tgravity\tanimation\tsource",
                F.Selector, F.Tiles, F.Palette, F.EffectValue, F.EffectValue, F.EffectValue, F.Animation,
                F.Source);
            Row(Interaction(0x0a), ["0", "object_code/common/interactions/breakTileDebris.s:interactionCode0a"], [0]);
            Row(Interaction(0x0a), ["1", "object_code/common/interactions/breakTileDebris.s:interactionCode0a"], [1]);
            Row(Interaction(0x0a), ["2", "object_code/common/interactions/breakTileDebris.s:interactionCode0a"], [2]);
            Row(Interaction(0x0a), ["3", "object_code/common/interactions/breakTileDebris.s:interactionCode0a"], [3]);

            Table("effects/side_scroll_bubble", "tile-base`tpalette`tspeed-raw`tturn-counter`tinitial-turns`tturns`tanimation`tsource",
                F.Tiles, F.Palette, F.EffectValue, F.EffectValue, F.EffectValue, F.EffectValue, F.Animation,
                F.Source);
            Row(Interaction(0x91), ["object_code/common/interactions/bubble.s:interactionCode91@subid00"], [0]);

            Table("effects/snow_debris", "tile-base\tpalette\tanimation",
                F.Tiles, F.Palette, F.Animation);
            Row(Interaction(0x09), [], [0]);

            Table("effects/volcano_rock", "sprite\ttile-base\tpalette\tradius\tdamage-quarters\tanimations-base64\tsource",
                F.Sprite, F.Tiles, F.Palette, F.EffectValue, F.EffectValue, F.EncodedAnimation, F.Source);
            Row(Part(0x11, 0x01), [null, "volcanoRock.s:volcanoRock_subid1"], Sequence(4));
        }

        private void SharedMetadata()
        {
            Table("metadata/biggoron_sword_animations", "animation\tsprite\ttile-base\toam-flags\tsource-offset\tcollision\tradius-y\tradius-x\tdamage\thealth\tsound\tframes\tsource",
                F.Selector, F.Sprite, F.HexTiles, F.HexPalette, F.SwordOffset, F.ItemCollision, F.RadiusY,
                F.RadiusX, F.RawDamage, F.HexHealth, F.SwordSound, F.Animation, F.Source);
            Row(Item(0x0c), ["0", "spr_swords", "data/itemAnimations.s:itemAnimation1e7ad;data/" + Game + "/itemAttributes.s:ITEM_BIGGORON_SWORD;data/" + Game + "/uncmpGfxHeaders.s:uncmpGfxHeader1b"], [new Pose(0, Format.Full | Format.AtLabel)]);
            Row(Item(0x0c, 0x01), ["1", "spr_swords", "data/itemAnimations.s:itemAnimation1e7b0;data/" + Game + "/itemAttributes.s:ITEM_BIGGORON_SWORD;data/" + Game + "/uncmpGfxHeaders.s:uncmpGfxHeader1b"], [new Pose(1, Format.Full | Format.AtLabel)]);
            Row(Item(0x0c, 0x02), ["2", "spr_swords", "data/itemAnimations.s:itemAnimation1e7b3;data/" + Game + "/itemAttributes.s:ITEM_BIGGORON_SWORD;data/" + Game + "/uncmpGfxHeaders.s:uncmpGfxHeader1b"], [new Pose(2, Format.Full | Format.AtLabel)]);
            Row(Item(0x0c, 0x03), ["3", "spr_swords", "data/itemAnimations.s:itemAnimation1e7b6;data/" + Game + "/itemAttributes.s:ITEM_BIGGORON_SWORD;data/" + Game + "/uncmpGfxHeaders.s:uncmpGfxHeader1b"], [new Pose(3, Format.Full | Format.AtLabel)]);
            Row(Item(0x0c, 0x04), ["4", "spr_swords", "data/itemAnimations.s:itemAnimation1e7b9;data/" + Game + "/itemAttributes.s:ITEM_BIGGORON_SWORD;data/" + Game + "/uncmpGfxHeaders.s:uncmpGfxHeader1b"], [new Pose(4, Format.Full | Format.AtLabel)]);
            Row(Item(0x0c, 0x05), ["5", "spr_swords", "data/itemAnimations.s:itemAnimation1e7bc;data/" + Game + "/itemAttributes.s:ITEM_BIGGORON_SWORD;data/" + Game + "/uncmpGfxHeaders.s:uncmpGfxHeader1b"], [new Pose(5, Format.Full | Format.AtLabel)]);
            Row(Item(0x0c, 0x06), ["6", "spr_swords", "data/itemAnimations.s:itemAnimation1e7bf;data/" + Game + "/itemAttributes.s:ITEM_BIGGORON_SWORD;data/" + Game + "/uncmpGfxHeaders.s:uncmpGfxHeader1b"], [new Pose(6, Format.Full | Format.AtLabel)]);
            Row(Item(0x0c, 0x07), ["7", "spr_swords", "data/itemAnimations.s:itemAnimation1e7c2;data/" + Game + "/itemAttributes.s:ITEM_BIGGORON_SWORD;data/" + Game + "/uncmpGfxHeaders.s:uncmpGfxHeader1b"], [new Pose(7, Format.Full | Format.AtLabel)]);

            Table("metadata/bombchu_animations", "animation\tsprite\ttile-base\toam-flags\tcollision\tradius-y\tradius-x\tdamage\thealth\tframes\tsource",
                F.Selector, F.Sprite, F.HexTiles, F.HexPalette, F.ItemCollision, F.RadiusY, F.RadiusX,
                F.RawDamage, F.HexHealth, F.Animation, F.Source);
            Row(Item(0x0d), ["0", "spr_common_sprites", "data/itemAnimations.s:itemAnimation1e7d3;data/" + Game + "/itemAttributes.s:ITEM_BOMBCHUS;data/" + Game + "/gfxHeaders.s:GFXH_COMMON_SPRITES"], [new Pose(0, Format.Full | Format.IgnoreLoop)]);
            Row(Item(0x0d, 0x01), ["1", "spr_common_sprites", "data/itemAnimations.s:itemAnimation1e7db;data/" + Game + "/itemAttributes.s:ITEM_BOMBCHUS;data/" + Game + "/gfxHeaders.s:GFXH_COMMON_SPRITES"], [new Pose(1, Format.Full | Format.IgnoreLoop)]);
            Row(Item(0x0d, 0x02), ["2", "spr_common_sprites", "data/itemAnimations.s:itemAnimation1e7e3;data/" + Game + "/itemAttributes.s:ITEM_BOMBCHUS;data/" + Game + "/gfxHeaders.s:GFXH_COMMON_SPRITES"], [new Pose(2, Format.Full | Format.IgnoreLoop)]);
            Row(Item(0x0d, 0x03), ["3", "spr_common_sprites", "data/itemAnimations.s:itemAnimation1e7eb;data/" + Game + "/itemAttributes.s:ITEM_BOMBCHUS;data/" + Game + "/gfxHeaders.s:GFXH_COMMON_SPRITES"], [new Pose(3, Format.Full | Format.IgnoreLoop)]);
            Row(Item(0x0d, 0x04), ["4", "spr_common_sprites", "data/itemAnimations.s:itemAnimation1e7f3;data/" + Game + "/itemAttributes.s:ITEM_BOMBCHUS;data/" + Game + "/gfxHeaders.s:GFXH_COMMON_SPRITES"], [new Pose(4, Format.Full | Format.IgnoreLoop)]);
            Row(Item(0x0d, 0x05), ["5", "spr_common_sprites", "data/itemAnimations.s:itemAnimation1e7fb;data/" + Game + "/itemAttributes.s:ITEM_BOMBCHUS;data/" + Game + "/gfxHeaders.s:GFXH_COMMON_SPRITES"], [new Pose(5, Format.Full | Format.IgnoreLoop)]);
            Row(Item(0x0d, 0x06), ["6", "spr_common_sprites", "data/itemAnimations.s:itemAnimation1e803;data/" + Game + "/itemAttributes.s:ITEM_BOMBCHUS;data/" + Game + "/gfxHeaders.s:GFXH_COMMON_SPRITES"], [new Pose(6, Format.Full)]);

            Table("metadata/gasha_nut", "sprite\ttile-base\tpalette\tanimation",
                F.Sprite, F.Tiles, F.Palette, F.Animation);
            Row(Interaction(0xb6, 0x0a), [null], [3]);

            Table("metadata/gasha_rewards", "type\ttreasure-id\tparameter\ttext-id\tsprite\ttile-base\tpalette\tanimation",
                F.Selector, F.GashaTreasure, F.GashaParameter, F.GashaText, F.Sprite, F.Tiles, F.Palette,
                F.Animation);
            Row(Interaction(0xb6), ["0", null], [2]);
            Row(Interaction(0xb6, 0x01), ["1", null], [0]);
            Row(Interaction(0xb6, 0x02), ["2", null], [0]);
            Row(Interaction(0xb6, 0x03), ["3", null], [0]);
            Row(Interaction(0xb6, 0x04), ["4", null], [0]);
            Row(Interaction(0xb6, 0x05), ["5", null], [0]);
            Row(Interaction(0xb6, 0x06), ["6", null], [3]);
            Row(Interaction(0xb6, 0x07), ["7", null], [3]);
            Row(Interaction(0xb6, 0x08), ["8", null], [0]);
            Row(Interaction(0xb6, 0x09), ["9", null], [0]);
        }

        private void SharedObjects()
        {
            Table("objects/dungeon_disappearing_platform_visual", "sprite\ttile-base\tpalette\tsource-grayscale-inverted\tanimations-base64\tsource",
                F.Sprite, F.Tiles, F.Palette, F.Inverted, F.EncodedAnimation, F.Source);
            Row(Interaction(0xa3), [null, $"data/{(_ages ? "ages" : "seasons")}/interactionAnimations.s:interactiona3Animations"], [0]);

            Table("objects/crows", "id\tsubid\tsprite\ttile-base\tpalette\tradius-y\tradius-x\tdamage-quarters\thealth\tspeed-raw\tperched-right\tperched-left\tflight-right\tflight-left",
                F.Selector, F.Selector, F.Sprite, F.Tiles, F.Palette, F.RadiusY, F.RadiusX,
                F.Damage, F.Health, F.EffectValue, F.Animation, F.Animation, F.Animation, F.Animation);
            const Format crowPose = Format.Full | Format.IgnoreLoop;
            foreach (byte crowId in new byte[] { 0x41, 0x4c })
                EnemySet(crowId, [0x00, 0x01], null,
                    [new Pose(0, crowPose)], [new Pose(1, crowPose)],
                    [new Pose(2, crowPose)], [new Pose(3, crowPose)]);

            Table("objects/business_scrub", "sprite\ttile-base\tpalette\tinverted",
                F.Sprite, F.Tiles, F.Palette, F.Inverted);
            Row(Interaction(0xce), [null]);

            Table("objects/business_scrub_animations", "animation\tencoded-animation",
                F.Selector, F.Animation);
            for (int i = 0; i < 5; i++)
                Row(Interaction(0xce), [i.ToString("x2")], [i]);

            Table("objects/dungeon_roller_visual", "sprite\ttile-base\tpalette\tsource-grayscale-inverted\tanimations-base64\tsource",
                F.Sprite, F.Tiles, F.Palette, F.Inverted, F.EncodedAnimation, F.Source);
            Row(Interaction(0x7a), [null, "data/" + Game + "/interactionAnimations.s:interaction7aAnimations"], Sequence(6));

            Table("objects/dungeon_spinner_visual", "sprite`ttile-base`tpalette`tsource-grayscale-inverted`tanimations-base64`tsource",
                F.Sprite, F.Tiles, F.Palette, F.Inverted, F.EncodedAnimation, F.Source);
            Row(Interaction(0x7d), [null, "data/" + Game + "/interactionData.s:interaction7dSubidData;interactionAnimations.s:interaction7dAnimations"], Sequence(4));

            Table("objects/keese", "id\tsubid\tsprite\ttile-base\tpalette\tradius-y\tradius-x\tdamage-quarters\thealth\tidle-animation\tfly-animation\traw-damage",
                F.Selector, F.Selector, F.Sprite, F.Tiles, F.Palette, F.RadiusY, F.RadiusX,
                F.Damage, F.Health, F.Animation, F.Animation, F.RawDamage);
            Row(Enemy(0x32), ["32", "00", null], [0], [1]);
            Row(Enemy(0x32), ["32", "01", null], [0], [1]);

            Table("objects/maple_visual", "sprite\ttile-base\tpalette\tanimations-base64\tsource",
                F.Sprite, F.Tiles, F.Palette, F.EncodedAnimation, F.Source);
            Row(default, ["spr_maple", "specialObjectAnimationData.s:specialObject0e"], Sequence(32, table: "specialObject0e"));

            Table("objects/minecart_visual", "sprite\ttile-base\tpalette\tsource-grayscale-inverted\tanimations-base64\tsource",
                F.Sprite, F.Tiles, F.Palette, F.Inverted, F.EncodedAnimation, F.Source);
            Row(Interaction(0x16), [null, "data/" + Game + "/interactionAnimations.s:interaction16Animations;specialObjectAnimationData.s:specialObject0aAnimationDataPointers"], [0, 1, new Pose(0, Table: "specialObject0a"), new Pose(1, Table: "specialObject0a")]);
        }
    }
}
