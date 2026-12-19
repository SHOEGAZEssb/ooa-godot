using F = Oracles.Importer.VisualField;

namespace Oracles.Importer;

internal static partial class NativeIndexCompiler
{
    private sealed partial class VisualCatalog
    {
        private void Ages()
        {
            AgesCutscenes();
            AgesEffects();
            AgesMetadata();
            AgesNpcs();
            AgesObjects();
            AgesWorld();
        }

        private void AgesCutscenes()
        {
            Table("cutscenes/black_tower_confrontation_animations", "id\tindex\tanimation\tsource",
                F.Selector, F.Selector, F.Animation, F.Source);
            AnimationSet(Interaction(0x37), 13);
            AnimationSet(Interaction(0x4d), 11);
            AnimationSet(Interaction(0x5e), 5);

            Table("cutscenes/black_tower_confrontation_visuals", "id\tsubid\tsprite\textra-sprite\ttile-base\tpalette\tdefault-animation\tsource",
                F.Selector, F.Selector, F.Sprite, F.ExtraSprites, F.Tiles, F.Palette, F.DefaultAnimation,
                F.Source);
            Row(Interaction(0x37, 0x0c), ["37", "0c", null, "spr_ralph_2", "data/ages/interactionData.s"]);
            Row(Interaction(0x4d, 0x05), ["4d", "05", null, "-", "data/ages/interactionData.s"]);
            Row(Interaction(0x5e), ["5e", "00", null, "-", "data/ages/interactionData.s"]);

            Table("cutscenes/black_tower_ending_animations", "id\tindex\tanimation\tsource",
                F.Selector, F.Selector, F.Animation, F.Source);
            AnimationSet(Interaction(0x4d), 11);
            AnimationSet(Interaction(0x57), 8);
            AnimationSet(Interaction(0x88), 3);
            AnimationSet(Interaction(0x31), 10);
            AnimationSet(Interaction(0x6b), 6);
            AnimationSet(Interaction(0x40), 4);
            AnimationSet(Interaction(0x3c), 11);
            AnimationSet(Interaction(0x3a), 14);
            AnimationSet(Interaction(0x43), 4);
            AnimationSet(Interaction(0x4b), 10);
            AnimationSet(Interaction(0x4c), 4);
            AnimationSet(Interaction(0x5d), 1);
            AnimationSet(Interaction(0xaa), 6);
            AnimationSet(Interaction(0xad), 8);
            AnimationSet(Interaction(0xb7), 2);
            AnimationSet(Interaction(0xc1), 1);
            AnimationSet(Interaction(0x84), 1);
            AnimationSet(Interaction(0xb9), 16);
            AnimationSet(Interaction(0xdf), 6);
            AnimationSet(Interaction(0x3f), 4);
            AnimationSet(Interaction(0xc0), 4);
            AnimationSet(Interaction(0x4a), 4);
            AnimationSet(Interaction(0xcf), 3);
            AnimationSet(Interaction(0xd4), 3);
            AnimationSet(Interaction(0xbc), 5);
            AnimationSet(Interaction(0xb0), 2);
            AnimationSet(Interaction(0x36), 8);
            AnimationSet(Interaction(0x37), 8);
            AnimationSet(Interaction(0x9f), 1);

            Table("cutscenes/black_tower_ending_visuals", "id\tsubid\tsprite\ttile-base\tpalette\tanimation\textra-sprite\tnative-flags\tsource",
                F.Selector, F.Selector, F.Sprite, F.Tiles, F.Palette, F.Animation, F.ExtraSprites,
                F.NativeFlags, F.Source);
            ActorSet(0x4d, [0x01, 0x02]);
            ActorSet(0x57, [0x01, 0x02]);
            ActorSet(0x88, [0x02]);
            ActorSet(0x31, [0x09, 0x02]);
            ActorSet(0x6b, [0x0e, 0x10]);
            ActorSet(0x40, [0x08]);
            ActorSet(0x3c, [0x0c, 0x00]);
            ActorSet(0x3a, [0x0b]);
            ActorSet(0x43, [0x05]);
            ActorSet(0x4b, "spr_vasu_snake_deadbunny", [0x03, 0x04, 0x05, 0x00]);
            ActorSet(0x4c, [0x01, 0x02, 0x03]);
            ActorSet(0x5d, [0x01]);
            ActorSet(0x31, [0x03]);
            ActorSet(0xaa, 1);
            ActorSet(0xad, [0x01, 0x02]);
            ActorSet(0xb7, 2);
            ActorSet(0xc1, 1);
            ActorSet(0x84, [0x09]);
            ActorSet(0xaa, [0x01]);
            ActorSet(0x6b, [0x03, 0x12]);
            ActorSet(0xb9, 8);
            ActorSet(0xdf, "spr_nayru_2", 1);
            ActorSet(0xdf, "spr_ralph_2", [0x01]);
            ActorSet(0x3c, [0x08, 0x09]);
            ActorSet(0x3f, [0x03]);
            ActorSet(0xc0, 1);
            Row(Interaction(0x4a, 0x09), ["4a", "09", "spr_triforce_sparkle_vineseed_bookofseals", "-", "data/ages/interactionData.s"], [0]);
            Row(Interaction(0x4a, 0x0a), ["4a", "0a", "spr_triforce_sparkle_vineseed_bookofseals", "-", "data/ages/interactionData.s"], [3]);
            Row(Interaction(0xcf), ["cf", "00", "spr_credits_sprites_2", "-", "data/ages/interactionData.s"], [0]);
            Row(Interaction(0xcf, 0x01), ["cf", "01", "spr_credits_sprites_2", "-", "data/ages/interactionData.s"], [1]);
            Row(Interaction(0xcf, 0x02), ["cf", "02", "spr_credits_sprites_2", "-", "data/ages/interactionData.s"], [2]);
            ActorSet(0xd4, 3);
            ActorSet(0x31, [0x08, 0x0a]);
            ActorSet(0x3c, [0x0f]);
            ActorSet(0xad, [0x09, 0x00]);
            ActorSet(0xbc, "spr_twinrova_2,spr_twinrova_3,spr_zelda_2", 4);
            ActorSet(0xb0, [0x02, 0x03]);
            ActorSet(0x36, "spr_nayru_2", [0x12, 0x11]);
            ActorSet(0x37, "spr_ralph_2", [0x0f]);
            ActorSet(0xaa, [0x02]);
            ActorSet(0x4d, [0x09]);
            ActorSet(0x3a, [0x0e]);
            ActorSet(0x43, [0x07]);
            ActorSet(0x9f, [0x01]);
            ActorSet(0x6b, [0x16]);

            Table("cutscenes/black_tower_escape_animations", "id\tindex\tanimation\tsource",
                F.Selector, F.Selector, F.Animation, F.Source);
            Row(Interaction(0x2c), ["2c", "0", "data/ages/interactionAnimations.s"], [0]);
            Row(Interaction(0x2c), ["2c", "1", "data/ages/interactionAnimations.s"], [1]);

            Table("cutscenes/black_tower_escape_visuals", "id\tsubid\tsprite\ttile-base\tpalette\tanimation\tsource",
                F.Selector, F.Selector, F.Sprite, F.Tiles, F.Palette, F.Animation, F.Source);
            Row(Interaction(0x2c), ["2c", "00", null, "data/ages/interactionData.s"], [0]);

            Table("cutscenes/black_tower_possession_animations", "id\tindex\tanimation\tsource",
                F.Selector, F.Selector, F.Animation, F.Source);
            AnimationSet(Interaction(0x4d), 11);
            AnimationSet(Interaction(0x3e), 1);

            Table("cutscenes/black_tower_possession_visuals", "id\tsubid\tsprite\ttile-base\tpalette\tdefault-animation\tsource",
                F.Selector, F.Selector, F.Sprite, F.Tiles, F.Palette, F.DefaultAnimation, F.Source);
            Row(Interaction(0x4d, 0x06), ["4d", "06", null, "data/ages/interactionData.s"]);
            Row(Interaction(0x4d, 0x07), ["4d", "07", null, "data/ages/interactionData.s"]);
            Row(Interaction(0x3e, 0x01), ["3e", "01", null, "data/ages/interactionData.s"]);
            Row(Interaction(0x3e, 0x02), ["3e", "02", null, "data/ages/interactionData.s"]);

            Table("cutscenes/black_tower_seed_visuals", "id\tsubid\tsprite\ttile-base\tpalette\tanimation\tsource-offset\tsource",
                F.Selector, F.Selector, F.Sprite, F.Tiles, F.Palette, F.Animation, F.HexOffset,
                F.Source);
            Row(Interaction(0xd7), ["d7", "00", null, "data/ages/interactionData.s;data/ages/objectGfxHeaders.s"], [13]);
            Row(Interaction(0xd7, 0x01), ["d7", "01", null, "data/ages/interactionData.s;data/ages/objectGfxHeaders.s"], [3]);
            Row(Interaction(0xd7, 0x02), ["d7", "02", null, "data/ages/interactionData.s;data/ages/objectGfxHeaders.s"], [2]);
            Row(Interaction(0xd7, 0x03), ["d7", "03", null, "data/ages/interactionData.s;data/ages/objectGfxHeaders.s"], [2]);
            Row(Interaction(0xd7, 0x04), ["d7", "04", null, "data/ages/interactionData.s;data/ages/objectGfxHeaders.s"], [2]);
            Row(Interaction(0xd7, 0x05), ["d7", "05", null, "data/ages/interactionData.s;data/ages/objectGfxHeaders.s"], [2]);
            Row(Interaction(0xd7, 0x06), ["d7", "06", null, "data/ages/interactionData.s;data/ages/objectGfxHeaders.s"], [2]);
            Row(Interaction(0xd7, 0x07), ["d7", "07", null, "data/ages/interactionData.s;data/ages/objectGfxHeaders.s"], [3]);
            Row(Interaction(0xd7, 0x08), ["d7", "08", null, "data/ages/interactionData.s;data/ages/objectGfxHeaders.s"], [3]);
            Row(Interaction(0x84, 0x03), ["84", "03", null, "data/ages/interactionData.s;data/ages/objectGfxHeaders.s"], [1]);
            Row(Interaction(0x84, 0x04), ["84", "04", null, "data/ages/interactionData.s;data/ages/objectGfxHeaders.s"], [0]);

            Table("cutscenes/bomb_upgrade_fairy_visuals", "name`tid`tsubid`tsprite`ttile-base`tpalette`tanimation`tsource-offset`tsource-grayscale-inverted",
                F.Selector, F.Selector, F.Selector, F.Sprite, F.Tiles, F.Palette, F.Animation,
                F.SheetOffset, F.Inverted);
            Row(Interaction(0x83, 0x01), ["bomb", "83", "01", null], [1]);
            Row(Interaction(0x83, 0x02), ["silver", "83", "02", null], [1]);
            Row(Interaction(0x84, 0x0e), ["sparkle", "84", "0e", null], [0]);
            Row(Interaction(0x05, 0x02), ["puff", "05", "02", null], [0]);
            Row(Interaction(0x08), ["debris", "08", "00", null], [0]);

            Table("cutscenes/companion_forest_exclamation", "sprite\ttile-base\tpalette\tanimation-base64\tsource",
                F.Sprite, F.Tiles, F.Palette, F.EncodedAnimation, F.Source);
            Row(Interaction(0x9f), [null, "companionScript_makeExclamationMark/exclamationMark.s:9f"], [0]);

            Table("cutscenes/companion_forest_flute", "sprite\ttile-base\tanimation-base64\tsource",
                F.Sprite, F.Tiles, F.EncodedAnimation, F.Source);
            Row(Interaction(0x38, 0x49), [null, "companionScripts.s:companionScript_subid0a_state2/interactionData.s:71"], [new Pose(0, Table: "interaction71")]);

            Table("cutscenes/defeated_moblin_visuals", "subid\tsprite\ttile-base\tpalette\tdefault-animation\tanimations-base64",
                F.Selector, F.Sprite, F.Tiles, F.Palette, F.DefaultAnimation, F.EncodedAnimation);
            Row(Interaction(0x72), ["0", null], Sequence(8));
            Row(Interaction(0x72, 0x01), ["1", null], Sequence(8));
            Row(Interaction(0x72, 0x02), ["2", null], Sequence(8));

            Table("cutscenes/family_child_animations", "animation\tencoded-data",
                F.Selector, F.EncodedAnimation);
            for (int i = 0; i < 24; i++)
                Row(Interaction(0x35), [i.ToString("x2")], [i]);
            Row(default, ["18"], Array.Empty<Pose>());

            Table("cutscenes/farore_visuals", "id\tsubid\tsprite\ttile-base\tpalette\tanimation\tsource-offset\tsource",
                F.Selector, F.Selector, F.Sprite, F.Tiles, F.Palette, F.Animation, F.HexOffset,
                F.Source);
            Row(Interaction(0x11, 0x01), ["11", "01", null, "data/ages/interactionData.s;data/ages/objectGfxHeaders.s"], [3]);
            Row(Interaction(0x84), ["84", "00", null, "data/ages/interactionData.s;data/ages/objectGfxHeaders.s"], [1]);
            Row(Interaction(0x84, 0x0c), ["84", "0c", null, "data/ages/interactionData.s;data/ages/objectGfxHeaders.s"], [0]);

            Table("cutscenes/goron_cave_effects", "id\tsubid\tsprite\ttile-base\tpalette\tanimation",
                F.Selector, F.Selector, F.Sprite, F.HexTiles, F.HexPalette, F.Animation);
            Row(Interaction(0x56), ["49", "01", null], [new Pose(1, Format.Full | Format.Tail, "part49")]);
            Row(Interaction(0x56), ["56", "00", null], [0]);
            Row(Interaction(0x9f), ["9f", "00", null], [0]);
            Row(Interaction(0x92, 0x01), ["92", "01", null], [0]);
            Row(Interaction(0x92, 0x02), ["92", "02", null], [1]);
            Row(Interaction(0x92, 0x03), ["92", "03", null], [2]);

            Table("cutscenes/harp_of_ages_visuals", "key\tid\tsubid\tsprite\textra-sprite\ttile-base\tpalette\tsource-offset\tanimation-0\tanimation-2\tanimation-7",
                F.Selector, F.Selector, F.Selector, F.Sprite, F.ExtraSprites, F.Tiles, F.Palette,
                F.HexOffset, F.Animation, F.Animation, F.Animation);
            Row(Interaction(0x36, 0x07), ["Nayru", "36", "07", null, "spr_nayru_2"], Array.Empty<Pose>(), [2], [7]);
            Row(Interaction(0x84, 0x0c), ["Sparkle", "84", "0c", null, ""], [0], Array.Empty<Pose>(), Array.Empty<Pose>());

            Table("cutscenes/maku_seed_animations", "id\tindex\tanimation\tsource",
                F.Selector, F.Selector, F.Animation, F.Source);
            AnimationSet(Interaction(0x87), 5);
            AnimationSet(Interaction(0xa6), 1);
            AnimationSet(Interaction(0x84), 1);
            AnimationSet(Interaction(0x8d), 4);
            AnimationSet(Interaction(0x93), 4);
            AnimationSet(Interaction(0x3c), 4);
            AnimationSet(Interaction(0x3a), 14);
            AnimationSet(Interaction(0x43), 1);
            AnimationSet(Interaction(0xad), 9);
            AnimationSet(Interaction(0x31), 4);

            Table("cutscenes/maku_seed_visuals", "id\tsubid\tsprites\ttile-base\tpalette\tanimation\tsource-offset\tsource",
                F.Selector, F.Selector, F.Sprite, F.Tiles, F.Palette, F.Animation, F.HexOffset,
                F.Source);
            Row(Interaction(0x87, 0x06), ["87", "06", "spr_makuadultsprites_1,spr_makuadultsprites_2", "data/ages/interactionData.s;data/ages/objectGfxHeaders.s"], [0]);
            Row(Interaction(0xa6), ["a6", "00", null, "data/ages/interactionData.s;data/ages/objectGfxHeaders.s"], [0]);
            Row(Interaction(0x84, 0x0f), ["84", "0f", null, "data/ages/interactionData.s;data/ages/objectGfxHeaders.s"], [0]);
            Row(Interaction(0x8d, 0x02), ["8d", "02", null, "data/ages/interactionData.s;data/ages/objectGfxHeaders.s"], [2]);
            Row(Interaction(0x93, 0x02), ["93", "02", "spr_twinrova_1,spr_twinrova_2,spr_twinrova_3", "data/ages/interactionData.s;data/ages/objectGfxHeaders.s"], [2]);
            Row(Interaction(0x93, 0x03), ["93", "03", "spr_twinrova_1,spr_twinrova_2,spr_twinrova_3", "data/ages/interactionData.s;data/ages/objectGfxHeaders.s"], [2]);
            Row(Interaction(0x93, 0x04), ["93", "04", "spr_twinrova_1,spr_twinrova_2,spr_twinrova_3", "data/ages/interactionData.s;data/ages/objectGfxHeaders.s"], [2]);
            Row(Interaction(0x93, 0x05), ["93", "05", "spr_twinrova_1,spr_twinrova_2,spr_twinrova_3", "data/ages/interactionData.s;data/ages/objectGfxHeaders.s"], [2]);
            Row(Interaction(0x93, 0x06), ["93", "06", "spr_twinrova_1,spr_twinrova_2,spr_twinrova_3", "data/ages/interactionData.s;data/ages/objectGfxHeaders.s"], [2]);
            Row(Interaction(0x93, 0x07), ["93", "07", "spr_twinrova_1,spr_twinrova_2,spr_twinrova_3", "data/ages/interactionData.s;data/ages/objectGfxHeaders.s"], [2]);
            Row(Interaction(0x3c, 0x0a), ["3c", "0a", null, "data/ages/interactionData.s;data/ages/objectGfxHeaders.s"], [2]);
            Row(Interaction(0x3a, 0x0a), ["3a", "0a", null, "data/ages/interactionData.s;data/ages/objectGfxHeaders.s"], [2]);
            Row(Interaction(0x43, 0x04), ["43", "04", null, "data/ages/interactionData.s;data/ages/objectGfxHeaders.s"], [4]);
            Row(Interaction(0xad, 0x05), ["ad", "05", "spr_zelda_1,spr_zelda_2", "data/ages/interactionData.s;data/ages/objectGfxHeaders.s"], [2]);
            Row(Interaction(0x31, 0x06), ["31", "06", null, "data/ages/interactionData.s;data/ages/objectGfxHeaders.s"], [6]);

            Table("cutscenes/maku_tree_flower", "sprite\ttile-base\tpalette\tanimation0\tanimation1\tanimation3",
                F.Sprite, F.Tiles, F.Palette, F.Animation, F.Animation, F.Animation);
            Row(Interaction(0x86), [null], [0], [1], [3]);

            Table("cutscenes/nayru_rescue_animations", "id\tindex\tanimation\tsource",
                F.Selector, F.Selector, F.Animation, F.Source);
            AnimationSet(Interaction(0x36), 8);
            AnimationSet(Interaction(0x37), 12);
            AnimationSet(Interaction(0x5e), 21);
            AnimationSet(Interaction(0x87), 5);
            AnimationSet(Interaction(0x8d), 4);
            AnimationSet(Interaction(0x3c), 4);
            AnimationSet(Interaction(0x3d), 4);
            AnimationSet(Interaction(0x39), 9);
            AnimationSet(Interaction(0x93), 4);
            AnimationSet(Interaction(0x63), 11);

            Table("cutscenes/nayru_rescue_visuals", "id\tsubid\tsprites\ttile-base\tpalette\tanimation\tsource",
                F.Selector, F.Selector, F.Sprite, F.Tiles, F.Palette, F.Animation, F.Source);
            Row(Interaction(0x36, 0x02), ["36", "02", "spr_nayru_1,spr_nayru_2", "data/ages/interactionData.s"], [2]);
            Row(Interaction(0x36, 0x03), ["36", "03", "spr_nayru_1,spr_nayru_2", "data/ages/interactionData.s"], [2]);
            Row(Interaction(0x36, 0x04), ["36", "04", "spr_nayru_1,spr_nayru_2", "data/ages/interactionData.s"], [2]);
            Row(Interaction(0x36, 0x05), ["36", "05", "spr_nayru_1,spr_nayru_2", "data/ages/interactionData.s"], [2]);
            Row(Interaction(0x36, 0x06), ["36", "06", "spr_nayru_1,spr_nayru_2", "data/ages/interactionData.s"], [2]);
            Row(Interaction(0x36, 0x08), ["36", "08", "spr_nayru_1,spr_nayru_2", "data/ages/interactionData.s"], [2]);
            Row(Interaction(0x36, 0x10), ["36", "10", "spr_nayru_1,spr_nayru_2", "data/ages/interactionData.s"], [2]);
            Row(Interaction(0x37, 0x04), ["37", "04", "spr_ralph_1,spr_ralph_2", "data/ages/interactionData.s"], [2]);
            Row(Interaction(0x37, 0x05), ["37", "05", "spr_ralph_1,spr_ralph_2", "data/ages/interactionData.s"], [2]);
            Row(Interaction(0x37, 0x06), ["37", "06", "spr_ralph_1,spr_ralph_2", "data/ages/interactionData.s"], [2]);
            Row(Interaction(0x37, 0x07), ["37", "07", "spr_ralph_1,spr_ralph_2", "data/ages/interactionData.s"], [2]);
            Row(Interaction(0x37, 0x08), ["37", "08", "spr_ralph_1,spr_ralph_2", "data/ages/interactionData.s"], [2]);
            Row(Interaction(0x37, 0x0e), ["37", "0e", "spr_ralph_1,spr_ralph_2", "data/ages/interactionData.s"], [2]);
            Row(Interaction(0x5e), ["5e", "00", null, "data/ages/interactionData.s"], [0]);
            Row(Interaction(0x87, 0x03), ["87", "03", "spr_makuadultsprites_1,spr_makuadultsprites_2", "data/ages/interactionData.s"], [0]);
            Row(Interaction(0x87, 0x04), ["87", "04", "spr_makuadultsprites_1,spr_makuadultsprites_2", "data/ages/interactionData.s"], [0]);
            Row(Interaction(0x87, 0x05), ["87", "05", "spr_makuadultsprites_1,spr_makuadultsprites_2", "data/ages/interactionData.s"], [0]);
            Row(Interaction(0x8d), ["8d", "00", null, "data/ages/interactionData.s"], [2]);
            Row(Interaction(0x3c, 0x05), ["3c", "05", null, "data/ages/interactionData.s"], [2]);
            Row(Interaction(0x3d, 0x03), ["3d", "03", null, "data/ages/interactionData.s"], [2]);
            Row(Interaction(0x39, 0x04), ["39", "04", null, "data/ages/interactionData.s"], [0]);
            Row(Interaction(0x39, 0x06), ["39", "06", null, "data/ages/interactionData.s"], [0]);
            Row(Interaction(0x93), ["93", "00", "spr_twinrova_1,spr_twinrova_2,spr_twinrova_3", "data/ages/interactionData.s"], [2]);
            Row(Interaction(0x93, 0x01), ["93", "01", "spr_twinrova_1,spr_twinrova_2,spr_twinrova_3", "data/ages/interactionData.s"], [2]);
            Row(Interaction(0x63, 0x3d), ["63", "3d", null, "data/ages/interactionData.s"], [3]);
            Row(Interaction(0x63, 0x3f), ["63", "3f", null, "data/ages/interactionData.s"], [0]);

            Table("cutscenes/palace_approach_ralph", "sprite\ttile-base\tpalette\tanimation\tsource",
                F.Sprite, F.Tiles, F.Palette, F.Animation, F.Source);
            Row(Interaction(0x37), [null, "ralph.s:@initSubid01"], [2]);

            Table("cutscenes/palace_possession_animations", "index\tanimation\tsource",
                F.Selector, F.Animation, F.Source);
            for (int i = 0; i < 20; i++)
                Row(Interaction(0x6e), [i.ToString("x2"), "data/ages/interactionAnimations.s:interaction6eAnimations"], [i]);

            Table("cutscenes/palace_possession_visuals", "subid\tsprite\ttile-base\tpalette\tanimation\tsource",
                F.Selector, F.Sprite, F.Tiles, F.Palette, F.Animation, F.Source);
            Row(Interaction(0x6d), ["0", null, "data/ages/interactionData.s:interaction6eSubidData"], [new Pose(0, Table: "interaction6e")]);
            Row(Interaction(0x6d, 0x01), ["1", null, "data/ages/interactionData.s:interaction6eSubidData"], [new Pose(6, Table: "interaction6e")]);
            Row(Interaction(0x3e), ["2", null, "data/ages/interactionData.s:interaction6eSubidData"], [new Pose(9, Table: "interaction6e")]);
            Row(Interaction(0x37), ["3", null, "data/ages/interactionData.s:interaction6eSubidData"], [new Pose(0, Table: "interaction6e")]);
            Row(Interaction(0x6d, 0x04), ["4", null, "data/ages/interactionData.s:interaction6eSubidData"], [new Pose(12, Table: "interaction6e")]);

            Table("cutscenes/palace_ralph_animations", "index\tanimation",
                F.Selector, F.Animation);
            for (int i = 0; i < 4; i++)
                Row(Interaction(0x37), [i.ToString()], [i]);

            Table("cutscenes/post_d7_animations", "id\tindex\tanimation\tsource",
                F.Selector, F.Selector, F.Animation, F.Source);
            Row(Interaction(0x8d), ["8d", "00", "data/ages/interactionAnimations.s"], [0]);
            Row(Interaction(0x8d), ["8d", "02", "data/ages/interactionAnimations.s"], [2]);
            AnimationSet(Interaction(0xb0), 2);
            AnimationSet(Interaction(0xa9), 1);
            Row(Interaction(0x4d), ["4d", "00", "data/ages/interactionAnimations.s"], [0]);
            Row(Interaction(0x4d), ["4d", "01", "data/ages/interactionAnimations.s"], [1]);
            Row(Interaction(0x4d), ["4d", "02", "data/ages/interactionAnimations.s"], [2]);
            Row(Interaction(0x4d), ["4d", "03", "data/ages/interactionAnimations.s"], [3]);
            Row(Interaction(0x4d), ["4d", "0a", "data/ages/interactionAnimations.s"], [10]);
            AnimationSet(Interaction(0x3c), 4);
            AnimationSet(Interaction(0x95), 1);
            AnimationSet(Interaction(0x3a), 3);
            Row(Interaction(0x43), ["43", "00", "data/ages/interactionAnimations.s"], [0]);
            Row(Interaction(0x43), ["43", "04", "data/ages/interactionAnimations.s"], [4]);
            AnimationSet(Interaction(0x84), 2);
            AnimationSet(Interaction(0x4b), 7);

            Table("cutscenes/post_d7_visuals", "id\tsubid\tsprite\ttile-base\tpalette\tdefault-animation\tsource-offset\tsource",
                F.Selector, F.Selector, F.Sprite, F.Tiles, F.Palette, F.DefaultAnimation, F.HexOffset,
                F.Source);
            Row(Interaction(0x8d, 0x01), ["8d", "01", null, "data/ages/interactionData.s"]);
            Row(Interaction(0xb0), ["b0", "00", null, "data/ages/interactionData.s"]);
            Row(Interaction(0xb0, 0x01), ["b0", "01", null, "data/ages/interactionData.s"]);
            Row(Interaction(0xa9, 0x04), ["a9", "04", null, "data/ages/interactionData.s"]);
            Row(Interaction(0x4d, 0x03), ["4d", "03", null, "data/ages/interactionData.s"]);
            Row(Interaction(0x4d, 0x04), ["4d", "04", null, "data/ages/interactionData.s"]);
            Row(Interaction(0x3c, 0x06), ["3c", "06", null, "data/ages/interactionData.s"]);
            Row(Interaction(0x95), ["95", "00", null, "data/ages/interactionData.s"]);
            Row(Interaction(0x3a, 0x09), ["3a", "09", null, "data/ages/interactionData.s"]);
            Row(Interaction(0x43, 0x03), ["43", "03", null, "data/ages/interactionData.s"]);
            Row(Interaction(0x84, 0x08), ["84", "08", null, "data/ages/interactionData.s"]);
            Row(Interaction(0x4b, 0x01), ["4b", "01", null, "data/ages/interactionData.s"]);
            Row(Interaction(0x4b, 0x02), ["4b", "02", null, "data/ages/interactionData.s"]);

            Table("cutscenes/remote_maku_first_essence_visuals", "key\tsprite\ttile-base\tpalette\tanimation",
                F.Selector, F.Sprite, F.Tiles, F.Palette, F.Animation);
            Row(Interaction(0x62), ["confetti-left", null], [0]);
            Row(Interaction(0x62), ["confetti-right", null], [1]);
            Row(Interaction(0x62, 0x01), ["confetti-past", null], [0]);
            Row(Interaction(0x84), ["sparkle", null], [1]);

            Table("cutscenes/room_of_rites_zelda_graphics", "extra-sprite\tsource",
                F.ExtraSprites, F.Source);
            Row(default, ["spr_zelda_2", "zelda.s:@commonInitWithExtraGraphics;objectGfxHeaders.s:$11/$12"]);

            Table("cutscenes/zelda_rescue_bird_animations", "index\tsprite\ttile-base\tpalette\tanimation\tdefault-animation\tsource",
                F.Selector, F.Sprite, F.Tiles, F.Palette, F.Animation, F.DefaultAnimation, F.Source);
            Row(Interaction(0x4c), ["0", null, "object_code/ages/interactions/bird.s"], [0]);
            Row(Interaction(0x4c), ["2", null, "object_code/ages/interactions/bird.s"], [2]);

            Table("cutscenes/zelda_rescue_impa_animations", "index\tsprite\ttile-base\tpalette\tanimation\tdefault-animation\tsource",
                F.Selector, F.Sprite, F.Tiles, F.Palette, F.Animation, F.DefaultAnimation, F.Source);
            Row(Interaction(0x31), ["0", null, "object_code/ages/interactions/impaInCutscene.s"], [0]);
            Row(Interaction(0x31), ["1", null, "object_code/ages/interactions/impaInCutscene.s"], [1]);
            Row(Interaction(0x31), ["2", null, "object_code/ages/interactions/impaInCutscene.s"], [2]);
            Row(Interaction(0x31), ["3", null, "object_code/ages/interactions/impaInCutscene.s"], [3]);
            Row(Interaction(0x31), ["9", null, "object_code/ages/interactions/impaInCutscene.s"], [9]);

            Table("cutscenes/zelda_rescue_zelda_animations", "index\tsprite\ttile-base\tpalette\tanimation\tdefault-animation\tsource",
                F.Selector, F.Sprite, F.Tiles, F.Palette, F.Animation, F.DefaultAnimation, F.Source);
            Row(Interaction(0xad), ["0", null, "object_code/ages/interactions/zelda.s"], [0]);
            Row(Interaction(0xad), ["1", null, "object_code/ages/interactions/zelda.s"], [1]);
            Row(Interaction(0xad), ["2", null, "object_code/ages/interactions/zelda.s"], [2]);
            Row(Interaction(0xad), ["3", null, "object_code/ages/interactions/zelda.s"], [3]);
        }

