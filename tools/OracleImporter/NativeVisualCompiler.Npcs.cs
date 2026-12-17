using System.Collections;
using System.Text.RegularExpressions;

namespace Oracles.Importer;

internal static partial class NativeIndexCompiler
{
    private static void BindNpcVisuals(string game, string folder, Hashtable symbols, NativeSymbols bindings, byte[] rom)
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

        // index the source room labels by their physical address to retain aliases such as 2:ed/ef.
        var objects = new Dictionary<(int Address, byte Id, byte Sub, byte Y, byte X, byte Arg), (NpcOrigin Origin, int Address)>();
        int objectBank = (int)symbols["parseObjectData"]! & ~0x3fff;
        foreach (string line in File.ReadLines(Path.Combine(folder, "objects/room_object_streams.tsv")).Skip(1))
        {
            string[] record = line.Split('\t');
            if (record[2] is not ("01" or "02" or "09")) continue;
            string label = record[^1].Split(':')[^1];
            if (label != "animalsWaitingForNayru" && !Regex.IsMatch(label, "^group[0-7]Map..ObjectData$")) continue;
            int at = objectBank + (Convert.ToUInt16(record[0], 16) & 0x3fff);
            bool parameter = record[2] == "09";
            if (rom[at] >= 0xf0) at++;
            if (parameter) at++;
            byte id = rom[at], sub = rom[at + 1];
            NpcOrigin origin = parameter ? NpcOrigin.Parameterized : NpcOrigin.Room;
            if (label == "animalsWaitingForNayru") origin = NpcOrigin.Waiting;
            if (id == 0x2e) origin = NpcOrigin.OldMan;
            if (id == 0x4f && record[2] == "01") origin = NpcOrigin.Impa;
            int x = 0, y = 0;
            if (origin is not (NpcOrigin.OldMan or NpcOrigin.Impa))
            {
                y = rom[at + (parameter ? 3 : 2)];
                x = rom[at + (parameter ? 4 : 3)];
            }
            objects.TryAdd(((int)symbols[label]!, id, sub, (byte)y, (byte)x, parameter ? rom[at + 2] : (byte)0), (origin, at));
        }

        foreach (string name in new[] { "npcs", "animals_waiting_for_nayru", "bipin_blossom_family" })
        foreach (string line in File.ReadLines(Path.Combine(folder, $"objects/{name}.tsv")).Skip(1))
        {
            string[] cells = line.Split('\t');
            bool family = name == "bipin_blossom_family";
            int shift = family ? 2 : 0;
            byte Hex(int index) => Convert.ToByte(cells[index + shift], 16);
            byte group = byte.Parse(cells[0]), room = Convert.ToByte(cells[1], 16), id = Hex(2), sub = Hex(3);
            byte variant = Hex(6);
            NpcOrigin origin = NpcOrigin.Family;
            int address = 0;
            if (!family)
            {
                string label = name == "animals_waiting_for_nayru" ? "animalsWaitingForNayru" : $"group{group}Map{room:x2}ObjectData";
                bool impa = id == 0x4f && room == 0x9e && group == 3;
                bool relocated = id == 0x2e || impa;
                var key = ((int)symbols[label]!, id, sub, relocated ? (byte)0 : Hex(4), relocated ? (byte)0 : Hex(5), impa ? (byte)0 : variant);
                if (!objects.TryGetValue(key, out var item)) throw new InvalidDataException($"Missing NPC in {label}, {id:x2}/{sub:x2}.");
                (origin, address) = item;
                if (impa) Bind($"impaNpc_determineTextAndPositionInHouse@val{variant:x2}");
            }
            string sprite = cells[8 + shift];
            if (!sprite.StartsWith("spr_", StringComparison.Ordinal) || !symbols.ContainsKey(sprite))
                throw new InvalidDataException($"Unknown NPC sprite {sprite}.");
            byte animation = byte.Parse(cells[11 + shift]);
            var properties = new VisualActor(VisualDomain.Interaction, id, sub).Resolve(rom, bindings);
            if (family || id == 0x49 && sub is >= 5 and <= 16 && sub != 11 || properties.Default == animation)
                animation = byte.MaxValue;
            if (origin == NpcOrigin.Impa) animation = variant;
            var implementation = cells[^1] switch
            {
                "event-owned" => NpcImplementation.Event,
                "ordinary-generic" => NpcImplementation.Generic,
                "specialized-native" => NpcImplementation.Specialized,
                _ => throw new InvalidDataException($"Unknown NPC implementation {cells[^1]}.")
            };
            var directions = new NativeAnimation[4];
            for (int i = 0; i < directions.Length; i++)
                if (!TryBindAnimation(bindings, cells[13 + shift + i], out directions[i]))
                    throw new InvalidDataException($"Missing animation for NPC {id:x2}/{sub:x2} direction {i}.");
            bindings.NpcVisuals.Add(new(origin, group, room, address, Convert.ToUInt16(cells[7 + shift], 16), sprite,
                animation, cells[12 + shift] == "1", implementation, directions));
        }
    }
}
