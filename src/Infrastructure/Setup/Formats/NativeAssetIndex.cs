using System;
using System.Collections.Generic;
using System.IO;

namespace Oracles.Importer;

/// <summary>Source bindings lost during assembly. No pixels, maps or table rows are stored here.</summary>
internal sealed class NativeAssetIndex
{
    internal sealed record Graphic(string Path, int Address, int TileCount, int Mode,
        int Columns, int Rows, bool Interleaved, bool Inverted);

    internal readonly List<Graphic> Graphics = [];
    internal readonly Dictionary<string, string> Headers = new(StringComparer.Ordinal);
    internal readonly NativeSymbols Ages = new(), Seasons = new();

    internal void Write(BinaryWriter writer)
    {
        Ages.Write(writer);
        Seasons.Write(writer);
        writer.Write(Headers.Count);
        foreach (var pair in Headers)
        {
            writer.Write(pair.Key);
            writer.Write(pair.Value);
        }
        writer.Write(Graphics.Count);
        foreach (Graphic entry in Graphics)
        {
            writer.Write(entry.Path);
            writer.Write(entry.Address);
            writer.Write(entry.TileCount);
            writer.Write(entry.Mode);
            writer.Write(entry.Columns);
            writer.Write(entry.Rows);
            writer.Write(entry.Interleaved);
            writer.Write(entry.Inverted);
        }
    }

    internal static NativeAssetIndex Read(BinaryReader reader)
    {
        var index = new NativeAssetIndex();
        index.Ages.Read(reader);
        index.Seasons.Read(reader);
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++) index.Headers.Add(reader.ReadString(), reader.ReadString());
        count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            var entry = new Graphic(reader.ReadString(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(),
                reader.ReadInt32(), reader.ReadInt32(), reader.ReadBoolean(), reader.ReadBoolean());
            if (entry.Address is < 0 or >= OfflineImport.RomBytes || entry.TileCount is <= 0 or > 2048 ||
                entry.Mode is < 0 or > 3 || entry.Columns is < 0 or > 128 || entry.Rows is < 0 or > 256 ||
                (entry.Columns != 0 && entry.Columns * entry.Rows < entry.TileCount))
                throw new InvalidDataException($"Invalid graphics descriptor for {entry.Path}.");
            index.Graphics.Add(entry);
        }
        return index;
    }
}