        private void AgesEffects()
        {
            Table("effects/beamos_beam", "animation-index`tsprite`ttile-base`tpalette`tradius-y`tradius-x`tdamage-quarters`tanimation`tsource",
                F.Selector, F.Sprite, F.Tiles, F.Palette, F.RadiusY, F.RadiusX, F.Damage,
                F.Animation, F.Source);
            Row(Part(0x29), ["0", null, "data/ages/partAnimations.s:partAnimation5b8c0"], [0]);
            Row(Part(0x29), ["1", null, "data/ages/partAnimations.s:partAnimation5b8c5"], [1]);
            Row(Part(0x29), ["2", null, "data/ages/partAnimations.s:partAnimation5b8ca"], [2]);
            Row(Part(0x29), ["3", null, "data/ages/partAnimations.s:partAnimation5b8cf"], [3]);
            Row(Part(0x29), ["4", null, "data/ages/partAnimations.s:partAnimation5b9c5"], [4]);
            Row(Part(0x29), ["5", null, "data/ages/partAnimations.s:partAnimation5b9ca"], [5]);
            Row(Part(0x29), ["6", null, "data/ages/partAnimations.s:partAnimation5b9cf"], [6]);
            Row(Part(0x29), ["7", null, "data/ages/partAnimations.s:partAnimation5b9d4"], [7]);

            Table("effects/black_tower_flame", "sprite\ttile-base\tpalette\tradius\tdamage-quarters\tsource-grayscale-inverted\tanimation\tsource",
                F.Sprite, F.Tiles, F.Palette, F.EffectValue, F.Damage, F.Inverted, F.Animation,
                F.Source);
            Row(Part(0x59), [null, "data/ages/partData.s:part59;data/ages/partAnimations.s:part59Animations"], [new Pose(0, Format.Full | Format.IgnoreLoop)]);

            Table("effects/blue_stalfos_parts", "id\tanimation-index\tsprite\ttile-base\tpalette\tsource-grayscale-inverted\tanimation\tpart-data\tsource",
                F.Selector, F.Selector, F.Sprite, F.Tiles, F.Palette, F.Inverted, F.Animation,
                F.PartData, F.Source);
            Row(Part(0x3d), ["3d", "0", null, "data/ages/partAnimations.s:partAnimation5ba60;data/ages/partData.s:part3d"], [new Pose(0, Format.Full)]);
            Row(Part(0x3d), ["3d", "1", null, "data/ages/partAnimations.s:partAnimation5ba6e;data/ages/partData.s:part3d"], [new Pose(1, Format.Full | Format.IgnoreLoop)]);
            Row(Part(0x3d), ["3d", "2", null, "data/ages/partAnimations.s:partAnimation5ba76;data/ages/partData.s:part3d"], [new Pose(2, Format.Full | Format.IgnoreLoop)]);
            Row(Part(0x3d), ["3d", "3", null, "data/ages/partAnimations.s:partAnimation5ba7e;data/ages/partData.s:part3d"], [new Pose(3, Format.Full | Format.IgnoreLoop)]);
            Row(Part(0x3d), ["3d", "4", null, "data/ages/partAnimations.s:partAnimation5ba8c;data/ages/partData.s:part3d"], [new Pose(4, Format.Full | Format.IgnoreLoop)]);

            Table("effects/burning_enemy", "sprite`ttile-base`tpalette`tframes`tgravity`tanimation`tsource",
                F.Sprite, F.Tiles, F.Palette, F.EffectValue, F.EffectValue, F.Animation, F.Source);
            Row(Part(0x12), [null, "object_code/common/parts/flame.s:partCode12;data/ages/partAnimations.s:part12Animations/part59OamDataPointers"], [new Pose(0, Format.Full)]);

            Table("effects/candle_flame", "animation-index\tsprite\ttile-base\tpalette\tsource-grayscale-inverted\tanimation\tsource",
                F.Selector, F.Sprite, F.Tiles, F.Palette, F.Inverted, F.Animation, F.Source);
            Row(Interaction(0x6b, 0x16), ["0", null, "data/ages/partAnimations.s:partAnimation5ba27"], [new Pose(0, Format.Full | Format.IgnoreLoop, "part36")]);
            Row(Interaction(0x6b, 0x16), ["1", null, "data/ages/partAnimations.s:partAnimation5ba32"], [new Pose(1, Format.Full | Format.IgnoreLoop, "part36")]);

            Table("effects/era_info", "subid`tsprite`ttile-base`tpalette`tanimation`tstart-y`tstart-x`tenter-step`ttarget-x`thold-updates`texit-step`texit-updates`tsource",
                F.Selector, F.Sprite, F.HexTiles, F.Palette, F.Animation, F.EffectValue, F.EffectValue,
                F.EffectValue, F.EffectValue, F.EffectValue, F.EffectValue, F.EffectValue, F.Source);
            Row(Interaction(0xe0), ["00", null, "data/ages/interactionData.s:interactione0SubidData;object_code/common/interactions/eraOrSeasonInfo.s"], [0]);
            Row(Interaction(0xe0, 0x01), ["01", null, "data/ages/interactionData.s:interactione0SubidData;object_code/common/interactions/eraOrSeasonInfo.s"], [0]);

            Table("effects/falling_boulder", "sprite\ttile-base\tpalette\tradius\tdamage-quarters\tdelays\tanimation-base64\tsource-grayscale-inverted\tsource",
                F.Sprite, F.Tiles, F.Palette, F.EffectValue, F.EffectValue, F.EffectValue, F.EncodedAnimation,
                F.Inverted, F.Source);
            Row(Part(0x45), [null, "fallingBoulderSpawner.s:partCode45;gfx_compressible/common/spr_boulder.properties"], [new Pose(0, Format.Full | Format.IgnoreLoop)]);

            Table("effects/keese_fire", "sprite\ttile-base\tpalette\tframes\tradius\tdamage-quarters\tlink-invincibility\tlink-knockback\tshield-invincibility\tshield-knockback\tshield-sound\tanimation\tsource",
                F.Sprite, F.Tiles, F.Palette, F.EffectValue, F.EffectValue, F.Damage, F.EffectValue,
                F.EffectValue, F.EffectValue, F.EffectValue, F.EffectValue, F.Animation, F.Source);
            Row(Part(0x20), [null, "object_code/common/parts/fire.s:partCode20;collisionEffects.s:LINKDMG_00+LINKDMG_28+ENEMYDMG_34"], [new Pose(0, Format.Full)]);

            Table("effects/lynel_beam", "animation-index\tsprite\ttile-base\tpalette\tsource-grayscale-inverted\tanimation\tsource",
                F.Selector, F.Sprite, F.Tiles, F.Palette, F.Inverted, F.Animation, F.Source);
            Row(Part(0x1b), ["0", null, "data/ages/partAnimations.s:partAnimation5b8c0"], [new Pose(0, Format.Full | Format.IgnoreLoop)]);
            Row(Part(0x1b), ["1", null, "data/ages/partAnimations.s:partAnimation5b8c5"], [new Pose(1, Format.Full | Format.IgnoreLoop)]);
            Row(Part(0x1b), ["2", null, "data/ages/partAnimations.s:partAnimation5b8ca"], [new Pose(2, Format.Full | Format.IgnoreLoop)]);
            Row(Part(0x1b), ["3", null, "data/ages/partAnimations.s:partAnimation5b8cf"], [new Pose(3, Format.Full | Format.IgnoreLoop)]);

            Table("effects/octogon_interactions", "id\tanimation-index\tsprite\ttile-base\tpalette\tsource-grayscale-inverted\tanimation\tsource",
                F.Selector, F.Selector, F.Sprite, F.Tiles, F.Palette, F.Inverted, F.Animation,
                F.Source);
            Row(Interaction(0x8e), ["8e", "0", null, "data/ages/interactionAnimations.s:interaction8eAnimations"], [0]);
            Row(Interaction(0x8e), ["8e", "1", null, "data/ages/interactionAnimations.s:interaction8eAnimations"], [1]);
            Row(Interaction(0x8e), ["8e", "2", null, "data/ages/interactionAnimations.s:interaction8eAnimations"], [2]);
            Row(Interaction(0x8e), ["8e", "3", null, "data/ages/interactionAnimations.s:interaction8eAnimations"], [3]);
            Row(Interaction(0x91), ["91", "0", null, "data/ages/interactionAnimations.s:interaction91Animations"], [0]);

            Table("effects/octogon_parts", "id\tanimation-index\tsprite\ttile-base\tpalette\tsource-grayscale-inverted\tanimation\tpart-data\tsource",
                F.Selector, F.Selector, F.Sprite, F.Tiles, F.Palette, F.Inverted, F.Animation,
                F.PartData, F.Source);
            Row(Part(0x48), ["48", "0", null, "data/ages/partAnimations.s:partAnimation5b98c;data/ages/partData.s:part48"], [new Pose(0, Format.Full | Format.IgnoreLoop)]);
            Row(Part(0x48), ["48", "1", null, "data/ages/partAnimations.s:partAnimation5b994;data/ages/partData.s:part48"], [new Pose(1, Format.Full | Format.IgnoreLoop)]);
            Row(Part(0x55), ["55", "0", null, "data/ages/partAnimations.s:partAnimation5b931;data/ages/partData.s:part55"], [new Pose(0, Format.Full | Format.IgnoreLoop)]);
            Row(Part(0x55), ["55", "1", null, "data/ages/partAnimations.s:partAnimation5bbe7;data/ages/partData.s:part55"], [new Pose(1, Format.Full)]);

            Table("effects/plasmarine_parts", "id\tanimation-index\tsprite\ttile-base\tpalette\tsource-grayscale-inverted\tanimation\tpart-data\tsource",
                F.Selector, F.Selector, F.Sprite, F.Tiles, F.Palette, F.Inverted, F.Animation,
                F.PartData, F.Source);
            Row(Part(0x43), ["43", "0", null, "data/ages/partAnimations.s:partAnimation5b98c;data/ages/partData.s:part43"], [new Pose(0, Format.Full | Format.IgnoreLoop)]);
            Row(Part(0x43), ["43", "1", null, "data/ages/partAnimations.s:partAnimation5bab4;data/ages/partData.s:part43"], [new Pose(1, Format.Full | Format.IgnoreLoop)]);
            Row(Part(0x43), ["43", "2", null, "data/ages/partAnimations.s:partAnimation5bae3;data/ages/partData.s:part43"], [new Pose(2, Format.Full | Format.IgnoreLoop)]);
            Row(Part(0x43), ["43", "3", null, "data/ages/partAnimations.s:partAnimation5b98c;data/ages/partData.s:part43"], [new Pose(3, Format.Full | Format.IgnoreLoop)]);
            Row(Part(0x43), ["43", "4", null, "data/ages/partAnimations.s:partAnimation5b994;data/ages/partData.s:part43"], [new Pose(4, Format.Full | Format.IgnoreLoop)]);

            Table("effects/ramrock_parts", "id\tanimation-index\tsprite\ttile-base\tpalette\tsource-grayscale-inverted\tanimation\tpart-data\tsource",
                F.Selector, F.Selector, F.Sprite, F.Tiles, F.Palette, F.Inverted, F.Animation,
                F.PartData, F.Source);
            Row(Part(0x34), ["34", "0", "spr_ramrock_1,spr_ramrock_2", "data/ages/partAnimations.s:partAnimation5b8c0;data/ages/partData.s:part34"], [new Pose(0, Format.Full | Format.IgnoreLoop)]);
            Row(Part(0x35), ["35", "0", "spr_ramrock_1,spr_ramrock_2", "data/ages/partAnimations.s:partAnimation5b8c0;data/ages/partData.s:part35"], [new Pose(0, Format.Full | Format.IgnoreLoop)]);
            Row(Part(0x35), ["35", "1", "spr_ramrock_1,spr_ramrock_2", "data/ages/partAnimations.s:partAnimation5b8c5;data/ages/partData.s:part35"], [new Pose(1, Format.Full | Format.IgnoreLoop)]);
            Row(Part(0x4f), ["4f", "0", null, "data/ages/partAnimations.s:partAnimation5ba60;data/ages/partData.s:part4f"], [new Pose(0, Format.Full)]);
            Row(Part(0x4f), ["4f", "1", null, "data/ages/partAnimations.s:partAnimation5ba6e;data/ages/partData.s:part4f"], [new Pose(1, Format.Full | Format.IgnoreLoop)]);
            Row(Part(0x4f), ["4f", "2", null, "data/ages/partAnimations.s:partAnimation5ba76;data/ages/partData.s:part4f"], [new Pose(2, Format.Full | Format.IgnoreLoop)]);
            Row(Part(0x4f), ["4f", "3", null, "data/ages/partAnimations.s:partAnimation5ba7e;data/ages/partData.s:part4f"], [new Pose(3, Format.Full | Format.IgnoreLoop)]);
            Row(Part(0x4f), ["4f", "4", null, "data/ages/partAnimations.s:partAnimation5ba8c;data/ages/partData.s:part4f"], [new Pose(4, Format.Full | Format.IgnoreLoop)]);

            Table("effects/smog_projectile", "animation-index\tsprite\ttile-base\tpalette\tradius-y\tradius-x\traw-damage\thealth\tcollision-mode\tanimation\tsource\tsource-grayscale-inverted",
                F.Selector, F.Sprite, F.Tiles, F.Palette, F.RadiusY, F.RadiusX, F.RawDamage,
                F.Health, F.EffectValue, F.Animation, F.Source, F.Inverted);
            Row(Part(0x4a), ["0", null, "data/ages/partAnimations.s:partAnimation5babc;data/ages/partData.s:partData+0250"], [new Pose(0, Format.Full)]);
            Row(Part(0x4a), ["1", null, "data/ages/partAnimations.s:partAnimation5bad0;data/ages/partData.s:partData+0250"], [new Pose(1, Format.Full)]);
            Row(Part(0x4a), ["2", null, "data/ages/partAnimations.s:partAnimation5bad9;data/ages/partData.s:partData+0250"], [new Pose(2, Format.Full | Format.IgnoreLoop)]);
            Row(Part(0x4a), ["3", null, "data/ages/partAnimations.s:partAnimation5bade;data/ages/partData.s:partData+0250"], [new Pose(3, Format.Full | Format.IgnoreLoop)]);

            Table("effects/spiked_ball", "animation-index\tsprite\ttile-base\tpalette\tradius-y\tradius-x\tdamage-quarters\tanimation\tsource",
                F.Selector, F.Sprite, F.Tiles, F.Palette, F.RadiusY, F.RadiusX, F.Damage,
                F.Animation, F.Source);
            Row(Part(0x2a), ["0", null, "data/ages/partAnimations.s:partAnimation5b8c0"], [new Pose(0, Format.Full | Format.IgnoreLoop)]);
            Row(Part(0x2a), ["1", null, "data/ages/partAnimations.s:partAnimation5b8c5"], [new Pose(1, Format.Full | Format.IgnoreLoop)]);

            Table("effects/stalfos_bone", "sprite\ttile-base\tpalette\tradius-y\tradius-x\tdamage-quarters\tspeed-raw\tanimation\tsource",
                F.Sprite, F.Tiles, F.Palette, F.RadiusY, F.RadiusX, F.Damage, F.EffectValue,
                F.Animation, F.Source);
            Row(Part(0x1c), [null, "object_code/common/parts/stalfosBone.s:partCode1c;data/ages/partData.s:part1c"], [0]);

            Table("effects/vire_projectile", "animation-index\tsprite\ttile-base\tpalette\tsource-grayscale-inverted\tanimation\tsource",
                F.Selector, F.Sprite, F.Tiles, F.Palette, F.Inverted, F.Animation, F.Source);
            Row(Part(0x3a), ["0", null, "data/ages/partAnimations.s:partAnimation5b970;part3aAnimations+00"], [new Pose(0, Format.Full | Format.IgnoreLoop)]);
            Row(Part(0x3a), ["1", null, "data/ages/partAnimations.s:partAnimation5b98c;part3aAnimations+02"], [new Pose(1, Format.Full | Format.IgnoreLoop)]);

            Table("effects/wizzrobe_projectile", "animation-index\tsprite\ttile-base\tpalette\tsource-grayscale-inverted\tanimation\tsource",
                F.Selector, F.Sprite, F.Tiles, F.Palette, F.Inverted, F.Animation, F.Source);
            Row(Part(0x1f), ["0", null, "data/ages/partAnimations.s:partAnimation5b8c0"], [new Pose(0, Format.Full | Format.IgnoreLoop)]);
            Row(Part(0x1f), ["1", null, "data/ages/partAnimations.s:partAnimation5b8c5"], [new Pose(1, Format.Full | Format.IgnoreLoop)]);
            Row(Part(0x1f), ["2", null, "data/ages/partAnimations.s:partAnimation5b8ca"], [new Pose(2, Format.Full | Format.IgnoreLoop)]);
            Row(Part(0x1f), ["3", null, "data/ages/partAnimations.s:partAnimation5b8cf"], [new Pose(3, Format.Full | Format.IgnoreLoop)]);

            Table("effects/zora_fire", "sprite\ttile-base\tpalette\tradius-y\tradius-x\tdamage-quarters\tspeed-raw\tanimation\tsource",
                F.Sprite, F.Tiles, F.Palette, F.RadiusY, F.RadiusX, F.Damage, F.EffectValue,
                F.Animation, F.Source);
            Row(Part(0x19), [null, "object_code/common/parts/fireProjectiles.s:partCode19"], [new Pose(0, Format.Full | Format.IgnoreLoop)]);
        }

