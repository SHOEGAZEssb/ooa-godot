
namespace Oracles;

// soldierSubid0d: story visibility is checked in state 0, then the script is
// advanced twice per state-1 update for stationary actors, once for patrollers.
internal sealed class PalaceFriendlySoldierRoomEntity : NpcRoomEntity, IPlayerInteractable, IPlayerRestriction
{
    private readonly PalaceFriendlySoldierScriptHost _host;
    private readonly CutsceneCommandRunner _runner;
    private readonly PalaceSoldierRecord _record;

    internal PalaceFriendlySoldierRoomEntity(NpcCharacter actor, PalaceSoldierDatabase database,
        OracleSaveData save, OracleRuntimeState runtime, Func<bool> textActive,
        Action<int, string, Vector2> showText) : base(actor, deleteInactiveScripted: true)
    {
        _record = database.Require(actor.Record.Var03);
        actor.SetActive(save.HasGlobalFlag(AgesGlobalFlag.FinishedGame));
        OrdinaryInitializationGraphics = InteractionGraphicsHeaders.For(actor.AssetRoot).Get(actor.Record.Id,actor.Record.SubId);
        InitializationGraphicsBeforePredicate = false;
        actor.SetBasePalette(_record.Palette);
        actor.SetDialogue(_record.TextId, _record.Message, true);
        actor.SetAnimationRate(0);
        _host = new(actor, database, _record, runtime, textActive, showText);
        _runner = new(_host); _runner.Start(database.Commands);
    }
    public bool DisablesSword => _host.InputDisabled;
    public bool DisablesItems => _host.InputDisabled;
    public bool DisablesMovement => _host.InputDisabled;
    public bool DisablesMenus => _host.InputDisabled;
    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        _host.Player = frame.Player;
        Entity.ShowInitializedPresentation();
        _runner.AdvanceFrame();
        return true;
    }
    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        _host.Player = frame.Player;
        _runner.AdvanceFrame();
        if (_record.Mode == 0)
        {
            _runner.AdvanceFrame();
            Entity.FaceLinkAndAnimateOneUpdate(frame.Player);
        }
        else
        {
            Entity.AdvanceAnimationUpdates(1);
            Entity.PushPlayerAwayAndUpdateDrawPriority(frame.Player);
        }
        return true;
    }
    // The source-specific host handles A presses, not the generic dialogue router.
    public override NpcCharacter? FindTalkTarget(Player player) => null;
    public bool TryInteract(Player player)
    {
        if (!Entity.ScriptButtonSensitive || !Entity.CanTalkTo(player)) return false;
        _host.PressA(); player.ApplyObjectInteractionGrace(); return true;
    }
}
