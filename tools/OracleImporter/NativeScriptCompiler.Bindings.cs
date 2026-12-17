using System.Text;
using System.Text.RegularExpressions;
using static Oracles.Importer.NativeSymbols;

namespace Oracles.Importer;

internal static partial class NativeIndexCompiler
{
    private static ScriptSite? BindSite(string[] fields, ScriptPosition position, int line, byte[] rom,
        NativeSymbols bindings, Func<int, MessageStyle, string> message)
    {
        int at = position.Address;
        string operation = fields[4], arg = fields[6];
        string payload = Encoding.UTF8.GetString(Convert.FromBase64String(fields[8]));
        int op = rom[at];
        string handler = "";
        int group = 0;
        var style = MessageStyle.Normal;
        NativeAnimation? animation = null;
        Receiver receiver = operation switch
        {
            "native" => Receiver.Native,
            "nativeyield" => Receiver.NativeYield,
            "gate" => Receiver.Gate,
            "gatecontinue" => Receiver.GateContinue,
            "entergenericnpc" => Receiver.EnterNpc,
            "scriptjumpyield" when op == 0xc6 => Receiver.MakuChoice,
            "scriptjumpyield" when op == 0xc8 => Receiver.TradeJump,
            "scriptjumpyield" or "jumpifmemoryeqyield" => Receiver.BranchYield,
            "jumpifmemoryeqyieldonmiss" => Receiver.YieldOnMiss,
            "jumptablememory" when op == 0xc8 => Receiver.TradeChoice,
            "jumptablememory" => Receiver.JumpTable,
            "jumptablememoryyield" => Receiver.JumpTableYield,
            "setangle" when op == 0x96 => Receiver.SetAngle,
            "setanimation" when op == 0x96 => Receiver.SetAnimation,
            "setanimationcontinue" when op == 0xe1 => Receiver.NativeAnimation,
            "setanimationcontinue" when op == 0xe0 => Receiver.LocalAnimation,
            "flicker" when op == 0xe0 => Receiver.Flicker,
            "jump" when op == 0xc0 => Receiver.Jump,
            "showtextdifferentforlinked" when op == 0xe1 => Receiver.RemoteMaku,
            "showtext" when op == 0x9d => Receiver.GenericText,
            "playsound" when op == 0xe1 => Receiver.PlaySound,
            "setglobalflag" when op is 0xe1 or 0xe0 => Receiver.GlobalFlag,
            "writeobjectbyte" when op == 0x80 => Receiver.State,
            "writeobjectbyte" when fields[6] == (rom[at + 1] & 63).ToString("x2") => Receiver.RelativeField,
            "writeobjectbyte" when fields[6] == (rom[at + 1] - 1).ToString("x2") => Receiver.PreviousField,
            "scriptjump" when fields[1].StartsWith("__fallthrough") => Receiver.Entry,
            "scriptjump" when fields[0].StartsWith("companionScript_subid") && fields[6] == "0" => Receiver.Entry,
            "checkmemoryeq" when op is 0xd1 or 0xd2 || payload is "MooshMounted" or "RickyMounted" or "LinkMounted" or "RoomEnemyCount" or "PlayerMoveComplete" => Receiver.Predicate,
            "setangle" when op == 0x8e => Receiver.SetAngle,
            "writememory" when op is 0x9c or >= 0xa8 and < 0xb0 or 0xe0 => Receiver.SpecialWrite,
            "nativeblock" when payload == "PlayHarpSong" => Receiver.HarpSong,
            "nativeblock" => Receiver.NativeBlock,
            "setdisabledobjectscontinue" => Receiver.DisabledContinue,
            "scriptend" when op != 0 => Receiver.End,
            "initcollisions" when op == 0x97 => Receiver.GenericInit,
            "checkabutton" when op == 0x97 => Receiver.GenericCheck,
            "showtext" when op == 0x97 => Receiver.GenericTalk,
            "showloadedtext" when op == 0x97 => Receiver.GenericLoaded,
            "scriptjump" when op == 0x97 => fields[0] == "zoraSubid11And12Script" ? Receiver.External : Receiver.GenericLoop,
            _ => Receiver.Default
        };
        bool accepted = operation switch
        {
            "native" or "nativeyield" or "gate" or "gatecontinue" => true,
            "entergenericnpc" => op == 0x97,
            "scriptend" => op == 0,
            "wait" => op == 0xd7 || op is >= 0xf0 and <= 0xfc,
            "scriptjump" or "scriptjumpyield" => op is >= 0x40 and <= 0x7f or 0x83,
            "setcoords" => op == 0x88,
            "setangle" => op is 0x89 or 0x96,
            "setspeed" => op == 0x8b,
            "applyspeed" => op == 0x8c,
            "setcollisionradii" => op == 0x8d,
            "writeobjectbyte" => op == 0x8e,
            "setanimation" => op is 0x8f or 0x96,
            "setanimationcontinue" => op == 0x96,
            "writememory" => op is 0x91 or 0x92,
            "getrandombits" => op == 0x93,
            "settextid" => op is 0x9c or 0x97,
            "showtext" => op is 0x98 or 0x9a,
            "showtextdifferentforlinked" => op == 0x9f,
            "checktext" => op == 0x99,
            "makeabuttonsensitive" => op == 0x9b,
            "showloadedtext" => op == 0x9d,
            "checkabutton" => op == 0x9e,
            "jumpifroomflagset" => op is 0xb0 or >= 0xcd and <= 0xcf,
            "orroomflag" => op == 0xb1,
            "setglobalflag" => op == 0xb6,
            "setdisabledobjects" => op is >= 0xb8 and <= 0xba,
            "disablemenu" => op == 0xbb,
            "enablemenu" => op == 0xbc,
            "disableinput" => op == 0xbd,
            "enableinput" => op == 0xbe,
            "callscript" => op == 0xc0,
            "return" => op == 0xc1,
            "jumpiftextoptioneq" => op == 0xc3,
            "jumpiftradeitemeq" => op == 0xc8,
            "jumpifmemoryeq" or "jumpifmemoryeqyield" or "jumpifmemoryeqyieldonmiss" =>
                op is 0xb5 or 0xc7 or 0xcb or 0xcc or 0xdf,
            "jumptablememory" or "jumptablememoryyield" => op is 0x87 or 0xc6 or 0xc4,
            "checkmemoryeq" => op is 0xd4 or 0xd5 or >= 0xa0 and <= 0xa7,
            "checkrupeedisplayupdated" => op == 0xda,
            "giveitem" => op == 0xde,
            "playsound" => op == 0xe3,
            "setmusic" => op == 0xe4,
            "initcollisions" => op == 0xeb,
            "move" => op is >= 0xec and <= 0xef,
            _ => false
        };
        if (!accepted && receiver == Receiver.Default) return null;
        switch (operation)
        {
            case "showtext" or "settextid" or "showtextdifferentforlinked":
                if (!ushort.TryParse(arg, System.Globalization.NumberStyles.HexNumber, null, out ushort id)) return null;
                if (receiver == Receiver.RemoteMaku) group = id & 0xff;
                if (position.Length == 2) group = id >> 8;
                if (fields[0] == "mayorsScript" && position.Length == 2) handler = "highOnly";
                if (fields[7] != "" && operation == "showtext") handler = "pos";
                string body = payload.Split('\0')[0];
                if (body.Length == 0) style = MessageStyle.None;
                else
                {
                    bool found = false;
                    if (id == 0x2404 && message(0x2500, MessageStyle.Normal) == body)
                    {
                        id = 0x2500;
                        handler = "keeper";
                    }
                    foreach (var form in Enum.GetValues<MessageStyle>())
                        if (message(id, form) == body) { found = true; style = form; break; }
                    if (!found) return null;
                }
                break;
            case "setanimation" or "setanimationcontinue" or "move":
                if (payload.Length == 0) break;
                if (payload == "native") style = MessageStyle.Native;
                else if (payload.Length == 1) style = MessageStyle.Key;
                else if (TryBindAnimation(bindings, payload, out var bound)) animation = bound;
                else return null;
                break;
            case "jumptablememory" or "jumptablememoryyield":
                var parts = payload.Split('|');
                if (parts.Length != 2) return null;
                handler = parts[0];
                group = parts[1].Split(',').Length;
                break;
            case "native" or "nativeyield" or "gate" or "gatecontinue" or "checkmemoryeq" or
                "writememory" or "jumpifmemoryeq" or "jumpifmemoryeqyield" or "jumpifmemoryeqyieldonmiss":
                handler = BindReceiver(payload, rom, position);
                if (handler == "") return null;
                break;
            case "jump" when receiver == Receiver.Jump: break;
            case "nativeblock":
                handler = payload;
                if (!Regex.IsMatch(payload, @"^[A-Za-z]+\x00?$")) return null;
                break;
            default:
                if (payload.Length != 0) return null;
                break;
        }
        return new ScriptSite(fields[0], fields[1], line, at, position.Length, fields[5], receiver, handler,
            group, style, animation);
    }

    private static string BindReceiver(string receiver, byte[] rom, ScriptPosition position)
    {
        // preserve symbolic host binding names while locating embedded numeric operands in the instruction.
        if (!Regex.IsMatch(receiver, @"^[A-Za-z0-9_$.<>:@,\-+ ()]+$")) return "";
        int at = position.Address;
        for (int i = position.Length - 1; i >= 1; i--)
        {
            string token = "$" + rom[at + i].ToString("x2");
            receiver = Regex.Replace(receiver, Regex.Escape(token) + "(?![0-9a-f])", "$$" + "{" + (char)('a' + i - 1) + "}");
        }
        if (position.Length >= 3)
        {
            string address = "$" + (rom[at + 1] + rom[at + 2] * 256).ToString("x4");
            receiver = receiver.Replace(address, "$" + "{w}");
        }
        return receiver;
    }
}
