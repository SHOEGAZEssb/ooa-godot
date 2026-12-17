using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;
using System.Linq;

namespace Oracles.Importer;

/// <summary>One animation stream and its own OAM pointer domain. All cell and timing data resides in the ROM.</summary>
internal readonly record struct NativeAnimation(int Start, int Pointers, byte OamBank, byte Frames,
    bool Parameters, bool Loop, bool Explicit = false, bool Terminal = false, int Graphics = 0, int Sheet = 0)
{
    internal const int FrameSize = 3, CellSize = 4;
    internal void Write(BinaryWriter writer)
    {
        writer.Write7BitEncodedInt(Start);
        writer.Write7BitEncodedInt(Pointers);
        writer.Write(OamBank);
        writer.Write(Frames);
        writer.Write(Parameters);
        writer.Write(Loop);
        writer.Write(Explicit);
        writer.Write(Terminal);
        writer.Write7BitEncodedInt(Graphics);
        if (Graphics != 0) writer.Write7BitEncodedInt(Sheet);
    }

    internal static NativeAnimation Read(BinaryReader reader)
    {
        var animation = new NativeAnimation(reader.Read7BitEncodedInt(), reader.Read7BitEncodedInt(),
            reader.ReadByte(), reader.ReadByte(), reader.ReadBoolean(), reader.ReadBoolean(),
            reader.ReadBoolean(), reader.ReadBoolean(), reader.Read7BitEncodedInt());
        return animation.Graphics == 0 ? animation : animation with { Sheet = reader.Read7BitEncodedInt() };
    }

    internal static int CellAddress(byte[] rom, int pointers, int offset, int bank) =>
        bank * 0x4000 + (BinaryPrimitives.ReadUInt16LittleEndian(rom.AsSpan(pointers + offset)) & 0x3fff);

    internal static void AppendFrame(StringBuilder output, byte[] rom, int frame, int cells, bool parameters, bool always = false, int[]? tiles = null)
    {
        if (output.Length != 0) output.Append('|');
        output.Append(rom[frame]);
        if (parameters && (always || rom[frame + 2] != 0)) output.Append(',').Append(rom[frame + 2]);
        output.Append('@');
        for (int i = 0; i < rom[cells]; i++)
        {
            if (i != 0) output.Append(';');
            int p = cells + 1 + i * CellSize;
            int tile = rom[p + 2];
            output.Append($"{rom[p]},{rom[p + 1]},{tiles?[tile] ?? tile},{rom[p + 3]}");
        }
    }

    internal string Decode(byte[] rom)
    {
        var output = new StringBuilder();
        int at = Start;
        int loopFrame = 0;
        int loopAddress = -1;
        int[]? tiles = Graphics == 0 ? null : new int[256];
        if (tiles != null) Array.Fill(tiles, -1);
        for (int i = 0; i < Frames; i++, at += FrameSize)
        {
            if (rom[at] == byte.MaxValue)
            {
                loopAddress = at + 1 + rom[at + 1] - 256;
                loopFrame = i;
                at = loopAddress;
            }
            int offset = rom[at + 1];
            if (tiles != null)
            {
                int source = Graphics + offset * FrameSize;
                int upload = BinaryPrimitives.ReadUInt16LittleEndian(rom.AsSpan(source + 1));
                int origin = ((upload & 0x3fe0) - (Sheet & 0x3fff)) / 16;
                for (int tile = 0; tile < (upload & 30); tile++) tiles[tile] = origin + tile;
                offset = rom[source] * sizeof(ushort);
            }
            int cells = CellAddress(rom, Pointers, offset, OamBank);
            AppendFrame(output, rom, at, cells, Parameters, Explicit, tiles);
        }
        if (Terminal) output.Append("~0");
        else if (Loop)
        {
            int target = at + 1 + rom[at + 1] - 256;
            if (target != loopAddress && target < Start || rom[at] != byte.MaxValue)
                throw new InvalidDataException($"Invalid animation loop at ${at:x}.");
            int loop = target == loopAddress ? loopFrame : (target - Start) / FrameSize;
            if (loop > 0 || Explicit) output.Append('~').Append(loop);
        }
        return output.ToString();
    }
}

internal sealed partial class NativeRomAssets
{
    private string RenderAnimation(NativeAnimation animation) => animation.Decode(_rom);

    private void ReadVisualTables()
    {
        foreach (var table in _symbols.Visuals)
        {
            _token.ThrowIfCancellationRequested();
            var result = new StringBuilder(table.Header).Append('\n');
            string[] columns = table.Header[2..].Replace("`t", "\t").Split('\t');
            foreach (var row in table.Rows)
            {
                var properties = row.Actor.Resolve(_rom, _symbols);
                int name = 0, set = 0;
                string sprite = "";
                for (int i = 0; i < table.Fields.Length; i++)
                {
                    if (i > 0) result.Append('\t');
                    var field = table.Fields[i];
                    result.Append(field switch
                    {
                        VisualField.Sprite => sprite = row.Names[name++],
                        VisualField.Selector or VisualField.Source or VisualField.ExtraSprites => row.Names[name++],
                        VisualField.AppendSprites => string.Join(',', row.Names[name++].Split(',', StringSplitOptions.RemoveEmptyEntries)
                            .Select(s => s + (_symbols.SpriteInversions[s] ? ":1" : ":0"))),
                        VisualField.HexOffset or VisualField.SheetOffset => properties.SheetOffset(field, _rom, _symbols, sprite.Split(',')[0]),
                        VisualField.Inverted => _symbols.SpriteInversions[sprite.Split(',')[0]] ? "1" : "0",
                        VisualField.DungeonInverted => sprite == "gfx_capcom_nintendo" || _symbols.SpriteInversions[sprite] ? "1" : "0",
                        VisualField.StaticOam => RenderAnimation(row.Animations[set++].Single()).Split('@')[1],
                        VisualField.EffectValue => row.Actor.EffectValue(columns[i], properties, _rom, _symbols, _ages),
                        VisualField.Animation => string.Join('^', row.Animations[set++].Select(RenderAnimation)),
                        VisualField.EncodedAnimation => Base64(string.Join('\n', row.Animations[set++].Select(RenderAnimation))),
                        _ => properties.Value(field, _rom, _symbols)
                    });
                }
                result.Append('\n');
            }
            Add(table.Path, Encoding.UTF8.GetBytes(result.ToString()));
        }
    }
}
