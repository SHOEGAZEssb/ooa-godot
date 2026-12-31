using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Oracles.Importer;

internal enum VisualField : byte
{
    Selector, Source, Sprite, Inverted, Tiles, Palette, RadiusY, RadiusX, Damage, Health, RawDamage,
    Animation, EncodedAnimation, DefaultAnimation, PartData, AppendSprites, SheetOffset, HexTiles, HexPalette, HexDefault,
    ExtraSprites, HexOffset, NativeFlags, StaticOam, ItemCollision, HexHealth, SwordSound, SwordOffset,
    GashaTreasure, GashaParameter, GashaText, DungeonInverted, EffectValue
}

internal enum VisualDomain : byte
{
    None, Interaction, Enemy, Part, Projectile, UnclampedInteraction, KingMoblinShot, Item, Impact
}

internal readonly partial record struct VisualActor(VisualDomain Domain, byte Id, byte SubId)
{
    internal VisualProperties Resolve(byte[] rom, NativeSymbols bindings)
    {
        const int pointerFlag = 0x80, bankMask = 0x3fff;
        switch (Domain)
        {
            case VisualDomain.Impact:
            {
                // ld a,flags / ldi (hl),a / ldi (hl),a / ld (hl),tile in the collision handlers.
                int flags = Id switch
                {
                    0x39 => bindings["partCode39@state1"] + 49,
                    0x3b => bindings["partCode3b@subid0@func_6ebd"] + 7,
                    0x82 => bindings["interactionCode82@break"] + 12,
                    _ => throw new InvalidDataException($"Unsupported impact actor {Id:x2}.")
                };
                return new(0, rom[flags + 4], rom[flags] & 7, 0, 0, 0, 0, 0, flags);
            }
            case VisualDomain.Item:
            {
                int row = bindings["itemData"] + Id * 3, properties = bindings["itemAttributes"] + Id * 4;
                int tile = rom[row + 1], flags = rom[row + 2];
                if (Id == 0x18 && SubId != 0)
                {
                    // the created Somaria block replaces the transient item's graphics.
                    int code = bindings["itemCode18@state1"];
                    tile = rom[code + 22];
                    flags = rom[code + 18];
                }
                return new(rom[row], tile, flags, 0, rom[properties + 1] >> 4, rom[properties + 1] & 15,
                    rom[properties + 2], rom[properties + 3], properties);
            }
            case VisualDomain.Interaction:
            case VisualDomain.UnclampedInteraction:
            {
                int row = bindings["interactionData"] + Id * 3;
                if (rom[row + 1] == pointerFlag)
                {
                    row = (row & ~bankMask) | (((rom[row + 2] << 8) | rom[row]) & bankMask);
                    for (int i = 0; i < SubId && (Domain == VisualDomain.UnclampedInteraction || (rom[row + 1] & pointerFlag) == 0); i++) row += 3;
                }
                int flags = rom[row + 2];
                return new(rom[row], rom[row + 1] & 127, (flags >> 4) & 7, flags & 15, 0, 0, 0, 0, row);
            }
            case VisualDomain.Enemy:
            {
                int row = bindings["enemyData"] + Id * 4;
                int descriptor = row + 2;
                if ((rom[descriptor] & pointerFlag) != 0)
                {
                    descriptor = (row & ~bankMask) | (((rom[row + 2] << 8) | rom[row + 3]) & bankMask);
                    for (int i = 0; i < SubId && (rom[descriptor] & pointerFlag) != 0; i++) descriptor += 2;
                }
                int flags = rom[descriptor + 1];
                int properties = bindings["extraEnemyData"] + (rom[descriptor] & 127) * 4;
                return new(rom[row], (flags & 15) * 2, (flags >> 4) & 7, 0, rom[properties],
                    rom[properties + 1], rom[properties + 2], rom[properties + 3], row, NativeEnemyOamFlags: flags >> 4);
            }
            case VisualDomain.Part:
            case VisualDomain.Projectile:
            case VisualDomain.KingMoblinShot:
            {
                int row = bindings["partData"] + Id * 8;
                return new(rom[row], rom[row + 5], rom[row + 6] & 7, 0, rom[row + 2] >> 4,
                    rom[row + 2] & 15, rom[row + 3], Domain == VisualDomain.Part ? rom[row + 4] : 1, row, Domain);
            }
            default: return default;
        }
    }
}

