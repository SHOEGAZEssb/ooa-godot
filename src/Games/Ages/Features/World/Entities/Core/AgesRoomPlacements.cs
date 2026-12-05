namespace Oracles;

// The stream owns order and admission. A room supplies constructors for its selected source rows.
internal sealed class AgesRoomPlacements(NativeObjectStreamDatabase program, int group, int room)
{
    private Dictionary<int, NativePlacementBinding>? _constructors;

    internal void Bind(int? order, int id, int subId, Func<IEnumerable<IRoomEntity>> create,
        Vector2? position = null, int? var03 = null) =>
        Bind(order, id, subId, (_, _) => create(), position, var03);

    internal void Bind(int? order, int id, int subId, Func<Vector2, int, IEnumerable<IRoomEntity>>? create = null,
        Vector2? position = null, int? var03 = null)
    {
        var instruction = program.PlacementInstruction(group is 6 or 7 ? group - 2 : group,
            room, order, id, subId, position, var03);
        if (!(_constructors ??= []).TryAdd(instruction.Address, new(order ?? 0, create)))
            throw new InvalidOperationException($"{instruction.Source}: duplicate placement binding in room ${group:x2}:${room:x2}.");
    }

    internal void BindNpc(NpcRecord record, Func<IRoomEntity> create) =>
        Bind(null, record.Id, record.SubId, () => [create()], new Vector2(record.X, record.Y), record.Var03);

    internal NativePlacementBinding? At(int address) =>
        _constructors is not null && _constructors.TryGetValue(address, out var binding) ? binding : null;
}
