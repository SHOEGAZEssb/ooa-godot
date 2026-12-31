using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadLinkMovement()
    {
        const string speed = "updateLinkSpeed_withParam@speedTable", swim = "linkSetSwimmingSpeed";
        const string top = "linkUpdateInAir", side = "linkUpdateInAir_sidescroll", flippers = "linkUpdateFlippersSpeed";
        const string feather = "parentItemCode_feather", featherSource = "featherParent.s:" + feather;
        const string mount = "setLinkMountingSpeed", dismount = "companionDismount";
        const string specials = "object_code/common/specialObjects/";
        int Value(string label, int offset) => _rom[_symbols[label] + offset];
        int Mode(int id) => Pointer(_symbols["specialObject00AnimationDataPointers"], id);
        int jump = Mode(0x18), cape = Mode(0x19);
        var rows = new StringBuilder("# key\tvalue\tsource\n");
        void Field(string key, int value, string source) => rows.Append($"{key}\t{value}\t{source}\n");
        void Link(string key, int value, string label) => Field(key, value, "link.s:" + label);
        void Frames(string prefix, int start, int count)
        {
            for (int i = 0; i < count; i++)
                Field(prefix + i, _rom[start + i * 3], $"data/{_game}/specialObjectAnimationData.s:animationData{start:x}");
        }
        void Gravity(string label, int full, int reduced, int limit, int operand)
        {
            Link("gravity", Value(label, full), label);
            Link("reduced-gravity", Value(label, reduced), label);
            Link("maximum-fall-speed", Value(label, limit) << 8, label);
            Field("jump-speed-z", (short)Word(_symbols[feather] + operand), featherSource);
        }
        Gravity(top, 90, 94, 107, _ages ? 62 : 50);
        Link("hole-standing-counter", Value(top, 142), top);
        Field("companion-mount-angle", Value(mount, 4), "commonCode.s:" + mount);
        Field("companion-jump-speed-raw", Value(mount, 18), "commonCode.s:" + mount);
        Field("companion-jump-speed-z", (short)(Value(mount, 22) | Value(mount, 25) << 8), "commonCode.s:" + mount);
        Field("companion-dismount-z", (sbyte)Value(dismount, 55), "commonCode.s:" + dismount);
        Field("companion-dismount-angle", Value(dismount, 49), "commonCode.s:" + dismount);
        Link("ice-velocity-interval", Value(speed, 9), speed);
        Link("jump-sound", Value(top, 54), top);
        Link("land-sound", Value(top, 147), top);
        Frames("animation-phase-", jump, 3);
        void Cape(string name, int value) => Field("cape-" + name, _ages ? 0 : value, "object_code/common/itemParents/featherParent.s");
        Cape("level", 2);
        Cape("speed-z", -128);
        Cape("minimum-speed-z", 256);
        Cape("phase-0", _rom[cape]);
        Cape("phase-1", _rom[cape + 3]);
        Cape("sound", Value(feather, 146));
        Table("metadata/top_down_air_constants", rows.ToString());

        const string escapedHeader = "# key`tvalue`tsource\n";
        rows.Clear().Append(escapedHeader);
        Gravity(side, 165, 174, 189, _ages ? 72 : 60);
        Link("water-exit-speed-z", (short)Word(_symbols["linkState01_sidescroll"] + (_ages ? 59 : 50)), "linkState01_sidescroll");
        Link("knockback-speed", Value("linkUpdateKnockback", 37), "linkUpdateKnockback");
        Link("ground-wall-mask", Value(side, 203), side);
        Link("ceiling-wall-mask", Value(side, 76), side);
        int landing = _ages ? 230 : 240;
        Link("landing-high-mask", Value(side, landing), side);
        Link("landing-high-offset", Value(side, landing + 2), side);
        Field("below-tile-offset", Value("sidescrollUpdateActiveTile", 17), "commonCode.s:sidescrollUpdateActiveTile");
        Link("bottom-boundary", Value(side, 219), side);
        Link("jump-sound", Value(side, 40), side);
        Link("land-sound", Value(side, landing + 22), side);
        Link("bottom-ladder-transition", _ages ? 0 : Value(side, 230), side);
        Link("normal-speed", Value(speed, 0), speed);
        Link("ice-velocity-interval", Value(speed, 9), speed);
        Field("platform-push-speed", 20, "circularSidescrollPlatform.s:sidescrollingPlatformCommon");
        Field("spike-tile", 2, "tileIndices.s:TILEINDEX_SS_SPIKE");
        Link("swim-speed", Value(swim, 10), swim);
        Link("fast-swim-speed", Value(swim, 6), swim);
        Frames("animation-phase-", jump, 3);
        Table("metadata/side_scroll_constants", rows.ToString());
        Table("metadata/ledge_jump_constants", "# key\tvalue\ninitial-speed-z\t-448\ntransition-speed-z\t-256\n" +
            $"gravity\t{Value(top, 90)}\njump-sound\t{Value(top, 54)}\nland-sound\t{Value(top, 147)}\n" +
            $"feet-offset\t5\nscan-step\t8\nmax-speed-length\t11\nanimation-phase-0\t{_rom[jump]}\nanimation-phase-1\t{_rom[jump + 3]}\nanimation-phase-2\t{_rom[jump + 6]}\n");

        rows.Clear().Append(escapedHeader);
        void Swim(string key, string label, int offset) => Field(key, Value(label, offset), specials + "link.s:" + label);
        Swim("base-speed", swim, 10);
        Swim("fast-speed", swim, 6);
        Swim("entry-updates", "overworldSwimmingState1", _ages ? 13 : 9);
        Swim("velocity-interval", swim, 18);
        Swim("burst-turn-updates", flippers, 28);
        Swim("burst-accelerate-updates", flippers, 46);
        Swim("burst-decelerate-updates", flippers, 87);
        Swim("burst-speed-step", flippers, 54);
        Swim("swim-sound", flippers, 49);
        Swim("dive-updates", "linkUpdateDiving", _ages ? 65 : 43);
        Frames("animation-frame-", Mode(11), 2);
        Frames("dive-animation-frame-", Mode(12), 2);
        Table("metadata/top_down_swim_constants", rows.ToString());
        if (_ages)
        {
            const string pressed = "linkUpdateVelocity@directionButtonPressed", mermaid = "linkUpdateVelocity@mermaidSuit";
            rows.Clear().Append(escapedHeader);
            Link("mermaid-entry-updates", Value("overworldSwimmingState1", 17), "overworldSwimmingState1");
            Link("mermaid-impulse-updates", Value(pressed, 9), pressed);
            Link("mermaid-impulse-counter", Value(pressed, 13), pressed);
            Link("mermaid-velocity-interval", Value(speed, 25), speed);
            Link("mermaid-target-speed", Value(speed, 21), speed);
            Link("mermaid-fast-target-speed", Value(mermaid, 15), mermaid);
            Table("metadata/mermaid_swim_constants", rows.ToString());
        }
        int warp = _symbols["warpTransition5_01"];
        string trigger = _ages ? "0\t00\t00\t00" : $"1\t{_rom[warp + 13]:x2}\t{_rom[warp + 32]:x2}\t{_rom[warp + 34]:x2}";
        Table("metadata/link_fall_landing", "# reads-tile`ttrampoline-tile`tgroup-mask`tgroup-value`tsource\n" +
            trigger + "\t" + specials + "link.s:warpTransition5_01\n");
        rows.Clear().Append("# kind`tindex`tvalue`tsource\n");
        rows.Append($"spawner\t0\t{(_ages ? 0x67 : 0x5f):x2}\tconstants/{_game}/interactions.s:INTERAC_COMPANION_SPAWNER\n");
        for (int i = 0, p = Mode(0x1b); i < 7; i++, p += 3)
            rows.Append($"parameter\t{i}\t{_rom[p + 2]:x2}\tdata/{_game}/specialObjectAnimationData.s:LINK_ANIM_MODE_FLUTE\n");
        for (int i = 0; i < 4; i++)
            rows.Append($"sound\t{i}\t{Value("parentItemCode_harp@sfxList", i):x2}\tobject_code/common/itemParents/harpFluteParent.s:@sfxList\n");
        foreach (int id in new[] { 0x510c, 0x510f })
            rows.Append($"text\t{id}\t{Base64(RawDialogue(id))}\ttext/{_game}/text.yaml:TX_{id:x4}\n");
        for (int i = 0; i < RoomsPerGroup; i++)
            if ((Value("companionCallableRooms", i >> 3) & 1 << (i & 7)) != 0)
                rows.Append($"room\t{i}\t01\tdata/{_game}/companionCallableRooms.s:companionCallableRooms\n");
        Table("objects/flute", rows.ToString());
    }
}
