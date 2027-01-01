namespace Oracles;

// jewelHelper.s $90:$01 moves the spawn point before its first script visit in linked games.
internal sealed class SeasonsUnderwaterJewel(SeasonsGameplaySession session, NativeObjectInstruction source,
    OracleRoomData room, IReadOnlyList<CutsceneCommand> commands)
    : SeasonsJewelScript(session, source, room, commands)
{
    internal const int SubId = 1;
    private const int LinkedRisePixels = 8;

    protected override void InitializeScript()
    {
        if (Session.Memory.ReadField("wIsLinkedGame") != 0) Position += Vector2.Up * LinkedRisePixels;
        RunScript();
    }

    public override int ReadMemory(string binding) => binding switch
    {
        "wIsLinkedGame" => Session.Memory.ReadField(binding),
        _ when binding.StartsWith("treasure:", StringComparison.Ordinal) =>
            Session.Inventory.HasTreasure(Convert.ToInt32(binding["treasure:".Length..], 16)) ? 1 : 0,
        _ => throw UnsupportedCommand(binding)
    };
}
