using System.Collections;
using static Oracles.Importer.NpcImplementation;

namespace Oracles.Importer;

internal static partial class NativeIndexCompiler
{
    private static void BindNpcVisuals(string game, Hashtable symbols, NativeSymbols bindings, byte[] rom, VisualCatalog catalog)
    {
        void Bind(string name) => bindings.Addresses.TryAdd(name, (int)symbols[name]!);
        foreach (string house in new[] { "left", "right" })
        {
            string key = $"spawnBipinBlossomFamilyObjects@{house}HouseInteractions";
            int bank = (int)symbols["interactionCodeac"]! / 0x4000;
            bindings.Addresses.TryAdd(key, (int)symbols[$"bank:{bank:x2}:{key}"]!);
        }
        Bind("childDetermineAnimationBase@animations");
        if (game != "ages") return;
        foreach (string name in new[] { "interactionCode2e@state0", "interactionCode9a@initSubid00", "interactionCode3b@initSubid05",
            "interactionCode41@subidNonzero", "interactionCode43@subid1", "soldierSubid04@state0", "soldierSubid0b@state0",
            "interactionCodecb@state0", "interactionCodee3@oamFlagsTable", "forestFairy_subid5To7NpcData",
            "forestFairy_subid0a@npcData", "forestFairy_standardUpdate_2@npcData", "forestFairy_subid10@npcData",
            "forestFairy_subid0b" }) Bind(name);

        Bind("animalsWaitingForNayru");
        foreach (var (group, room, address, origin) in NativeRomAssets.DiscoverNpcs(rom, bindings))
        {
            byte id = rom[address], sub = rom[address + 1];
            byte arg = origin is NpcOrigin.Parameterized or NpcOrigin.Waiting or NpcOrigin.Family ? rom[address + 2] : (byte)0;
            void Register(NpcProfile profile)
            {
                var actor = new VisualActor(VisualDomain.Interaction, id, id == 0xbf && sub == 0x0c ? (byte)0 : sub);
                var directions = new NativeAnimation[4];
                for (int i = 0; i < directions.Length; i++)
                {
                    int pose = profile.Directions?[i] ?? (profile.Pose == Facing ? i : profile.Pose);
                    directions[i] = catalog.Direction(id, pose);
                }
                bindings.NpcVisuals.Add(new(origin, group, room, origin == NpcOrigin.Family ? 0 : address,
                    profile.Text, catalog.Sprite(actor), profile.Animation, profile.Pose == Facing, profile.Kind, directions));
            }

            switch (origin)
            {
                case NpcOrigin.Impa:
                    foreach (byte variant in new byte[] { 0, 1, 2, 3, 4, 5, 9, 10, 11, 13, 14 })
                    {
                        Bind($"impaNpc_determineTextAndPositionInHouse@val{variant:x2}");
                        ushort text = variant switch { 0 or 9 => 0x0120, 1 or 10 => 0x0121, 2 or 3 or 4 or 11 => 0x0122, 13 => 0x012c, _ => 0x0123 };
                        Register(new(Specialized, text, Facing, variant));
                    }
                    break;
                case NpcOrigin.Waiting:
                    Register((id, arg) switch
                    {
                        (0x39, 0) => new(Specialized, 0x5715, 6, 6),
                        (0x4b, 0) => new(Specialized, 0x5717, Facing, 2),
                        (0x39, 2) => new(Specialized, 0x5719, 5, 5),
                        _ => throw new InvalidDataException($"Unknown animal {id:x2}/{arg:x2}.")
                    });
                    break;
                case NpcOrigin.Family:
                    Register(FamilyProfile(id, sub, arg));
                    break;
                default:
                    if (RoomProfile(id, sub, arg) is { } profile) Register(profile);
                    break;
            }
        }
    }

    private const int Facing = -1;
    private sealed record NpcProfile(NpcImplementation Kind, ushort Text, int Pose, byte Animation = byte.MaxValue,
        int[]? Directions = null);

