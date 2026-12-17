using System;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadSymmetry()
    {
        if (!_ages) return;
        var rows = new StringBuilder("# key`tvalue\n");
        void Value(string name, int value) => rows.Append($"{name}\t{value}\n");
        void Flag(string name, string flag)
        {
            int value = _symbols.Flags.IndexOf("GLOBALFLAG_" + flag);
            if (value < 0) throw new System.IO.InvalidDataException($"Missing Ages flag {flag}.");
            Value(name, value);
        }
        int Nut(int offset) => Operand("interactionCodeb1_body", offset);
        Value("placed-flag", Nut(0x12));
        Flag("sister-flag", "TALKED_TO_SYMMETRY_SISTER");
        Flag("brother-flag", "TALKED_TO_SYMMETRY_BROTHER");
        Flag("finished-flag", "FINISHEDGAME");
        Table("objects/symmetry_constants", rows.ToString());
        rows.Clear().Append("# key`tvalue\n");
        var nut = _placements.Single(p => p.Op == 2 && p.Id == 0xb1 && p.Sub == 0);
        Value("group", nut.Group);
        Value("room", nut.Room);
        Value("x", nut.X);
        Value("y", nut.Y);
        Value("placed-y", Nut(0xe4));
        Value("rise-wait", Nut(0x8f));
        Value("rise-distance", Nut(0xc0));
        Value("land-wait", Nut(0xfa));
        Value("gravity", Nut(0xed));
        Value("darken", unchecked((sbyte)Operand("darkenRoomLightly", 1)));
        Value("speed", Nut(0xd8));
        Value("stop-music", Nut(0xa1));
        Value("drop-sound", Nut(0xf3));
        Value("solve-sound", Nut(0xfd));
        Table("objects/tuni_nut_constants", rows.ToString());

        rows.Clear().Append("# key`tvalue\n");
        int Carpenter(int offset) => Operand("interactionCode9a", offset);
        int Pair(int offset) => Word(_symbols["interactionCode9a"] + offset);
        int Bridge(int offset) => Operand("interaction6b_bridgeToNuunSimpleScript", offset);
        var search = _placements.Single(p => p.Op == 1 && p.Id == 0x9a && p.Sub == 0xff);
        Value("bridge-flag", Carpenter(0x12));
        Flag("flute-flag", "GOT_FLUTE");
        Flag("talked-flag", "TALKED_TO_HEAD_CARPENTER");
        Value("zelda-flag", Carpenter(0x1f));
        Value("gravity", Carpenter(0x171));
        Value("jump-speed", unchecked((short)Pair(0x1a6)));
        Value("found-mask", Carpenter(0x110));
        Value("state-address", Pair(0x8c));
        Value("found-address", Pair(0xf7));
        Value("blocker-position", Carpenter(0x185));
        Value("blocker-tile", Carpenter(0x183));
        Value("boss-complete-x", Carpenter(0x12d));
        Value("bridge-top", Bridge(0x0a));
        Value("bridge-bottom", Bridge(0x14));
        Value("bridge-sound", Bridge(6));
        Value("search-exit-room", search.Room);
        Value("departure-gravity", Carpenter(0x1a0));
        Value("departure-speed", Carpenter(0x196));
        Value("jump-sound", Carpenter(0x1ac));
        Value("return-room", Operand("interactionCode9a@warpDest", 1));
        Value("return-position", Operand("interactionCode9a@warpDest", 3));
        Value("exit-boundary", Carpenter(0x76));
        Value("exit-push-x", Carpenter(0xb6));
        Value("exit-invincibility", -unchecked((sbyte)Carpenter(0x9a)));
        Value("mount-lock-frames", Carpenter(0x9f));
        Table("objects/carpenter_constants", rows.ToString());
        int text = Pair(0x7d);
        Table("objects/carpenter_leave_text", "# text-id`tmessage\n" + $"{text:x4}\t{Base64(Dialogue(text))}\n");
    }
}
