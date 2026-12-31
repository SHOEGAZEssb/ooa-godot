using System.Text;
using System.Text.Json;

namespace Oracles;

/// <summary>Presentation only: physical addresses and comparable fields, never inferred matches.</summary>
internal static class TasLiveSlotPanels
{
    internal const string Green = "#89e5c4", Red = "#ff8080", Gray = "#aab3c4";
    private static readonly (string Pool, int Base, int Count, string Letter)[] Pools =
    [
        ("special", 0xd000, 6, "S"), ("item", 0xd600, 10, "I"),
        ("interaction", 0xd040, 16, "N"), ("enemy", 0xd080, 16, "E"),
        ("part", 0xd0c0, 16, "P")
    ];
    private static readonly (string Pool, int Address, string Letter)[] Slots = Pools
        .SelectMany(pool => Enumerable.Range(0, pool.Count)
            .Select(i => (pool.Pool, Address: pool.Base + i * 0x100, pool.Letter)))
        .OrderBy(slot => slot.Address).ToArray();
    private static readonly (string Field, string Heading, int Width)[] Top =
    [
        ("enabled","EN",2), ("id","ID",2), ("subid","SI",2), ("var03","03",2),
        ("state","ST",2), ("substate","SS",2), ("x_fixed","X",4), ("y_fixed","Y",4), ("z_fixed","Z",4), ("speed_z","SZ",4),
        ("collision_radius_y","RY",2), ("collision_radius_x","RX",2), ("damage","DM",2), ("related_obj1","R1",4),
        ("var30","30",2), ("var31","31",2), ("var32","32",2), ("var33","33",2), ("oam_flags","OF",2), ("var3e","3E",2), ("var3f","3F",2), ("var2a","2A",2), ("var3a","3A",2), ("var38","38",2), ("var39","39",2), ("var18","18",2)
    ];
    private static readonly (string Field, string Heading, int Width)[] Bottom =
    [
        ("counter1","C1",2), ("counter2","C2",2), ("direction","DR",2), ("angle","AN",2), ("speed","SP",2), ("speed_tmp","TM",2), ("var12","12",2), ("var13","13",2),
        ("visible","VI",2), ("visible_flags","VF",2), ("anim_counter","AC",2), ("anim_parameter","AP",2),
        ("health","HP",2), ("hit_pending","HT",2), ("invincibility_counter","IV",2),
        ("knockback_angle","KA",2), ("knockback_counter","KC",2), ("stun_counter","SC",2),
        ("var34","34",2), ("var35","35",2), ("var36","36",2), ("var37","37",2), ("collision_type","CT",2), ("collision_mode","CM",2), ("related_obj2","R2",4), ("animation_pointer","PTR",4), ("oam_tile_base","TB",2), ("var3d","3D",2), ("oam_flags_backup","OB",2), ("related_obj2_page","RP",2), ("var19","19",2), ("sprite_tile_offset","TO",2), ("ages_seed_shooter_origin","SH",2)
    ];