    // selectors describe the port's NPC ownership and text entry points. Other interactions
    // are handled by their own object or event tables and do not enter the NPC catalog.
    private static NpcProfile? RoomProfile(byte id, byte sub, byte arg) => (id, sub) switch
    {
        (0x10, 0x00) or (0x3a, 0x0c) or (0x3b, 0x07) or (0x3c, 0x0b or 0x0e) or (0x40, 0x0c) or
        (0x48, >= 0x1a and <= 0x1c) or
        (0x58, 0x03) or
        (0x59, 0x00) or
        (0x6b, 0x13) or
        (0xab, 0x0e) => new(Specialized, 0, 2),
        (0x28, 0x0a) => new(Specialized, 0x4311, 9, 9),
        (0x29, 0x00) or (0x2a, 0x00) or (0x3c, 0x10) or (0x49, 0x0b) or (0x4b, 0x06) or (0x51, 0x00) or
        (0x54, 0x00 or 0x01) or
        (0x57, 0x03) or
        (0x5a, 0x00) or
        (0x5b, 0x00) or
        (0x5c, 0x00) or
        (0x5d, 0x02) or
        (0x89, 0x00) or
        (0xc8, 0x00) or
        (0xce, 0x00 or 0x03 or 0x06) => new(Specialized, 0, 0),
        (0x2d, 0x00) or (0x5f, 0x80) or (0x6d, 0x00) or (0x83, 0x00) or (0x87, 0x00) or (0x88, 0x00) or
        (0x9a, >= 0xb2 and <= 0xb4 or >= 0xc2 and <= 0xc4 or >= 0xd2 and <= 0xd4) or
        (0x9c, 0x00 or 0x01) or
        (0xc9, 0x80) => new(Event, 0, 0),
        (0x2e, 0x00) => new(Specialized, 0x3318, Facing),
        (0x2e, 0x01) => new(Specialized, 0x3315, Facing),
        (0x30, 0x00) => new(Specialized, 0, 2, Directions: [2, 2, 2, 3]),
        (0x30, 0x01) or (0xc3, 0x00) => new(Event, 0, 4),
        (0x31, 0x00) or (0x40, 0x03 or 0x05) or (0x48, >= 0x00 and <= 0x04) or (0x4d, 0x06) or
        (0xab, 0x11 or 0x12) => new(Event, 0, 2),
        (0x31, 0x04) or (0x8b, 0x01 or 0x02) => new(Event, 0, Facing, 2),
        (0x31, 0x05) => new(Event, 0, Facing, 3, Directions: [1, 2, 3, 4]),
        (0x31, 0x07) => new(Event, 0, 2, 2),
        (0x32, 0x02) => new(Event, 0x4106, Facing),
        (0x36, 0x01) => new(Event, 0x1d01, Facing),
        (0x36, 0x0a) => new(Event, 0x1d12, 1, 1),
        (0x36, 0x0b) => new(Specialized, 0x1d14, Facing),
        (0x36, 0x0c) => new(Generic, 0x1d15, Facing),
        (0x36, 0x0d) => new(Generic, 0x1d17, Facing),
        (0x36, 0x13) => new(Specialized, 0x1d21, Facing),
        (0x37, 0x03) => new(Specialized, 0x2a0b, Facing),
        (0x37, 0x09) => new(Event, 0x2a16, Facing),
        (0x37, 0x0a) => new(Event, 0x2a19, Facing),
        (0x37, 0x0b) => new(Specialized, 0x2a1a, Facing),
        (0x37, 0x0c) => new(Event, 0x1313, Facing),
        (0x37, 0x0d) => new(Event, 0x2a1e, Facing),
        (0x37, 0x10) => new(Specialized, 0x2a20, Facing),
        (0x37, 0x11) => new(Specialized, 0x2a21, Facing),
        (0x37, 0x12) => new(Generic, 0x2a23, Facing),
        (0x38, 0x00) or (0x44, >= 0x02 and <= 0x04) => new(Generic, 0, 4),
        (0x39, 0x02) => new(Generic, 0x5700, 6, 6),
        (0x39, 0x03) => new(Generic, 0x5701, 7, 7),
        (0x39, 0x07) => new(Specialized, 0x5715, 0),
        (0x3a, 0x02) => new(Specialized, 0x1441, Facing),
        (0x3a, 0x03) => new(Generic, 0x1420, Facing),
        (0x3a, 0x04 or 0x05) => new(Generic, 0x1430, Facing),
        (0x3a, 0x06 or 0x07) => new(Generic, 0x1400, Facing),
        (0x3a, 0x08) => new(Generic, 0x1414, Facing),
        (0x3a, 0x0d) => new(Event, 0x1622, Facing),
        (0x3b, 0x01 or 0x02) => new(Generic, 0x1520, Facing),
        (0x3b, 0x03 or 0x04) => new(Generic, 0x1500, Facing),
        (0x3b, 0x05) => new(Generic, 0x1510, Facing),
        (0x3b, 0x06) => new(Generic, 0x4d19, Facing),
        (0x3b, 0x08) => new(Generic, 0x0f03, Facing),
        (0x3c, 0x02) => new(Generic, 0x2500, Facing),
        (0x3c, 0x03) => new(Event, 0x2512, Facing),
        (0x3c, 0x04) => new(Event, 0x2511, Facing),
        (0x3c, 0x07) => new(Specialized, 0x2517, Facing),
        (0x3c, 0x0d) => new(Specialized, 0x251c, Facing),
        (0x3d, 0x00) => new(Specialized, 0x3800, Facing),
        (0x3d, 0x02) => new(Generic, 0x1809, Facing),
        (0x3d, 0x04) => new(Generic, 0x4d00, Facing),
        (0x3d, 0x05) => new(Generic, 0x4d2d, Facing),
        (0x3f, 0x00) => new(Generic, 0x2910, Facing),
        (0x3f, 0x01) => new(Generic, 0x2903, Facing),
        (0x3f, 0x02) => new(Event, 0x2911, Facing),
        (0x40, 0x00) => new(Generic, 0x5900, Facing),
        (0x40, 0x01) => new(Generic, 0x5902, Facing),
        (0x40, 0x02 or 0x09) => new(Event, 0x5903, Facing),
        (0x40, 0x04) => new(Event, 0x1303, Facing),
        (0x40, 0x06) => new(Event, 0x5905, Facing),
        (0x40, 0x0b) => new(Event, 0, 1, 1),
        (0x40, 0x0d) or (0x52, >= 0x00 and <= 0x02) or (0x53, 0x00) => new(Specialized, 0, Facing),
        (0x41, 0x00) => new(Generic, 0x2606, Facing, 2),
        (0x41, >= 0x01 and <= 0x06) => new(Generic, 0, 5),
        (0x42, 0x00) => new(Generic, 0x0f00, 4),
        (0x42, 0x01) => new(Generic, 0x0f02, 4),
        (0x43, 0x00) => new(Generic, 0x1710, 4),
        (0x43, 0x01 or 0x02) => new(Generic, 0x1701, 4),
        (0x43, 0x06) => new(Specialized, 0x1712, 4),
        (0x44, 0x00) => new(Generic, 0x1620, 4),
        (0x45, 0x00) => new(Generic, 0x180a, 4),
        (0x45, 0x01) => new(Generic, 0x1800, 4),
        (0x46, >= 0x00 and <= 0x02) => new(Specialized, 0, 1),
        (0x48, 0x05) => new(Specialized, 0x0a00, Facing),
        (0x48, 0x06 or >= 0x08 and <= 0x0a) => new(Specialized, 0x0a0b, Facing),
        (0x48, 0x07) => new(Specialized, 0x0a0a, Facing),
        (0x48, 0x0b) => new(Specialized, 0x0a0e, Facing),
        (0x48, 0x0d) => new(Specialized, 0x0a1c, Facing),
        (0x48, 0x0e) => new(Specialized, 0x0a37, Facing),
        (0x48, 0x0f) => new(Specialized, 0x0a1d, Facing),
        (0x48, 0x10) => new(Specialized, 0x0a1e, Facing),
        (0x48, 0x11) => new(Specialized, 0x0a40, Facing),
        (0x48, 0x12) => new(Generic, 0x0a64, Facing),
        (0x48, 0x13) => new(Generic, 0x0a65, Facing),
        (0x48, 0x14) => new(Generic, 0x0a66, Facing),
        (0x48, 0x15) => new(Generic, 0x0a60, Facing),
        (0x48, 0x16) => new(Generic, 0x0a61, Facing),
        (0x48, 0x17) => new(Generic, 0x0a62, Facing),
        (0x48, 0x18) => new(Generic, 0x0a63, Facing),
        (0x48, 0x19) => new(Specialized, 0x0a67, Facing),
        (0x48, 0x1d) => new(Specialized, 0x0a68, Facing),
        (0x48, 0x1e) => new(Specialized, 0x0a6a, Facing),
        (0x48, 0x1f) => new(Generic, 0x0a6c, Facing),
        (0x49, 0x05) => new(Specialized, 0x110d, 0),
        (0x49, 0x06) => new(Specialized, 0x1110, 1),
        (0x49, 0x07) => new(Specialized, 0x1113, 1),
        (0x49, 0x08) => new(Specialized, 0x110e, 0),
        (0x49, 0x09) => new(Specialized, 0x1111, 1),
        (0x49, 0x0a) => new(Specialized, 0x1114, 1),
        (0x49, 0x0c) => new(Specialized, 0x1112, 1),
        (0x49, 0x0d) => new(Specialized, 0x1115, 1),
        (0x49, 0x0e) => new(Specialized, 0x1127, 0),
        (0x49, 0x0f) => new(Specialized, 0x1128, 1),
        (0x49, 0x10) => new(Specialized, 0x1129, 1),
        (0x4c, 0x04) or (0x72, 0x00) => new(Event, 0, 1),
        (0x4d, 0x00) => new(Event, 0x1301, Facing),
        (0x4d, 0x03) => new(Event, 0x130b, Facing),
        (0x4d, 0x0a) => new(Generic, 0x131a, Facing),
        (0x4e, 0x00) => new(Generic, 0x1c05, Facing),
        (0x4e, 0x02) => new(Generic, (ushort)(0x1c14 + arg), Facing),
        (0x4e, 0x03) => new(Generic, 0x4d0a, Facing),
        (0x4e, 0x04) => new(Generic, 0x4d14, Facing),
        (0x4f, 0x01) => new(Specialized, 0x012b, Facing),
        (0x4f, 0x02) => new(Generic, 0x012f, Facing),
        (0x52, 0x03) => new(Specialized, 0x3300, Facing),
        (0x52, 0x04) => new(Specialized, 0x3302, Facing),
        (0x52, 0x05) => new(Specialized, 0x3304, Facing),
        (0x52, 0x06) => new(Specialized, 0x3306, Facing),
        (0x55, 0x00) => new(Specialized, 0x0b03, Facing),
        (0x57, 0x00) => new(Specialized, 0x1b00, 0),
        (0x58, 0x00) => new(Specialized, 0x1001, Facing),
        (0x58, 0x01) => new(Generic, (ushort)(0x1007 + arg), Facing),
        (0x58, 0x02) => new(Event, 0x1003, Facing),
        (0x65, 0x00) => new(Specialized, 0, 1, Directions: [1, 1, 2, 1]),
        (0x66, 0x00 or 0x04 or 0x05 or 0x08 or >= 0x0a and <= 0x0e or 0x10) or (0x94, 0x00 or 0x01) => new(Event, 0, Facing),
        (0x66, 0x06) => new(Event, 0x247b, Facing),
        (0x66, 0x07) => new(Event, 0x2472, Facing),
        (0x66, 0x09) => new(Event, 0x24a8, Facing),
        (0x66, 0x0f) => new(Generic, 0x4d28, Facing),
        (0x68, 0x00) => new(Specialized, 0x1c12, Facing),
        (0x68, 0x01) => new(Generic, 0x1c13, Facing, Directions: [4, 1, 6, 7]),
        (0x69, 0x00) => new(Specialized, 0x2700, 0, Directions: [0, 0, 2, 0]),
        (0x69, 0x01) => new(Specialized, 0x2708, 0, Directions: [0, 0, 2, 0]),
        (0x6a, 0x00) => new(Specialized, 0x270c, 0),
        (0x6b, 0x14) => new(Specialized, 0, 9),
        (0x73, 0x00) => new(Event, 0x1204, 0),
        (0x73, 0x01) => new(Event, 0x1205, 0),
        (0x73, 0x02) => new(Event, 0x1206, 0),
        (0x89, 0x01) => new(Specialized, 0, 1, 1),
        (0x89, 0x06) => new(Specialized, 0, 6, 6),
        (0x94, 0x02) => new(Event, 0, 8),
        (0x9a, 0x00) => new(Event, 0x2301, 4, 4),
        (0x9a, 0x01) => new(Event, 0, 6, 6),
        (0x9a, 0x02) => new(Event, 0x230c, 2, 2),
        (0x9a, 0x03) => new(Event, 0x230d, 2, 2),
        (0x9a, 0x04) => new(Event, 0x230e, 2, 2),
        (0x9a, 0x09) => new(Specialized, 0x2313, 0),
        (0x9d, 0x00) => new(Specialized, 0x2c00, Facing, 0, Directions: [0, 0, 2, 1]),
        (0xab, 0x00) => new(Generic, 0x3410, Facing),
        (0xab, 0x01) => new(Generic, 0x3413, Facing),
        (0xab, 0x02) => new(Generic, 0x3415, Facing),
        (0xab, 0x03) => new(Generic, 0x3417, Facing),
        (0xab, 0x04) => new(Generic, 0x341a, Facing),
        (0xab, 0x05) => new(Generic, 0x3420, Facing),
        (0xab, 0x06) => new(Generic, 0x3424, Facing),
        (0xab, 0x07) => new(Generic, 0x3425, Facing),
        (0xab, 0x08) => new(Generic, 0x3427, Facing),
        (0xab, 0x09) => new(Generic, 0x3428, Facing),
        (0xab, 0x10) => new(Event, 0x3430, 3, 3),
        (0xab, 0x13) => new(Generic, 0x3447, Facing),
        (0xab, 0x14) => new(Generic, 0x3449, Facing),
        (0xab, 0x15) => new(Generic, 0x344b, Facing),
        (0xab, 0x16) => new(Generic, 0x3446, Facing),
        (0xab, 0x17) => new(Generic, 0x3440, Facing),
        (0xab, 0x18) => new(Generic, 0x3442, Facing),
        (0xab, 0x19) => new(Generic, 0x3444, Facing),
        (0xab, 0x1a) => new(Generic, 0x344d, Facing),
        (0xab, 0x1b) => new(Generic, 0x344e, Facing),
        (0xad, 0x00) => new(Event, 0x3d05, Facing),
        (0xad, 0x04) => new(Event, 0x0607, Facing),
        (0xad, 0x07) => new(Specialized, 0x0605, Facing),
        (0xad, 0x08) => new(Generic, 0x060b, Facing),
        (0xba, 0x00) => new(Specialized, 0x5711, 0),
        (0xbf, 0x00) => new(Event, 0x2d0c, Facing),
        (0xbf, 0x02) => new(Event, 0x2d19, Facing),
        (0xbf, 0x04) => new(Event, 0x2d23, Facing),
        (0xbf, 0x06 or 0x07) => new(Event, 0x2d0b, Facing),
        (0xbf, 0x08 or 0x09) => new(Event, 0x2d10, Facing),
        (0xbf, 0x0a) => new(Event, 0x2d20, Facing),
        (0xbf, 0x0b) => new(Event, 0x2d21, Facing),
        (0xbf, 0x0c) => new(Event, 0x2d2c, Facing),
        (0xc4, 0x00) => new(Specialized, 0x3608, Facing),
        (0xc4, 0x01) => new(Specialized, 0x3609, Facing),
        (0xc4, 0x02) => new(Specialized, 0x360a, Facing),
        (0xc4, 0x03) => new(Specialized, 0x360b, Facing),
        (0xc4, 0x04) => new(Specialized, 0x360d, Facing),
        (0xca, 0x00) => new(Event, 0x2c06, 4),
        (0xca, 0x01) => new(Specialized, 0x2c11, 4),
        (0xcb, 0x00) => new(Specialized, 0x4d05, 0),
        (0xcc, 0x00) => new(Event, 0x3714, 4),
        (0xcd, 0x00) => new(Generic, 0x4d0f, 4),
        (0xd5, 0x00) => new(Specialized, 0x4d1e, 0),
        (0xd6, 0x00) => new(Specialized, 0x4d23, 0),
        (0xe3, 0x00) => new(Specialized, 0x3200, 0, 0),
        (0xe3, 0x01) => new(Specialized, 0x3201, 0, 0),
        (0xe3, 0x02) => new(Specialized, 0x3202, 0, 0),
        (0xe3, 0x03) => new(Specialized, 0x3203, 0, 0),
        (0xe3, 0x04) => new(Specialized, 0x3204, 0, 0),
        (0xe3, 0x05) => new(Specialized, 0x3205, 0, 0),
        (0xe3, 0x06) => new(Specialized, 0x3206, 0, 0),
        (0xe3, 0x07) => new(Specialized, 0x3207, 0, 0),
        (0xe3, 0x08) => new(Specialized, 0x3208, 0, 0),
        (0xe3, 0x09) => new(Specialized, 0x3209, 0, 0),
        (0xe5, 0x00 or 0x01) => new(Specialized, 0, 0, Directions: [0, 0, 2, 0]),
        _ => null
    };

