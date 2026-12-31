using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private VisualProperties InteractionGraphics(int id, int sub) =>
        new VisualActor(VisualDomain.Interaction, (byte)id, (byte)sub).Resolve(_rom, _symbols);

    private string SpriteName(VisualProperties properties)
    {
        if (properties.Graphic == 0) return "spr_common_sprites";
        int row = _symbols["objectGfxHeaderTable"] + 3 * properties.Graphic;
        int source = (_rom[row] & 63) * BankSize + ((_rom[row + 1] * 256 + _rom[row + 2]) & BankMask);
        foreach (var (name, address) in _symbols.Addresses)
            if (source == address && name.StartsWith("spr_", StringComparison.Ordinal)) return name;
        throw new InvalidDataException($"Missing sprite header {properties.Graphic:x2}, address {source:x}.");
    }

    private void ReadScenePlacements()
    {
        if (!_ages) return;
        var fairies = new StringBuilder("# index\ty\tx\tpalette\tanimation\tsource\n");
        var fake = new StringBuilder("# index\tid\tsubid\ty\tx\tvar03\tsprite\ttile-base\tpalette\tinitial-animation\tflee-animation\tsignal-wait\tflee-counter\tangle\tspeed\n");
        var rescue = new StringBuilder("# actor\tid\tsubid\ty\tx\tsprite\ttile-base\tpalette\tup-animation\tright-animation\tdown-animation\tleft-animation\n");
        for (int i = 0; i < 3; i++)
        {
            int p = _symbols["forestFairy_discoveredPositions"] + 2 * i;
            string pose = ObjectPose("interaction49", Math.Min(i, 1));
            fairies.Append($"{i}\t{_rom[p]:x2}\t{_rom[p + 1]:x2}\t{i + 1}\t{pose}\tforestFairy.s:forestFairy_discoveredPositions\n");

            int monster = _symbols["impaOctoroks"] + 2 + 6 * i;
            int id = _rom[monster], sub = _rom[monster + 1], variant = _rom[monster + 2];
            int counter = _symbols["impaOctorokCode@countersAndAngles"] + 2 * variant;
            int angle = _rom[counter + 1], initial = _rom[_symbols["interactionCode32@animations"] + variant];
            var graphic = InteractionGraphics(id, sub);
            fake.Append($"{i}\t{id:x2}\t{sub:x2}\t{_rom[monster + 3]:x2}\t{_rom[monster + 4]:x2}\t{variant:x2}\t");
            fake.Append($"{SpriteName(graphic)}\t{graphic.Tiles}\t{graphic.Palette}\t{ObjectPose("interaction32", initial)}\t{ObjectPose("interaction32", angle / 8)}\t");
            fake.Append($"{_rom[_symbols["impaOctorokCode@substate0"] + 12]}\t{_rom[counter]}\t{angle:x2}\t{_rom[_symbols["impaOctorokCode@substate1"] + 10]:x2}\n");

            var sprout = _placements.Single(o => o.Group == 1 && o.Room == 0x38 && o.Id == 0x88);
            int moblin = _symbols["moblinsAttackingMakuSprout"] + 1 + 4 * (i - 1);
            id = i == 0 ? sprout.Id : _rom[moblin];
            sub = i == 0 ? sprout.Sub : _rom[moblin + 1];
            int y = i == 0 ? sprout.Y : _rom[moblin + 2], x = i == 0 ? sprout.X : _rom[moblin + 3];
            graphic = InteractionGraphics(id, sub);
            string role = i switch { 0 => "Sprout", 1 => "MoblinLeft", _ => "MoblinRight" };
            rescue.Append($"{role}\t{id:x2}\t{sub:x2}\t{y:x2}\t{x:x2}\t{SpriteName(graphic)}\t{graphic.Tiles}\t{graphic.Palette}");
            for (int dir = 0; dir < 4; dir++) rescue.Append('\t').Append(ObjectPose($"interaction{id:x2}", i == 0 ? 0 : dir));
            rescue.Append('\n');
        }
        Table("cutscenes/fairies_woods_discovered", fairies.ToString());
        Table("cutscenes/impa_intro_octoroks", fake.ToString());
        Table("cutscenes/maku_sprout_rescue_actors", rescue.ToString());

        var flames = new StringBuilder("# subid\ty\tx\tsprite\ttile-base\tpalette\tinverted\tanimation\tsave-room\tsave-add\tsource\n");
        int code = _symbols["interactionCodea9@state0"];
        // E still points at the high OAM byte when getThisRoomFlags returns.
        int save = (_rom[_symbols["interactiona9OamDataPointers"] + 1] & _rom[code + 35]) * 8;
        for (int sub = 0; sub < 9; sub++)
        {
            int p = _symbols["interactionCodea9@positions"] + 2 * sub;
            var graphic = InteractionGraphics(0xa9, sub);
            flames.Append($"{sub:x2}\t{_rom[p]:x2}\t{_rom[p + 1]:x2}\t{SpriteName(graphic)}\t{graphic.Tiles}\t{graphic.Palette}\t0\t");
            flames.Append($"{ObjectPose("interactiona9", graphic.Default)}\t{_rom[code + 40]:x2}\t{save:x2}\ttwinrovaFlame.s;interactionData.s\n");
        }
        Table("objects/twinrova_flames", flames.ToString());

        var water = new StringBuilder("# group\troom\torder\tsubid\ty\tx\tsprite\ttile-base\tpalette\tanimation\tsource\n");
        foreach (var o in _placements.Where(o => o.Group == 1 && o.Room == 0x41 && o.Id == 0x9e))
        {
            var graphic = InteractionGraphics(o.Id, o.Sub);
            water.Append($"{o.Group}\t{o.Room:x2}\t{o.Order}\t{o.Sub:x2}\t{o.Y:x2}\t{o.X:x2}\t{SpriteName(graphic)}\t{graphic.Tiles}\t{graphic.Palette}\t");
            water.Append($"{ObjectPose("interaction9e", graphic.Default)}\tmainData.s:{o.Label}:{o.Line};waterPushblock.s:interactionCode9e\n");
        }
        Table("objects/water_pushblocks", water.ToString());

        var portals = new StringBuilder("# group\troom\tsubid\ty\tx\tsprite\ttile-base\tpalette\tloop-start\tanimation\tcollision-radius\toam-flags\tanimation-cursors\n");
        var portal = InteractionGraphics(0xe1, 0);
        var portalCursors = new List<int>();
        string stream = ObjectPose("interactione1", portal.Default, cursors: portalCursors);
        int flags = _rom[portal.Address + 2] >> 4;
        string cursorStream = string.Join(',', portalCursors.Select(cursor => cursor.ToString("x4")));
        int loop = int.Parse(stream.Split('~')[1]);
        int radius = Operand("interactionCodee1@commonInit", 13);
        foreach (var o in _placements.Where(o => o.Id == 0xe1 && o.Op is 2 or 9))
            portals.Append($"{o.Group}\t{o.Room:x2}\t{o.Sub:x2}\t{o.Y:x2}\t{o.X:x2}\t{SpriteName(portal)}\t{portal.Tiles}\t{portal.Palette}\t{loop}\t{stream}\t{radius}\t{flags:x2}\t{cursorStream}\n");
        Table("objects/timePortals", portals.ToString());

        int glow = _symbols["tingle_createGlowAroundLink"];
        var sparkle = InteractionGraphics(_rom[glow + 2], _rom[glow + 1]);
        Table("objects/tingle_upgrade_glow", "# id\tsubid\tlifetime\tsprite\tsource-offset\ttile-base\tpalette\tanimation\tsource\n" +
            $"{_rom[glow + 2]:x2}\t{_rom[glow + 1]:x2}\t{_rom[glow + 10]}\tspr_link\t{sparkle.SheetOffset(VisualField.HexOffset, _rom, _symbols, "spr_link")}\t" +
            $"{sparkle.Tiles}\t{sparkle.Palette}\t{ObjectPose("interaction84", sparkle.Default)}\tscripts/ages/scriptHelper.s:tingle_createGlowAroundLink;" +
            "object_code/ages/interactions/sparkle.s:@runSubid04;interactionData.s:interaction84SubidData;objectGfxHeaders.s:\n");
        ReadTokayVisuals();
    }

    private void ReadTokayVisuals()
    {
        int start = Pointer(_symbols["specialObject00AnimationDataPointers"], 5);
        Table("cutscenes/tokay_thief_jump_abi", "# id\tmode\tduration\tgraphic\tparameter\tpointer\tsource\n" +
            $"00\t05\t{_rom[start]}\t{_rom[start + 1]:x2}\t{_rom[start + 2]:x2}\t{((start + 3) & BankMask) | BankSize:x4}\t" +
            $"tokay.s:tokayThief_jump;specialObjectAnimationData.s:animationData{start:x}\n");
        foreach (bool theft in new[] { true, false })
        {
            var rows = new StringBuilder(theft ? "# item-index`tsubid`tsprite`ttile-base`tpalette`tanimation\n" :
                "# prize-code\taccessory-subid\tsprite\ttile-base\tpalette\tanimation\n");
            int table = _symbols[theft ? "tokayItemGraphics" : "tokayGame_checkRupees@gfx"];
            for (int i = 0; i < (theft ? 5 : 6); i++)
            {
                int sub = _rom[table + i];
                var graphic = InteractionGraphics(0x63, sub);
                string format = theft ? "D" : "x2";
                rows.Append($"{i}\t{sub:x2}\t{SpriteName(graphic)}\t{graphic.Tiles.ToString(format)}\t{graphic.Palette.ToString(format)}\t");
                rows.Append(ObjectPose("interaction63", graphic.Default)).Append('\n');
            }
            Table(theft ? "cutscenes/tokay_theft_accessories" : "objects/wild_tokay_prizes", rows.ToString());
        }
        var meat = new StringBuilder("# parameter\ty-offset\tx-offset\tvisible\tanimation\tsprite\ttile-base\tpalette\tencoded\n");
        var held = InteractionGraphics(0x63, 0x73);
        for (int i = 0; i < 5; i++)
        {
            int row = _symbols["interactionCode63@data"] + 4 * i;
            meat.Append($"{i}\t{(sbyte)_rom[row]}\t{(sbyte)_rom[row + 1]}\t{_rom[row + 2]:x2}\t{_rom[row + 3]:x2}\t");
            meat.Append($"{SpriteName(held)}\t{held.Tiles:x2}\t{held.Palette:x2}\t{ObjectPose("interaction63", _rom[row + 3])}\n");
        }
        Table("objects/wild_tokay_meat_accessory", meat.ToString());

        var shop = new StringBuilder("# order\tplaced-subid\ty\tx\tsprite\ttile-base\tpalette\tanimation\n");
        var placements = _placements.Where(o => o.Group == 2 && o.Room == 0xe4 && o.Id == 0x81).ToArray();
        foreach (int sub in placements.Select(o => o.Sub).Concat(Enumerable.Range(0, 7).Except(placements.Select(o => o.Sub))))
        {
            var item = placements.SingleOrDefault(o => o.Sub == sub);
            var props = InteractionGraphics(0x81, sub);
            shop.Append($"{(item.Id == 0 ? -1 : item.Order)}\t{sub:x2}\t{item.Y:x2}\t{item.X:x2}\t{SpriteName(props)}\t");
            shop.Append($"{props.Tiles:x2}\t{props.Palette:x2}\t{ObjectPose("interaction81", props.Default)}\n");
        }
        Table("objects/tokay_shop_items", shop.ToString());

        var eyes = new StringBuilder("# order\tgroup\troom\tid\tsubid\ty\tx\troom-flag-required\tsprite\ttile-base\tpalette\tanimation\tsource\n");
        foreach (var o in _placements.Where(o => o.Group == 1 && o.Room == 0xba && o.Id == 0x80))
        {
            var props = InteractionGraphics(o.Id, o.Sub);
            eyes.Append($"{o.Order}\t{o.Group}\t{o.Room:x2}\t{o.Id:x2}\t{o.Sub:x2}\t{o.Y:x2}\t{o.X:x2}\t{(o.Sub == 5 ? 0 : 128):x2}\t");
            eyes.Append($"{SpriteName(props)}\t{props.Tiles:x2}\t{props.Palette:x2}\t{ObjectPose("interaction80", props.Default)}\t");
            eyes.Append($"objects/ages/mainData.s:{o.Label}[INTERAC_DECORATION ${o.Id:x2}:${o.Sub:x2}]\n");
        }
        Table("objects/tokay_entrance_eyes", eyes.ToString());
    }
}
