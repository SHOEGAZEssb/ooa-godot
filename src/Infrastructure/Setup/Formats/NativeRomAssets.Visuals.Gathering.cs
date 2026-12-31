using System;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadGathering()
    {
        if (!_ages) return;
        ReadMakuScene();
        ReadRaftScene();
        var rows = new StringBuilder("# index`tid`tsubid`ty`tx`tvar03`tname`tsprite`ttile-base`tpalette`tdefault-animation`tanimation-0`tanimation-1`tanimation-2`tanimation-3`tanimation-4`tanimation-5`tanimation-6`tanimation-7`tanimation-8`tanimation-9`tanimation-10`tinitial-animation`textra-sprite\n");
        int index = 0;
        void Actor(string role, int id, int sub, int y, int x, int count = 11, int? initial = null)
        {
            var actor = InteractionGraphics(id, sub);
            rows.Append($"{index++}\t{id:x2}\t{sub:x2}\t{y:x2}\t{x:x2}\t00\t{role}\t{SpriteName(actor)}\t{actor.Tiles}\t{actor.Palette}\t{actor.Default}");
            for (int i = 0; i < 11; i++)
            {
                rows.Append('\t');
                if (i < count) rows.Append(ObjectPose($"interaction{id:x2}", i, includeTerminalLoop: true));
            }
            rows.Append($"\t{initial ?? actor.Default}\t");
            if (id is 0x36 or 0x37) rows.Append(SpriteName(actor with { Graphic = actor.Graphic + 1 }));
            rows.Append('\n');
        }
        void Entry(string role, string source, int i, int count = 11, int? initial = null)
        {
            int p = _symbols[source] + 1 + 4 * i;
            Actor(role, _rom[p], _rom[p + 1], _rom[p + 2], _rom[p + 3], count, initial);
        }
        const string stage = "nayruAndAnimalsInIntro";
        Entry("Nayru", stage, 0, 8, 4);
        Entry("Ralph", stage, 1, initial: 0);
        Entry("Bear", stage, 2, 3);
        Entry("Monkey", stage, 3, 9, 2);
        Entry("Rabbit", stage, 4, 10);
        Entry("Boy", stage, 5, initial: 0);
        Entry("Bird", stage, 6, 4);
        // unplaced Veran forms use the presentation table's common anchor.
        const int anchor = 0x58;
        Actor("GhostVeran", _rom[_symbols["impaSubid0@substateE"] + 17], 0, anchor, anchor, 1);
        Actor("HumanVeran", _rom[_symbols["runVeranGhostSubid0@substate2"] + 8], 0, anchor, anchor);
        Actor("RalphSword", 0x5e, 0, 0, 0);
        Entry("AftermathRalph", "objectData7725", 0, initial: 9);
        Entry("AftermathImpa", "objectData7725", 1, 10);
        Entry("VignetteGuy", "objectData7705", 0, initial: 3);
        Entry("VignetteOldMan", "objectData7705", 1, 5);
        Entry("VignetteGirl", "objectData7705", 2, initial: 1);
        Entry("VignetteBoy", "objectData771b", 0, initial: 1);
        Entry("VignetteLady", "objectData771b", 1);
        Actor("Exclamation", 0x9f, 0, 0, 0, 2);
        Table("cutscenes/nayru_intro_actors", rows.ToString());
        int nativeSet = _symbols["objectData7705"];
        if (_rom[nativeSet] != 0xf2 || _rom[nativeSet + 17] != 0xff)
            throw new System.IO.InvalidDataException("Nayru lightning vignette must be the four positioned source interactions.");
        Table("cutscenes/nayru_lightning_vignette_placements", "# index\tid\tsubid\ty\tx\n" +
            string.Join('\n', Enumerable.Range(0, 4).Select(i =>
            {
                int p = nativeSet + 1 + i * 4;
                return $"{i}\t{_rom[p]:x2}\t{_rom[p+1]:x2}\t{_rom[p+2]:x2}\t{_rom[p+3]:x2}";
            })) + "\n");
        int strikes = _symbols["interaction6b_subid05@lightningPositions"];
        int interval = _rom[_symbols["interaction6b_subid05@substate1"] + 5];
        int villagerSubId = _symbols["interactionOscillateXRandomly"] / BankSize;
        Table("cutscenes/nayru_lightning_vignette_strikes", "# index\ty\tx\tinterval\tvillager-subid\n" +
            string.Join('\n', Enumerable.Range(0, 4).Select(i =>
                $"{i}\t{_rom[strikes+2*i]:x2}\t{_rom[strikes+2*i+1]:x2}\t{interval}\t{villagerSubId:x2}")) + "\n");

        int note = _symbols["interactionCodea0@state0"], angle = _rom[note + 11], speed = _rom[note + 26] * 256 / 40;
        double radians = Math.PI * angle / 16;
        var music = InteractionGraphics(0xa0, 1);
        var bolt = new VisualActor(VisualDomain.Part, 0x27, 0).Resolve(_rom, _symbols);
        int frames = 0, duration = 0;
        for (int p = Pointer(_symbols["part27Animations"], 0); _rom[p + 2] != 255; p += NativeAnimation.FrameSize)
        {
            frames++;
            duration += _rom[p];
        }
        string flash = ObjectPose("part27", 0, parameters: false, length: frames);
        Table("cutscenes/nayru_intro_effects", "# name\tsprite\ttile-base\tpalette\tduration\tspeed\tangle\tsway\tvelocity-x-fixed\tvelocity-y-fixed\tanimation\n" +
            $"MusicNote\t{SpriteName(music)}\t{music.Tiles}\t{music.Palette}\t{_rom[note + 30]}\t{(speed / 256.0).ToString(System.Globalization.CultureInfo.InvariantCulture)}\t" +
            $"{angle}\t1\t{(int)(Math.Sin(radians) * speed)}\t{(int)(-Math.Cos(radians) * speed)}\t{ObjectPose("interactiona0", music.Default)}\n" +
            $"Lightning\t{SpriteName(bolt)}\t{bolt.Tiles}\t{bolt.Palette}\t{duration}\t0\t0\t0\t0\t0\t{flash}\n");

        int bear = _symbols["bear_state1@substate1"], monkey = _symbols["monkeySubid0State1@substate0"];
        int leap = _symbols["monkeySubid0State1@substate2"], rabbit = _symbols["rabbitSubid0@substate0"];
        int boy = _symbols["boyRunSubid00@substate0"], bird = _symbols["bird_runSubid0@substate1"];
        int flap = _symbols["bird_updateGravityAndHopWhenHitGround"];
        // rst_jumpTable leaves the low byte of the substate address in A. The monkey's first
        // escape lookup runs into the next animation table but still uses the monkey OAM.
        string escape = Base64(ObjectPose("interaction39", leap & 255));
        // Bear and rabbit keep their shocked animation when signal $10
        // installs the delay; their wait handlers call Animate in addition
        // to the common NPC animation tail. Bear keeps that tail on escape.
        Table("cutscenes/nayru_intro_flee", "# actor`tdelay`tangle`tspeed-raw`twait-jump-speed-z`twait-gravity`trepeat-wait-jump`tescape-jump-speed-z`tescape-gravity`trepeat-escape-jump`twait-for-landing`twait-animation`tescape-animation`tclear-escape-z-high`tinitial-escape-animation-base64`twait-animation-updates`tescape-animation-updates\n" +
            $"Bear\t{_rom[bear + 32]}\t{_rom[bear + 46]}\t{_rom[bear + 50]:x2}\t0\t0\t0\t0\t0\t0\t0\t-1\t{_rom[bear + 52]}\t0\t\t2\t2\n" +
            $"Monkey\t{_rom[monkey + 28]}\t{_rom[leap + 11]}\t{_rom[leap + 19]:x2}\t{(short)Word(leap + 61)}\t{_rom[leap + 55]}\t1\t{(short)Word(leap + 24)}\t{_rom[leap + 43]}\t1\t0\t{_rom[monkey + 30]}\t{_rom[leap + 51]}\t1\t{escape}\t1\t1\n" +
            $"Rabbit\t{_rom[rabbit + 30]}\t{_rom[rabbit + 44]}\t{_rom[rabbit + 48]:x2}\t0\t0\t0\t{(short)Word(rabbit + 50)}\t{_rom[rabbit + 67]}\t1\t0\t-1\t{_rom[rabbit + 56]}\t0\t\t2\t1\n" +
            $"Boy\t0\t{_rom[boy + 51]}\t{_rom[boy + 55]:x2}\t{(short)Word(boy + 29)}\t{_rom[boy + 40]}\t0\t0\t0\t0\t1\t{_rom[boy + 35]}\t0\t0\t\t1\t1\n" +
            $"Bird\t{_rom[bird + 12]}\t{_rom[bird + 36]}\t{_rom[bird + 40]:x2}\t{(short)Word(flap + 8)}\t{_rom[flap + 1]}\t1\t{(short)Word(bird + 42)}\t0\t0\t0\t{_rom[bird + 17]}\t{_rom[bird + 48]}\t1\t\t1\t1\n");
    }

    private void ReadMakuScene()
    {
        var tree = _placements.Single(o => o.Group == 0 && o.Room == 0x38 && o.Id == 0x87);
        int input = _symbols["interactionCode87@simulatedInput"], script = _symbols["makuTree_subid01Script_body"];
        int palette = _rom[_symbols["interactionCode87@subid01"] + 18], warp = _symbols["makuTreeDisappearingCutsceneHandler@warpDest"];
        int initial = _rom.AsSpan(_symbols["makuTreeDisappearingCutsceneHandler@paletteHeaders"], 4).IndexOf((byte)palette);
        var rows = new StringBuilder("# group\troom\tid\tsubid\tinitial-palette\tinput-idle\tinput-right\tinput-stop\tinput-up\tinput-tail\tintro-delay\tpost-intro\tfrown-delay\tdisappearance\tpost-ahh\tfinish-delay\tsource-transition\tdestination-group\tdestination-room\tdestination-position\tdestination-parameter\tdestination-transition\tanimation0\tanimation1\tanimation2\tanimation3\tanimation4\textra-sprite\ttextbox-position\tintro-base64\tahh-base64\thelp-base64\n");
        rows.Append($"{tree.Group}\t{tree.Room:x2}\t{tree.Id:x2}\t{tree.Sub:x2}\t{initial}");
        for (int i = 0; i < 5; i++) rows.Append($"\t{Word(input + i * 3)}");
        foreach (int i in new[] { 10, 14, 21, 28, 34, 40 })
            rows.Append($"\t{(_rom[script + i] == 0xd7 ? _rom[script + i + 1] : DelayFrames[_rom[script + i] & 15])}");
        // m_HardcodedWarpA is copied directly into wWarpDestVariables:
        // byte 2 is wWarpTransition (arrival handler/parameter), byte 4
        // is wWarpTransition2 (cutscene03 with the delayed fade flag).
        // The source tile's ordinary departure handler is not executed.
        int arrival = _rom[warp + 2], fade = _rom[warp + 4];
        if ((fade & 0x8f) != 0x83)
            throw new System.IO.InvalidDataException("Maku hardcoded warp must select delayed cutscene03.");
        const int fadeOutHandler = 2;
        rows.Append($"\t{fadeOutHandler}\t{_rom[warp] & 7}\t{_rom[warp + 1]:x2}\t{_rom[warp + 3]:x2}\t{(arrival >> 4) & 7}\t{arrival & 0x0f}");
        for (int i = 0; i < 5; i++) rows.Append('\t').Append(ObjectPose("interaction87", i, includeTerminalLoop: true));
        var props = InteractionGraphics(tree.Id, tree.Sub);
        rows.Append($"\t{SpriteName(props with { Graphic = props.Graphic + 1 })}\t2");
        foreach (int i in new[] { 13, 31, 37 })
            rows.Append('\t').Append(Base64(RawDialogue(0x500 + _rom[script + i]).Replace(@"\pos(2)", "")));
        Table("cutscenes/maku_tree_cutscene", rows.Append('\n').ToString());
    }

    private void ReadRaftScene()
    {
        int state = _symbols["interactionCodee6@subid0"], check = _symbols["interactionCodee6@state1"];
        int mounted = _symbols["interactionCodee6@mountedRaft"], move = _symbols["specialObjectCode_raft@updateMovement"];
        int park = _symbols["specialObjectCode_raft@notDismounting"], dismount = _symbols["specialObjectCode_raft@checkDismount"];
        int id = _rom[state + 20], oam = _symbols["specialObjectSetOamVariables@data"] + id * 2;
        int sheet = _symbols["specialObject13GfxPointers"], palette = _rom[oam + 1] & 7;
        var rows = new StringBuilder("# group\troom\tsubid\ty\tx\tinteraction-id\tspecial-id\tchanged-rooms-flag\tdimitri-state-address\tdimitri-mask\tpast-mask\tradius\tspeed\tknockback-speed\tdismount-collision\tdismount-delay\tdismount-walk\tsprite\twaiting-tile-base\twaiting-palette\twaiting-vertical\twaiting-horizontal\tmounted-palette\tmounted-vertical\tmounted-horizontal\tmounted-vertical-offsets\tmounted-horizontal-offsets\tvalid-tiles\tsource\tinner-radius\tinstrument-lock\tdismount-wait\tmounted-tile-base\tmounted-oam-flags\n");
        var poses = new string[2];
        var offsets = new string[2];
        for (int mode = 0; mode < 2; mode++)
        {
            int p = Pointer(_symbols["specialObject13AnimationDataPointers"], mode);
            var frames = new StringBuilder();
            var origins = new string[2];
            for (int i = 0; i < 2; i++, p += NativeAnimation.FrameSize)
            {
                int entry = sheet + 3 * _rom[p + 1];
                int cells = NativeAnimation.CellAddress(_rom, _symbols["specialObject13OamDataPointers"], _rom[entry] * 2, SpecialObjectOamBank);
                NativeAnimation.AppendFrame(frames, _rom, p, cells, true);
                origins[i] = ((Word(entry + 1) & 0x3fe0) - (_symbols["spr_raft"] & BankMask)).ToString("x");
            }
            poses[mode] = frames.ToString();
            offsets[mode] = string.Join(',', origins);
        }
        int tiles = _symbols["specialObjectCode_raft@raftCalculateAdjacentWallsBitset@validTiles"];
        string valid = string.Join(',', Enumerable.Range(0, 256).Select(i => _rom[tiles + i]).TakeWhile(tile => tile != 0).Select(tile => tile.ToString("x2")));
        foreach (var o in _placements.Where(o => o.Group == 1 && o.Id == 0xe6 && o.Op == 2))
        {
            var waiting = InteractionGraphics(o.Id, o.Sub);
            rows.Append($"{o.Group}\t{o.Room:x2}\t{o.Sub:x2}\t{o.Y:x2}\t{o.X:x2}\t{o.Id:x2}\t{id:x2}\t{_rom[state + 9]:x2}\t{Word(state + 1):x4}\t40\t80\t");
            rows.Append($"{_rom[check + 4]:x2}\t{_rom[move + 3]:x2}\t28\t{_rom[park + 48]:x2}\t{_rom[park + 7]:x2}\t{_rom[dismount + 23]:x2}\tspr_raft\t0\t{waiting.Palette}\t");
            rows.Append($"{ObjectPose("interactione6", 0)}\t{ObjectPose("interactione6", 1)}\t{palette}\t{poses[0]}\t{poses[1]}\t{offsets[0]}\t{offsets[1]}\t{valid}\t");
            rows.Append($"mainData.s:group{o.Group}Map{o.Room:X2}ObjectData;interactionCodee6;specialObjectCode_raft\t{_rom[mounted + 5]:x2}\t{_rom[mounted + 5]:x2}\t");
            rows.Append($"{_rom[_symbols["specialObjectCode_raft@state0"] + 28]:x2}\t{_rom[oam]:x2}\t{_rom[oam + 1]:x2}\n");
        }
        Table("cutscenes/raft", rows.ToString());
    }
}
