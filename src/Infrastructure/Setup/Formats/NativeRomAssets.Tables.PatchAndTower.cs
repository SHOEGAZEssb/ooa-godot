using System;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadPatchAndTower()
    {
        if (!_ages) return;
        int Patch(int offset) => Operand("interactionCode94", offset);
        int jump = Operand("patch_jump", 20);
        int Cart(int offset) => Operand("patch_subid02@state0", offset);
        if (Cart(5) != 0x78)
            throw new System.IO.InvalidDataException("Patch cart state zero no longer creates the shared switch tile toggler.");
        Table("objects/patch_constants", "# key`tvalue\n" +
            $"repaired-flag\t{Patch(0x4a)}\nspeed\t{Patch(0x45)}\nbeetle-delay\t{Patch(0x2e6)}\nfixed-item-life\t{Patch(0x3dc)}\n" +
            $"jump-sound\t{jump}\nwhistle\t{Patch(0x106)}\nsolve-sound\t{Patch(0x18f)}\n" +
            $"cart-switch-mask\t{Cart(8)}\ncart-switch-position\t{Cart(0x0c)}\ncart-switch-index\t{Cart(0x10)}\ncart-angle\t{Cart(0x1a)}\ncart-speed\t{Cart(0x1e)}\ncart-radius\t{Cart(0x20)}\n");
        var reset = _placements.Single(p => p.Op == 1 && p.Id == 0x90 && p.Sub == 0x10);
        int resetRoutine = _symbols["miscPuzzles_subid10"];
        Table("objects/patch_reset", "# group`troom`taddress`tcount\n" +
            $"{reset.Group}\t{reset.Room:x2}\t{Word(resetRoutine + 1):x4}\t{_rom[resetRoutine + 4]}\n");
        var rows = new StringBuilder("# name`tmode`troom-flag\n");
        foreach (ushort key in new ushort[] { 0x4c01, 0x0501, 0x0502, 0x0504, 0x0505 })
        {
            int table = _symbols["treasureObjectData"] + (key >> 8) * 4;
            int flags = _rom[Pointer(table + 1, 0) + (key & 255) * 4];
            rows.Append($"{_symbols.Treasures[key]}\t{flags & 7}\t{(flags >> 3) & 1}\n");
        }
        Table("objects/patch_rewards", rows.ToString());
        rows.Clear().Append("# id`tflags\n");
        void Messages(string script, params int[] offsets)
        {
            foreach (int offset in offsets)
            {
                int p = _symbols[script] + offset;
                int flags = _rom[p] switch
                {
                    0x98 => 0,
                    0x9a => 2,
                    _ => throw new System.IO.InvalidDataException($"Unsupported Patch text opcode ${_rom[p]:x2} at ${p:x}.")
                };
                rows.Append($"{_rom[p + 1]:x2}{_rom[p + 2]:x2}\t{flags}\n");
            }
        }
        const string helper = "patch_upstairsRepairTuniNutScript@npcLoop", main = "patch_upstairsRepairedEverythingScript";
        Messages(helper, 0x0b, 0x10, 0x17, 0x22, 0x2a, 0x31, 0x3a, 0x67, 0x6e, 0x78, 0x87);
        Messages(main, 0x19, 0x82, 0x33, 0x41, 0x48);
        Messages(helper, 0x41);
        Messages(main, 2);
        Table("objects/patch_text_flags", rows.ToString());

        int speed80 = Operand("fallingRock_subid06", 49), speed100 = Operand("villagerSubid02Script_part2", 2);
        Table("objects/black_tower_constants", "# key\tvalue\n" + $"speed-80\t{speed80}\nspeed-100\t{speed100}\n");
        rows.Clear().Append("# selector\tindex\tvalue\n");
        void Selectors(string key, string label, int count, int high = 0)
        {
            for (int i = 0; i < count; i++)
            {
                int value = high << 8 | Operand(label, i);
                rows.Append($"{key}\t{i}\t{value:x2}\n");
            }
        }
        Selectors("pickaxe-animation", "pickaxeWorker_setAnimationFromVar03@animations", 8);
        Selectors("pickaxe-text", "pickaxeWorker_chooseRandomBlackTowerText@blackTowerText", 8, Operand("pickaxeWorker_chooseRandomBlackTowerText", 14));
        Selectors("hardhat-text", "hardhatWorker_chooseTextForPatroller@textIDs", 5, Operand("hardhatWorker_chooseTextForPatroller", 21));
        Selectors("soldier-text", "soldierGetRandomVar32Val@data", 4, Operand("soldierGetRandomVar32Val", 14));
        Table("objects/black_tower_selectors", rows.ToString());
        rows.Clear().Append("# subid\tdelay\troute\tsource\n");
        int subid = 0;
        foreach (string label in new[] { "blackTower_getMovingFlamesNextTileCoords@leftFlame",
            "blackTower_getMovingFlamesNextTileCoords@topFlame", "blackTower_getMovingFlamesNextTileCoords@rightFlame",
            "blackTower_getMovingFlamesNextTileCoords@bottomFlame" })
        {
            int delay = Operand("partCode59@table_7ebd", subid);
            rows.Append($"{subid++:x2}\t{delay:x2}\t");
            int start = _symbols[label];
            for (int p = start; _rom[p] != 0; p++)
            {
                if (p / BankSize != start / BankSize)
                    throw new System.IO.InvalidDataException($"Unterminated Black Tower flame route {label}.");
                rows.Append($"{_rom[p]:x2},");
            }
            rows.Append($"00\tkingMoblinMinionMain.s:{label[label.IndexOf('@')..]};blackTowerMovingFlames.s:@table_7ebd\n");
        }
        Table("objects/black_tower_flames", rows.ToString());
    }
}
