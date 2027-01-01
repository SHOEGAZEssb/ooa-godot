
namespace Oracles;

// Ages companionScripts.s:$71:$00 is an enabled1 interaction. var3a is
// decremented by its body before the native script's separate wait/call loop.
internal sealed class MooshRescueControllerRoomEntity(MooshRescueEvent owner)
    : CompanionScriptControllerRoomEntity
{
    internal byte ShakeCounter { get; set; }
    protected override bool InitializeController() => owner.InitializeController(this);
    protected override bool AdvanceController() => owner.AdvanceController(this);
}