    internal static string[] Format(JsonElement rom, JsonElement clone, bool aligned, bool original)
    {
        var panels = new string[2];
        var left = Index(rom);
        var right = Index(clone);
        for (int col = 0; col < 2; col++)
        {
            var sb = new StringBuilder("ADDR P O ");
            foreach (var (_, heading, width) in Top) sb.Append(heading.PadRight(width)).Append(' ');
            sb.Append('\n');
            for (int i = 0; i < Bottom.Length; i++)
            {
                var (_, heading, width) = Bottom[i];
                sb.Append(heading.PadRight(width));
                if (i % 2 == 1) sb.Append(' ');
            }
            sb.Append('\n');
            foreach (var slot in Slots.Skip(col * 32).Take(32))
            {
                left.TryGetValue(slot.Address, out var a);
                right.TryGetValue(slot.Address, out var b);
                var own = original ? a : b;
                var occupiedA = Property(a, "occupied");
                var occupiedB = Property(b, "occupied");
                var occupied = original ? occupiedA : occupiedB;
                bool both = occupiedA.ValueKind == JsonValueKind.True && occupiedB.ValueKind == JsonValueKind.True;
                string status = Compare(occupiedA, occupiedB, aligned);
                sb.Append(Color($"{slot.Address:X4} {slot.Letter} {Value(occupied, 1)}", status)).Append(' ');
                if (occupied.ValueKind != JsonValueKind.True)
                {
                    sb.Append(Color(occupied.ValueKind == JsonValueKind.False ? "EMPTY" : "N/A", status)).Append("\n\n");
                    continue;
                }
                var af = Property(a, "fields");
                var bf = Property(b, "fields");
                var of = Property(own, "fields");
                bool identityDiffers = new[] { "id", "subid" }.Any(field =>
                    Compare(Property(af, field), Property(bf, field), true) == Red);
                const string seedOriginField = "ages_seed_shooter_origin";
                var originalId = Property(af, "id");
                var originalOrigin = Property(af, seedOriginField);
                var cloneOrigin = Property(bf, seedOriginField);
                var cloneOwner = Property(b, "owner");
                bool seedOrigin = slot.Pool == "item" && originalId.ValueKind == JsonValueKind.Number &&
                    originalId.GetInt32() is >= 0x20 and <= 0x24 &&
                    cloneOwner.ValueKind == JsonValueKind.String && cloneOwner.GetString() == nameof(EmberSeedRoomEntity) &&
                    cloneOrigin.ValueKind is JsonValueKind.True or JsonValueKind.False &&
                    Compare(originalId, Property(bf, "id"), true) == Green;
                if (seedOrigin) identityDiffers |= Compare(originalOrigin, cloneOrigin, true) != Green;
                bool identityKnown = slot.Address == 0xd000 || seedOrigin || new[] { "id", "subid" }.All(field =>
                    Known(Property(af, field)) && Known(Property(bf, field)));
                void AppendLine((string Field, string Heading, int Width)[] fields)
                {
                    for (int i = 0; i < fields.Length; i++)
                    {
                        var (field, _, width) = fields[i];
                        bool comparable = aligned && both && (field is "id" or "subid" or "enabled" ||
                            seedOrigin && field == seedOriginField || identityKnown && !identityDiffers);
                        sb.Append(Color(Value(Property(of, field), width),
                            Compare(Property(af, field), Property(bf, field), comparable)));
                        if (fields == Top || i % 2 == 1) sb.Append(' ');
                    }
                    sb.Append('\n');
                }
                AppendLine(Top);
                AppendLine(Bottom);
            }
            panels[col] = sb.ToString();
        }
        return panels;
    }

    private static Dictionary<int, JsonElement> Index(JsonElement snapshot)
    {
        var slots = new Dictionary<int, JsonElement>();
        var pools = Property(snapshot, "object_slots");
        foreach (var (pool, _, _, _) in Pools)
        {
            var rows = Property(pools, pool);
            if (rows.ValueKind != JsonValueKind.Array) continue;
            foreach (var row in rows.EnumerateArray())
                if (Property(row, "address").TryGetInt32(out int address)) slots[address] = row;
        }
        return slots;
    }

    internal static JsonElement Property(JsonElement owner, string field) =>
        owner.ValueKind == JsonValueKind.Object && owner.TryGetProperty(field, out var value) ? value : default;

    internal static bool Known(JsonElement value) =>
        value.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null);

    internal static string Compare(JsonElement a, JsonElement b, bool aligned) =>
        !aligned || !Known(a) || !Known(b) ? Gray : a.GetRawText() == b.GetRawText() ? Green : Red;

    internal static string Color(string value, string color) => $"[color={color}]{value}[/color]";

    private static string Value(JsonElement value, int width)
    {
        if (!Known(value)) return new string('-', width);
        int n = value.ValueKind == JsonValueKind.True ? 1 :
            value.ValueKind == JsonValueKind.False ? 0 : value.GetInt32();
        return (n & ((1 << (width * 4)) - 1)).ToString($"X{width}");
    }
}
