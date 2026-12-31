using System;
using System.Buffers.Binary;
using System.Collections.Generic;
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

    internal string Decode(byte[] rom, ICollection<int>? cursors = null)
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
            // _enemyNextAnimationFrame stores the CPU address immediately
            // after the three consumed source bytes, not the OAM pointer.
            cursors?.Add((at & 0x3fff) + 0x4000 + FrameSize);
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
            switch (table.Path)
            {
                case "opening/animations.tsv":
                    WriteOpeningAnimationCursorTable(table.Rows.Where(row => row.Actor.Id is 0x4e or 0x4f or 0x86 or 0x88 or 0xa5));
                    break;
                case "objects/keese.tsv":
                    WriteEnemyCursorTable("keese", table.Rows);
                    break;
                case "objects/octoroks.tsv":
                    WriteEnemyCursorTable("octorok", table.Rows);
                    break;
                case "objects/stalfos.tsv":
                    WriteEnemyCursorTable("stalfos", table.Rows);
                    break;
                case "objects/king_moblin_actors.tsv":
                    WriteEnemyCursorTable("king_moblin_minion", table.Rows.Where(row => row.Actor.Id == 0x56));
                    WriteEnemyCursorTable("king_moblin_boss", table.Rows.Where(row => row.Actor.Id == 0x7f));
                    // PART $3f and $47 deliberately share both native
                    // animation streams, while resolving separate OAM.
                    var largeBombRow = table.Rows.Single(row => row.Actor.Id == 0x3f);
                    var smallBombRow = table.Rows.Single(row => row.Actor.Id == 0x47);
                    var largeMotion = largeBombRow.Animations.SelectMany(group => group)
                        .Select(animation => (animation.Start, animation.Frames, animation.Loop, animation.Terminal));
                    var smallMotion = smallBombRow.Animations.SelectMany(group => group)
                        .Select(animation => (animation.Start, animation.Frames, animation.Loop, animation.Terminal));
                    if (!largeMotion.SequenceEqual(smallMotion))
                        throw new InvalidDataException("King Moblin bombs must share native animation streams.");
                    WriteEnemyCursorTable("king_moblin_bomb", [largeBombRow]);
                    break;
                case "objects/common_enemies.tsv":
                    foreach (var (id, name) in new (int, string)[]
                    {
                        (0x25, "goponga_flower"), (0x30, "tektite"), (0x34, "zol"), (0x3a, "water_tektite"),
                        (0x0c, "arrow_moblin"), (0x10, "rope"), (0x20, "masked_moblin"), (0x22, "arrow_shrouded_stalfos"),
                        (0x17, "ghini"), (0x3e, "peahat"), (0x40, "wizzrobe"),
                        (0x1c, "iron_mask"), (0x39, "fire_keese")
                    })
                    {
                        var rows = table.Rows.Where(row => row.Actor.Id == id).ToArray();
                        if (rows.Length != 0) WriteEnemyCursorTable(name, rows);
                    }
                    break;
            }
        }
        // enemyLoadGraphicsAndProperties writes the resolved descriptor's
        // entire high nibble, including sprite bank and palette. Existing
        // visual tables deliberately keep the low three palette bits.
        var enemyFlags = new StringBuilder("# id\tsubid\toam-flags\n");
        foreach (var actor in _symbols.Visuals.SelectMany(table => table.Rows).Select(row => row.Actor)
            .Where(actor => actor.Domain == VisualDomain.Enemy).Distinct().OrderBy(actor => actor.Id).ThenBy(actor => actor.SubId))
        {
            int flags = actor.Resolve(_rom,_symbols).NativeEnemyOamFlags;
            if ((uint)flags > 15) throw new InvalidDataException("Invalid native enemy OAM flags.");
            enemyFlags.AppendLine($"{actor.Id:x2}\t{actor.SubId:x2}\t{flags:x2}");
        }
        Add("metadata/enemy_oam_flags.tsv", Encoding.UTF8.GetBytes(enemyFlags.ToString()));
        // The direct descriptor is independent of subtype. It remains valid
        // for dynamically reused subids and actors whose specialized visual
        // import does not use VisualDomain.Enemy (e.g. Vine Sprout).
        // $ff marks a subtype-table descriptor, which requires an exact row.
        byte[] fixedEnemyFlags = new byte[0x80];
        int enemyData = _symbols["enemyData"];
        for (int id = 0; id < fixedEnemyFlags.Length; id++)
        {
            int descriptor = enemyData + id * 4 + 2;
            fixedEnemyFlags[id] = (_rom[descriptor] & 0x80) != 0
                ? (byte)0xff : (byte)(_rom[descriptor + 1] >> 4);
        }
        Add("metadata/enemy_fixed_oam_flags.bin", fixedEnemyFlags);
    }

    private void WriteOpeningAnimationCursorTable(IEnumerable<VisualRow> rows)
    {
        // Decode the same source frame stream as the imported opening
        // animation. Its actual cursor follows ROM loop jumps, not the pose index.
        var cursorRows = new StringBuilder("# id\tindex\tframe\tcursor\n");
        foreach (var row in rows)
        {
            var cursors = new List<int>();
            _ = row.Animations.Single().Single().Decode(_rom, cursors);
            for (int frame = 0; frame < cursors.Count; frame++)
                cursorRows.Append(row.Names[0]).Append('\t').Append(row.Names[1]).Append('\t')
                    .Append(frame).Append('\t').Append(cursors[frame].ToString("x4")).Append('\n');
        }
        Add("opening/animation_cursors.tsv", Encoding.UTF8.GetBytes(cursorRows.ToString()));
    }

    private void WriteEnemyCursorTable(string key, IEnumerable<VisualRow> rows)
    {
        // Decode the very same source animations and preserve their imported
        // ordering. A common enemy row packs its animation list into one field,
        // whereas dedicated species use one field per animation.
        var cursorRows = new StringBuilder("# subid\tanimation\tframe\tcursor\n");
        foreach (var row in rows)
        {
            var animations = row.Animations.SelectMany(group => group).ToArray();
            for (int animation = 0; animation < animations.Length; animation++)
            {
                var cursors = new List<int>();
                _ = animations[animation].Decode(_rom, cursors);
                for (int frame = 0; frame < cursors.Count; frame++)
                    cursorRows.Append(row.Names[1]).Append('\t').Append(animation).Append('\t')
                        .Append(frame).Append('\t').Append(cursors[frame].ToString("x4")).Append('\n');
            }
        }
        Add($"objects/{key}_animation_cursors.tsv", Encoding.UTF8.GetBytes(cursorRows.ToString()));
    }
}