        private void AgesMetadata()
        {
            Table("metadata/somaria_animations", "item-id\tanimation\tsprite\ttile-base\toam-flags\tcollision\tradius-y\tradius-x\tdamage\thealth\tframes\tsource",
                F.Selector, F.Selector, F.Sprite, F.HexTiles, F.HexPalette, F.ItemCollision, F.RadiusY,
                F.RadiusX, F.RawDamage, F.HexHealth, F.Animation, F.Source);
            Row(Item(0x04), ["04", "0", "spr_cane_of_somaria", "data/itemAnimations.s:itemAnimation1e7ad;object_code/ages/items/caneOfSomaria.s"], [new Pose(0, Format.Full | Format.AtLabel)]);
            Row(Item(0x04, 0x01), ["04", "1", "spr_cane_of_somaria", "data/itemAnimations.s:itemAnimation1e7b0;object_code/ages/items/caneOfSomaria.s"], [new Pose(1, Format.Full | Format.AtLabel)]);
            Row(Item(0x04, 0x02), ["04", "2", "spr_cane_of_somaria", "data/itemAnimations.s:itemAnimation1e7b3;object_code/ages/items/caneOfSomaria.s"], [new Pose(2, Format.Full | Format.AtLabel)]);
            Row(Item(0x04, 0x03), ["04", "3", "spr_cane_of_somaria", "data/itemAnimations.s:itemAnimation1e7b6;object_code/ages/items/caneOfSomaria.s"], [new Pose(3, Format.Full | Format.AtLabel)]);
            Row(Item(0x04, 0x04), ["04", "4", "spr_cane_of_somaria", "data/itemAnimations.s:itemAnimation1e7b9;object_code/ages/items/caneOfSomaria.s"], [new Pose(4, Format.Full | Format.AtLabel)]);
            Row(Item(0x04, 0x05), ["04", "5", "spr_cane_of_somaria", "data/itemAnimations.s:itemAnimation1e7bc;object_code/ages/items/caneOfSomaria.s"], [new Pose(5, Format.Full | Format.AtLabel)]);
            Row(Item(0x04, 0x06), ["04", "6", "spr_cane_of_somaria", "data/itemAnimations.s:itemAnimation1e7bf;object_code/ages/items/caneOfSomaria.s"], [new Pose(6, Format.Full | Format.AtLabel)]);
            Row(Item(0x04, 0x07), ["04", "7", "spr_cane_of_somaria", "data/itemAnimations.s:itemAnimation1e7c2;object_code/ages/items/caneOfSomaria.s"], [new Pose(7, Format.Full | Format.AtLabel)]);
            Row(Item(0x18), ["18", "0", "spr_common_sprites", "data/itemAnimations.s:itemAnimation1e89b;object_code/ages/items/caneOfSomaria.s"], [new Pose(0, Format.Full | Format.SecondLabel)]);
            Row(Item(0x18, 0x01), ["18", "1", "spr_common_sprites", "data/itemAnimations.s:itemAnimation1e8a4;object_code/ages/items/caneOfSomaria.s"], [new Pose(1, Format.AtLabel)]);
            Row(Item(0x18, 0x02), ["18", "2", "spr_common_sprites", "data/itemAnimations.s:itemAnimation1e8a7;object_code/ages/items/caneOfSomaria.s"], [new Pose(2, Format.AtLabel)]);

            Table("metadata/switch_hook_animations", "item-id\tanimation\tsprite\ttile-base\toam-flags\tcollision\tradius-y\tradius-x\tdamage\thealth\tframes\tsource",
                F.Selector, F.Selector, F.Sprite, F.HexTiles, F.HexPalette, F.ItemCollision, F.RadiusY,
                F.RadiusX, F.RawDamage, F.HexHealth, F.Animation, F.Source);
            Row(Item(0x0a), ["0a", "0", "spr_switch_hook", "data/itemAnimations.s:itemAnimation1e7ad;data/ages/itemAttributes.s:ITEM_$0a"], [new Pose(0, Format.Full | Format.AtLabel)]);
            Row(Item(0x0a, 0x01), ["0a", "1", "spr_switch_hook", "data/itemAnimations.s:itemAnimation1e7b0;data/ages/itemAttributes.s:ITEM_$0a"], [new Pose(1, Format.Full | Format.AtLabel)]);
            Row(Item(0x0a, 0x02), ["0a", "2", "spr_switch_hook", "data/itemAnimations.s:itemAnimation1e853;data/ages/itemAttributes.s:ITEM_$0a"], [new Pose(2, Format.Full | Format.AtLabel)]);
            Row(Item(0x0a, 0x03), ["0a", "3", "spr_switch_hook", "data/itemAnimations.s:itemAnimation1e865;data/ages/itemAttributes.s:ITEM_$0a"], [new Pose(3, Format.Full | Format.AtLabel)]);
            Row(Item(0x0a, 0x04), ["0a", "4", "spr_switch_hook", "data/itemAnimations.s:itemAnimation1e877;data/ages/itemAttributes.s:ITEM_$0a"], [new Pose(4, Format.Full | Format.AtLabel)]);
            Row(Item(0x0a, 0x05), ["0a", "5", "spr_switch_hook", "data/itemAnimations.s:itemAnimation1e889;data/ages/itemAttributes.s:ITEM_$0a"], [new Pose(5, Format.Full | Format.AtLabel)]);
            Row(Item(0x0b), ["0b", "0", "spr_common_sprites", "data/itemAnimations.s:itemAnimation1e7ad;data/ages/itemAttributes.s:ITEM_$0b"], [new Pose(0, Format.Full | Format.AtLabel)]);

            Table("metadata/treasure_object_visuals", "graphic\tsprite\ttile-base\tpalette\tdefault-animation\tanimation\tsource-grayscale-inverted",
                F.Selector, F.Sprite, F.HexTiles, F.HexPalette, F.HexDefault, F.Animation, F.Inverted);
            foreach (byte graphic in new byte[]
            {
                0x00, 0x05, 0x06, 0x0d, 0x0e, 0x10, 0x11, 0x12, 0x13, 0x14, 0x15, 0x16,
                0x17, 0x19, 0x1a, 0x1b, 0x1c, 0x1f, 0x20, 0x21, 0x23, 0x24, 0x25, 0x26,
                0x27, 0x28, 0x29, 0x2a, 0x2b, 0x2c, 0x2d, 0x2e, 0x2f, 0x30, 0x31, 0x33,
                0x34, 0x35, 0x3a, 0x3b, 0x3c, 0x3e, 0x40, 0x41, 0x42, 0x43, 0x44, 0x45,
                0x46, 0x47, 0x48, 0x49, 0x4a, 0x4b, 0x4c, 0x4d, 0x4e, 0x4f, 0x50, 0x51,
                0x52, 0x53, 0x55, 0x56, 0x57, 0x58, 0x5b, 0x5c, 0x68, 0x69, 0x6a, 0x6b,
                0x70, 0x71, 0x72, 0x73, 0x74, 0x75, 0x76, 0x77, 0x78, 0x79, 0x7a, 0x7b
            })
                Row(Interaction(0x60, graphic), [graphic.ToString("x2"), graphic == 0x2f && _ages ? "gfx_capcom_nintendo" : null], [-1]);
        }

