namespace Oracles;

internal sealed class EnemySmallKeyScriptHost(EnemySmallKeyRoomEntity entity, RoomEntityManager owner,
    GroundTreasureGrantRequest treasure) : CutsceneCommandHost
{
    public override bool DialogueOpen => owner.IsScriptTextActive();
    public override bool ScriptExecutionBlocked => DialogueOpen || entity.PlayerDying;
    public override bool RoomFlagSet(int flag) =>
        owner.SaveData?.HasRoomFlag(treasure.Group, treasure.Room, checked((byte)flag)) == true;
    public override bool GateOpen(string gate) => gate == "NoEnemies"
        ? owner.RoomEnemyCount == 0 : throw UnsupportedCommand($"read small-key gate '{gate}'");
    public override void RunNativeHandler(string handler)
    {
        if (handler != "SpawnSmallKey") throw UnsupportedCommand($"run small-key handler '{handler}'");
        entity.SpawnSmallKey();
    }
    public override void ScriptEnded() { }
}
