namespace Oracles;

// jewelHelper.s:$90:$04/$05 execute the source script on their initialization visit.
// Only the two script bindings differ; the common interpreter owns branches,
// tile writes and termination, and the shared chest system grants the reward.
internal sealed class SeasonsJewelChestScript(SeasonsGameplaySession session,
    NativeObjectInstruction source, OracleRoomData room, IReadOnlyList<CutsceneCommand> commands)
    : SeasonsJewelScript(session, source, room, commands)
{
    internal const int First = 4, Second = 5;

    internal static string Program(int subId) => subId switch
    {
        First => "jewelHelperScript_spoolSwampSquareJewel",
        Second => "jewelHelperScript_eyeglassLakeSquareJewel",
        _ => throw new ArgumentOutOfRangeException(nameof(subId))
    };

    protected override void InitializeScript() => RunScript();

    public override int ReadMemory(string binding) => binding == "wIsLinkedGame"
        ? Session.Memory.ReadField("wIsLinkedGame") : throw UnsupportedCommand(binding);

    public override void WriteMemory(string binding, int value)
    {
        int offset = binding switch
        {
            "$ccbd" => 0,
            "$ccbe" => 1,
            _ => throw UnsupportedCommand(binding)
        };
        Session.Memory.SetField("wChestContentsOverride", checked((byte)value), offset);
    }
}