internal readonly record struct VisualProperties(int Graphic, int Tiles, int Palette, int Default, int RadiusY,
    int RadiusX, int Damage, int Health, int Address, VisualDomain Domain = VisualDomain.None, int NativeEnemyOamFlags = -1)
{
    internal string Value(VisualField field, byte[] rom, NativeSymbols bindings) => field switch
    {
        VisualField.ItemCollision => rom[Address].ToString("x2"),
        VisualField.HexHealth => Health.ToString("x2"),
        VisualField.SwordOffset => ((rom[bindings["uncmpGfxHeader1b"] + 1] * 256 +
            rom[bindings["uncmpGfxHeader1b"] + 2] - bindings["spr_swords"]) & 0x3fff).ToString(),
        VisualField.SwordSound => rom[bindings["itemCode0c@state0"] + 9].ToString("x2"),
        VisualField.GashaTreasure or VisualField.GashaParameter => rom[bindings["interactionCodeb6@gashaTreasures"] +
            (Address - bindings["interactionb6SubidData"]) / 3 * 2 + (field == VisualField.GashaParameter ? 1 : 0)].ToString("x2"),
        VisualField.GashaText => (0x3500 + rom[bindings["interactionCodeb6@lowTextIndices"] +
            (Address - bindings["interactionb6SubidData"]) / 3]).ToString("x4"),
        VisualField.Tiles => Tiles.ToString(),
        VisualField.Palette => Palette.ToString(),
        VisualField.DefaultAnimation => Default.ToString(),
        VisualField.HexTiles => Tiles.ToString("x2"),
        VisualField.HexPalette => Palette.ToString("x2"),
        VisualField.HexDefault => Default.ToString("x2"),
        VisualField.RadiusY => RadiusY.ToString(),
        VisualField.RadiusX => RadiusX.ToString(),
        VisualField.Damage => (Domain switch
        {
            // King Moblin's PART $3f and $47 damage bytes are also native
            // signed Link damage units, not quarter-heart counts.
            VisualDomain.KingMoblinShot => (-Damage & 255) / 2,
            VisualDomain.Projectile => (256 - Damage) / 2,
            _ => (-Damage & 255) / 2
        }).ToString(),
        VisualField.NativeFlags => (Domain is VisualDomain.Part or VisualDomain.Projectile or VisualDomain.KingMoblinShot
            ? rom[Address + 6] : rom[Address + 2] >> 4).ToString("x2"),
        VisualField.Health => Health.ToString(),
        VisualField.RawDamage => Damage.ToString("x2"),
        VisualField.PartData => string.Join(',', rom.AsSpan(Address, 8).ToArray()),
        _ => throw new InvalidDataException($"Unsupported actor property {field}.")
    };

    internal string SheetOffset(VisualField field, byte[] rom, NativeSymbols bindings, string sprite)
    {
        int header = bindings["objectGfxHeaderTable"] + Graphic * 3;
        int address = rom[header + 1] * 256 + rom[header + 2];
        int offset = Graphic == 0 ? 0 : (address - bindings[sprite]) & 0x3fff;
        return offset.ToString(field == VisualField.HexOffset ? "x4" : "D");
    }
}

internal sealed record VisualTable(string Path, string Header, VisualField[] Fields, List<VisualRow> Rows);
internal sealed record VisualRow(VisualActor Actor, List<string> Names, List<NativeAnimation[]> Animations);

