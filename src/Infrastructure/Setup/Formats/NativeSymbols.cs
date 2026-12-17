using System;
using System.Collections.Generic;
using System.IO;

namespace Oracles.Importer;

/// <summary>Links ROM offsets to symbol names and source locations lost during assembly.</summary>
internal sealed partial class NativeSymbols
{
    internal sealed record Block(string Label, List<int> Lines);
    internal static readonly string[] PlacementTables =
    [
        "ancient_tomb_objects", "crown_dungeon_objects", "heros_cave_objects", "jabu_dungeon_objects",
        "mermaid_dungeon_objects", "moonlit_grotto_objects", "shared_interactions", "skull_dungeon_objects",
        "spirits_grave_objects", "wing_dungeon_objects", "tokay_dimitri_room",
        "dimitri_departure_placements", "room_of_rites_ritual", "final_dungeon_entry_placements",
        "library_placements", "pushblock_synchronizers"
    ];
    internal readonly Dictionary<string, int> Addresses = new(StringComparer.Ordinal);
    internal readonly Dictionary<string, List<Block>> Files = new(StringComparer.Ordinal);
    internal sealed record DialogueTable(string Path, string Header, List<(ushort Id, string Source)> Entries);
    internal readonly List<DialogueTable> Dialogue = [];
    internal readonly Dictionary<ushort, string> Treasures = [];
    internal readonly List<string> Flags = [];
    internal int this[string name] => Addresses[name];

    internal void Write(BinaryWriter writer)
    {
        WriteVisuals(writer);
        WriteScripts(writer);
        writer.Write7BitEncodedInt(Flags.Count);
        foreach (string name in Flags) writer.Write(name);
        writer.Write7BitEncodedInt(Treasures.Count);
        foreach (var (id, name) in Treasures)
        {
            writer.Write(id);
            writer.Write(name);
        }
        writer.Write7BitEncodedInt(Dialogue.Count);
        foreach (var table in Dialogue)
        {
            writer.Write(table.Path);
            writer.Write(table.Header);
            writer.Write7BitEncodedInt(table.Entries.Count);
            foreach (var (id, source) in table.Entries)
            {
                writer.Write(id);
                writer.Write(source);
            }
        }
        writer.Write7BitEncodedInt(Addresses.Count);
        foreach (var (name, address) in Addresses)
        {
            writer.Write(name);
            writer.Write7BitEncodedInt(address);
        }
        writer.Write7BitEncodedInt(Files.Count);
        foreach (var (path, blocks) in Files)
        {
            writer.Write(path);
            writer.Write7BitEncodedInt(blocks.Count);
            int previous = 0;
            foreach (var block in blocks)
            {
                writer.Write(block.Label);
                writer.Write7BitEncodedInt(block.Lines.Count);
                foreach (int line in block.Lines)
                {
                    writer.Write7BitEncodedInt(line - previous);
                    previous = line;
                }
            }
        }
    }

    internal void Read(BinaryReader reader)
    {
        LoadVisuals(reader);
        LoadScripts(reader);
        int flags = reader.Read7BitEncodedInt();
        for (int i = 0; i < flags; i++) Flags.Add(reader.ReadString());
        int treasures = reader.Read7BitEncodedInt();
        for (int i = 0; i < treasures; i++) Treasures.Add(reader.ReadUInt16(), reader.ReadString());
        int tables = reader.Read7BitEncodedInt();
        for (int i = 0; i < tables; i++)
        {
            var table = new DialogueTable(reader.ReadString(), reader.ReadString(), []);
            int entries = reader.Read7BitEncodedInt();
            for (int j = 0; j < entries; j++) table.Entries.Add((reader.ReadUInt16(), reader.ReadString()));
            Dialogue.Add(table);
        }
        int addresses = reader.Read7BitEncodedInt();
        for (int i = 0; i < addresses; i++)
        {
            string name = reader.ReadString();
            int address = reader.Read7BitEncodedInt();
            if ((uint)address >= OfflineImport.RomBytes) throw new InvalidDataException($"Invalid offset for {name}.");
            Addresses.Add(name, address);
        }
        int files = reader.Read7BitEncodedInt();
        for (int i = 0; i < files; i++)
        {
            var blocks = new List<Block>();
            Files.Add(reader.ReadString(), blocks);
            int count = reader.Read7BitEncodedInt(), line = 0;
            for (int j = 0; j < count; j++)
            {
                var block = new Block(reader.ReadString(), []);
                blocks.Add(block);
                int lines = reader.Read7BitEncodedInt();
                for (int k = 0; k < lines; k++)
                    block.Lines.Add(line += reader.Read7BitEncodedInt());
            }
        }
    }
}
