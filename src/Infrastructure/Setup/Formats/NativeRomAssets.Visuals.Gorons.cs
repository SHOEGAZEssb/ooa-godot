using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadGoronCave()
    {
        if (!_ages) return;
        var rows = new StringBuilder("# kind\tid\tvalue\tposition\n");
        void Row(string kind, string id, string value, int position = 0) => rows.Append($"{kind}\t{id}\t{value}\t{position}\n");
        void BytesRow(string id, string source, int length) =>
            Row("bytes", id, string.Join(',', Enumerable.Range(0, length).Select(i => _rom[_symbols[source] + i].ToString("x2"))));
        foreach (var (label, index) in _symbols.GoronEntries) Row("entry", label, index.ToString());
        foreach (var (first, last) in new[] { (0x2400, 0x24e5), (0x3100, 0x3127), (0x3130, 0x3159), (0x2c06, 0x2c10) })
        for (int id = first; id <= last; id++)
        {
            string body = Dialogue(id);
            bool positioned = body.StartsWith(@"\pos(", StringComparison.Ordinal);
            Row("text", id.ToString("x4"), Base64(positioned ? body[7..] : body), positioned ? body[5] - '0' : 0);
        }
        foreach (int id in new[] { 0x66, 0x8b, 0x4e })
        {
            foreach (int pose in new[] { 0, 1, 2, 3, 4, 6, 8 })
            {
                if (id == 0x8b && pose > 4) continue;
                Row("animation", $"{id:x2}:{pose}", ObjectPose($"interaction{id:x2}", pose, includeTerminalLoop: true));
            }
            var actor = InteractionGraphics(id, 0);
            Row("sprite", id.ToString("x2"), SpriteName(actor), actor.Tiles);
            Row("bytes", $"palette-{id:x2}", actor.Palette.ToString("x2"));
        }
        foreach (string type in new[] { "goron", "subrosian" })
        {
            int p = _symbols[type + "Dancers"];
            // the room stream packs var03 before the coordinates.
            Row("bytes", $"dancers-{type}", string.Join(',', Enumerable.Range(0, 7).SelectMany(i =>
                new[] { 2, 3, 5, 6, 4 }.Select(offset => _rom[p + 6 * i + offset].ToString("x2")))));
        }
        BytesRow("crystal-behaviourTable", "targetCartCrystal_loadBehaviour@behaviourTable", 48);
        for (int i = 0; i < 3; i++)
            BytesRow($"crystal-configuration{i}", $"targetCartCrystal_loadPosition@configuration{i}", 24);
        foreach (var (id, length) in new[] { ("780f", 73), ("789d", 32), ("790b", 16), ("791b", 32), ("7962", 64), ("79a2", 9) })
            BytesRow("bomb-" + id, "table_" + id, length);
        foreach (string layout in new[] { "minigameLayout1_topHalf", "minigameLayout1_bottomHalf", "minigameLayout2_topHalf",
            "minigameLayout2_bottomHalf", "normalRoomLayout" })
            BytesRow("bigbang-" + layout, "goron_bigBang_" + layout, 24);
        for (int i = 0; i < 2; i++)
            Row("animation", $"49:{i}", ObjectPose("part49", i, explicitParameters: true) + (i == 1 ? "~0" : ""));
        var bomb = new VisualActor(VisualDomain.Part, 0x49, 0).Resolve(_rom, _symbols);
        Row("sprite", "49", SpriteName(bomb), bomb.Tiles);
        var goron = InteractionGraphics(0x66, 0);
        Row("extra-sprite", "66", SpriteName(goron with { Graphic = goron.Graphic + 1 }));
        foreach (string type in new[] { "goron", "biggoron" })
        {
            BytesRow($"gallery-{type}-Positions", "shootingGallery_targetPositions_" + type, 10);
            BytesRow($"gallery-{type}-Tiles", "shootingGallery_targetTiles_" + type, 100);
        }
        foreach (string level in new[] { "platinum", "gold", "silver", "bronze" })
            BytesRow("dance-" + level, "goronDance_sequenceData@" + level, 160);
        foreach (string reward in new[] { "BROTHER_EMBLEM_00", "MERMAID_KEY_00", "GASHA_SEED_00", "LAVA_JUICE_00",
            "BOOMERANG_02", "BOMBS_05", "BIGGORON_SWORD_00", "BOMBCHUS_02", "OLD_MERMAID_KEY_00", "ROCK_BRISKET_00", "RING_14", "RING_15" })
        {
            var (key, name) = _symbols.Treasures.Single(t => t.Value == "TREASURE_OBJECT_" + reward);
            Row("reward", $"{key >> 8:x2}:{key & 255:x2}", name);
        }
        BytesRow("hint-treasures", "goron_showTextForClairvoyantGoron@treasures", 7);
        foreach (var (sub, length) in new[] { ("0c", 32), ("0d", 20), ("0e", 44) })
            BytesRow("generic-" + sub, "goron_determineTextForGenericNpc@subid" + sub, length);
        BytesRow("angles", "fallingRock_subid02@angles", 24);
        BytesRow("falling-positions", "fallingRock_chooseRandomPosition@positionList1", 32);
        BytesRow("explosion-positions", "goron_createExplosionIndex@positions", 16);
        BytesRow("explosion-groups", "goron_countdownToNextExplosionGroup@explosionIndices", 32);
        BytesRow("explosion-counters", "goron_countdownToNextExplosionGroup@counters", 8);
        BytesRow("barrier", "goron_clearRockBarrier@clearedTiles", 15);
        Row("bytes", "dialogue-table", string.Join(',', Enumerable.Range(0, 9)
            .Select(i => $"24{_rom[_symbols["goron_showTextForSubid05@text"] + i]:x2}")));
        foreach (string helper in new[] { "goron_targetCarts_setLinkPositionToCartPlatform", "goron_targetCarts_setLinkPositionAfterGame", "goron_bigBang_initLinkPosition", "shootingGallery_initLinkPosition", "shootingGallery_initLinkPositionAfterGame", "shootingGallery_initLinkPositionAfterBiggoronGame", "goronDance_initLinkPosition" })
        {
            int at = _symbols[helper];
            // ld a,direction; ld bc,YX (ldbc expands to the same instruction).
            if (_rom[at] != 0x3e || _rom[at + 2] != 0x01 || _rom[at + 1] > 3)
                throw new InvalidDataException($"Unexpected minigame placement operands in {helper}.");
            Row("bytes", "placement-" + helper, $"{_rom[at + 3]:x2},{_rom[at + 4]:x2},{_rom[at + 1]:x2}");
        }
        Table("cutscenes/goron_cave_data", rows.ToString());
        var cursorRows = new StringBuilder("# animation\tframe\tcursor\n");
        for (int animation = 0; animation < 9; animation++)
        {
            var cursors = new System.Collections.Generic.List<int>();
            _ = ObjectPose("interaction66", animation, includeTerminalLoop: true, cursors: cursors);
            for (int frame = 0; frame < cursors.Count; frame++)
                cursorRows.Append(animation).Append('\t').Append(frame).Append('\t')
                    .Append(cursors[frame].ToString("x4")).Append('\n');
        }
        Table("cutscenes/goron_dance_animation_cursors", cursorRows.ToString());
        // The native script compiler already resolves each macro through the
        // assembled ROM. Keep the actual continuation addresses, not an
        // estimated opcode length or a raw source-line-to-index conversion.
        var supportScript = _symbols.Scripts.Single(s => s.Path == "cutscenes/goron_cave_commands.tsv");
        if (!supportScript.GlobalIndex) throw new InvalidDataException("Goron script cursor requires global command indices.");
        int supportBank = supportScript.Sites.First(s => s.Program == "goron_subid01Script").Offset / BankSize;
        var supportRows = new StringBuilder("# index\tcursor\n");
        var supportOffsets = new HashSet<int>();
        for (int index = 0; index < supportScript.Sites.Count; index++)
        {
            var site = supportScript.Sites[index];
            if (site.Program != "goron_subid01Script") continue;
            if (site.Offset / BankSize != supportBank || !supportOffsets.Add(site.Offset))
                throw new InvalidDataException("Goron support script command must represent one distinct native address.");
            supportRows.Append(index).Append('\t').Append(((site.Offset & BankMask) | 0x4000).ToString("x4")).Append('\n');
        }
        if (supportOffsets.Count == 0) throw new InvalidDataException("Missing Goron support script cursor source.");
        Table("cutscenes/goron_support_script_cursors", supportRows.ToString());
    }
}
