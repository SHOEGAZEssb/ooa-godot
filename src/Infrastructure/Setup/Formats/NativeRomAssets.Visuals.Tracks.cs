using System;
using System.IO;
using System.Numerics;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadVisuals(NativeAssetIndex index)
    {
        ReadTileAnimations();
        ReadLynnaStock();
        ReadGathering();
        ReadEndingTables(index);
        ReadGoronCave();
        ReadEnemyHandlers();
        ReadSceneDetails();
        ReadRoomVisuals();
        ReadScenePlacements();
        ReadBossProfiles();
        ReadObjectVisuals();
        ReadEffectTables();
        ReadOpeningSprites();
        ReadLinkForms();
        ReadSceneVisuals();
        ReadNpcVisuals();
        ReadLinkVisuals();
        ReadCompanionVisuals();
        ReadVisualTables();
    }

    private void ReadTileAnimations()
    {
        int table = _symbols["animationGroupTable"];
        int groups = (Pointer(table, 0) - table) / sizeof(ushort);
        var states = new StringBuilder("# group\tinitial-state\tsource\n");
        var tracks = new StringBuilder("# group\ttrack\tframes(duration:gfx-index)\n");
        for (int id = 0; id < groups; id++)
        {
            int group = Pointer(table, id);
            int state = _rom[group];
            states.Append($"{id}\t{state:x2}\tdata/{_game}/animationGroups.s:animationGroup{id:x2}\n");
            int count = BitOperations.PopCount((uint)(state & 15));
            for (int track = 0; track < count; track++)
            {
                tracks.Append($"{id}\t{track}\t");
                int first = Pointer(group + 1, track);
                for (int at = first; _rom[at] != byte.MaxValue; at += 2)
                {
                    if (at != first) tracks.Append(',');
                    tracks.Append($"{_rom[at]}:{_rom[at + 1]}");
                }
                tracks.Append('\n');
            }
        }
        Table("animations/groups", states.ToString());
        Table("animations/tracks", tracks.ToString());
        const int baseAddress = 0x8800, tileBytes = 16;
        int headers = _ages ? 112 : 98;
        var uploads = new StringBuilder("# index\tsheet\tdestination-tile\ttile-count\tsource-tile\n");
        for (int id = 0; id < headers; id++)
        {
            int at = _symbols["animationGfxHeaders"] + id * GraphicsCommandBytes;
            int source = Address(_rom[at], BigWord(at + 1));
            int sheet = 0, offset = int.MaxValue;
            for (int i = 1; i <= 3; i++)
            {
                int delta = source - _symbols[$"gfx_animations_{i}"];
                if (delta < 0 || delta >= offset) continue;
                sheet = i;
                offset = delta;
            }
            if (sheet == 0) throw new InvalidDataException($"Unknown animated tile source ${source:x}.");
            int destination = ((BigWord(at + 3) & 0xfff0) - baseAddress) / tileBytes;
            uploads.Append($"{id}\t{sheet}\t{destination}\t{(_rom[at + 5] & 127) + 1}\t{offset / tileBytes}\n");
        }
        Table("animations/headers", uploads.ToString());
    }
}
