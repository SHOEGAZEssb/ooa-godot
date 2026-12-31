namespace Oracles;

// shopItem.s follows the replacement table *after* each game's stock gates.
// shopkeeper.s checks capacity separately from the price comparison.
internal static class ShopRules
{
    internal const int Hearts = 1, Shield = 3, Bombs = 4, Flute = 0x0d,
        IronShield = 0x11, MirrorShield = 0x12, GashaSeed = 0x13;

    internal static StockRecord? ResolveStock(Func<int, byte>? readSave, int subId, int order,
        int y, int x, Func<int, ItemRecord> lookup)
    {
        const int unavailable = 0x80;
        var visited = new HashSet<int>();
        while ((subId & unavailable) == 0)
        {
            if (!visited.Add(subId))
                throw new InvalidOperationException($"shopItem.s: replacement cycle at $47:${subId:x2}.");
            var item = lookup(subId);
            if (readSave is null || item.ReplacementMask == 0 ||
                (readSave(item.ReplacementAddress) & item.ReplacementMask) == 0)
                return new(item, order, y, x);
            x = unchecked((byte)(x + item.ReplacementXOffset));
            subId = item.ReplacementSubId;
        }
        return null;
    }

    // shopItemState0 publishes these shared replacement predicates before
    // choosing stock. A pending graphics query can evaluate the same values
    // without mutating save memory before the handler's actual visit.
    internal static byte StockFlags(byte previous, bool canBuyFlute, bool hasBombchus) =>
        (byte)((previous & ~0x38) | (canBuyFlute ? 8 : 0) | (hasBombchus ? 0x10 : 0x20));

    internal static byte? GraphicsHeader(string assetRoot, StockRecord? stock) =>
        stock is { } selected ? InteractionGraphicsHeaders.For(assetRoot)
            .Get(InteractionId.ShopItem, selected.Item.SubId) : null;

    // shopkeeperState2 publishes the price and both refusal predicates before
    // starting the purchase script. The rupee check has priority over capacity.
    internal static bool PreparePurchase(OracleRuntimeState memory, InventoryState inventory, ItemRecord item, int keeperSubId = 0)
    {
        byte insufficient = (byte)(inventory.Rupees < item.Price ? 1 : 0);
        memory.SetField("wShopHaveEnoughRupees", insufficient);
        memory.SetField("wcbad", insufficient);
        SetPriceText(memory, item.Price);
        return keeperSubId == 0 && AlreadyOwned(inventory, item.SubId);
    }

    internal static void SetPriceText(OracleRuntimeState memory, int price)
    {
        static byte Bcd(int value) => (byte)((value / 10 % 10 << 4) | value % 10);
        memory.SetField("wTextNumberSubstitution", Bcd(price));
        memory.SetField("wTextNumberSubstitution", Bcd(price / 100), 1);
    }

    // shopkeeperCheckLinkHasItemAlready only runs for keeper $46:$00.
    private static bool AlreadyOwned(InventoryState inventory, int subId) => subId switch
    {
        Hearts => inventory.HealthQuarters == inventory.MaxHealthQuarters,
        Bombs => inventory.Bombs == inventory.MaxBombs,
        Shield or IronShield or MirrorShield => inventory.HasTreasure(TreasureId.Shield),
        Flute => inventory.HasTreasure(TreasureId.Flute),
        GashaSeed => false,
        _ => throw new NotSupportedException($"shopkeeper.s: unsupported normal stock $47:${subId:x2}.")
    };
}

/// <summary>Common INTERAC_SHOPKEEPER dispatch tail for the game's own state/script variant.</summary>
internal static class ShopkeeperPhysicalVisit
{
    // shopkeeper.s: interactionCode46 calls the state handler, followed by
    // interactionAnimateAsNpc. Keep both in the same admitted physical visit.
    internal static void Run(NpcCharacter npc, Player link, Action handler)
    {
        handler();
        npc.AnimateAsNpcOneUpdate(link);
    }
}
