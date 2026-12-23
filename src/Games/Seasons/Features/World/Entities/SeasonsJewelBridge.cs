namespace Oracles;

// jewelHelper.s:$90:$02 creates PART $06 once. The script starts running on the following visit.
internal sealed class SeasonsJewelBridge(SeasonsGameplaySession session, NativeObjectInstruction source,
    OracleRoomData room, LightableTorchState torches, byte[] torch, IReadOnlyList<CutsceneCommand> commands)
    : SeasonsJewelScript(session, source, room, commands)
{
    internal const byte SubId = 0x02;
    protected override void InitializeScript()
    {
        if (!RoomFlagSet(torch[0])) Session.Entities.TryCreateLightableTorch(torches, torch[1]);
    }

    public override bool MemoryEquals(string binding, int value) =>
        binding == "wNumTorchesLit" ? torches.LitCount == value : throw UnsupportedCommand(binding);
}
