using System;
using System.IO;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadSharedTables()
    {
        if (_ages)
        {
            using var stream = typeof(NativeRomAssets).Assembly.GetManifestResourceStream("Oracles.CommandVocabulary")
                ?? throw new InvalidDataException("Missing command schema.");
            using var reader = new StreamReader(stream);
            byte[] schema = Encoding.UTF8.GetBytes(reader.ReadToEnd().ReplaceLineEndings("\n").TrimEnd('\n') + "\n");
            const string vocabulary = "cutscenes/script_command_vocabulary.tsv";
            Add(vocabulary, schema);
            _files.Add("common/" + vocabulary, schema);
        }
        const int gbaModePaletteData = 0xfc09d, components = 32;
        Shared("gba_palette_components.bin", _rom.AsSpan(gbaModePaletteData, components).ToArray());
        int wave = _ages ? 0x47ba : 0x478b;
        int angles = _ages ? 0x1f05 : 0x1ec3;
        int walls = _ages ? 0x15ed2 : 0x15da9;
        int enemyBank = _ages ? 0x0d : 0x0c;
        const int speedTable = 0xc09b, speedRows = 24, speedStride = 0x50, angleCount = 32;
        const string enemySource = "object_code/common/enemies/commonCode.s:";
        Write("screen_wave_sine", "order\tcoefficient\tsource", 32,
            i => $"{i}\t{_rom[wave + i]}\tcode/bank1.s:initWaveScrollValues_body@sineWave");
        Write("object_relative_angles", "octant\tband\tangle\tsource", 64,
            i => $"{i / 8}\t{i % 8}\t{_rom[angles + i]:x2}\tbank0.pushDirectionData+{i:x2}");
        Write("object_speed_vectors", "speed-code\tspeed-fixed\tangle\ty-fixed\tx-fixed\tsource", speedRows * angleCount, i =>
        {
            int row = i / angleCount, angle = i % angleCount, speed = (row + 1) * 0x20;
            int offset = speedTable + row * speedStride + angle * sizeof(short);
            return $"{(row + 1) * 5:x2}\t{speed}\t{angle:x2}\t{(short)Word(offset)}\t{(short)Word(offset + 0x10)}\tbank3.objectSpeedTable:SPEED_{speed:x}";
        });
        Write("switch_hook_wall_probes", "sidescroll\tindex\ty\tx\tsource", 16,
            i => $"{i / 8}\t{i % 8}\t{Pair(walls + i * 2)}\tobject_code/common/specialObjects/link.s:calculateAdjacentWallsBitset");
        Write("enemy_bounce_angles", "index\tangle\tsource", 48,
            i => $"{i}\t{_rom[Address(enemyBank, 0x431f) + i]:x2}\t{enemySource}ecom_bounceOffScreenBoundary@angleTable+{i:x2}");
        Probes("enemy_adjacent_wall_offsets", "sideview", Address(enemyBank, 0x425e));
        Probes("enemy_topdown_adjacent_wall_offsets", "topDown", Address(enemyBank, 0x429e));

        string Pair(int address) => $"{(sbyte)_rom[address]}\t{(sbyte)_rom[address + 1]}";
        void Probes(string table, string kind, int start) =>
            Write(table, "octant\tprobe\ty-delta\tx-delta\tsource", 32,
                i => $"{i / 4}\t{i % 4}\t{Pair(start + i * 2)}\t{enemySource}ecom_{kind}AdjacentWallOffsetTable+{i * 2:x2}");

        void Write(string name, string header, int rows, Func<int, string> row)
        {
            var data = new StringBuilder("# " + header + "\n");
            for (int i = 0; i < rows; i++) data.Append(row(i)).Append('\n');
            Shared(name + ".tsv", Encoding.UTF8.GetBytes(data.ToString()));
        }

        void Shared(string name, byte[] data)
        {
            string path = "metadata/" + name;
            if (_ages) Add(path, data);
            else
            {
                if (!data.AsSpan().SequenceEqual(_files["ages/" + path]))
                    throw new InvalidDataException($"ROMs disagree on shared table {name}.");
                _files.Add("common/" + path, data);
            }
        }
    }
}
