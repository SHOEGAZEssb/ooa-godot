namespace Oracles;

// fallDownHole.s:@checkUpdateHoleEvent / clearFallDownHoleEventBuffer.
// Only the two original Ages consumers may use this shared scratch region.
internal static class FallDownHoleEventBuffer
{
    private const int Start = 0xcfd8, End = 0xcfe0;
    private const byte Item = 0, Interaction = 0x40, Enemy = 0x80;

    private static GeneratedTable Source => GeneratedTable.Load(
        AgesGameContent.AssetRoot + "objects/toilet_hand_hole_reactions.tsv",
        new GeneratedTableSchema("hole event room and reaction tables", GeneratedTableKeySemantics.Ordered,
            ["kind", "key", "value", "source"], headerRequired: true));

    internal static void Clear(OracleRuntimeState memory)
    {
        for (int address = Start; address < End; address++) memory.SetWramByte(address, 0xff);
    }

    internal static void Publish(OracleRuntimeState memory, OracleRoomData activeRoom, ObjectFellInHoleKind kind)
    {
        if (memory.Game != OracleGame.Ages) return;
        int room = activeRoom.Id, group = activeRoom.Group;
        if (!Source.Rows.Any(row => row.RequiredString(0) == "room" &&
            row.HexByte(1) == room && row.HexByte(2) == group)) return;
        (byte type, int id) = kind switch
        {
            ObjectFellInHoleKind.Bomb => (Item, ItemId.Bomb),
            ObjectFellInHoleKind.Bombchu => (Item, TreasureId.Bombchus),
            ObjectFellInHoleKind.CaneOfSomariaBlock => (Item, 0x18),
            ObjectFellInHoleKind.EmberSeed => (Item, ItemId.EmberSeed),
            ObjectFellInHoleKind.ScentSeed => (Item, ItemId.ScentSeed),
            ObjectFellInHoleKind.GaleSeed => (Item, ItemId.GaleSeed),
            ObjectFellInHoleKind.MysterySeed => (Item, ItemId.MysterySeed),
            ObjectFellInHoleKind.BraceletObject => (Item, ItemId.Bracelet),
            ObjectFellInHoleKind.PushBlock => (Interaction, InteractionId.PushBlock),
            ObjectFellInHoleKind.HarmlessHardhatBeetle => (Enemy, AgesEnemyId.HarmlessHardhatBeetle),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
        for (int address = Start; address < End; address += 2)
        {
            if (memory.ReadWramByte(address) != 0xff) continue;
            memory.SetWramByte(address, type);
            memory.SetWramByte(address + 1, checked((byte)id));
            return;
        }
    }

    internal static int FirstToiletReaction(OracleRuntimeState memory)
    {
        int type = memory.ReadWramByte(Start), id = memory.ReadWramByte(Start + 1);
        var typeRow = Source.Rows.FirstOrDefault(row => row.RequiredString(0) == "object-type" && row.HexByte(1) == type);
        if (typeRow is null) return -1;
        string table = typeRow.HexByte(2) == 0 ? "item" : "interaction";
        var reaction = Source.Rows.FirstOrDefault(row => row.RequiredString(0) == table && row.HexByte(1) == id);
        return reaction is null ? -1 : reaction.HexByte(2);
    }
}
