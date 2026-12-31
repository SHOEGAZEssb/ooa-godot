
namespace Oracles;

/// <summary>Shared ITEM_BRACELET/ITEM_BOMB pickup and release animation.</summary>
internal static class BraceletLiftSequence
{
    internal static void Begin(OracleRuntimeState memory, string assetRoot, bool createdBomb = false) =>
        LinkNativeAnimationDatabase.For(assetRoot).Set(memory, createdBomb ? 0x12 : 0x15, page: 0xd2);

    // The source state3 chooses mode $25 for a mounted throw (Ages
    // additionally requires the companion to be Minecart), otherwise $16.
    internal static bool BeginThrow(OracleRuntimeState memory, string assetRoot, int itemId)
    {
        if (memory.ReadWramByte(0xd201) != itemId) return false;
        bool mounted = (memory.ReadField("wLinkObjectIndex") & 1) != 0 &&
            (memory.Game == OracleGame.Seasons || memory.ReadWramByte(0xd101) == SpecialObjectId.Minecart);
        LinkNativeAnimationDatabase.For(assetRoot).Set(memory, mounted ? 0x25 : 0x16, page: 0xd2);
        return true;
    }

    internal static bool AdvanceThrow(OracleRuntimeState memory, string assetRoot)
    {
        // State4 reads the terminal bit before advancing, so the final
        // animation remains selected until the following parent visit.
        if ((memory.ReadWramByte(0xd221) & 0x80) != 0) return true;
        LinkNativeAnimationDatabase.For(assetRoot).Animate(memory, page: 0xd2);
        return false;
    }

    internal static bool Advance(Player player, OracleRuntimeState memory, string assetRoot,
        Action<int> setLiftOffset)
    {
        // parentItemCode_bracelet state2 advances the actual frame and then
        // consumes its parameter for the carried object's offset or release.
        LinkNativeAnimationDatabase.For(assetRoot).Animate(memory, page: 0xd2);
        int parameter = memory.ReadWramByte(0xd221);
        int stage = parameter switch
        {
            0 => 0,
            4 => 1,
            8 => 2,
            _ when (parameter & 0x80) != 0 => 2,
            _ => throw new InvalidOperationException($"Unexpected native lift parameter ${parameter:x2}.")
        };
        player.SetBraceletActionPose(stage switch
        {
            0 => BraceletActionPose.PullStrain,
            1 => BraceletActionPose.Pull,
            _ => BraceletActionPose.LiftHigh
        }, publishParentGraphic: false);
        setLiftOffset(stage);
        if ((parameter & 0x80) == 0) return false;
        player.ClearBraceletActionPose();
        return true;
    }
}
