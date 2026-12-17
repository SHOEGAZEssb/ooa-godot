using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadOpeningSprites()
    {
        const string header = "# kind\tindex\tduration\tsource-offset\tbase-palette\toam-parts\n";
        var rows = new StringBuilder(_ages ? header.Replace("\t", "`t") : header);
        var loops = new StringBuilder(_ages ? "# index\tloop-start\tsource\n" : "# animation\tloop-start\tparameters\tsource\n");
        int link = _symbols["specialObject00AnimationDataPointers"], scene = _symbols["specialObject08AnimationDataPointers"];
        int bank = _ages ? 0x13 : 0x12;
        if (_ages)
        {
            Frames("link-spin", 8, scene, false);
            Frames("link-vanish", 5, scene, false);
            foreach (int i in new[] { 0, 1, 2, 3, 6, 0x0b, 0x0d, 0x0f, 0x10, 0x11, 0x12, 0x15, 0x16 })
                Frames($"link-cutscene-{i:x2}", i, scene, true, recordLoop: true);
            Frames("link-harp", 0x1d, link, true, limit: 13);
            Frames("link-harp-item", 0x1d, link, true, limit: 17);
            Frames("link-flute-item", 0x1b, link, true);
        }
        else
        {
            for (int i = 0; i < 23; i++)
            for (int direction = 0; direction < 4; direction++)
                Frames($"link-native-{i:x2}-{direction}", i, scene, true, direction, direction == 0);
            Frames("link-spin", 8, scene, true);
            Frames("link-vanish", 5, scene, true);
        }
        Sparkle("orb-descend", (byte)(_ages ? 0x0d : 9));
        Sparkle("orb-vanish", 6);
        Table("cutscenes/new_game_intro_sprites", rows.ToString());
        Table(_ages ? "cutscenes/link_cutscene_loops" : "opening/link_loops", loops.ToString());

        void Frames(string kind, int mode, int table, bool retain, int direction = 0, bool recordLoop = false, int limit = 64)
        {
            int start = Pointer(table, mode);
            var parameters = new List<string>();
            int[] tiles = new int[256];
            Array.Fill(tiles, -1);
            int loop = 0;
            for (int i = 0; i < limit; i++)
            {
                int at = start + i * NativeAnimation.FrameSize, graphic = _rom[at + 1];
                if (graphic >= 0x40) graphic += direction;
                int gfx = _symbols["specialObject00GfxPointers"] + graphic * NativeAnimation.FrameSize;
                int packed = Word(gfx + 1), offset = packed & BankMask & ~31;
                int cells = NativeAnimation.CellAddress(_rom, _symbols["specialObject00OamDataPointers"], 2 * _rom[gfx], bank);
                parameters.Add(_rom[at + 2].ToString("x2"));
                rows.Append($"{kind}\t{i}\t{_rom[at]}\t{(retain ? 0 : offset):x4}\t0\t");
                if (!retain) rows.Append(SceneParts(cells));
                else
                {
                    for (int t = 0; t < (packed & 31); t++) tiles[t] = offset / 16 + t;
                    for (int p = 0; p < _rom[cells]; p++)
                    {
                        if (p > 0) rows.Append(';');
                        int part = cells + 1 + p * NativeAnimation.CellSize;
                        int tile = _rom[part + 2] & 0xfe;
                        if (tiles[tile] < 0 || tiles[tile + 1] != tiles[tile] + 1)
                            throw new InvalidDataException($"Missing {kind} sprite pair {tile:x2}, frame {i}.");
                        rows.Append($"{_rom[part]:x2},{_rom[part + 1]:x2},{tiles[tile]:x2},{_rom[part + 3]:x2}");
                    }
                }
                rows.Append('\n');
                int next = at + NativeAnimation.FrameSize;
                // mode $12 retains an explicit loop after its terminal parameter.
                if (_rom[next] == 255)
                {
                    loop = (next + 1 + _rom[next + 1] - 256 - start) / NativeAnimation.FrameSize;
                    break;
                }
                if (_rom[at + 2] == 255) break;
            }
            if (!recordLoop) return;
            loops.Append($"{mode:x2}\t{loop}\t");
            if (!_ages) loops.Append(string.Join(',', parameters)).Append('\t');
            loops.Append($"data/{_game}/specialObjectAnimationData.s:animationData{start:x}\n");
        }

        void Sparkle(string kind, byte sub)
        {
            var actor = new VisualActor(VisualDomain.Interaction, 0x84, sub).Resolve(_rom, _symbols);
            int offset = int.Parse(actor.SheetOffset(VisualField.SheetOffset, _rom, _symbols, "spr_link")) + actor.Tiles * 16;
            int start = Pointer(_symbols["interaction84Animations"], actor.Default);
            for (int i = 0; ; i++)
            {
                int at = start + i * NativeAnimation.FrameSize;
                if (_rom[at] == 255) break;
                int cells = NativeAnimation.CellAddress(_rom, _symbols["interaction84OamDataPointers"], _rom[at + 1], bank + 1);
                rows.Append($"{kind}\t{i}\t{_rom[at]}\t{offset:x4}\t{actor.Palette}\t{SceneParts(cells)}\n");
            }
        }
    }
}
