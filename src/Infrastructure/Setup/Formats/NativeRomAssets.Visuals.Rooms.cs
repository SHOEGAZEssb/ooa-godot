using System;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadRoomVisuals()
    {
        const int firstKey = 0x42;
        var keys = new StringBuilder("# group\troom\ttreasure\tsubid\tsprite\ttile-base\tpalette\tanimation\tsource\n");
        for (int group = 0; group < (_ages ? 6 : 1); group++)
        for (int p = Pointer(_symbols["nextToOverworldKeyhole@roomsWithKeyholesTable"], group); _rom[p] != 0; p += 2)
        {
            int room = _rom[p], item = _rom[p + 1], sub = item - firstKey;
            var graphic = InteractionGraphics(0x18, sub);
            keys.Append($"{group}\t{room:x2}\t{item:x2}\t{sub:x2}\t{SpriteName(graphic)}\t{graphic.Tiles:x2}\t{graphic.Palette:x2}\t");
            keys.Append($"{ObjectPose("interaction18", graphic.Default)}\tinteractableTiles.s:@group{group}/ROOM_{_game.ToUpperInvariant()}_{group:x}{room:x2}\n");
        }
        Table("objects/overworld_keyholes", keys.ToString());

        int bipin = _symbols["interactionCode28@bipin0"], update = _symbols["interactionCode28@updateSpeed"];
        int initial = _rom[bipin + 12], toggle = _rom[update + 22];
        Table("objects/running_bipin", "# speed-raw\tinitial-angle\tminimum-x\tspan-x\treverse-angle-xor\tinitial-animation\tanimation-toggle-xor\tinitial-animation-data\talternate-animation-data\tsource\n" +
            $"{_rom[bipin + 4]:x2}\t{_rom[bipin + 8]:x2}\t{_rom[update + 7]:x2}\t{_rom[update + 9]:x2}\t{_rom[update + 16]:x2}\t{initial:x2}\t{toggle:x2}\t" +
            $"{ObjectPose("interaction28", initial)}\t{ObjectPose("interaction28", initial ^ toggle)}\tobject_code/common/interactions/bipin.s:@bipin0;@updateSpeed\n");

        if (!_ages) return;
        var rabbit = _placements.First(o => o.Group == 1 && o.Room == 0x84 && o.Id == 0x4b);
        int stone = _rom[_symbols["interactionCode4b_body@setStonePaletteAndAnimation"] + 1];
        Table("objects/stone_rabbit", "# group\troom\tid\tsubid\tpalette\tanimation-index\tcollision-radius\tanimation\tsource\n" +
            $"{rabbit.Group}\t{rabbit.Room:x2}\t{rabbit.Id:x2}\t{rabbit.Sub:x2}\t{stone:x2}\t{stone:x2}\t{_rom[_symbols["interactionCode4b_body@initSubid6"] + 25]:x2}\t" +
            $"{ObjectPose("interaction4b", stone)}\tmainData.s:{rabbit.Label};rabbitMain.s:@initSubid6;rabbitMain.s:@state1\n");
        ReadChevalItems();
        ReadLynnaStates();
        ReadGroundItems();
    }

    private int VisualTreasureRecord(int key)
    {
        int p = _symbols["treasureObjectData"] + 4 * (key >> 8);
        return (_rom[p] & 0x80) == 0 ? p : Pointer(p + 1, 0) + 4 * (key & 255);
    }

    private void ReadChevalItems()
    {
        int logic = _symbols["interaction6b_subid0a"], script = _symbols["interaction6b_subid0aScript"];
        int first = _rom[logic + 17], flag = 1 << ((_rom[logic + 9] >> 3) & 7);
        foreach (bool rope in new[] { false, true })
        {
            var o = _placements.Single(o => o.Id == 0x6b && o.Sub == first + (rope ? 1 : 0));
            int give = _symbols["interaction6b_subid0aScript@" + (rope ? "chevalRope" : "bombs")] + (rope ? 0 : 3);
            int key = BigWord(give + 1), wait = DelayFrames[_rom[give + (rope ? 7 : 3)] & 15];
            var graphic = InteractionGraphics(o.Id, o.Sub);
            Table($"objects/room{o.Group}{o.Room:x2}_interactions",
                "# group`troom`torder`tid`tsubid`ty`tx`tvar03`titem-room-flag`ttreasure-object`ttreasure-id`ttreasure-subid`ttreasure-parameter`tpost-grant-wait`tcollision-radius-y`tcollision-radius-x`tpickup-distance`t" +
                (rope ? "remembered-id-value`t" : "") + "sprite`ttile-base`tpalette`tanimation-index`tanimation`tsource\n" +
                $"{o.Group}\t{o.Room:x2}\t{o.Order}\t{o.Id:x2}\t{o.Sub:x2}\t{o.Y:x2}\t{o.X:x2}\t{o.Sub - first:x2}\t{flag:x2}\t" +
                $"{_symbols.Treasures[(ushort)key]}\t{key >> 8:x2}\t{key & 255:x2}\t{_rom[VisualTreasureRecord(key) + 1]:x2}\t{wait}\t" +
                $"{_rom[script + 1]:x2}\t{_rom[script + 2]:x2}\t0e\t" + (rope ? $"{_rom[give + 6]:x2}\t" : "") +
                $"{SpriteName(graphic)}\t{graphic.Tiles:x2}\t{graphic.Palette:x2}\t{graphic.Default:x2}\t{ObjectPose("interaction6b", graphic.Default)}\tmainData.s:{o.Label}\n");
        }
        var rows = new StringBuilder("# order`tkind`tid`tsubid`ty`tx`tvar03`tsprite`ttile-base`tpalette`tanimation-index`tanimation`tsource\n");
        foreach (var o in _placements.Where(o => o.Group == 5 && o.Room == 0xbf && o.Op == 2))
        {
            bool lever = o.Id == 0x61, block = o.Sub == 0x0d;
            string kind = lever ? "lever" : block ? "sliding-block" : "flippers";
            int variant = lever ? 0 : block ? o.X >= 0xc0 ? 1 : 0 : o.Sub - first;
            var graphic = InteractionGraphics(o.Id, o.Sub);
            string sprite = $"{SpriteName(graphic)}\t{graphic.Tiles:x2}\t{graphic.Palette:x2}";
            rows.Append($"{o.Order}\t{kind}\t{o.Id:x2}\t{o.Sub:x2}\t{o.Y:x2}\t{o.X:x2}\t{variant:x2}\t{sprite}\t{graphic.Default:x2}\t");
            rows.Append($"{ObjectPose($"interaction{o.Id:x2}", graphic.Default)}\tmainData.s:{o.Label}\n");
            if (!lever) continue;
            rows.Append($"{o.Order + 1}\tlever-connection\t{o.Id:x2}\t80\t{o.Y:x2}\t{o.X:x2}\t00\t{sprite}\t02\t");
            rows.AppendJoin('^', Enumerable.Range(2, 5).Select(i => ObjectPose("interaction61", i)));
            rows.Append("\tlever.s:interactionCode61/@updateLeverConnectionObject\n");
        }
        Table("objects/room5bf_interactions", rows.ToString());
        int leverInit = _symbols["interactionCode61@state0"], pull = _symbols["interactionCode61@substate0"];
        int squish = _symbols["interaction6b_subid0d@state0"], flippers = _symbols["interaction6b_subid0aScript@flippers"];
        int reward = BigWord(flippers + 1);
        Table("objects/room5bf_constants", "# group`troom`titem-room-flag`ttreasure-id`ttreasure-subid`ttreasure-parameter`tlever-length`tpull-speed`tlever-radius-y`tlever-radius-x`tlink-y-offset`tblock-radius`tdistance-mask`tdistance-shift`tsquish-y`tsquish-x`tsquish-range`tconnection-step`tpost-grant-wait`tcollision-radius-y`tcollision-radius-x`tpickup-distance`tmove-sound`tfull-sound`tsource\n" +
            $"5\tbf\t{flag:x2}\t{reward >> 8:x2}\t{reward & 255:x2}\t{_rom[VisualTreasureRecord(reward) + 1]:x2}\t" +
            $"{_rom[_symbols["interactionCode61@leverLengths"] + 3]:x2}\t{_rom[pull + 30]:x2}\t{_rom[leverInit + 51]:x2}\t{_rom[leverInit + 54]:x2}\t" +
            $"{_rom[leverInit + 96]:x2}\t{_rom[squish + 9]:x2}\t{_rom[squish + 40]:x2}\t02\t{_rom[squish + 79]:x2}\t{_rom[squish + 78]:x2}\t{_rom[squish + 76]:x2}\t" +
            $"10\t{DelayFrames[_rom[flippers + 3] & 15]}\t{_rom[script + 1]:x2}\t{_rom[script + 2]:x2}\t0e\t{_rom[pull + 86]:x2}\t{_rom[_symbols["interactionCode61@updatePullOffset"] + 13]:x2}\t" +
            "miscellaneous1.s:interaction6b_subid0a/0d;lever.s:interactionCode61\n");
        var impa = _placements.Single(o => o.Group == 3 && o.Room == 0x9e && o.Id == 0x4f);
        int stairs = _symbols["impaNpc_subid00@state0"];
        Table("objects/nayru_house", "# group\troom\tinteraction-id\tsubid\tstair-position\tstair-tile\tpreserve-rendered\tsource\n" +
            $"{impa.Group}\t{impa.Room:x2}\t{impa.Id:x2}\t{impa.Sub:x2}\t{_rom[stairs + 1]:x2}\t{_rom[stairs + 4]:x2}\t1\timpaNpc.s:impaNpc_subid00\n");
    }

    private void ReadLynnaStates()
    {
        var states = new StringBuilder("# actor\tphase\tgroup\troom\tid\tsubid\ty\tx\tpalette-kind\tpalette\tinitial-animation\tanimation-mode\tbehavior\ttext-id\tanimation\tsource\tutf8-base64\n");
        int stone = _symbols["interactionCode3c@initSubid0d"], restored = _symbols["interactionCode3c@initSubid0d@notStone"];
        int lady = _symbols["interactionCode3d@initSubid0"];
        foreach (var o in _placements.Where(o => o.Group == 2 && o.Room == 0x0e && o.Op == 2))
        foreach (bool saved in new[] { false, true })
        {
            bool boy = o.Id == 0x3c, frozen = boy && !saved;
            int x = !saved ? o.X : _rom[boy ? restored + 1 : lady + 18];
            int palette = boy ? _rom[saved ? restored + 9 : stone + 14] : InteractionGraphics(o.Id, o.Sub).Palette;
            int pose = boy ? frozen ? _rom[stone + 24] : InteractionGraphics(o.Id, o.Sub).Default : _rom[lady + 1];
            int text = frozen ? 0 : BigWord(_symbols[boy ? "boySubid0dScript" : saved ? "oldLadySubid0Script@notStone" : "oldLadySubid0Script"] + (saved ? 1 : 5));
            string source = !boy ? "oldLady.s:@initSubid0;oldLadySubid0Script" : frozen ? "boy.s:@initSubid0d;boyRunSubid0d" : "boy.s:@@notStone;boySubid0dScript";
            states.Append($"{(boy ? "boy" : "old-lady")}\t{(saved ? "after" : "before")}-saved-nayru\t{o.Group}\t{o.Room:x2}\t{o.Id:x2}\t{o.Sub:x2}\t{o.Y:x2}\t{x:x2}\t");
            states.Append($"{(frozen ? "palh-a2" : "standard")}\t{palette:x2}\t{pose:x2}\t{(frozen ? "fixed" : "directional")}\t");
            states.Append($"{(frozen ? "push" : saved ? "face-animate" : "animate")}\t{text:x4}\t{ObjectPose($"interaction{o.Id:x2}", pose)}\t{source}\t{(text == 0 ? "" : Base64(Dialogue(text)))}\n");
        }
        Table("objects/room20e_npc_states", states.ToString());
    }

    private void ReadGroundItems()
    {
        var items = new StringBuilder("# group\troom\torder\ty\tx\ttreasure-object\tsprite\ttile-base\tpalette\tanimation\tcompletion-text-id\tcompletion-text-base64\trequire-room-item-clear\tset-room-item\tstate-address\tstate-mask\tstate-value\trequire-treasure-clear\tspawn-mode\tgrab-mode\tinitial-speed-z\tgravity\tmove-speed\tsource\tsource-grayscale-inverted\tnative-spawner\n");
        int heart = Word(_symbols["interactiondc_subid07"] + 9), gloves = _symbols["interactionCode74"];
        int jump = _symbols["interactionCode60@m5State1"], fall = _symbols["interactionCode60@m5State2"];
        foreach (var o in _placements.Where(o => o.Op == 2 && o.Id == 0xdc && o.Sub == 7).Concat(_placements.Where(o => o.Op == 2 && o.Id == 0x74)))
        {
            bool piece = o.Id == 0xdc;
            int key = piece ? heart : _rom[gloves + 12] << 8, reward = VisualTreasureRecord(key);
            var props = InteractionGraphics(0x60, _rom[reward + 3]);
            items.Append($"{o.Group}\t{o.Room:x2}\t{o.Order}\t{o.Y:x2}\t{o.X:x2}\t{_symbols.Treasures[(ushort)key]}\t{SpriteName(props)}\t{props.Tiles}\t{props.Palette}\t");
            items.Append($"{ObjectPose("interaction60", props.Default)}\t");
            if (piece) items.Append($"0049\t{Base64(RawDialogue(0x49))}\t1\t1\t0000\t00\t00\t00\t");
            else items.Append($"0000\t\t0\t0\t{Word(gloves + 1):x4}\t{(1 << ((_rom[gloves + 4] >> 3) & 7)) | _rom[gloves + 8]:x2}\t{_rom[gloves + 8]:x2}\t{key >> 8:x2}\t");
            items.Append($"{_rom[reward] >> 4}\t{_rom[reward] & 3}\t");
            if (piece) items.Append("0\t0\t0\tmiscellaneous2.s:interactiondc_subid07\t1\t-\n");
            else items.Append($"{(short)Word(jump + 14)}\t{_rom[fall + 7]}\t{_rom[jump + 34]:x2}\trickysGloveSpawner.s:interactionCode74;treasure.s:@spawnMode5\t1\t{o.Id:x2}\n");
        }
        Table("objects/ground_treasures", items.ToString());
    }
}
