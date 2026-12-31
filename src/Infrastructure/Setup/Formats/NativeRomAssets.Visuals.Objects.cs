using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Linq;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private string ObjectPose(string actor, int index, bool parameters = true, bool explicitParameters = false, int? length = null, bool includeTerminalLoop = false, ICollection<int>? cursors = null)
    {
        int start = Pointer(_symbols[actor + "Animations"], index), pointers = _symbols[actor + "OamDataPointers"];
        int bank = (_ages ? 0x14 : 0x13) - (actor.StartsWith("enemy", StringComparison.Ordinal) || actor.StartsWith("item", StringComparison.Ordinal) ? 1 : 0);
        int count = 0, end = start, origin = start;
        bool loop = false;
        while (true)
        {
            if (++count > 64) throw new InvalidDataException($"Missing animation terminator in {actor} {index:x2}.");
            end += NativeAnimation.FrameSize;
            if (count == length || (_rom[end - 1] == 255 && (!includeTerminalLoop || _rom[end] != 255))) break;
            if (_rom[end] != 255) continue;
            int target = end + 1 + _rom[end + 1] - 256;
            // a second entry can begin midway through a repeating cycle (horizontal credits).
            if (target < origin)
            {
                origin = end = target;
                continue;
            }
            loop = target != start;
            break;
        }
        return new NativeAnimation(start, pointers, (byte)bank, (byte)count, parameters, loop, explicitParameters).Decode(_rom, cursors);
    }

    private void ReadObjectVisuals()
    {
        ReadMapleItems();
        ReadOwlStatues();
        // Terminal sparkle animations consume the native three-byte stream.
        // Resolve its initial animation from the actual interaction subid.
        var sparkleCursors = new StringBuilder("# subid\tanimation\tcursors\n");
        foreach (byte subid in new byte[] { 1, 2 })
        {
            var properties = new VisualActor(VisualDomain.Interaction, 0x84, subid).Resolve(_rom, _symbols);
            var cursors = new List<int>();
            string animation = ObjectPose("interaction84", properties.Default, includeTerminalLoop: true, cursors: cursors);
            sparkleCursors.Append($"{subid:x2}\t{animation}\t{string.Join(',', cursors.Select(cursor => cursor.ToString("x4")))}\n");
        }
        Table("objects/terminal_sparkle_animation_cursors", sparkleCursors.ToString());
        var beadCursors = new StringBuilder("# index\tanimation\tcursors\n");
        for (int index = 0; index < 16; index++)
        {
            var cursors = new List<int>();
            string animation = ObjectPose("part53", index, cursors: cursors);
            beadCursors.Append($"{index}\t{animation}\t{string.Join(',', cursors.Select(cursor => cursor.ToString("x4")))}\n");
        }
        Table("objects/blue_energy_bead_animation_cursors", beadCursors.ToString());
        var platforms = new StringBuilder("# size\tradius-x\tradius-y\tspeed\tsprite\ttile-base\tpalette\tsource-grayscale-inverted\tanimations-base64\n");
        int speed = _rom[_symbols["interactionCode79@state0"] + 25];
        for (byte size = 0; size < 6; size++)
        {
            var props = new VisualActor(VisualDomain.Interaction, 0x79, size).Resolve(_rom, _symbols);
            int radius = _symbols["interactionCode79@collisionRadii"] + 2 * size;
            string pose = ObjectPose("interaction79", props.Default, false);
            platforms.Append($"{size}\t{_rom[radius + 1]}\t{_rom[radius]}\t{speed}\tspr_dungeon_sprites\t{props.Tiles}\t{props.Palette}\t1\t{Base64(pose)}\n");
        }
        Table("objects/moving_platform_sizes", platforms.ToString());
        var shared = new StringBuilder("# kind\tindex\tsprite\ttile-base\tpalette\tanimation\tlow-y\tlow-x\n");
        foreach (bool eye in new[] { true, false })
        {
            byte id = (byte)(eye ? 0xe2 : 0x7e);
            var props = new VisualActor(VisualDomain.Interaction, id, 0).Resolve(_rom, _symbols);
            string pose = ObjectPose($"interaction{id:x2}", props.Default);
            for (int i = 0; i < (eye ? 8 : 1); i++)
            {
                int offset = _symbols["interactionCodee2@lowPositionValues"] + 2 * i;
                if (eye) shared.Append($"eye\t{i}\tspr_polsvoice_hardhatbeetle_spikedbeetle_beamon");
                else shared.Append("portal\t0\tspr_common_sprites");
                shared.Append($"\t{props.Tiles}\t{props.Palette}\t{pose}\t{(eye ? _rom[offset] : -1)}\t{(eye ? _rom[offset + 1] : -1)}\n");
            }
        }
        Table("objects/dungeon_shared_visuals", shared.ToString());
        if (!_ages) return;
        var birds = new StringBuilder("# subid\tanimation0\tanimation1\tanimation2\tanimation3\ttutorial-text\tutf8-base64\n");
        string poses = string.Join('\t', Enumerable.Range(0, 4).Select(i => ObjectPose("interactione3", i)));
        for (int i = 0; i < 10; i++)
        {
            int text = 0x320a + i;
            birds.Append($"{i:x2}\t{poses}\t{text:x4}\t{Base64(RawDialogue(text))}\n");
        }
        Table("objects/know_it_all_birds", birds.ToString());
    }

    private void ReadMapleItems()
    {
        var rows = new StringBuilder("# index\tsprite\ttile-base\tpalette\tanimation\tvalue\ttreasure\tnormal-parameter\tboosted-parameter\tboost-ring\trare-weight\tstandard-weight\tlink-weight\tunique-mask\tsource\n");
        for (int i = 0; i < 14; i++)
        {
            int frame = _symbols["partCode15@oamData"] + 3 * i;
            int treasure = _symbols["partCode15@itemDropTreasureTable"] + 4 * i;
            int mask = i is >= 1 and <= 4 ? _rom[_symbols["mapleSpawnItemDrops@itemBitmasks"] + i - 1] : 0;
            int rare = _rom[_symbols["maple_itemDropDistributionTable@rareItems"] + i];
            int standard = _rom[_symbols["maple_itemDropDistributionTable@standardItems"] + i];
            int link = _rom[_symbols["maple_linkItemDropDistribution"] + i];
            // the heart piece is created via createTreasure, bypassing the giveTreasure parameter pair.
            int normal = i == 0 ? _rom[_symbols["partCode15@func_4e6e"] + 1] : _rom[treasure + 2];
            int boosted = i == 0 ? normal : _rom[treasure + 3];
            string sprite = i < 5 ? "spr_quest_items_5" : "spr_common_items";
            string pose = ObjectPose("part14", _rom[frame + 2], false, length: 1);
            rows.Append($"{i}\t{sprite}\t{_rom[frame]}\t{_rom[frame + 1]}\t{pose}\t{_rom[_symbols["mapleItemValues"] + i]}\t");
            rows.Append($"{_rom[treasure]}\t{normal}\t{boosted}\t{(sbyte)_rom[treasure + 1]}\t{rare}\t{standard}\t{link}\t{mask}\t");
            rows.Append("itemFromMaple.s:@oamData/@itemDropTreasureTable\n");
        }
        Table("objects/maple_items", rows.ToString());
    }

    private void ReadOwlStatues()
    {
        int init = _symbols["partCode13"], floor = _symbols["partCode13@state0"], solid = _symbols["objectMakeTileSolid"];
        int activate = _symbols["partCode13@state2"], speak = _symbols["partCode13@state3"];
        int offsets = _symbols["partCode13@owlStatueSparkleOffset"];
        byte sub = _rom[activate + 36] == 0x2c ? _rom[activate + 38] : (byte)0;
        var statue = new VisualActor(VisualDomain.Part, 0x13, 0).Resolve(_rom, _symbols);
        var spark = new VisualActor(VisualDomain.Interaction, 0x84, sub).Resolve(_rom, _symbols);
        string idle = ObjectPose("part13", 0), speaking = ObjectPose("part13", 1), glow = ObjectPose("interaction84", spark.Default);
        string pairs = string.Join(';', Enumerable.Range(0, 6).Select(i => $"{(sbyte)_rom[offsets + 2 * i + 1]},{(sbyte)_rom[offsets + 2 * i]}"));
        string sprite = _ages ? "spr_roller_owl_barrier_orb" : "spr_roller_owl_magnetspinner";
        string sparkle = _ages ? "spr_triforce_sparkle_vineseed_bookofseals" : "spr_triforce_sparkle";
        var rows = new StringBuilder("# subid\ttext-id\tutf8-base64\tsprite\ttile-base\tpalette\tcollision-mode\tradius-y\tradius-x\tdamage\thealth\tidle-animation\tspeaking-animation\tfloor-tile\tfloor-collision\tmystery-collision\tactivation-counter\tspeaking-counter\ttext-counter\tsparkle-offsets\tsparkle-sprite\tsparkle-tile-base\tsparkle-palette\tsparkle-animation\tsource\tsparkle-subid\n");
        var placed = _objectInstructions.Values.Where(obj => obj.Op == 8 && obj.Id == 0x13).Select(obj => obj.Sub);
        var subIds = _ages ? Enumerable.Range(0, 20).Concat(placed) : placed;
        foreach (int i in subIds.Distinct().Order())
        {
            int text = _rom[speak + 20] * 256 + i;
            rows.Append($"{i:x2}\t{text:x4}\t{Base64(RawDialogue(text))}\t{sprite}\t{statue.Tiles:x2}\t{statue.Palette}\t{_rom[statue.Address + 1]:x2}\t");
            rows.Append($"{statue.RadiusY}\t{statue.RadiusX}\t{statue.Damage:x2}\t{statue.Health:x2}\t{idle}\t{speaking}\t");
            rows.Append($"{_rom[floor + 13]:x2}\t{_rom[solid + 4]:x2}\t{_rom[init + 6]:x2}\t{_rom[init + 21]}\t{_rom[activate + 6]}\t{_rom[speak + 14]}\t");
            rows.Append($"{pairs}\t{sparkle}\t{spark.Tiles:x2}\t{spark.Palette}\t{glow}\tobject_code/common/parts/owlStatue.s:partCode13+TX_{text:x4}\t{sub}\n");
        }
        Table("objects/owl_statues", rows.ToString());
    }
}