    private static NpcProfile FamilyProfile(byte id, byte sub, byte arg) => (id, sub, arg) switch
    {
        (0x28, 0x00, 0x00) => new(Specialized, 0x4300, 4, Directions: [4, 5, 4, 4]),
        (0x28, 0x01, 0x00) => new(Specialized, 0x4302, 3),
        (0x28, 0x02, 0x00) or (0x28, 0x03, 0x00) => new(Specialized, 0x4303, 3),
        (0x28, 0x04, 0x00) => new(Specialized, 0x4304, 3),
        (0x28, 0x05, 0x00) => new(Specialized, 0x4305, 2),
        (0x28, 0x06, 0x00) => new(Specialized, 0x4306, 3),
        (0x28, 0x07, 0x00) => new(Specialized, 0x4307, 3),
        (0x28, 0x08, 0x00) or (0x28, 0x09, 0x00) => new(Specialized, 0x4308, 3),
        (0x2b, 0x00, 0x00) => new(Specialized, 0x4400, 0),
        (0x2b, 0x01, 0x00) => new(Specialized, 0x440b, 0),
        (0x2b, 0x02, 0x00) => new(Specialized, 0x4412, 4),
        (0x2b, 0x03, 0x00) => new(Specialized, 0x4413, 0),
        (0x2b, 0x04, 0x00) => new(Specialized, 0x4417, 4),
        (0x2b, 0x05, 0x00) => new(Specialized, 0x4418, 4),
        (0x2b, 0x06, 0x00) => new(Specialized, 0x4419, 4),
        (0x2b, 0x06, 0x01) => new(Specialized, 0x441a, 4),
        (0x2b, 0x06, 0x02) => new(Specialized, 0x441b, 4),
        (0x2b, 0x07, 0x00) => new(Specialized, 0x4425, 4),
        (0x2b, 0x07, 0x01) => new(Specialized, 0x4426, 4),
        (0x2b, 0x07, 0x02) => new(Specialized, 0x4427, 4),
        (0x2b, 0x07, 0x03) => new(Specialized, 0x4428, 4),
        (0x2b, 0x08, 0x00) => new(Specialized, 0x4429, 4),
        (0x2b, 0x08, 0x01) => new(Specialized, 0x442a, 4),
        (0x2b, 0x08, 0x02) => new(Specialized, 0x442b, 4),
        (0x2b, 0x08, 0x03) => new(Specialized, 0x442c, 4),
        (0x2b, 0x09, 0x00) => new(Specialized, 0x442d, 4),
        (0x2b, 0x09, 0x01) => new(Specialized, 0x442e, 4),
        (0x2b, 0x09, 0x02) => new(Specialized, 0x442f, 4),
        (0x2b, 0x09, 0x03) => new(Specialized, 0x4430, 4),
        (0x35, 0x00, 0x01) => new(Specialized, 0x4700, 0),
        (0x35, 0x00, 0x04) => new(Specialized, 0x4701, 0),
        (0x35, 0x00, 0x07) => new(Specialized, 0x4702, 0),
        (0x35, 0x01, 0x02) => new(Specialized, 0x4200, 2),
        (0x35, 0x01, 0x05) => new(Specialized, 0x4201, 2),
        (0x35, 0x01, 0x08) => new(Specialized, 0x4202, 2),
        (0x35, 0x02, 0x03) => new(Specialized, 0x4900, 5),
        (0x35, 0x02, 0x06) => new(Specialized, 0x4901, 5),
        (0x35, 0x02, 0x09) => new(Specialized, 0x4902, 5),
        (0x35, 0x03, 0x0a) => new(Specialized, 0x4b00, 8),
        (0x35, 0x03, 0x0e) => new(Specialized, 0x4b01, 8),
        (0x35, 0x03, 0x12) => new(Specialized, 0x4b0a, 8),
        (0x35, 0x04, 0x0b) => new(Specialized, 0x4a00, 11),
        (0x35, 0x04, 0x0f) => new(Specialized, 0x4a01, 11),
        (0x35, 0x04, 0x13) => new(Specialized, 0x4a06, 11),
        (0x35, 0x05, 0x0c) => new(Specialized, 0x4800, 20),
        (0x35, 0x05, 0x10) => new(Specialized, 0x4801, 20),
        (0x35, 0x05, 0x14) => new(Specialized, 0x4804, 20),
        (0x35, 0x06, 0x0d) => new(Specialized, 0x4600, 21),
        (0x35, 0x06, 0x11) => new(Specialized, 0x4601, 21),
        (0x35, 0x06, 0x15) => new(Specialized, 0x4603, 21),
        (0x35, 0x07, 0x00) => new(Specialized, 0, 23),
        _ => throw new InvalidDataException($"Unknown family member {id:x2}/{sub:x2} variant {arg:x2}.")
    };
}

