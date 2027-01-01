using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadCompanionVisuals()
    {
        const int riderRows = 0x33, retainedFrame = 0x32, retainedSource = 0x2f, tileBytes = 16;
        int oamBank = _ages ? 0x13 : 0x12;
        string source = $"data/{_game}/specialObjectAnimationData.s";
        int rider = _symbols["specialObject09GfxPointers"], riderOam = _symbols["specialObject09OamDataPointers"];
        var riderFrames = new List<string>();
        var riderOffsets = new List<string>();
        for (int id = 0; id < riderRows; id++)
        {
            int cell = _rom[rider + id * NativeAnimation.FrameSize];
            int upload = rider + (id == retainedFrame ? retainedSource : id) * NativeAnimation.FrameSize;
            int offset = (Word(upload + 1) & BankMask & ~31) - (_symbols["spr_link"] & BankMask);
            riderOffsets.Add(offset.ToString("x4"));
            var frame = new StringBuilder("127@");
            AppendOam(frame, Address(oamBank, Word(riderOam + cell * sizeof(ushort))));
            riderFrames.Add(frame.ToString());
        }

        int riderPalette = _rom[_symbols["specialObjectSetOamVariables@data"] + 0x09 * 2 + 1] & 7;
        Table("metadata/companion_rider_visual",
            "# sprite`tpalette`tframes-base64`tsource-offsets`tsource\n" +
            $"spr_link\t{riderPalette}\t{Base64(string.Join('\n', riderFrames))}\t{string.Join(',', riderOffsets)}\t{source}:specialObject09GfxPointers/specialObject09OamDataPointers\n");

        var frames = new StringBuilder("# id`tanimation`tframe`tcursor`tgfx`tsource\n");
        var graphics = new StringBuilder("# id`tgfx`toam-address`tsource\n");
        const int ricky = 0x0b, dimitri = 0x0c, moosh = 0x0d;
        foreach (var (id, name, graphicCount, animationCount) in new[]
            { (ricky, "ricky", 52, 37), (dimitri, "dimitri", 54, 40), (moosh, "moosh", 63, 27) })
        {
            string prefix = $"specialObject{id:x2}";
            int gfx = _symbols[prefix + "GfxPointers"], oam = _symbols[prefix + "OamDataPointers"];
            int animations = _symbols[prefix + "AnimationDataPointers"], sheet = _symbols["spr_" + name] & BankMask;
            int palette = _rom[_symbols["specialObjectSetOamVariables@data"] + id * 2 + 1] & 7;
            var cells = new int[graphicCount];
            for (int index = 0; index < graphicCount; index++)
            {
                int slot = _rom[gfx + index * NativeAnimation.FrameSize];
                cells[index] = Address(oamBank, Word(oam + slot * sizeof(ushort)));
                graphics.Append($"{id:x2}\t{index:x2}\t{cells[index] & BankMask:x4}\t{source}:{prefix};oamData{cells[index]:x}\n");
            }
            var sequences = new List<string>();
            var offsets = new List<string>();
            for (int index = 0; index < animationCount; index++)
            {
                int start = Pointer(animations, index), cursor = start;
                var encoded = new StringBuilder();
                var bases = new List<string>();
                // a loop can reach the same cursor with a different set of retained tiles.
                var states = new Dictionary<string, int>(StringComparer.Ordinal);
                int[] tiles = new int[256];
                Array.Fill(tiles, -1);
                int previous = -1;
                while (true)
                {
                    if (_rom[cursor] == byte.MaxValue) cursor += _rom[cursor + 1] + 1 - 256;
                    int duration = _rom[cursor], graphic = _rom[cursor + 1], parameter = _rom[cursor + 2];
                    if (graphic != previous)
                    {
                        int upload = Word(gfx + graphic * NativeAnimation.FrameSize + 1);
                        int origin = ((upload & BankMask & ~31) - sheet) / tileBytes;
                        for (int tile = 0; tile < (upload & 30); tile++) tiles[tile] = origin + tile;
                        previous = graphic;
                    }
                    string state = $"{cursor}/{graphic}/{string.Join(',', tiles)}";
                    if (!states.TryAdd(state, bases.Count))
                    {
                        int loop = states[state];
                        if (loop > 0) encoded.Append('~').Append(loop);
                        break;
                    }
                    if (bases.Count >= 256) throw new InvalidDataException($"Unterminated {name} animation {index:x2}.");
                    int address = cells[graphic], first = int.MaxValue;
                    for (int part = 0; part < _rom[address]; part++)
                        first = Math.Min(first, tiles[_rom[address + 3 + part * NativeAnimation.CellSize]]);
                    if (bases.Count > 0) encoded.Append('|');
                    encoded.Append(duration);
                    if (parameter != 0) encoded.Append(',').Append(parameter);
                    encoded.Append('@');
                    for (int part = 0; part < _rom[address]; part++)
                    {
                        if (part > 0) encoded.Append(';');
                        int p = address + 1 + part * NativeAnimation.CellSize;
                        int tile = tiles[_rom[p + 2]] - first;
                        encoded.Append($"{_rom[p]},{_rom[p + 1]},{tile},{_rom[p + 3]}");
                    }
                    cursor += NativeAnimation.FrameSize;
                    frames.Append($"{id:x2}\t{index:x2}\t{bases.Count}\t{(cursor & BankMask) + BankSize:x4}\t{graphic:x2}\t{source}:animationData{start:x}\n");
                    bases.Add((first * tileBytes).ToString("x"));
                    if (id == moosh && (parameter & 128) != 0 || id == ricky && parameter == byte.MaxValue) break;
                }
                sequences.Add(encoded.ToString());
                offsets.Add(string.Join(',', bases));
            }
            Table($"metadata/{name}_visual",
                "# sprite`tpalette`tanimations-base64`tanimation-source-offsets-base64`tsource\n" +
                $"spr_{name}\t{palette}\t{Base64(string.Join('\n', sequences))}\t{Base64(string.Join('\n', offsets))}\t{source}:{prefix}\n");
        }
        Table("metadata/companion_native_graphics", graphics.ToString());
        Table("metadata/companion_native_animation", frames.ToString());
    }
}