internal sealed partial class NativeSymbols
{
    internal readonly record struct EnemyHandler(byte Id, byte Sub, string Handler, string Name, bool Common, string Dispatch);
    internal readonly List<EnemyHandler> EnemyHandlers = [];
    internal readonly List<(string Label, int Index)> GoronEntries = [];
    internal readonly List<VisualTable> Visuals = [];
    internal readonly Dictionary<string, bool> SpriteInversions = new(StringComparer.Ordinal);

    private void WriteVisuals(BinaryWriter writer)
    {
        WriteNpcVisuals(writer);
        writer.Write7BitEncodedInt(GoronEntries.Count);
        foreach (var (label, index) in GoronEntries)
        {
            writer.Write(label);
            writer.Write7BitEncodedInt(index);
        }
        writer.Write7BitEncodedInt(EnemyHandlers.Count);
        foreach (var binding in EnemyHandlers)
        {
            writer.Write(binding.Id);
            writer.Write(binding.Sub);
            writer.Write(binding.Handler);
            writer.Write(binding.Name);
            writer.Write(binding.Common);
            writer.Write(binding.Dispatch);
        }
        writer.Write7BitEncodedInt(SpriteInversions.Count);
        foreach (var (name, inverted) in SpriteInversions)
        {
            writer.Write(name);
            writer.Write(inverted);
        }
        writer.Write7BitEncodedInt(Visuals.Count);
        foreach (var table in Visuals)
        {
            writer.Write(table.Path);
            writer.Write(table.Header);
            writer.Write7BitEncodedInt(table.Fields.Length);
            foreach (var field in table.Fields) writer.Write((byte)field);
            writer.Write7BitEncodedInt(table.Rows.Count);
            foreach (var row in table.Rows)
            {
                writer.Write((byte)row.Actor.Domain);
                writer.Write(row.Actor.Id);
                writer.Write(row.Actor.SubId);
                writer.Write7BitEncodedInt(row.Names.Count);
                foreach (string name in row.Names) writer.Write(name);
                writer.Write7BitEncodedInt(row.Animations.Count);
                foreach (var set in row.Animations)
                {
                    writer.Write7BitEncodedInt(set.Length);
                    foreach (var animation in set) animation.Write(writer);
                }
            }
        }
    }

    private void LoadVisuals(BinaryReader reader)
    {
        LoadNpcVisuals(reader);
        for (int entries = reader.Read7BitEncodedInt(); entries > 0; entries--)
            GoronEntries.Add((reader.ReadString(), reader.Read7BitEncodedInt()));
        for (int handlers = reader.Read7BitEncodedInt(); handlers > 0; handlers--)
            EnemyHandlers.Add(new(reader.ReadByte(), reader.ReadByte(), reader.ReadString(), reader.ReadString(),
                reader.ReadBoolean(), reader.ReadString()));
        int count = reader.Read7BitEncodedInt();
        for (int i = 0; i < count; i++) SpriteInversions.Add(reader.ReadString(), reader.ReadBoolean());
        count = reader.Read7BitEncodedInt();
        for (int i = 0; i < count; i++)
        {
            string path = reader.ReadString(), header = reader.ReadString();
            var fields = reader.ReadBytes(reader.Read7BitEncodedInt()).Select(value => (VisualField)value).ToArray();
            var table = new VisualTable(path, header, fields, []);
            int rows = reader.Read7BitEncodedInt();
            for (int r = 0; r < rows; r++)
            {
                var actor = new VisualActor((VisualDomain)reader.ReadByte(), reader.ReadByte(), reader.ReadByte());
                var row = new VisualRow(actor, [], []);
                int names = reader.Read7BitEncodedInt();
                for (int n = 0; n < names; n++) row.Names.Add(reader.ReadString());
                int sets = reader.Read7BitEncodedInt();
                for (int j = 0; j < sets; j++)
                {
                    var set = new NativeAnimation[reader.Read7BitEncodedInt()];
                    for (int k = 0; k < set.Length; k++) set[k] = NativeAnimation.Read(reader);
                    row.Animations.Add(set);
                }
                table.Rows.Add(row);
            }
            Visuals.Add(table);
        }
    }
}
