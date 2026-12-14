namespace Oracles;

// Keep actor data with the selected room manager. Ages installs its imported
// NPCs at room load, while Seasons allocates native slots during $ac dispatch.
internal sealed class FamilyActorFactory(RoomEntityManager entities)
{
    private RunningBipinRecord? _running;
    private FamilyChildMotionDatabase? _motion;
    private FamilyNpcScriptDatabase? _scripts;
    internal RunningBipinRecord RunningBipin => _running ??=
        BipinBlossomFamilyInteractionDatabase.LoadRunningBipin(entities.AssetRoot);

    internal FamilyActorRoomEntity Create(NpcCharacter npc) => npc.Record switch
    {
        { Id: InteractionId.Bipin, SubId: 0 } =>
            new RunningBipinRoomEntity(npc, RunningBipin, entities.RuntimeState),
        { Id: InteractionId.Bipin or InteractionId.Blossom } => new FamilyNpcRoomEntity(npc),
        { Id: InteractionId.Child } => new FamilyChildRoomEntity(npc,
            _motion ??= new FamilyChildMotionDatabase(entities.AssetRoot), entities),
        var row => throw new NotSupportedException(
            $"bipinBlossomFamilySpawner.s: unsupported actor ${row.Id:x2}:${row.SubId:x2}.")
    };

    internal FamilyNpcScriptHost? BindScript(FamilyActorRoomEntity actor, RoomSession rooms,
        DialogueBox dialogue, InventoryState inventory, Func<bool> openNameEntry)
    {
        _scripts ??= new FamilyNpcScriptDatabase(entities.AssetRoot);
        actor.Script = _scripts.HasScript(actor.Npc.Record)
            ? new FamilyNpcScriptHost(actor.Npc, _scripts, rooms, entities, dialogue,
                inventory, entities.Treasures, openNameEntry)
            : null;
        return actor.Script;
    }
}
