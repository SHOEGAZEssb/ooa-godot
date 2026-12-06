
namespace Oracles;

internal sealed class RoomEntityValidationOptions
{
    internal NpcDatabase? Npcs { get; init; }
    internal EnemyDatabase? Enemies { get; init; }
    internal ItemDropDatabase? ItemDrops { get; init; }
    internal TimePortalDatabase? TimePortals { get; init; }
    internal OracleRandom? Random { get; init; }
    internal OracleSaveData? SaveData { get; init; }
    internal OracleRuntimeState? RuntimeState { get; init; }
    internal InventoryState? Inventory { get; init; }
    internal Func<long>? AnimationTick { get; init; }
    internal TreasureDatabase? Treasures { get; init; }
    internal RoomSession? Rooms { get; init; }
}

internal sealed class RoomEntityValidationFixture : IDisposable
{
    private readonly bool _ownsRoot;
    private bool _disposed;

    internal Node Root { get; }
    internal RoomEntityManager Manager { get; }

    private RoomEntityValidationFixture(
        Node root,
        bool ownsRoot,
        RoomEntityValidationOptions options)
    {
        Root = root;
        _ownsRoot = ownsRoot;
        string pack = AgesGameContent.AssetRoot;
        Manager = new RoomEntityManager(root, pack, owner => owner.BindAgesFactory(
            options.Npcs ?? NpcDatabase.For(pack), options.Enemies ?? EnemyDatabase.For(pack),
            options.TimePortals ?? new TimePortalDatabase(), options.Rooms),
            options.Random ?? new OracleRandom(), options.SaveData,
            options.RuntimeState ?? OracleRuntimeState.CreateInitialized(OracleGame.Ages), options.Inventory,
            options.Treasures ?? TreasureDatabase.For(pack), options.ItemDrops ?? ItemDropDatabase.For(pack),
            options.AnimationTick);
    }

    internal static RoomEntityValidationFixture ForRoot(
        Node root,
        RoomEntityValidationOptions? options = null) =>
        new(root, false, options ?? new RoomEntityValidationOptions());

    internal static RoomEntityValidationFixture Attach(
        Node owner,
        string name,
        RoomEntityValidationOptions? options = null)
    {
        var root = new Node { Name = name };
        owner.AddChild(root);
        return new RoomEntityValidationFixture(
            root, true, options ?? new RoomEntityValidationOptions());
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        if (GodotObject.IsInstanceValid(Root))
            Manager.Clear();
        Manager.Dispose();
        if (!_ownsRoot || !GodotObject.IsInstanceValid(Root))
            return;
        Root.GetParent()?.RemoveChild(Root);
        Root.Free();
    }
}
