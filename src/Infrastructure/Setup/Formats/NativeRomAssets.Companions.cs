using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadCompanions()
    {
        const string folder = "object_code/common/specialObjects/";
        var probes = new StringBuilder("# kind`tindex`tx`ty`tsource\n");
        foreach (var (kind, label, count) in new[] { ("carry", "dimitriTileOffsets", 4),
            ("cliff", "companionCheckHopDownCliff@directionOffsets", 4), ("collision", "companionCalculateAdjacentWallsBitset@offsets", 8) })
        {
            string file = kind == "carry" ? "dimitri" : "commonCode";
            for (int i = 0, p = _symbols[label], x = 0, y = 0; i < count; i++, p += 2)
            {
                if (kind != "collision") x = y = 0;
                y += (sbyte)_rom[p];
                x += (sbyte)_rom[p + 1];
                probes.Append($"{kind}\t{i}\t{x}\t{y}\t{folder}{file}.s:{label}\n");
            }
        }
        Table("metadata/companion_terrain_probes", probes.ToString());
        int v = _symbols["checkCollisionForCompanion"];
        // Seasons checkCollisionForCompanion has two CP tile / RET Z
        // instructions after testing the sign of Ricky's Z coordinate.
        if (!_ages && (_rom[v + 0x22] != 0xfe || _rom[v + 0x24] != 0xc8 ||
            _rom[v + 0x25] != 0xfe || _rom[v + 0x27] != 0xc8))
            throw new InvalidOperationException("Seasons airborne Ricky tile exceptions changed.");
        string airborneRicky = _ages ? "-" : $"{_rom[v + 0x23]:x2},{_rom[v + 0x26]:x2}";
        Table("metadata/companion_tiles", "# vine-top`tvine-middle`tvine-bottom`tvine-top-collision`tricky-airborne-passable`tsource\n" +
            $"{_rom[v + 13]:x2}\t{_rom[v + 9]:x2}\t{_rom[v + 5]:x2}\t{_rom[v + 15]:x2}\t{airborneRicky}\t{folder}commonCode.s:checkCollisionForCompanion;companionCheckHopDownCliff\n");
        var weapons = new StringBuilder("# item`tcollision-type`tdamage`tsource\n");
        foreach (int id in new[] { 0x28, 0x2a, 0x2b })
        {
            int p = _symbols["itemAttributes"] + 4 * id;
            weapons.Append($"{id:x2}\t{_rom[p] & 127:x2}\t{256 - _rom[p + 2]}\tdata/{_game}/itemAttributes.s:ITEM_{id:x2}\n");
        }
        Table("metadata/companion_weapons", weapons.ToString());
        int hover = _symbols["mooshState8Substate1"];
        Table("metadata/moosh_hover", "# water-hazard`tframes`texclamation-z-offset`tsource\n" +
            $"{_rom[hover + 4]}\t{_rom[hover + 32]}\t{-_rom[hover + 25]}\t{folder}moosh.s:mooshState8Substate1\n");
        int mount = _symbols["loadRememberedCompanion"];
        string data = _ages ? $"0\t{_rom[mount + 25]:x2}\t{_rom[mount + 57]:x2}\t{_rom[mount + 60]:x2}\t{_rom[mount + 50]:x2}" : "1\t-1\t00\t00\t00";
        Table("metadata/remembered_companion_initialization",
            "# copy-mount-point`tinteraction-companion-id`tinteraction-id`tinteraction-subid`tinteraction-tileset-mask`tsource\n" +
            $"{data}\tcode/roomInitialization.s:loadRememberedCompanion\n");
    }
}
