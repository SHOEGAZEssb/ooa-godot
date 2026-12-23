using System;
using System.Buffers.Binary;
using System.Numerics;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadDungeonPuzzles()
    {
        int Value(string label, int offset) => _rom[_symbols[label] + offset];
        int Wait(string label, int offset) => DelayFrames[Value(label, offset) - 0xf0];
        var keys = new StringBuilder("# key\tvalue\n");
        void Field(string key, int value) => keys.Append($"{key}\t{value}\n");
        void Save(string name)
        {
            Table("objects/" + name, keys.ToString());
            keys.Clear().Append("# key\tvalue\n");
        }
        void Radii(int part, string prefix = "")
        {
            int radii = Value("partData", part * 8 + 2);
            Field(prefix + "radius-y", radii >> 4);
            Field(prefix + "radius-x", radii & 15);
        }

        Radii(5);
        Field("collision-z", (sbyte)Value("partCode05", 31));
        int off = Value("partCode05@updateTile", 17);
        Field("off-tile", off);
        Field("on-tile", off + 1);
        Field("overworld-on-tile", Value("partCode05@flipOverworldSwitch", 1));
        Field("sound", Value("partCode05", 16));
        Save("part_switch_behavior");
        int bridge = _symbols["partCode0c@tileValues"];
        var steps = new StringBuilder("# angle\thalf\tfull\tstep\twait\n");
        for (int angle = 0; angle < 4; angle++)
            steps.Append($"{angle}\t{HexFields(bridge + angle * 2, 2)}\t{_rom[bridge + 8 + angle]:x2}\t{_rom[bridge + 18]}\n");
        Table("objects/bridge_spawner", steps.ToString());
        Field("unlit-tile", Value("partCode08@state0", 13));
        Field("lit-tile", Value("partCode06@subid0State2", 22));
        Field("overworld-lit-tile", Value("partCode06@subid0State2", 18));
        Radii(6);
        uint mask = BinaryPrimitives.ReadUInt32LittleEndian(_rom.AsSpan(_symbols["partActiveCollisions"] + 6 * 4));
        Field("item-collision", BitOperations.TrailingZeroCount(mask));
        Field("light-sound", Value("partCode06@subid0State2", 5));
        Field("full-dark-parameter", Value("darkenRoom", 1));
        Field("partial-dark-parameter", Value("brightenRoomLightly", 1));
        Save("lightable_torch_constants");
        Field("treasure-puff-wait", Value("interactionCode60@spawnMode1", 12));
        Save("dungeon_reward_constants");

        int bank = _symbols["doorController_shutUntilEnemiesDead"] / BankSize;
        for (int sub = 0x10; sub <= (_ages ? 0x17 : 0x15); sub++)
        {
            int p = Address(bank, Word(_symbols["interactionCode1e@scriptSubidTable"] + 2 * sub));
            Field($"door-y-{sub:x2}", _rom[p + 1]);
            Field($"door-x-{sub:x2}", _rom[p + 2]);
            Field($"door-angle-{sub:x2}", _rom[p + 4]);
            Field($"door-speed-{sub:x2}", _rom[p + 5] < 0x80 ? 0 : _rom[p + 6]);
        }
        Field("door-torch-wait", Wait("doorController_shutUntilTorchesLit", 15));
        Field("door-entry-scratch-mask", 1 << (Value("doorController_closeDoorWhenLinkNotTouchingAndFlipcfc0", 5) & 7));
        for (int i = 0; i < 4; i++) Field($"enemy-stair-tile-{i}", Value("interactionCode12@replacementTiles", i));
        Field("pushable-block", Value("interactionCode13@state0", 18));
        Field("push-delay", Value("interactionCode13@state2", 18));
        Field("solve-wait", Wait("doorController_shutUntilEnemiesDead", 11));
        Field("chest-puff-wait", Wait("spawnChestAfterPuff", 3));
        Field("door-frame-wait", Value("interactionCode1e@interleaveDoorTile", 38));
        Field("open-tile", Value("interactionCode1e@shutterTiles", 16));
        string[] directions = ["up", "right", "down", "left"];
        for (int i = 0; i < directions.Length; i++)
            Field("closed-" + directions[i], Value("interactionCode1e@shutterTiles", 17 + 2 * i));
        Field("solve-sound", Value("interactionCode12@subid04", 17));
        Field("door-sound", Value("interactionCode1e@interleaveDoorTile", 1));
        Field("button-tile", Value("partCode09@updateTileBeforeDeletion", 13));
        Field("pressed-button-tile", Value("partCode09@updateTileBeforeDeletion", 5));
        Radii(9, "button-");
        Field("button-object-release-delay", Value("partCode09@somethingOnButton", 15));
        Field("button-sound", Value("partCode09@setTriggerAndPlaySound", 15));
        Field("respawning-bush-cut-tile", Value("partCode0f", 15));
        Field("respawning-bush-regen-tile", Value("partCode0f@state2", 14));
        Field("respawning-bush-ready-tile", Value("partCode0f@state3", 9));
        Field("respawning-bush-delay", Value("partCode0f", 9));
        Field("respawning-bush-regen-wait", Value("partCode0f@state2", 10));
        Field("respawning-bush-ready-wait", Value("partCode0f@state3", 5));
        Radii(0xf, "respawning-bush-");
        Save("dungeon_puzzle_constants");
    }
}
