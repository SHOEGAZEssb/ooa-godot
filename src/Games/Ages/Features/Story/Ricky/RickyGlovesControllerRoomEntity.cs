
namespace Oracles;

// Ages companionScripts.s:$71:$03 installs its script independently of $67.
internal sealed class RickyGlovesControllerRoomEntity(RickyGlovesEvent owner)
    : CompanionScriptControllerRoomEntity
{
    internal int NativeId => owner.Database.Record.ControllerId;
    internal int NativeSubId => owner.Database.Record.ControllerSubId;
    protected override bool InitializeController() => owner.InitializeController(this);
    protected override bool AdvanceController() => owner.AdvanceController(this);
}