internal sealed partial class NativeRomAssets
{
    // use the runtime object decoder for run headers and room aliases.
    internal static IEnumerable<(byte Group, byte Room, int Address, NpcOrigin Origin)> DiscoverNpcs(byte[] rom, NativeSymbols bindings)
    {
        var assets = new NativeRomAssets(rom, OracleGame.Ages, new(StringComparer.Ordinal), CancellationToken.None, bindings);
        assets.ReadObjectStreams();
        int Actor(RoomPlacement p) => p.Address + (rom[p.Address] >= 0xf0 ? 1 : 0) + (p.Op == 9 ? 1 : 0);
        var roots = assets._roomRoots.ToLookup(root => root.Address);
        foreach (var p in assets._placements)
        {
            if (p.Op is not (1 or 2 or 9) || p.Id == 0x4f && p.Op == 1) continue;
            var origin = p.Id == 0x2e ? NpcOrigin.OldMan : p.Op == 9 ? NpcOrigin.Parameterized : NpcOrigin.Room;
            // multiple room labels may own a single command stream.
            if (p.Order == 0)
                foreach (var alias in roots[p.Address])
                    if (alias.Group != p.Group || alias.Room != p.Room)
                        yield return ((byte)alias.Group, (byte)alias.Room, Actor(p), origin);
            yield return ((byte)p.Group, (byte)p.Room, Actor(p), origin);
        }

        var impa = assets._placements.Single(p => p.Group == 3 && p.Room == 0x9e && p.Id == 0x4f && p.Op == 1);
        yield return ((byte)impa.Group, (byte)impa.Room, Actor(impa), NpcOrigin.Impa);
        for (int at = bindings["animalsWaitingForNayru"]; rom[at] != 0xff;)
        {
            var animal = assets._objectInstructions[at];
            if (animal.Op != 9) throw new InvalidDataException($"Unexpected waiting animal opcode {animal.Op:x2}.");
            yield return (0, 0x39, Actor(animal), NpcOrigin.Waiting);
            at = animal.Next;
        }

        foreach (string house in new[] { "left", "right" })
        {
            int table = bindings[$"spawnBipinBlossomFamilyObjects@{house}HouseInteractions"];
            for (int stage = 0; stage <= 9; stage++)
            {
                int list = assets.Pointer(table, stage);
                int variants = stage < 4 ? 1 : stage < 7 ? 3 : 4;
                for (int variant = 0; variant < variants; variant++)
                {
                    int start = variants == 1 ? list : assets.Pointer(list, variant);
                    for (int at = start; rom[at] != 0; at += 5)
                        yield return (2, house == "left" ? (byte)0xea : (byte)0xeb, at, NpcOrigin.Family);
                }
            }
        }
    }
}