        private void AgesNpcs()
        {
            Table("npcs/palace_soldier_animations", "index\tanimation",
                F.Selector, F.Animation);
            for (int i = 0; i < 4; i++)
                Row(Interaction(0x40), [i.ToString()], [i]);
        }

        private void AgesObjects()
        {
            Table("objects/black_tower_visuals", "key\tsprite\ttile-base\tpalette\tanimation",
                F.Selector, F.Sprite, F.Tiles, F.Palette, F.Animation);
            Row(Interaction(0x57, 0x03), ["pickaxe-0", null], [0]);
            Row(Interaction(0x57, 0x03), ["pickaxe-1", null], [1]);
            Row(Interaction(0x58, 0x03), ["hardhat-0", null], [0]);
            Row(Interaction(0x58, 0x03), ["hardhat-1", null], [1]);
            Row(Interaction(0x58, 0x03), ["hardhat-2", null], [2]);
            Row(Interaction(0x58, 0x03), ["hardhat-3", null], [3]);
            Row(Interaction(0x58), ["hardhat-work", null], [4]);
            Row(Interaction(0x40, 0x0c), ["soldier-0", null], [0]);
            Row(Interaction(0x40, 0x0c), ["soldier-1", null], [1]);
            Row(Interaction(0x40, 0x0c), ["soldier-2", null], [2]);
            Row(Interaction(0x40, 0x0c), ["soldier-3", null], [3]);
            Row(Interaction(0x60, 0x1b), ["shovel", null], [0]);

            Table("objects/carpenter_facing", "direction`tanimation",
                F.Selector, F.Animation);
            for (int i = 0; i < 4; i++)
                Row(Interaction(0x9a), [i.ToString()], [i]);

            Table("objects/carpenter_scripts", "subid`tentry`tanimation",
                F.Selector, F.Selector, F.Animation);
            Row(Interaction(0x9a), ["00", "0"], [4]);
            Row(Interaction(0x9a), ["01", "0"], [6]);
            Row(Interaction(0x9a), ["02", "21"], [2]);
            Row(Interaction(0x9a), ["03", "29"], [2]);
            Row(Interaction(0x9a), ["04", "37"], [2]);
            Row(Interaction(0x9a), ["05", "50"], [5]);
            Row(Interaction(0x9a), ["06", "70"], [3]);
            Row(Interaction(0x9a), ["07", "99"], [2]);
            Row(Interaction(0x9a), ["08", "111"], [2]);

            Table("objects/common_enemies", "id\tsubid\tsprites\ttile-base\tpalette\tsource-grayscale-inverted\tradius-y\tradius-x\tdamage-quarters\thealth\tanimations-base64\traw-damage",
                F.Selector, F.Selector, F.Sprite, F.Tiles, F.Palette, F.Inverted, F.RadiusY,
                F.RadiusX, F.Damage, F.Health, F.EncodedAnimation, F.RawDamage);
            EnemySet(0x34, [0x00, 0x01], null, [new Pose(0, Format.AtLabel), 1, 2, new Pose(3, Format.AtLabel), 4, 5]);
            EnemySet(0x43, 3, 0x00);
            EnemySet(0x0d, 8, 0x00, 0x01);
            EnemySet(0x54, 4, 0x00);
            EnemySet(0x7c, [0x00], "spr_smog_1,spr_smog_2", Sequence(6));
            EnemySet(0x74, 5, 0x00, 0x01);
            EnemySet(0x75, 3, 0x00, 0x01);
            EnemySet(0x7d, [0x00, 0x01, 0x02], "spr_octogon_1,spr_octogon_2,spr_octogon_3", [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, new Pose(16, Format.AtLabel), new Pose(17, Format.AtLabel), 18, new Pose(19, Format.AtLabel), new Pose(20, Format.AtLabel), new Pose(21, Format.AtLabel)]);
            EnemySet(0x4b, 2, 0x00);
            EnemySet(0x24, 2, 0x00);
            EnemySet(0x16, 8, 0x00);
            EnemySet(0x39, 4, 0x00);
            EnemySet(0x12, 1, 0x00);
            EnemySet(0x0e, 3, 0x00, 0x01, 0x05);
            EnemySet(0x1c, 6, 0x00, 0x01);
            EnemySet(0x45, [0x00, 0x01, 0x02, 0x03, 0x04], null, [new Pose(0, Format.AtLabel), 1, 2, 3, 4, 5, 6, 7, 8, 9]);
            EnemySet(0x2a, 1, 0x03);
            EnemySet(0x15, 1, 0x00);
            EnemySet(0x3c, 3, 0x00, 0x01);
            EnemySet(0x35, [0x00, 0x01, 0x02], null, [new Pose(0, Format.AtLabel), new Pose(1, Format.AtLabel), 2, 3, new Pose(4, Format.SecondLabel), new Pose(5, Format.SecondLabel), new Pose(6, Format.AtLabel), new Pose(7, Format.AtLabel)]);
            EnemySet(0x40, 5, 0x00, 0x01, 0x02);
            EnemySet(0x55, 4, 0x00);
            EnemySet(0x21, 4, 0x00, 0x01);
            EnemySet(0x2d, 2, 0x00);
            EnemySet(0x2c, 2, 0x00, 0x01);
            EnemySet(0x1e, 7, 0x00);
            EnemySet(0x08, 2, 0x00);
            EnemySet(0x18, 3, 0x00);
            EnemySet(0x25, 5, 0x00);
            EnemySet(0x27, 8, 0x00, 0x01);
            EnemySet(0x0b, [0x01], null, [new Pose(0, Format.AtLabel), 1, new Pose(2, Format.AtLabel)]);
            EnemySet(0x0a, 4, 0x00);
            EnemySet(0x0b, [0x00], null, [new Pose(0, Format.AtLabel), 1, new Pose(2, Format.AtLabel)]);
            EnemySet(0x0c, 4, 0x00, 0x01);
            EnemySet(0x10, 2, 0x00, 0x01, 0x02, 0x03);
            EnemySet(0x13, 1, 0x00);
            EnemySet(0x51, 1, 0x02, 0x03);
            EnemySet(0x14, 2, 0x00);
            EnemySet(0x17, 2, 0x00, 0x01, 0x02);
            EnemySet(0x19, 1, 0x00);
            EnemySet(0x1b, 1, 0x00, 0x01, 0x03);
            EnemySet(0x1d, 1, 0x00);
            EnemySet(0x20, 4, 0x00, 0x01);
            EnemySet(0x1a, 1, 0x00);
            EnemySet(0x22, 4, 0x00, 0x01);
            EnemySet(0x23, 5, 0x00);
            EnemySet(0x28, 2, 0x00);
            EnemySet(0x33, 2, 0x00);
            EnemySet(0x2f, 9, 0x00);
            EnemySet(0x36, 2, 0x00);
            EnemySet(0x37, 1, 0x00);
            EnemySet(0x3b, 2, 0x00);
            EnemySet(0x3e, 2, 0x00);
            EnemySet(0x47, 4, 0x00);
            EnemySet(0x49, 4, 0x00);
            EnemySet(0x30, 3, 0x00, 0x01, 0x02);
            EnemySet(0x3a, 1, 0x00);
            EnemySet(0x49, 4, 0x01);
            EnemySet(0x4a, 4, 0x00, 0x01);
            EnemySet(0x4d, 1, 0x00);
            EnemySet(0x5f, 1, 0x00);
            EnemySet(0x4e, 4, 0x00);
            EnemySet(0x4f, 10, 0x00);
            EnemySet(0x3d, 4, 0x00, 0x01);
            EnemySet(0x48, 4, 0x00, 0x01);
            EnemySet(0x52, 2, 0x00, 0x02);
            EnemySet(0x38, 1, 0x00);
            EnemySet(0x63, 1, 0x00);
            EnemySet(0x4f, 10, 0x01, 0x02, 0x03);

            Table("objects/crows", "id\tsubid\tsprite\ttile-base\tpalette\tradius-y\tradius-x\tdamage-quarters\thealth\tspeed-raw\tperched-right\tperched-left\tflight-right\tflight-left",
                F.Selector, F.Selector, F.Sprite, F.Tiles, F.Palette, F.RadiusY, F.RadiusX,
                F.Damage, F.Health, F.EffectValue, F.Animation, F.Animation, F.Animation, F.Animation);
            EnemySet(0x41, [0x00, 0x01], null, [new Pose(0, Format.Full | Format.IgnoreLoop)], [new Pose(1, Format.Full | Format.IgnoreLoop)], [new Pose(2, Format.Full | Format.IgnoreLoop)], [new Pose(3, Format.Full | Format.IgnoreLoop)]);

            Table("objects/deku_scrub_animations", "animation\tencoded-animation",
                F.Selector, F.Animation);
            Row(Interaction(0xd6), ["00"], [0]);
            Row(Interaction(0xd6), ["01"], [new Pose(1, Format.ThroughLoop)]);
            Row(Interaction(0xd6), ["03"], [new Pose(3, Format.ThroughLoop)]);

            Table("objects/dungeon_bosses", "id\tsubid\tsprites\ttile-base\tpalette\tsource-grayscale-inverted\tradius-y\tradius-x\tdamage-quarters\thealth\tanimations-base64",
                F.Selector, F.Selector, F.Sprite, F.Tiles, F.Palette, F.Inverted, F.RadiusY,
                F.RadiusX, F.Damage, F.Health, F.EncodedAnimation);
            EnemySet(0x3f, [0x00], "spr_giantghini_1,spr_giantghini_2", [0]);
            EnemySet(0x42, 1, 0x00);
            EnemySet(0x70, [0x00], "spr_giantghini_1,spr_giantghini_2", [0, 1]);
            EnemySet(0x71, [0x00], "spr_swoop,spr_pound", [0, 1, new Pose(2, Format.AtLabel), new Pose(3, Format.AtLabel)]);
            EnemySet(0x72, [0x00], "spr_subterror_1,spr_subterror_2,spr_subterror_3", Sequence(8));
            EnemySet(0x78, [0x00], "spr_pumpkinhead_1,spr_pumpkinhead_2,spr_pumpkinhead_3", Sequence(15));
            EnemySet(0x79, [0x00], "spr_headthwomp_1,spr_headthwomp_2,spr_headthwomp_3", [new Pose(0, Format.AtLabel), 1, new Pose(2, Format.AtLabel), 3, new Pose(4, Format.AtLabel), 5, new Pose(6, Format.AtLabel), 7, ..Sequence(9, 8, Format.AtLabel)]);
            EnemySet(0x7a, [0x00], "spr_shadowhag_1,spr_shadowhag_2", Sequence(7));
            EnemySet(0x73, [0x00, 0x01, 0x02, 0x03], "spr_armoswarrior,spr_armoswarriorshield,spr_armoswarriorsword", Sequence(12));
            EnemySet(0x7b, 2, 0x00, 0x01);
            EnemySet(0x11, 1, 0x00, 0x01, 0x02, 0x03);
            EnemySet(0x26, 2, 0x00);
            EnemySet(0x76, 7, 0x00, 0x01);
            EnemySet(0x7e, [0x00], "spr_plasmarine_1,spr_plasmarine_2,spr_plasmarine_3", Sequence(3));
            EnemySet(0x77, [0x00, 0x01, 0x02, 0x03], "spr_bluestalfos_1,spr_bluestalfos_2,spr_bluestalfos_3", Sequence(5));
            EnemySet(0x07, [0x00], "spr_ramrock_1,spr_ramrock_2", [0, 1, 2, 3, new Pose(4, Format.AtLabel)]);
            EnemySet(0x05, [0x00, 0x01, 0x02, 0x03, 0x04, 0x05], null, [0, 1, 2, 3, ..Sequence(4, 4, Format.AtLabel)]);

            Table("objects/dungeon_interaction_visuals", "key\tsprites\ttile-base\tpalette\tsource-grayscale-inverted\tanimations-base64",
                F.Selector, F.Sprite, F.Tiles, F.Palette, F.DungeonInverted, F.EncodedAnimation);
            Row(Interaction(0x79, 0x05), ["platform-05", null], [5]);
            Row(Interaction(0x79, 0x01), ["platform-09", null], [1]);
            Row(Interaction(0x79), ["platform-00", null], [0]);
            Row(Interaction(0x79, 0x01), ["platform-01", null], [1]);
            Row(Interaction(0x79, 0x02), ["platform-02", null], [2]);
            Row(Interaction(0x79, 0x03), ["platform-03", null], [3]);
            Row(Interaction(0x79, 0x04), ["platform-04", null], [4]);
            Row(Interaction(0x19, 0x05), ["colored-cube", null], [0, 1, 2, 3, 4, 5, ..Sequence(24, 6, Format.AtLabel)]);
            Row(Interaction(0x1a), ["cube-flame", null], [0]);
            Row(Interaction(0xa1), ["moving-side-platform", null], Sequence(5, encoding: Format.AtLabel));
            Row(Interaction(0xa4), ["circular-side-platform", null], [new Pose(0, Format.AtLabel)]);
            Row(Interaction(0x16), ["minecart", null], [0, 1, new Pose(0, Table: "specialObject0a"), new Pose(1, Table: "specialObject0a")]);
            Row(Interaction(0x1b), ["minecart-gate", null], Sequence(4));
            Row(Interaction(0x0b, 0x01), ["eyesoar-spawn", null], [1]);
            Row(Interaction(0x17, 0x1e), ["eternal-spirit", null], [3]);
            Row(Interaction(0x17, 0x1f), ["ancient-wood", null], [2]);
            Row(Interaction(0x17, 0x20), ["echoing-howl", null], [2]);
            Row(Interaction(0x17, 0x21), ["burning-flame", null], [2]);
            Row(Interaction(0x17, 0x22), ["sacred-soil", null], [2]);
            Row(Interaction(0x17, 0x23), ["bereft-peak", null], [2]);
            Row(Interaction(0x17, 0x24), ["rolling-sea", null], [3]);
            Row(Interaction(0x17, 0x25), ["falling-star", null], [3]);
            Row(Interaction(0x7b), ["stone-panel-left", null], [0]);
            Row(Interaction(0x7b, 0x01), ["stone-panel-right", null], [1]);
            Row(Interaction(0x82), ["sarcophagus", null], [1]);
            Row(Interaction(0x77), ["enemy-attached-key", null], [0]);
            Row(Interaction(0x02), ["green-poof", "gfx_capcom_nintendo"], [0]);
            Row(Interaction(0x7f, 0x01), ["essence-pedestal", null], [0]);
            Row(Interaction(0x7f, 0x02), ["essence-glow", null], [3]);
            Row(Part(0x53), ["energy-bead", null], Sequence(16, encoding: Format.Full));
            Row(Part(0x42), ["pumpkin-projectile", null], [0]);
            Row(Part(0x39), ["head-thwomp-fireball", null], [0]);
            Row(new(VisualDomain.Impact, 0x39, 0x00), ["head-thwomp-fireball-impact", "spr_common_sprites"], [new Pose(1, Table: "part39")]);
            Row(Part(0x3c), ["head-thwomp-circular-projectile", null], [0]);
            Row(Part(0x3b), ["head-thwomp-boulder", null], [0]);
            Row(new(VisualDomain.Impact, 0x3b, 0x00), ["head-thwomp-boulder-impact", "spr_common_sprites"], [new Pose(1, Table: "part3b")]);
            Row(Part(0x24), ["grotto-crystal", null], [0, 1]);
            Row(new(VisualDomain.Impact, 0x82, 0x00), ["grotto-crystal-break", "spr_common_sprites"], [new Pose(0, Table: "interaction82")]);
            Row(Part(0x03), ["grotto-orb", null], [0, 1]);
            Row(Part(0x32), ["subterror-dirt", null], [new Pose(0, Format.AtLabel)]);
            Row(Part(0x41), ["shadow-hag-shadow", null], [0, new Pose(1, Table: "part01"), new Pose(0, Table: "interaction1c"), new Pose(0, Table: "interactiona3"), new Pose(4, Table: "part2b")]);
            Row(Part(0x33), ["rotatable-seed-thing", null], [0, new Pose(1, Format.AtLabel), new Pose(2, Format.AtLabel), new Pose(3, Format.AtLabel)]);
            Row(Part(0x46), ["seed-shooter-eye-statue", null], Sequence(17));

            Table("objects/explosion_debris_visuals", "subid\tsprite\ttile-base\tpalette\tanimation\tsource",
                F.Selector, F.Sprite, F.Tiles, F.Palette, F.Animation, F.Source);
            Row(Interaction(0x99), ["0", null, "data/ages/interactionData.s:interaction99SubidData"], [0]);
            Row(Interaction(0x99, 0x01), ["1", null, "data/ages/interactionData.s:interaction99SubidData"], [1]);
            Row(Interaction(0x99, 0x02), ["2", null, "data/ages/interactionData.s:interaction99SubidData"], [1]);

            Table("objects/falling_rock_visuals", "id\tsubid\tsprite\ttile-base\tpalette\tanimation\tsource",
                F.Selector, F.Selector, F.Sprite, F.Tiles, F.Palette, F.Animation, F.Source);
            Row(Interaction(0x92, 0x01), ["92", "01", null, "data/ages/interactionData.s"], [0]);
            Row(Interaction(0x92, 0x02), ["92", "02", "gfx_capcom_nintendo", "data/ages/interactionData.s"], [1]);

            Table("objects/farore_memory", "sprite\ttile-base\tpalette\tanimation\tsource",
                F.Sprite, F.Tiles, F.Palette, F.Animation, F.Source);
            Row(Interaction(0x1c), [null, "data/ages/interactionData.s"], [0]);

            Table("objects/final_dungeon_decoration", "sprite\ttile-base\tpalette\tsource-grayscale-inverted\tanimation\tsource",
                F.Sprite, F.Tiles, F.Palette, F.Inverted, F.Animation, F.Source);
            Row(Interaction(0x80), [null, "decoration.s:$80:$00;interactionData.s"], [0]);

            Table("objects/fountain_visuals", "subid\tsprite\ttile-base\tpalette\tanimation\tsource",
                F.Selector, F.Sprite, F.Tiles, F.Palette, F.Animation, F.Source);
            Row(Interaction(0x80, 0x09), ["09", null, "data/ages/interactionData.s:interaction80SubidData"], [6]);
            Row(Interaction(0x80, 0x0a), ["0a", null, "data/ages/interactionData.s:interaction80SubidData"], [7]);

            Table("objects/ganon_actors", "id\tsubid\tsprites\ttile-base\tpalette\tsource-grayscale-inverted\tradius-y\tradius-x\tdamage-quarters\thealth\tanimations-base64",
                F.Selector, F.Selector, F.Sprite, F.Tiles, F.Palette, F.Inverted, F.RadiusY,
                F.RadiusX, F.Damage, F.Health, F.EncodedAnimation);
            EnemySet(0x04, [0x00], null, [0, 1, 2, 3, 4, 5, 6, ..Sequence(6, 7, Format.AtLabel), 13, new Pose(14, Format.AtLabel)]);
            EnemySet(0x60, [0x00], null, [0]);
            Row(new(VisualDomain.Projectile, 0x50, 0x00), ["50", "00", null], [new Pose(0, Format.Full | Format.Tail), new Pose(1, Format.Full | Format.Tail)]);
            Row(new(VisualDomain.Projectile, 0x51, 0x00), ["51", "00", null], [new Pose(0, Format.Full), new Pose(1, Format.Full | Format.Tail), new Pose(2, Format.Full | Format.Tail), new Pose(3, Format.Full | Format.Tail), new Pose(4, Format.Full)]);
            Row(new(VisualDomain.Projectile, 0x52, 0x00), ["52", "00", null], Sequence(4, encoding: Format.Full));

            Table("objects/ganon_visuals", "animation\tsprites\tsource",
                F.Selector, F.Sprite, F.Source);
            // the revival loads all slots. Idle replaces slot one and attacks also replace slot two.
            var headers = new Dictionary<string, List<string>>();
            List<string>? sheets = null;
            foreach (var node in _repository.Open("data/ages/gfxHeaders.s").Nodes.Where(n => n.IsActive))
            {
                if (node.Name == "m_GfxHeaderStart" && node.Operands.Count > 1 && node.Operands[1].StartsWith("GFXH_GANON_", StringComparison.Ordinal))
                    sheets = headers[node.Operands[1]["GFXH_GANON_".Length..]] = [];
                if (node.Name == "m_GfxHeaderEnd") sheets = null;
                if (node.Name == "m_GfxHeader") sheets?.Add(node.Operands[0]);
            }
            string[] sets = ["revival", "revival", "idle", "idle", "B", "C", "E", "B", "G", "F", "B", "G", "F", "revival", "D"];
            for (int i = 0; i < sets.Length; i++)
            {
                var sprites = headers["REVIVAL"].ToArray();
                if (sets[i] != "revival") sprites[1] = headers["A"].Single();
                if (sets[i] is not ("revival" or "idle")) sprites[2] = headers[sets[i]].Single();
                Row(default, [i.ToString(), string.Join(',', sprites), "ganon.s:enemySetAnimation/GFXH_GANON_" + sets[i]]);
            }

            Table("objects/jabu_bubbles", "subid\tsprite\ttile-base\tpalette\tanimation",
                F.Selector, F.Sprite, F.Tiles, F.Palette, F.Animation);
            Row(Part(0x16), ["0", null], [new Pose(0, Format.Full | Format.IgnoreLoop)]);
            Row(Part(0x16), ["1", null], [new Pose(1, Format.Full | Format.IgnoreLoop)]);

            Table("objects/king_moblin_actors", "id\tsubid\tsprites\ttile-base\tpalette\tsource-grayscale-inverted\tradius-y\tradius-x\tdamage-quarters\thealth\tanimations-base64",
                F.Selector, F.Selector, F.Sprite, F.Tiles, F.Palette, F.Inverted, F.RadiusY,
                F.RadiusX, F.Damage, F.Health, F.EncodedAnimation);
            EnemySet(0x7f, [0x00], "spr_kingmoblin_2,spr_kingmoblin_3,spr_kingmoblin_4,spr_kingmoblin_5", Sequence(7));
            EnemySet(0x56, [0x00, 0x01], null, Sequence(4));
            Row(new(VisualDomain.KingMoblinShot, 0x3f, 0x00), ["3f", "00", null], [new Pose(0, Format.Full), new Pose(1, Format.Full | Format.Tail)]);
            Row(new(VisualDomain.KingMoblinShot, 0x47, 0x00), ["47", "00", null], [new Pose(0, Format.Full), new Pose(1, Format.Full | Format.Tail)]);

            Table("objects/library_visuals", "id\tsubid\tsprite\ttile-base\tpalette\tanimation0\tanimation1\tanimation2\tanimation3",
                F.Selector, F.Selector, F.Sprite, F.Tiles, F.Palette, F.Animation, F.Animation,
                F.Animation, F.Animation);
            Row(Interaction(0x52), ["52", "00", null], [0], [1], [2], [3]);
            Row(Interaction(0xb4), ["b4", "00", null], [0], [1], [2], [3]);
            Row(Interaction(0x80, 0x07), ["80", "07", null], [2], [1], [2], [3]);
            Row(Interaction(0x80, 0x08), ["80", "08", null], [4], [1], [2], [3]);
            Row(Interaction(0x3b, 0x07), ["3b", "07", null], [0], [1], [2], [3]);
            Row(Interaction(0xab, 0x0e), ["ab", "0e", null], [0], [1], [2], [3]);
            Row(Interaction(0x3c, 0x0b), ["3c", "0b", null], [0], [1], [2], [3]);
            Row(Interaction(0x2a), ["2a", "00", null], [0], Array.Empty<Pose>(), Array.Empty<Pose>(), Array.Empty<Pose>());
            Row(Interaction(0x9a, 0x09), ["9a", "09", null], [0], [1], [2], [3]);

            Table("objects/lynna_shop_animations", "interaction-id\tanimation\tencoded-animation",
                F.Selector, F.Selector, F.Animation);
            AnimationSet(Interaction(0x5f), 1);
            AnimationSet(Interaction(0xc9), 2);
            AnimationSet(Interaction(0x46), 4);

            Table("objects/maple_book", "sprite\ttile-base\tpalette\tanimation\tsource",
                F.Sprite, F.Tiles, F.Palette, F.Animation, F.Source);
            Row(Interaction(0x17, 0x36), [null, "interactionData.s:interactiona5SubidData"], [new Pose(0, Table: "interactiona5")]);

            Table("objects/moblin_flag_decoration", "sprite\ttile-base\tpalette\tsource-grayscale-inverted\tanimation\tsource",
                F.Sprite, F.Tiles, F.Palette, F.Inverted, F.Animation, F.Source);
            Row(Interaction(0x80, 0x01), [null, "object_code/ages/interactions/decoration.s:interactionCode80;interactionData.s"], [1]);

            Table("objects/monkey_animations", "id\tindex\tanimation\tsource",
                F.Selector, F.Selector, F.Animation, F.Source);
            AnimationSet(Interaction(0x39), 9);
            AnimationSet(Interaction(0x63), 11);

            Table("objects/monkey_visuals", "id\tsubid\tsprite\ttile-base\tpalette\tanimation\tsource",
                F.Selector, F.Selector, F.Sprite, F.Tiles, F.Palette, F.Animation, F.Source);
            Row(Interaction(0x39, 0x05), ["39", "05", null, "data/ages/interactionData.s"], [0]);
            Row(Interaction(0x63, 0x3d), ["63", "3d", null, "data/ages/interactionData.s"], [3]);

            Table("objects/ocean_visuals", "role\tid\tsubid\tsprite\ttile-base\tpalette\tanimation",
                F.Selector, F.Selector, F.Selector, F.Sprite, F.Tiles, F.Palette, F.Animation);
            Row(Interaction(0x9c, 0x02), ["potion", "9c", "02", null], [1]);

            Table("objects/octoroks", "id`tsubid`tsprite`ttile-base`tpalette`tradius-y`tradius-x`tdamage-quarters`thealth`tspeed-raw`tcounter-mask`tup-animation`tright-animation`tdown-animation`tleft-animation`traw-damage",
                F.Selector, F.Selector, F.Sprite, F.Tiles, F.Palette, F.RadiusY, F.RadiusX,
                F.Damage, F.Health, F.EffectValue, F.EffectValue, F.Animation, F.Animation, F.Animation,
                F.Animation, F.RawDamage);
            EnemySet(0x09, [0x00, 0x01, 0x02], null, [0], [1], [2], [3]);

            Table("objects/palace_possession_enemies", "id\tsubid\tsprites\ttile-base\tpalette\tsource-grayscale-inverted\tradius-y\tradius-x\tdamage-quarters\thealth\tanimations-base64",
                F.Selector, F.Selector, F.Sprite, F.Tiles, F.Palette, F.Inverted, F.RadiusY,
                F.RadiusX, F.Damage, F.Health, F.EncodedAnimation);
            EnemySet(0x61, [0x00, 0x01, 0x02, 0x03], "spr_nayru_ambi_possessed,spr_veran_human,spr_darklink,spr_veranbeetle_wing", Sequence(11));

            Table("objects/palace_veran_projectile", "id\tsubid\tsprites\ttile-base\tpalette\tsource-grayscale-inverted\tradius-y\tradius-x\tdamage-quarters\thealth\tanimations-base64",
                F.Selector, F.Selector, F.Sprite, F.Tiles, F.Palette, F.Inverted, F.RadiusY,
                F.RadiusX, F.Damage, F.Health, F.EncodedAnimation);
            Row(new(VisualDomain.Projectile, 0x37, 0x00), ["37", "00", null], [new Pose(0, Format.Full), new Pose(1, Format.Full)]);

            Table("objects/patch_animations", "index`tanimation",
                F.Selector, F.Animation);
            for (int i = 0; i < 13; i++)
                Row(Interaction(0x94), [i.ToString()], [i]);

            Table("objects/patch_explosion", "sprite`ttile-base`tpalette`tanimation",
                F.Sprite, F.Tiles, F.Palette, F.Animation);
            Row(Interaction(0x56), [null], [0]);

            Table("objects/patch_visuals", "subid`tsprite`ttile-base`tpalette`tanimation",
                F.Selector, F.Sprite, F.Tiles, F.Palette, F.Animation);
            Row(Interaction(0x94, 0x02), ["2", null], [8]);
            Row(Interaction(0x94, 0x04), ["4", null], [9]);
            Row(Interaction(0x94, 0x05), ["5", null], [9]);
            Row(Interaction(0x94, 0x06), ["6", null], [10]);
            Row(Interaction(0x94, 0x07), ["7", null], [11]);

            Table("objects/placed_parts", "id\tsprite\ttile-base\tpalette\tsource-grayscale-inverted\tradius-y\tradius-x\tdamage-quarters\thealth\tmode\tinitial-collision\tanimations-base64\tsource",
                F.Selector, F.Sprite, F.Tiles, F.Palette, F.Inverted, F.RadiusY, F.RadiusX,
                F.Damage, F.Health, F.EffectValue, F.EffectValue, F.EncodedAnimation, F.Source);
            Row(Part(0x23), ["23", null, "data/ages/partData.s:part23;data/ages/partAnimations.s:part23Animations"], [new Pose(0, Format.Full), new Pose(1, Format.Full)]);
            Row(Part(0x28), ["28", null, "data/ages/partData.s:part28;data/ages/partAnimations.s:part28Animations"], [new Pose(0, Format.Full), new Pose(1, Format.Full)]);

            Table("objects/room149_family_visuals", "key\tsprite\ttile-base\tpalette\tanimation",
                F.Selector, F.Sprite, F.Tiles, F.Palette, F.Animation);
            Row(Interaction(0x38, 0x02), ["father-default", null], [4]);
            Row(Interaction(0x38, 0x02), ["father-throw", null], [new Pose(1, Table: "interaction31")]);
            Row(Interaction(0x38, 0x02), ["father-stone", null], [new Pose(7, Table: "interaction35")]);
            Row(Interaction(0x38, 0x1f), ["boy", null], [new Pose(3, Table: "interaction31")]);
            Row(Interaction(0x43), ["observer", null], [4]);
            Row(Interaction(0x60, 0x3f), ["ball", null], [0]);

            Table("objects/sea_fairy_visuals", "role\tid\tsubid\tsprite\ttile-base\tpalette\tanimation-index\tanimation\tsource-offset",
                F.Selector, F.Selector, F.Selector, F.Sprite, F.Tiles, F.Palette, F.Selector,
                F.Animation, F.SheetOffset);
            Row(Interaction(0xd5, 0x01), ["fairy", "d5", "01", null, "0"], [0]);
            Row(Interaction(0x84, 0x04), ["flash", "84", "04", null, "0"], [0]);
            Row(Interaction(0x84, 0x0a), ["ray", "84", "0a", null, "1"], [1]);
            Row(Interaction(0x84, 0x02), ["trail", "84", "02", null, "1"], [1]);
            Row(Interaction(0xab, 0x0c), ["zora", "ab", "0c", null, "0"], [0]);
            Row(Interaction(0xab, 0x0c), ["zora", "ab", "0c", null, "1"], [1]);
            Row(Interaction(0xab, 0x0c), ["zora", "ab", "0c", null, "2"], [2]);
            Row(Interaction(0xab, 0x0c), ["zora", "ab", "0c", null, "3"], [3]);
            Row(Part(0x26), ["powder", "26", "00", null, "0"], [0]);

            Table("objects/shared_npc_animations", "id\tindex\tanimation",
                F.Selector, F.Selector, F.Animation);
            AnimationSet(Interaction(0x36), 5);
            AnimationSet(Interaction(0x37), 4);
            AnimationSet(Interaction(0x3c), 4);
            Row(Interaction(0x39), ["39", "05"], [5]);
            Row(Interaction(0x39), ["39", "06"], [6]);
            AnimationSet(Interaction(0x5d), 1);

            Table("objects/shared_npc_extra_graphics", "id\tsprite",
                F.Selector, F.Sprite);
            Row(default, ["36", "spr_nayru_2"]);

            Table("objects/stalfos", "id\tsubid\tsprite\ttile-base\tpalette\tradius-y\tradius-x\tdamage-quarters\thealth\tspeed-raw\twalk-animation\tjump-animation",
                F.Selector, F.Selector, F.Sprite, F.Tiles, F.Palette, F.RadiusY, F.RadiusX,
                F.Damage, F.Health, F.EffectValue, F.Animation, F.Animation);
            EnemySet(0x31, [0x00, 0x02], null, [0], [1]);

            Table("objects/tingle_animations", "owner\tanimation\tencoded\tsource",
                F.Selector, F.Selector, F.Animation, F.Source);
            Row(Interaction(0xc8), ["tingle", "0", "interactionAnimations.s:interactionc8Animations"], [0]);
            Row(Interaction(0xc8), ["tingle", "1", "interactionAnimations.s:interactionc8Animations"], [1]);
            Row(Interaction(0xc8), ["tingle", "2", "interactionAnimations.s:interactionc8Animations"], [2]);
            Row(Interaction(0xc8), ["tingle", "3", "interactionAnimations.s:interactionc8Animations"], [3]);
            Row(default, ["balloon", "0", "partAnimations.s:part44Animations"], [new Pose(0, Format.First, "part44")]);
            Row(Interaction(0x56), ["explosion", "0", "interactionAnimations.s:interaction56Animations"], [0]);
            Row(Interaction(0x84), ["sparkle", "1", "interactionAnimations.s:interaction84Animations"], [1]);

            Table("objects/tokay_interaction_animations", "animation\tencoded",
                F.Selector, F.Animation);
            for (int i = 0; i < 10; i++)
                Row(Interaction(0x48), [i.ToString("x2")], [i]);

            Table("objects/tokay_native_visuals", "key\tid\tsubid\tsprite\ttile-base\tpalette\tanimation\tsource",
                F.Selector, F.Selector, F.Selector, F.Sprite, F.HexTiles, F.HexPalette, F.Animation,
                F.Source);
            Row(Interaction(0x63, 0x14), ["shield1", "63", "14", null, "tokay.s/rosa.s/miscellaneous1.s:initialization"], [0]);
            Row(Interaction(0x63, 0x15), ["shield2", "63", "15", null, "tokay.s/rosa.s/miscellaneous1.s:initialization"], [0]);
            Row(Interaction(0x63, 0x73), ["museum-meat", "63", "73", null, "tokay.s/rosa.s/miscellaneous1.s:initialization"], [3]);
            Row(Interaction(0x6b, 0x09), ["rosa-shovel", "6b", "09", null, "tokay.s/rosa.s/miscellaneous1.s:initialization"], [1]);
            Row(Interaction(0x9f), ["exclamation", "9f", "00", null, "tokay.s/rosa.s/miscellaneous1.s:initialization"], [0]);

            Table("objects/tuni_nut_visuals", "name`tsprite`tsource-offset`ttile-base`tpalette`tanimation",
                F.Selector, F.Sprite, F.SheetOffset, F.Tiles, F.Palette, F.Animation);
            Row(Interaction(0x17, 0x1a), ["nut", null], [2]);
            Row(Interaction(0x7f, 0x03), ["sparkle", null], [new Pose(0, Table: "interaction11")]);

            Table("objects/twinrova_actors", "id\tsubid\tsprites\ttile-base\tpalette\tsource-grayscale-inverted\tradius-y\tradius-x\tdamage-quarters\thealth\tanimations-base64",
                F.Selector, F.Selector, F.Sprite, F.Tiles, F.Palette, F.Inverted, F.RadiusY,
                F.RadiusX, F.Damage, F.Health, F.EncodedAnimation);
            EnemySet(0x03, [0x00], "spr_twinrovamerged_1,spr_twinrova_1,spr_twinrova_2,spr_twinrova_3", Sequence(13));
            EnemySet(0x01, [0x00], "spr_twinrova_6,spr_twinrova_7,spr_twinrova_8,spr_twinrova_9,spr_twinrovamerged_2", Sequence(10));
            EnemySet(0x5d, [0x00], null, [0]);
            EnemySet(0x5e, [0x00], null, [0]);
            Row(new(VisualDomain.Projectile, 0x4b, 0x00), ["4b", "00", null], [new Pose(0, Format.Full)]);
            Row(new(VisualDomain.Projectile, 0x4c, 0x00), ["4c", "00", null], [new Pose(0, Format.Full), new Pose(1, Format.Full)]);
            Row(new(VisualDomain.Projectile, 0x4d, 0x00), ["4d", "00", null], [new Pose(0, Format.Full)]);
            Row(new(VisualDomain.Projectile, 0x4e, 0x00), ["4e", "00", null], [new Pose(0, Format.Full)]);

            Table("objects/twinrova_snow_debris", "sprite\ttile-base\tpalette\tinverted\tanimation\tsource",
                F.Sprite, F.Tiles, F.Palette, F.Inverted, F.Animation, F.Source);
            Row(Interaction(0x09), [null, "breakTileDebris.s:interactionCode09"], [0]);

            Table("objects/vasu_shop_animations", "interaction-id\tanimation\tencoded-animation",
                F.Selector, F.Selector, F.Animation);
            AnimationSet(Interaction(0x89), 9);
            AnimationSet(Interaction(0xe5), 2);

            Table("objects/veran_fairy_actors", "id\tsubid\tsprites\ttile-base\tpalette\tsource-grayscale-inverted\tradius-y\tradius-x\tdamage-quarters\thealth\tanimations-base64",
                F.Selector, F.Selector, F.Sprite, F.Tiles, F.Palette, F.Inverted, F.RadiusY,
                F.RadiusX, F.Damage, F.Health, F.EncodedAnimation);
            EnemySet(0x06, [0x00], "spr_veran_human,spr_darklink,spr_fairyveran_1", Sequence(7));
            EnemySet(0x64, [0x00], null, Sequence(4));
            Row(new(VisualDomain.Projectile, 0x2d, 0x00), ["2d", "00", null], [new Pose(0, Format.Full), new Pose(1, Format.Full)]);
            Row(new(VisualDomain.Projectile, 0x2f, 0x00), ["2f", "00", null], [new Pose(0, Format.Full)]);

            Table("objects/veran_final_actors", "id\tsubid\tsprites\ttile-base\tpalette\tsource-grayscale-inverted\tradius-y\tradius-x\tdamage-quarters\thealth\tanimations-base64",
                F.Selector, F.Selector, F.Sprite, F.Tiles, F.Palette, F.Inverted, F.RadiusY,
                F.RadiusX, F.Damage, F.Health, F.EncodedAnimation);
            EnemySet(0x02, [0x00], "spr_beetleveran,spr_spiderveran,spr_spiderbeeveran_1,spr_spiderbeeveran_2", Sequence(12));
            EnemySet(0x1f, [0x00], null, [0, 1]);
            Row(new(VisualDomain.Projectile, 0x56, 0x00), ["56", "00", null], Sequence(5, encoding: Format.Full));
            Row(new(VisualDomain.Projectile, 0x58, 0x00), ["58", "00", null], Sequence(5, encoding: Format.Full));

            Table("objects/veran_spider", "id\tsubid\tsprites\ttile-base\tpalette\tsource-grayscale-inverted\tradius-y\tradius-x\tdamage-quarters\thealth\tanimations-base64",
                F.Selector, F.Selector, F.Sprite, F.Tiles, F.Palette, F.Inverted, F.RadiusY,
                F.RadiusX, F.Damage, F.Health, F.EncodedAnimation);
            EnemySet(0x0f, [0x01], null, [0]);
        }

        private void AgesWorld()
        {
            Table("world/pirate_ship_visuals", "sprite\ttile-base\tpalette\tup\tright\tdown\tleft\tcrew-jump\tsource",
                F.Sprite, F.Tiles, F.Palette, F.Animation, F.Animation, F.Animation, F.Animation,
                F.Animation, F.Source);
            Row(Interaction(0xc2), [null, "object_code/ages/interactions/pirateShip.s;pirate.s"], [0], [1], [2], [3], [new Pose(2, Table: "interactionc4")]);
        }
    }
}
