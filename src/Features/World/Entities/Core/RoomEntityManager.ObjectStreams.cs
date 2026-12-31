
namespace Oracles;

internal readonly record struct NativePlacementBinding(int Order, Func<Vector2, int, IEnumerable<IRoomEntity>>? Create);

public sealed partial class RoomEntityManager
{
    internal IEnumerable<IRoomEntity> CreateNativeObjectStream(int group, OracleRoomData room, int entry,
        EnemyPlacementContext placement, Func<byte> roomFlags, Func<NativeObjectInstruction, int?>? boundOrder = null,
        Func<NativeObjectInstruction, NativePlacementBinding?>? typedPlacement = null)
    {
        var data=NativeObjectStreamDatabase.For(AssetRoot);
        var reader = new NativeObjectStreamReader(data, _runtimeState, roomFlags);
        int placementOrder = 0;
        var reservations = new EnemyPlacementReservations(_runtimeState, room);
        foreach (var instruction in reader.Read(entry))
        {
            var binding = typedPlacement?.Invoke(instruction);
            int? order = binding?.Order ?? (boundOrder is null ? placementOrder : boundOrder(instruction));
            if (order is null) continue;
            if (instruction.IsInteraction)
            {
                if (!InteractionSlotAvailable) { reader.AllocationFailed(); continue; }
                if (binding?.Create is { } create)
                {
                    using var actors = create(new(instruction.X, instruction.Y), 0).GetEnumerator();
                    if (!actors.MoveNext()) continue;
                    var primary = actors.Current;
                    // composite handlers can supply a logical owner without a native adapter.
                    // The placed instruction still occupies its physical INTERACTION page.
                    if (primary.NativePool == NativeObjectPool.None && primary is not (INativeSpecialObjectRoomEntity or INativeItemRoomEntity) &&
                        primary.PresentationNode is not NpcCharacter { Active: false } && InteractionSlots.IndexOf(primary) < 0)
                        InteractionSlots.Bind(primary, InteractionSlots.FindFree());
                    DeclareInteractionGraphics(primary, instruction);
                    yield return primary;
                    while (actors.MoveNext()) yield return actors.Current;
                }
                else if (_factory.CreateStreamInteraction(instruction,room,placement) is { } interaction)
                {
                    DeclareInteractionGraphics(interaction, instruction);
                    yield return interaction;
                }
                continue;
            }
            var source = NativeObjectDeclarations.Placement(instruction, group, room.Id, order.Value, 0xff);
            placementOrder++;
            foreach (var entity in PlaceRoomObject(source, room, placement, reservations, reader.AllocationFailed, binding))
                yield return entity;
        }
    }

    private sealed record PlacedInteractionIdentity(int Id, int SubId);
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<IRoomEntity,PlacedInteractionIdentity>
        _placedInteractionIdentities = new();

    // The parser declares the identity of the actual allocated owner.
    // It is available on the initial physical visit even for handlers
    // whose managed logic never needs a complete WRAM-backed object.
    internal (int Id,int SubId)? PlacedInteractionIdentityOf(IRoomEntity actor)
        => InteractionSlots.IndexOf(actor) >= 0 && _placedInteractionIdentities.TryGetValue(actor,out var identity)
            ? (identity.Id,identity.SubId) : null;

    private void DeclareInteractionGraphics(IRoomEntity actor, NativeObjectInstruction instruction)
    {
        if (actor.NativePool != NativeObjectPool.Interaction && InteractionSlots.IndexOf(actor) < 0) return;
        _placedInteractionIdentities.AddOrUpdate(actor,new(instruction.Id,instruction.SubId));
        ObjectGraphics.DeclareRoomObject(actor, InteractionGraphicsHeaders.For(AssetRoot).Get(instruction.Id, instruction.SubId));
    }

    internal void ParseNativeObjectStream(string label) =>
        ParseNativeObjectStream(label, EnemyPlacementContext.FromRuntime(_runtimeState));

    internal void ParseNativeObjectStream(string label,EnemyPlacementContext placement)
    {
        var room=_roomForActiveEntities;
        foreach (var entity in CreateNativeObjectStream(room.Group, room, NativeObjectStreamDatabase.For(AssetRoot).Entry(label),
            placement, () => _saveData?.GetRoomFlags(room.Group, room.Id) ??
                throw new InvalidOperationException($"{label}: native object pointers require the save owner.")))
            AddEntity(entity);
    }
}
