using System.Collections;
using System.Text;
using System.Text.RegularExpressions;

namespace Oracles.Importer;

internal static partial class NativeIndexCompiler
{
    private static void ResolveVisualTables(string game, string folder, AssemblySourceRepository repository,
        Hashtable symbols, NativeSymbols bindings, byte[] rom)
    {
        var actors = new List<(VisualActor Actor, VisualProperties Properties)>();
        foreach (var (domain, name, size) in new[] { (VisualDomain.Interaction, "interaction", 3),
            (VisualDomain.Enemy, "enemy", 4), (VisualDomain.Part, "part", 8) })
        {
            for (int id = 0; id < 256; id++)
            {
                if (!symbols.ContainsKey($"{name}{id:x2}Animations")) continue;
                int baseRow = bindings[name + "Data"] + size * id;
                for (int sub = 0; sub < 256; sub++)
                {
                    var actor = new VisualActor(domain, (byte)id, (byte)sub);
                    var properties = actor.Resolve(rom, bindings);
                    actors.Add((actor, properties));
                    if (domain == VisualDomain.Part) break;
                    if (domain == VisualDomain.Interaction)
                    {
                        if (properties.Address == baseRow || (rom[properties.Address + 1] & 128) != 0) break;
                    }
                    else
                    {
                        if ((rom[baseRow + 2] & 128) == 0) break;
                        int desc = (baseRow & ~0x3fff) | ((rom[baseRow + 2] & 63) << 8) | rom[baseRow + 3];
                        if ((rom[desc + 2 * sub] & 128) == 0) break;
                    }
                }
            }
        }
        var sprites = new Dictionary<int, string>();
        foreach (string line in repository.Open($"data/{game}/objectGfxHeaders.s").Lines)
        {
            var match = Regex.Match(line, @"/\* \$(..) \*/ m_ObjectGfxHeader (\w+)");
            if (!match.Success) continue;
            sprites[Convert.ToInt32(match.Groups[1].Value, 16)] = match.Groups[2].Value;
        }

        bool Sprite(string name)
        {
            if (bindings.SpriteInversions.ContainsKey(name)) return true;
            if (!(name.StartsWith("spr_", StringComparison.Ordinal) || name.StartsWith("gfx_", StringComparison.Ordinal)) || !symbols.ContainsKey(name)) return false;
            foreach (string type in new[] { "gfx", "gfx_compressible" })
            foreach (string scope in new[] { game, "common" })
            {
                string prefix = Path.Combine(repository.Root, type, scope, name);
                if (!File.Exists(prefix + ".png")) continue;
                bool invert = name.StartsWith("spr_", StringComparison.Ordinal);
                if (File.Exists(prefix + ".properties"))
                {
                    var match = Regex.Match(File.ReadAllText(prefix + ".properties"), @"(?im)^\s*invert:\s*(\w+)");
                    if (match.Success) invert = bool.Parse(match.Groups[1].Value);
                }
                bindings.SpriteInversions.Add(name, invert);
                return true;
            }
            return false;
        }

        foreach (string name in sprites.Values.Distinct())
            if (name.StartsWith("spr_", StringComparison.Ordinal) && symbols[name] is int address)
                bindings.Addresses.TryAdd(name, address);

        foreach (string path in Directory.EnumerateFiles(folder, "*.tsv", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(folder, f).Replace('\\', '/')).Order(StringComparer.Ordinal))
        {
            if (path == "effects/item_drops.tsv") continue;
            string[] lines = File.ReadAllLines(Path.Combine(folder, path));
            if (lines.Length < 2 || !lines[0].StartsWith("# ") || lines[0].StartsWith("# script")) continue;
            string[] columns = lines[0][2..].Replace("`t", "\t").Split('\t');
            string[] first = lines[1].Split('\t');
            if (columns.Length != first.Length) continue;
            bool treasure = path is "metadata/treasure_object_visuals.tsv" or "objects/tokay_native_visuals.tsv" or "cutscenes/goron_cave_effects.tsv";
            bool item = columns.Contains("oam-flags") && columns.Contains("collision") && columns.Contains("frames");
            bool gasha = path == "metadata/gasha_rewards.tsv";
            bool effect = VisualActor.Effect(path, first[0], first.ElementAtOrDefault(1) ?? "").Domain != VisualDomain.None;
            VisualField? Identify(string column, string example) => column switch
            {
                "actor" when effect => VisualField.Selector,
                "perched-right" or "perched-left" or "flight-right" or "flight-left" or "hole-animation" or
                    "walk-animation" or "jump-animation" when effect => VisualField.Animation,
                "tile-base" when path == "effects/era_info.tsv" => VisualField.HexTiles,
                "damage-quarters" when path is "effects/volcano_rock.tsv" or "effects/falling_boulder.tsv" => VisualField.EffectValue,
                "frames" when effect => VisualField.EffectValue,
                "palette-a" when effect => VisualField.Palette,
                "normal-animation" or "bounce-animation" or "high-knockback-animation" or
                    "up-animation" or "right-animation" or "down-animation" or "left-animation" when effect => VisualField.Animation,
                "type" when gasha => VisualField.Selector,
                "treasure-id" when gasha => VisualField.GashaTreasure,
                "parameter" when gasha => VisualField.GashaParameter,
                "text-id" when gasha => VisualField.GashaText,
                "item-id" when item => VisualField.Selector,
                "oam-flags" when item => VisualField.HexPalette,
                "collision" when item => VisualField.ItemCollision,
                "damage" when item => VisualField.RawDamage,
                "health" when item => VisualField.HexHealth,
                "sound" when item => VisualField.SwordSound,
                "source-offset" when item => VisualField.SwordOffset,
                "source-grayscale-inverted" when path == "objects/dungeon_interaction_visuals.tsv" => VisualField.DungeonInverted,
                "id" or "subid" or "index" or "interaction-id" or "animation-index" or "direction"
                    or "graphic" or "key" or "owner" or "role" or "entry" or "name" => VisualField.Selector,
                "source" => VisualField.Source,
                "animation" when !example.Contains('@') => VisualField.Selector,
                "sprite" or "sprites" => VisualField.Sprite,
                "append-sprites" => VisualField.AppendSprites,
                "extra-sprite" => VisualField.ExtraSprites,
                "native-flags" => VisualField.NativeFlags,
                "source-offset" => example.Length == 4 ? VisualField.HexOffset : VisualField.SheetOffset,
                "tile-base" => treasure || item ? VisualField.HexTiles : VisualField.Tiles,
                "palette" => treasure ? VisualField.HexPalette : VisualField.Palette,
                "default-animation" => treasure ? VisualField.HexDefault : VisualField.DefaultAnimation,
                "source-grayscale-inverted" or "source-inverted" or "inverted" => VisualField.Inverted,
                "radius-y" => VisualField.RadiusY,
                "radius-x" => VisualField.RadiusX,
                "damage-quarters" => VisualField.Damage,
                "health" => VisualField.Health,
                "raw-damage" => VisualField.RawDamage,
                "part-data" => VisualField.PartData,
                "animations-base64" or "animation-base64" or "encoded-data" => VisualField.EncodedAnimation,
                "animation" or "encoded-animation" or "frames" or "encoded" or "up" or "down" or "left" or "right"
                    or "crew-jump" or "idle-animation" or "fly-animation" => VisualField.Animation,
                _ when Regex.IsMatch(column, @"^animation-?\d+$") =>
                    path == "effects/boss_shadow.tsv" ? VisualField.StaticOam : VisualField.Animation,
                _ when effect => VisualField.EffectValue,
                _ => null
            };
            var fields = columns.Select((c, i) => Identify(c, first[i])).ToArray();
            bool namesOnly = path is "objects/ganon_visuals.tsv" or "objects/shared_npc_extra_graphics.tsv" or "cutscenes/room_of_rites_zelda_graphics.tsv";
            if (fields.Contains(null) || !effect && !namesOnly && !fields.Any(f => f is VisualField.EncodedAnimation or VisualField.Animation or VisualField.DefaultAnimation or VisualField.StaticOam)) continue;
            var table = new VisualTable(path, lines[0], fields.Select(f => f!.Value).ToArray(), []);
            foreach (string line in lines.Skip(1))
            {
                string[] cells = line.Split('\t');
                if (cells.Length != columns.Length || !TryRow(cells, table, out var visual))
                    throw new InvalidDataException($"Cannot resolve native visual {game}/{path}, row {table.Rows.Count}.");
                table.Rows.Add(visual);
            }
            bindings.Visuals.Add(table);
        }

        bool TryRow(string[] cells, VisualTable table, out VisualRow row)
        {
            row = new(default, [], []);
            var properties = new List<int>();
            string? sprite = null;
            for (int i = 0; i < table.Fields.Length; i++)
            {
                string value = cells[i];
                switch (table.Fields[i])
                {
                    case VisualField.Sprite:
                        string[] names = value.Split(',');
                        if (!names.All(Sprite)) return false;
                        sprite = names[0];
                        bindings.Addresses.TryAdd(sprite, (int)symbols[sprite]!);
                        row.Names.Add(value);
                        break;
                    case VisualField.AppendSprites:
                    case VisualField.ExtraSprites:
                        string[] extras = value.Split(',', StringSplitOptions.RemoveEmptyEntries)
                            .Select(v => v.Split(':')[0]).ToArray();
                        if (!extras.All(v => v == "-" || Sprite(v))) return false;
                        row.Names.Add(string.Join(',', extras));
                        break;
                    case VisualField.Source:
                        if (!value.Contains(".s:") && !value.Contains(".s")) return false;
                        row.Names.Add(value);
                        break;
                    case VisualField.Selector:
                        if (!Regex.IsMatch(value, @"^[\w.-]+$")) return false;
                        row.Names.Add(value);
                        break;
                    case VisualField.Inverted:
                    case VisualField.DungeonInverted:
                        if (table.Fields[i] == VisualField.DungeonInverted && sprite == "gfx_capcom_nintendo") break;
                        if (sprite is null || value != (bindings.SpriteInversions[sprite] ? "1" : "0")) return false;
                        break;
                    case VisualField.StaticOam:
                    case VisualField.Animation:
                    case VisualField.EncodedAnimation:
                    {
                        if (table.Fields[i] == VisualField.StaticOam) value = "127@" + value;
                        bool encoded = table.Fields[i] == VisualField.EncodedAnimation;
                        if (encoded) value = Encoding.UTF8.GetString(Convert.FromBase64String(value));
                        var streams = value.Length == 0 ? [] : value.Split(encoded ? '\n' : '^');
                        var references = new NativeAnimation[streams.Length];
                        for (int j = 0; j < streams.Length; j++)
                            if (!TryBindAnimation(bindings, streams[j], out references[j])) return false;
                        row.Animations.Add(references);
                        break;
                    }
                    default:
                        properties.Add(i);
                        break;
                }
            }
            if (properties.Count == 0 || table.Path == "objects/maple_visual.tsv") return true;
            var effectActor = VisualActor.Effect(table.Path, cells[0], cells.ElementAtOrDefault(1) ?? "");
            if (effectActor.Domain != VisualDomain.None)
            {
                row = row with { Actor = effectActor };
                return true;
            }
            bool Match(VisualProperties p) => properties.All(i => cells[i] ==
                (table.Fields[i] is VisualField.HexOffset or VisualField.SheetOffset
                    ? p.SheetOffset(table.Fields[i], rom, bindings, sprite!) : p.Value(table.Fields[i], rom, bindings)));
            if (table.Path is "metadata/gasha_rewards.tsv" or "metadata/gasha_nut.tsv")
            {
                var actor = new VisualActor(VisualDomain.Interaction, 0xb6,
                    table.Path == "metadata/gasha_nut.tsv" ? (byte)10 : byte.Parse(cells[0]));
                row = row with { Actor = actor };
                return Match(actor.Resolve(rom, bindings));
            }
            if (table.Fields.Contains(VisualField.ItemCollision))
            {
                byte id = table.Path switch
                {
                    "metadata/bombchu_animations.tsv" => 0x0d,
                    "metadata/biggoron_sword_animations.tsv" => 0x0c,
                    _ => Convert.ToByte(cells[0], 16)
                };
                var actor = new VisualActor(VisualDomain.Item, id, byte.Parse(cells[table.Header.StartsWith("# item-id") ? 1 : 0]));
                row = row with { Actor = actor };
                return Match(actor.Resolve(rom, bindings));
            }
            if (table.Path == "objects/dungeon_interaction_visuals.tsv")
            {
                byte id = cells[0] switch
                {
                    "head-thwomp-fireball-impact" => 0x39, "head-thwomp-boulder-impact" => 0x3b,
                    "grotto-crystal-break" => 0x82, _ => 0
                };
                if (id != 0)
                {
                    var actor = new VisualActor(VisualDomain.Impact, id, 0);
                    row = row with { Actor = actor };
                    return Match(actor.Resolve(rom, bindings));
                }
            }
            if (table.Path == "metadata/treasure_object_visuals.tsv")
            {
                var actor = new VisualActor(VisualDomain.Interaction, 0x60, Convert.ToByte(cells[0], 16));
                if (!Match(actor.Resolve(rom, bindings))) return false;
                row = row with { Actor = actor };
                return true;
            }
            if (table.Header.Contains("animations-base64") && table.Header.Contains("health"))
            {
                var actor = new VisualActor(VisualDomain.Enemy, Convert.ToByte(cells[0], 16), Convert.ToByte(cells[1], 16));
                if (!Match(actor.Resolve(rom, bindings))) actor = actor with
                {
                    Domain = table.Path == "objects/king_moblin_actors.tsv" ? VisualDomain.KingMoblinShot : VisualDomain.Projectile
                };
                if (!Match(actor.Resolve(rom, bindings))) return false;
                row = row with { Actor = actor };
                return true;
            }
            int idIndex = Array.IndexOf(table.Header[2..].Split('\t'), "id");
            if (idIndex >= 0 && table.Header.Contains("subid") && !table.Header.Contains("health"))
            {
                var actor = new VisualActor(VisualDomain.Interaction, Convert.ToByte(cells[idIndex], 16), Convert.ToByte(cells[idIndex + 1], 16));
                // the NPC catalog includes five unused entries after interaction $50's terminator.
                if (table.Path == "npcs/visuals.tsv") actor = actor with { Domain = VisualDomain.UnclampedInteraction };
                if (Match(actor.Resolve(rom, bindings)))
                {
                    row = row with { Actor = actor };
                    return true;
                }
            }
            foreach (var (actor, props) in actors)
            {
                if (sprite is not null && !(props.Graphic == 0 && sprite == "spr_common_sprites") &&
                    (!sprites.TryGetValue(props.Graphic, out string? name) || sprite != name)) continue;
                if (!Match(props)) continue;
                row = row with { Actor = actor };
                return true;
            }
            return false;
        }
    }
}
