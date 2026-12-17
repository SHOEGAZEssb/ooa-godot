using System;
using System.IO;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadLinkVisuals()
    {
        const int linkModes = 32, specialObjects = 20;
        var flags = new StringBuilder("# item-id\tflags\tsource\n");
        for (int id = 0; id < linkModes; id++)
        {
            int offset = 2 * id;
            flags.Append($"{id:x2}\t{_rom[_symbols["linkItemAnimationTable"] + offset]:x2}\tdata/{_game}/itemUsageTables.s:linkItemAnimationTable+{offset:x2}\n");
        }
        Table("metadata/parent_item_animation_flags", flags.ToString());
        var oams = new StringBuilder("# id`ttile-base`tflags`tsource\n");
        for (int id = 0; id < specialObjects; id++)
        {
            int row = _symbols["specialObjectSetOamVariables@data"] + id * 2;
            oams.Append($"{id:x2}\t{_rom[row]:x2}\t{_rom[row + 1]:x2}\tobject_code/common/specialObjects/commonCode.s:specialObjectSetOamVariables@data\n");
        }
        Table("metadata/special_object_oam", oams.ToString());

        ReadRideFrames(false);
        if (_ages) ReadRideFrames(true);

        int gfx = _symbols["specialObject00GfxPointers"], oam = _symbols["specialObject00OamDataPointers"];
        int animations = _symbols["specialObject00AnimationDataPointers"], bank = _ages ? 0x13 : 0x12;
        string source = $"data/{_game}/specialObjectAnimationData.s";
        const string graphicHeader = "# kind`tvariant`tphase`tdirection`tgraphics-index`toam-index`tbyte-offset`toam`tsource\n";
        var body = new StringBuilder(graphicHeader.Replace("`t", "\t"));
        var graphics = new StringBuilder(graphicHeader);
        const int swing = 0x22, cartSwing = 0x26, underwater = 0x2d, lift = 0x14, dig = 0x1a, cape = 0x19;
        Parent("biggoron_sword", 0x23, 0x27);
        Parent("item_throw", 0x21, 0x25);
        if (_ages) Parent("somaria", swing, cartSwing, underwater);
        Table("metadata/biggoron_sword_link_graphics", body.ToString());

        Poses("attack", swing, 3);
        if (_ages)
        {
            for (int variant = 0; variant < 3; variant++) Directions("shooter", variant, 0, 0x38 + 8 * variant, 8);
            Poses("underwater-attack", underwater, 3);
        }
        Poses("minecart-attack", cartSwing, 4);
        Poses("shovel", dig, 2, 2);
        for (int pose = 0; pose < 3; pose++)
            Directions("bracelet", pose, 0, pose == 2 ? Graphic(swing, 1) : Graphic(lift, pose));
        Directions("minecart", 0, 0, 0x58);
        Directions("minecart", 0, 1, 0x84);
        for (int variant = 0; variant < 4; variant++)
        for (int phase = 0; phase < 2; phase++) Directions("shield", variant, phase, 0x68 + 4 * variant + 0x2c * phase);
        if (!_ages) Poses("cape", cape, 3);
        Table("metadata/link_item_graphics", graphics.ToString());

        foreach (var (name, mode) in new[] { ("gale", 3), ("fall", 4), ("flute", 0x1b) })
        {
            int start = Pointer(animations, mode);
            bool flute = name == "flute";
            string label = flute ? "LINK_ANIM_MODE_FLUTE" : $"animationData{start:x}";
            var rows = new StringBuilder(flute ? "# index`tduration`tgraphics-index`tparameter`tsource-offset`toam`tsource\n" :
                "# index`tduration`tgraphics-index`tsource-offset`toam`tsource\n");
            int[] tiles = new int[256];
            Array.Fill(tiles, -1);
            for (int frame = 0; ; frame++)
            {
                int cursor = start + frame * NativeAnimation.FrameSize;
                if (_rom[cursor] == 255) break;
                int graphic = _rom[cursor + 1], parameter = _rom[cursor + 2];
                const int down = 2;
                if (name == "fall") graphic += down;
                int row = gfx + graphic * NativeAnimation.FrameSize;
                int packed = Word(row + 1);
                int first = (packed & BankMask & ~31) / 16;
                for (int i = 0; i < (packed & 31); i++) tiles[i] = first + i;
                int cells = Address(bank, Word(oam + _rom[row] * sizeof(ushort)));
                rows.Append($"{frame}\t{_rom[cursor]}\t{graphic:x2}\t");
                if (flute) rows.Append($"{parameter:x2}\t");
                rows.Append("0000\t");
                for (int part = 0; part < _rom[cells]; part++)
                {
                    if (part > 0) rows.Append(';');
                    int at = cells + 1 + part * NativeAnimation.CellSize;
                    int tile = _rom[at + 2] & 0xfe;
                    if (tiles[tile] < 0 || tiles[tile + 1] != tiles[tile] + 1)
                        throw new InvalidDataException($"Missing {name} OBJ tile {tile:x2}, frame {frame}.");
                    rows.Append($"{_rom[at]},{_rom[at + 1]},{tiles[tile]},{_rom[at + 3]}");
                }
                rows.Append($"\t{source}:{label};specialObject00GfxPointers/specialObject00OamDataPointers\n");
                if (parameter == 255) break;
            }
            Table($"metadata/link_{name}_animation", rows.ToString());
        }

        void Parent(string name, params int[] modes)
        {
            var rows = new StringBuilder("# mode\tframe\tduration\tgraphic\tparameter\tsource\n");
            foreach (int mode in modes)
            {
                int start = Pointer(animations, mode);
                for (int i = 0; ; i++)
                {
                    int at = start + i * NativeAnimation.FrameSize;
                    rows.Append($"{mode:x2}\t{i}\t{_rom[at]}\t{_rom[at + 1]:x2}\t{_rom[at + 2]:x2}\t{source}:animationData{start:x}+{i}\n");
                    if (name == "biggoron_sword") Directions("biggoron", mode, i, _rom[at + 1]);
                    if ((_rom[at + 2] & 0x80) != 0) break;
                }
            }
            Table($"metadata/{name}_parent_animations", rows.ToString());
        }

        int Graphic(int mode, int phase) => _rom[Pointer(animations, mode) + phase * NativeAnimation.FrameSize + 1];

        void Poses(string name, int mode, int phases, int step = 1)
        {
            for (int i = 0; i < phases; i++) Directions(name, 0, i, Graphic(mode, i * step));
        }

        void Directions(string name, int variant, int phase, int first, int directions = 4)
        {
            var result = name == "biggoron" ? body : graphics;
            for (int dir = 0; dir < directions; dir++)
            {
                int index = first + dir, row = gfx + index * NativeAnimation.FrameSize;
                int slot = _rom[row], offset = Word(row + 1) & BankMask & ~31;
                result.Append($"{name}\t{variant}\t{phase}\t{dir}\t{index:x2}\t{slot:x2}\t{offset:x4}\t");
                AppendOam(result, Address(bank, Word(oam + slot * sizeof(ushort))));
                result.Append($"\t{source}:specialObject00GfxPointers\n");
            }
        }
    }

    private void ReadRideFrames(bool raft)
    {
        var rows = new StringBuilder(raft ? "# kind\tanimation\tframe\tnext-pointer\toam-pointer\tsource\n" :
            "# kind`tanimation`tframe`tduration`tgraphic`tparameter`tnext-pointer`toam-pointer`tsource\n");
        foreach (bool mounted in new[] { false, true })
        {
            string actor = mounted ? (raft ? "specialObject13" : "specialObject0a") : (raft ? "interactione6" : "interaction16");
            string label = actor + (mounted ? "AnimationDataPointers" : "Animations");
            int oam = _symbols[actor + "OamDataPointers"];
            for (int mode = 0; mode < 2; mode++)
            {
                int start = Pointer(_symbols[label], mode);
                for (int i = 0; i < (mounted || raft ? 2 : 1); i++)
                {
                    int delta = i * NativeAnimation.FrameSize, at = start + delta;
                    int next = ((at + NativeAnimation.FrameSize) & BankMask) | BankSize;
                    int graphic = _rom[at + 1];
                    int offset = mounted ? _rom[_symbols[actor + "GfxPointers"] + graphic * NativeAnimation.FrameSize] * sizeof(ushort) : graphic;
                    string kind = mounted ? "mounted" : "waiting";
                    rows.Append($"{kind}\t{mode}\t{i}\t");
                    if (!raft) rows.Append($"{_rom[at]}\t{graphic:x2}\t{_rom[at + 2]:x2}\t");
                    rows.Append($"{next:x4}\t{Word(oam + offset):x4}\tdata/{_game}");
                    if (raft) rows.Append(mounted ? $"/specialObjectAnimationData.s:animationData{start:x}+{delta:x2}\n" :
                        $"/interactionAnimations.s:interactionAnimation{start:x}+{delta:x2}\n");
                    else rows.Append($":{label}[{mode}]+{delta}\n");
                }
            }
        }
        Table(raft ? "cutscenes/raft_animation_state" : "objects/minecart_animation_state", rows.ToString());
    }
}
