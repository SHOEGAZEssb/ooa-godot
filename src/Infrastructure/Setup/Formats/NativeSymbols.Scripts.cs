using System;
using System.Collections.Generic;
using System.IO;

namespace Oracles.Importer;

internal sealed partial class NativeSymbols
{
    // receiver adaptations used by the port. The native opcode, argument bytes and destinations
    // are read from the cartridge, including when a single opcode has several host steps.
    internal enum Receiver : byte
    {
        Default, Native, NativeYield, NativeBlock, Gate, GateContinue, EnterNpc, BranchYield,
        YieldOnMiss, Check, Write, SetAnimation, SetAngle, Text, SetTextId, Return, GlobalFlag,
        JumpTable, JumpTableYield, Jump, SetMusic, SetDisabled, PlaySound, RelativeField, PreviousField, State,
        Entry, End, GenericInit, GenericCheck, GenericTalk, GenericLoaded, GenericLoop, Predicate, SpecialWrite,
        NativeAnimation, LocalAnimation, External, DisabledContinue, Flicker, RemoteMaku, ImpaHelp,
        TradeChoice, TradeJump,
        // keep the serialized receiver IDs after the retired Maku shortcut ($2c).
        GenericText = 45, HarpSong, Intro, IntroBlock, AngleAndAnimation, PlaySoundContinue
    }

    internal enum MessageStyle : byte { Normal, Raw, WithoutPosition, RawWithoutPosition, Shop, None, Key, Native, SingleLine }

    internal sealed record ScriptSite(string Program, string Label, int Line, int Offset, int Size,
        string Actor, Receiver Host, string Handler, int Group, MessageStyle Style, NativeAnimation? Animation);
    internal sealed record ScriptTable(string Path, bool Escaped, bool GlobalIndex, List<ScriptSite> Sites);
    internal readonly List<ScriptTable> Scripts = [];
    internal readonly Dictionary<string, List<NativeAnimation>> EventAnimations = new(StringComparer.Ordinal);

    private void WriteScripts(BinaryWriter writer)
    {
        writer.Write7BitEncodedInt(EventAnimations.Count);
        foreach (var (name, animations) in EventAnimations)
        {
            writer.Write(name);
            writer.Write7BitEncodedInt(animations.Count);
            foreach (var animation in animations) animation.Write(writer);
        }
        var names = new Dictionary<string, int>(StringComparer.Ordinal);
        void Symbol(string name)
        {
            if (names.TryGetValue(name, out int index)) writer.Write7BitEncodedInt(index);
            else
            {
                writer.Write7BitEncodedInt(names.Count);
                names.Add(name, names.Count);
                writer.Write(name);
            }
        }
        writer.Write7BitEncodedInt(Scripts.Count);
        foreach (var table in Scripts)
        {
            writer.Write(table.Path);
            writer.Write(table.Escaped);
            writer.Write(table.GlobalIndex);
            writer.Write7BitEncodedInt(table.Sites.Count);
            foreach (var site in table.Sites)
            {
                Symbol(site.Program);
                Symbol(site.Label);
                writer.Write7BitEncodedInt(site.Line);
                writer.Write7BitEncodedInt(site.Offset);
                writer.Write7BitEncodedInt(site.Size);
                Symbol(site.Actor);
                writer.Write((byte)site.Host);
                Symbol(site.Handler);
                writer.Write7BitEncodedInt(site.Group);
                writer.Write((byte)site.Style);
                writer.Write(site.Animation.HasValue);
                site.Animation?.Write(writer);
            }
        }
    }

    private void LoadScripts(BinaryReader reader)
    {
        int events = reader.Read7BitEncodedInt();
        for (int i = 0; i < events; i++)
        {
            string name = reader.ReadString();
            int count = reader.Read7BitEncodedInt();
            var animations = EventAnimations[name] = [];
            for (int j = 0; j < count; j++) animations.Add(NativeAnimation.Read(reader));
        }
        var names = new List<string>();
        string Symbol()
        {
            int index = reader.Read7BitEncodedInt();
            if (index == names.Count) names.Add(reader.ReadString());
            return names[index];
        }
        int tables = reader.Read7BitEncodedInt();
        for (int i = 0; i < tables; i++)
        {
            var table = new ScriptTable(reader.ReadString(), reader.ReadBoolean(), reader.ReadBoolean(), []);
            int sites = reader.Read7BitEncodedInt();
            for (int j = 0; j < sites; j++)
            {
                var site = new ScriptSite(Symbol(), Symbol(), reader.Read7BitEncodedInt(),
                    reader.Read7BitEncodedInt(), reader.Read7BitEncodedInt(), Symbol(), (Receiver)reader.ReadByte(),
                    Symbol(), reader.Read7BitEncodedInt(), (MessageStyle)reader.ReadByte(),
                    reader.ReadBoolean() ? NativeAnimation.Read(reader) : null);
                if (site.Offset < 0 || site.Size <= 0 || site.Offset > OfflineImport.RomBytes - site.Size)
                    throw new InvalidDataException($"Invalid script location {table.Path}:{site.Line}.");
                table.Sites.Add(site);
            }
            Scripts.Add(table);
        }
    }
}
