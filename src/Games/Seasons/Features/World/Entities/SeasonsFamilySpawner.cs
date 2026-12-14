namespace Oracles;

// bipinBlossomFamilySpawner.s allocates each actor before releasing the
// spawner. A later interaction slot gets its state-zero visit in this pass.
internal sealed class SeasonsFamilySpawner(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data,
    NativeObjectInstruction source, OracleRoomData room) : INativeInteractionRoomEntity, IFixedRoomEntity,
    IRoomEntityLifetime, IScreenTransitionPreloadRoomEntity
{
    private const int Enabled = 0x40, Id = 0x41, SubId = 0x42;
    private NativeInteractionState _state = null!;
    public Node2D? PresentationNode => null;
    public void SetTransitionDrawOffset(Vector2 offset) { }
    public bool Finished { get; private set; }
    public bool NativeInitializationPending => !Finished;

    public void BindNativeInteractionSlot(int slot)
    {
        _state = new(session.Memory, slot);
        _state.Clear();
        _state[Enabled] = 1;
        _state[Id] = source.Id;
        _state[SubId] = source.SubId;
        _state.Position = new(source.X, source.Y);
    }
    public void ReleaseNativeInteractionSlot() => _state.Clear();

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        SpawnFamily();
        return ScreenTransitionPresentation.Hidden;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) => SpawnFamily();

    private void SpawnFamily()
    {
        if (Finished) return;
        if (BipinBlossomFamilyStateResolver.SelectVariant(session.Save, session.Memory) is { } variant)
        {
            foreach (var placement in data.Family(source.SubId, variant))
            {
                if (!session.Entities.InteractionSlotAvailable) break;
                var row = source with
                {
                    Id = placement.Id, SubId = placement.SubId, Var03 = placement.Var03,
                    Y = placement.Y, X = placement.X
                };
                var npc = data.Create(row, room, session.World.SpritePalettes);
                npc.SetScriptAnimation(data.Animation(row.Id, placement.Animation));
                var factory = session.Entities.FamilyActors;
                var actor = factory.Create(npc);
                actor.BindSpawn(session.Memory, session.Link);
                session.Entities.AddEntity(actor);
                factory.BindScript(actor, session.Rooms, session.Dialogue,
                    session.Inventory, () => session.Menus!.KidName.Open());
            }
        }
        Finished = true;
        _state.Clear();
    }
}
