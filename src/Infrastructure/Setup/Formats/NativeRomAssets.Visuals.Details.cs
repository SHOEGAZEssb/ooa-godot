using System;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadSceneDetails()
    {
        if (!_ages) return;
        ReadTokayItems();
        ReadRockEffects();

        string HexList(string name, int count) => string.Join(',', Enumerable.Range(0, count).Select(i => _rom[_symbols[name] + i].ToString("x2")));
        var dog = new StringBuilder("# key\tvalue\n");
        dog.Append($"counters\t{HexList("mamamuDog_randomCounterValues", 8)}\n");
        for (int i = 0; i < 4; i++) dog.Append($"animation-{i}\t{ObjectPose("interaction54", i)}\n");
        dog.Append($"roaming-map0\t{HexList("dog_setTargetPositionIndex@map0", 14)}\nroaming-text\t{Base64(RawDialogue(0x7f))}\n");
        Table("cutscenes/mamamu_dog", dog.ToString());

        var vire = _placements.Single(o => o.Group == 4 && o.Room == 0xe6 && o.Id == 0xb8);
        var props = InteractionGraphics(vire.Id, vire.Sub);
        Table("cutscenes/vire_entrance", "# group\troom\torder\ty\tx\tsprite\ttile-base\tpalette\tanimation\tinit-speed\tinit-sound\tsource\n" +
            $"{vire.Group}\t{vire.Room:x2}\t{vire.Order}\t{vire.Y:x2}\t{vire.X:x2}\t{SpriteName(props)}\t{props.Tiles}\t{props.Palette}\t" +
            $"{ObjectPose("interactionb8", props.Default)}\t{_rom[_symbols["vire_setScript"] + 12]}\t{_rom[_symbols["vire_subid0@state0"] + 9]}\t" +
            $"objects/ages/mainData.s:{vire.Label};vire.s:vire_subid0\n");

        int run = _symbols["rickyStateASubstate3"], hop = _symbols["rickyStateASubstate7"];
        Table("cutscenes/ricky_departure", "# air-animation`tground-animation-base`tpunch-animation`tdiagonal-angle`twall-probe-angle`texit-angle`thop-delay`tleft-mask`tsource\n" +
            $"{_rom[_symbols["rickyStateASubstate2"] + 29]:x2}\t{_rom[run + 13]:x2}\t{_rom[_symbols["rickyStateASubstate5"] + 13]:x2}\t" +
            $"{_rom[run + 4]:x2}\t{_rom[hop + 8]:x2}\t{_rom[hop + 18]:x2}\t8\t{1 << ((_rom[_symbols["rickyStateASubstate7@leftScreen"] + 17] >> 3) & 7):x2}\t" +
            "object_code/common/specialObjects/ricky.s:rickyStateASubstate2-7 (ROM_AGES)\n");

        var wreck = new StringBuilder("# subid\tsprite\ttile-base\tpalette\tanimation\tduration\n");
        foreach (int sub in new[] { 0, 1, 2, 8 })
        {
            props = sub == 8 ? InteractionGraphics(8, 0) : InteractionGraphics(0x64, sub);
            wreck.Append($"{sub}\t{SpriteName(props)}\t{props.Tiles}\t{props.Palette}\t");
            wreck.Append($"{ObjectPose(sub == 8 ? "interaction08" : "interaction64", sub == 2 ? 1 : 0)}\t{(sub == 8 ? 20 : 0)}\n");
        }
        Table("cutscenes/raftwreck_effects", wreck.ToString());

        var vines = new StringBuilder("# subid\tdefault-position\tsprite\ttile-base\tpalette\tsource-grayscale-inverted\tanimation\tspeed-raw\tpush-delay\tmove-frames\tcliff-overlap-radius\tcliff-ground-proximity\tcliff-debris-interaction\tcollision-radius-y\tcollision-radius-x\tsource\n");
        var vine = new VisualActor(VisualDomain.Enemy, 0x62, 0).Resolve(_rom, _symbols);
        int start = _symbols["vineSprout_state0"], cliff = _symbols["vineSprout_linkJumpingDownCliff"];
        for (int sub = 0; sub < 6; sub++)
        {
            int position = _rom[_symbols["vineSprout_getDefaultPosition@defaultVinePositions"] + sub];
            vines.Append($"{sub:x2}\t{position:x2}\t{SpriteName(vine)}\t{vine.Tiles}\t{vine.Palette}\t1\t{ObjectPose("enemy62", 0)}\t");
            vines.Append($"{_rom[start + 29]:x2}\t{_rom[start + 25]}\t{_rom[_symbols["vineSprout_state1"] + 132]}\t");
            vines.Append($"{_rom[_symbols["vineSprout_checkLinkInSprout"] + 11]}\t{_rom[cliff + 11]}\t{_rom[_symbols["vineSprout_destroy"] + 1]:x2}\t");
            vines.Append($"{vine.RadiusY}\t{vine.RadiusX}\t");
            vines.Append($"object_code/ages/enemies/vineSprout.s:ENEMY_VINE_SPROUT+{sub:x2};data/ages/enemyData.s\n");
        }
        Table("objects/vine_sprouts", vines.ToString());

        var troy = _placements.Single(o => o.Group == 3 && o.Room == 0xfb && o.Id == 0xca);
        int loop = _symbols["troySubid1Script@loop"], choice = _symbols["troy_chooseRandomAnimalText"];
        int first = BigWord(loop + 9), repeat = BigWord(loop + 19);
        var house = new StringBuilder("# group\troom\tid\tsubid\troom-flag\trandom-mask\tchoice\tfirst-text-id\trepeat-text-id\tanimal-text-id\tsource\tfirst-utf8-base64\trepeat-utf8-base64\tanimal-utf8-base64\n");
        for (int i = 0; i <= _rom[choice + 4]; i++)
        {
            int text = (first & 0xff00) + _rom[choice + 6] + i;
            house.Append($"{troy.Group}\t{troy.Room:x2}\t{troy.Id:x2}\t{troy.Sub:x2}\t{_rom[loop + 2]:x2}\t{_rom[choice + 4]:x2}\t{i:x2}\t");
            house.Append($"{first:x4}\t{repeat:x4}\t{text:x4}\tmainData.s:{troy.Label};troy.s:@subid1;scriptHelper.s:troySubid1Script\t");
            house.Append($"{Base64(RawDialogue(first))}\t{Base64(RawDialogue(repeat))}\t{Base64(RawDialogue(text))}\n");
        }
        Table("objects/troy_house", house.ToString());
    }

    private void ReadRockEffects()
    {
        var chip = InteractionGraphics(0x92, 6);
        var worker = InteractionGraphics(0x57, 0);
        int pick = _symbols["interactionCode57@subid00"], create = _symbols["interactionCode57@createDirtChips"];
        int rock = _symbols["fallingRock_subid06@state0"], angles = _symbols["fallingRock_subid06@angles"];
        Table("objects/room148_pickaxe", "# worker-sprite\tworker-tile-base\tworker-palette\twork-animation\ttalk-animation\tdebris-sprite\tdebris-tile-base\tdebris-animation\ttext-id\tutf8-base64\tsound\tdebris-count\toffset-y\toffset-x\tspeed\tspeed-z\tgravity\tangle-0\tangle-1\tdebris-palette\n" +
            $"{SpriteName(worker)}\t{worker.Tiles}\t{worker.Palette}\t{ObjectPose("interaction57", 2)}\t{ObjectPose("interaction57", 3)}\t" +
            $"{SpriteName(chip)}\t{chip.Tiles}\t{ObjectPose("interaction92", 1)}\t1b00\t{Base64(RawDialogue(0x1b00))}\t" +
            $"{_rom[pick + 26]}\t{_rom[create + 2]}\t{_rom[create + 35]}\t{_rom[create + 50]}\t{_rom[rock + 43]}\t{(short)(_rom[rock + 50] * 256 + _rom[rock + 47])}\t" +
            $"{_rom[_symbols["fallingRock_updateSpeedAndDeleteWhenLanded"] + 1]}\t{_rom[angles]}\t{_rom[angles + 1]}\t{_rom[pick + 37]}\n");

        var blue = InteractionGraphics(0x92, 4);
        int count = _rom[_symbols["func_6bca"] + 7];
        string debris = string.Join('\t', Enumerable.Range(0, count).Select(i => _rom[_symbols["fallingRock_subid02@angles"] + i].ToString("x2")));
        Table("cutscenes/shooting_gallery_debris", "# sprite\ttile-base\tblue-palette\tred-palette\tanimation\tcount\tlifetime\tspeed\tangle0\tangle1\tangle2\tangle3\tsource\n" +
            $"{SpriteName(blue)}\t{blue.Tiles}\t{blue.Palette}\t{InteractionGraphics(0x92, 5).Palette}\t{ObjectPose("interaction92", blue.Default)}\t{count}\t" +
            $"{_rom[_symbols["fallingRock_subid05@state0"] + 9]}\t{_rom[_symbols["fallingRock_subid02@state0"] + 56]}\t{debris}\tball.s:func_6bca;fallingRock.s:fallingRock_subid04/subid05\n");
    }

    private void ReadTokayItems()
    {
        var holders = new StringBuilder("# subid\ttreasure\titem-graphic\tgrant-object\tgrant-subid\tgrant-parameter\titem-sprite\titem-tile-base\titem-palette\titem-animation\n");
        int give = _symbols["tokayGiveItemToLink"];
        for (int i = 0; i < 5; i++)
        {
            int sub = i + _rom[give + 16], id = _rom[_symbols["tokayIslandStolenItems"] + i];
            int grant = _rom[give + (i == 0 ? 13 : 20)], key = id * 256 + grant;
            int icon = _rom[_symbols["tokayItemGraphics"] + i];
            var held = InteractionGraphics(0x63, icon);
            holders.Append($"{sub:x2}\t{id:x2}\t{icon:x2}\t{_symbols.Treasures[(ushort)key]}\t{grant:x2}\t{_rom[VisualTreasureRecord(key) + 1]:x2}\t");
            holders.Append($"{SpriteName(held)}\t{held.Tiles:x2}\t{held.Palette:x2}\t{ObjectPose("interaction63", held.Default)}\n");
        }
        Table("objects/tokay_item_holders", holders.ToString());
        var meat = InteractionGraphics(0x8c, 0);
        int food = _symbols["interactionCode8c@state0"];
        Table("objects/wild_tokay_meat_constants", "# key\tvalue\ttext\n" +
            $"sound-fall\t{_rom[food + 59]}\t-\nsound-land\t{_rom[food + 73]}\t-\nmeat-sprite\t0\t{SpriteName(meat)}\n" +
            $"meat-tile-base\t{meat.Tiles}\t-\nmeat-palette\t{meat.Palette}\t-\nmeat-animation\t0\t{ObjectPose("interaction8c", meat.Default)}\n" +
            $"meat-start-y\t{_rom[food + 17]}\t-\nmeat-start-x\t{_rom[food + 16]}\t-\nmeat-start-z\t{(sbyte)_rom[food + 24]}\t-\n" +
            $"meat-fall-delay\t{_rom[food + 9]}\t-\nmeat-fall-gravity\t{_rom[food + 64]}\t-\nmeat-collision-radius\t{_rom[food + 11]}\t-\n" +
            $"meat-drop-life\t{_rom[_symbols["interactionCode8c@state2"] + 41]}\t-\n");

        var seed = InteractionGraphics(0x8f, 0);
        int arc = _symbols["interactionCode8f@state0"], flame = _symbols["interactionCode8f@state2"];
        Table("objects/tokay_rescue_ember", "# sprite\ttile-base\tpalette\tseed-animation\tflame-sprite\tflame-tile-base\tflame-palette\tflame-animation\tspeed-z\tgravity\tflame-counter\tsource\n" +
            $"{SpriteName(seed)}\t{seed.Tiles:x2}\t{seed.Palette:x2}\t{ObjectPose("interaction8f", seed.Default)}\tspr_common_sprites\t{_rom[flame + 13]:x2}\t{seed.Palette:x2}\t" +
            $"{ObjectPose("interaction8f", _rom[flame + 19])}\t{(short)Word(arc + 4)}\t{_rom[arc + 19]}\t{_rom[flame + 17]}\t" +
            "tokayCutsceneEmberSeed.s:interactionCode8f;interactionAnimations.s:interaction8fAnimations\n");

        var npc = _placements.Single(o => o.Group == 1 && o.Room == 0xac && o.Id == 0x48);
        int plant = _symbols["tokayAtSeedlingPlotScript@plantSeedling"];
        int decoration = _rom[plant + 20], subid = _rom[plant + 21];
        var plot = InteractionGraphics(decoration, subid);
        Table("objects/tokay_seedling_plot", "# group\troom\tnpc-id\tnpc-subid\tdecoration-id\tdecoration-subid\ty\tx\troom-flag\tspeed\tmove-counter\tplanted-x-offset\tintro-wait\tdone-wait\tsprite\ttile-base\tpalette\tanimation\tsource\n" +
            $"{npc.Group}\t{npc.Room:x2}\t{npc.Id:x2}\t{npc.Sub:x2}\t{decoration:x2}\t{subid:x2}\t{_rom[plant + 22]:x2}\t{_rom[plant + 23]:x2}\t" +
            $"80\t{_rom[plant + 10]:x2}\t{_rom[plant + 12]:x2}\t{_rom[_symbols["interactionCode48@initSubid11"] + 11]:x2}\t" +
            $"{DelayFrames[_rom[plant + 3] & 15]}\t{DelayFrames[_rom[plant + 26] & 15]}\t{SpriteName(plot)}\t{plot.Tiles:x2}\t{plot.Palette:x2}\t{ObjectPose("interaction80", plot.Default)}\t" +
            $"objects/ages/mainData.s:{npc.Label};scripts/ages/scripts.s:tokayAtSeedlingPlotScript;object_code/ages/interactions/tokay.s:@initSubid11;object_code/ages/interactions/decoration.s:interactionCode80\n");
    }
}
