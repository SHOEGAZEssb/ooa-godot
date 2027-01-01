using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private static void ValidateNativePlacementDeclarations()
    {
        var data = NativeObjectStreamDatabase.For(AgesGameContent.AssetRoot);
        var records = data.RoomObjects().ToArray();
        string Coordinate(int value) => value < 0 ? "-1" : value.ToString("x2");
        string Row(RoomObjectRecord record)
        {
            string kind = record.Kind switch
            {
                RoomObjectKind.RandomEnemy => "R", RoomObjectKind.FixedEnemy => "F", RoomObjectKind.ParameterEnemy => "B",
                RoomObjectKind.ReservingPart => "P", RoomObjectKind.ParameterPart => "Q", RoomObjectKind.ItemDrop => "I",
                _ => throw new InvalidOperationException($"Unexpected native placement {record.Kind}.")
            };
            return FormattableString.Invariant($"{record.Group}\t{record.Room:x2}\t{record.Order}\t{kind}\t{record.Id:x2}\t{record.SubId:x2}\t{record.Flags:x2}\t{record.Count}\t{Coordinate(record.Y)}\t{Coordinate(record.X)}\t{Coordinate(record.PackedPosition)}\t{record.ConditionMask:x2}\t{record.Var03:x2}");
        }
        // captured from the independently source-parsed, ROM-cross-checked pre-migration stream.
        string digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            string.Join('\n', records.Select(Row).OrderBy(row => row, StringComparer.Ordinal)))));
        FailIf(records.Length != 1150 || digest != "FB3B3F46B69D97739495A26B9C1C89AA4BA779955376D1C9C3BF4114310DEACE",
            "Native declarations changed the 1,150 source placement identities, orders, flags, counts, coordinates, masks or var03 bytes.");
        foreach (var record in records)
            FailIf(!record.Source.Contains(data.At(record.NativeAddress, record.Source).Source, StringComparison.Ordinal),
                $"{record.Source}: native placement lost its instruction boundary.");
        foreach (var room in records.GroupBy(record => (record.Group, record.Room)))
            FailIf(!room.Select(record => record.Order).SequenceEqual(Enumerable.Range(0, room.Count())),
                $"Native room ${room.Key.Group:x1}:${room.Key.Room:x2} declaration order is not contiguous.");
        ValidateNativePlacementLookup();
    }

    [Godot.IgnoreMember]
    private static void ValidateNativePlacementLookup()
    {
        // Independent instruction walk (no cached binding view) across both imported packs.
        foreach (string assetRoot in new[] { AgesGameContent.AssetRoot, SeasonsGameContent.AssetRoot })
        {
            var data = NativeObjectStreamDatabase.For(assetRoot);
            IEnumerable<NativeObjectInstruction> Walk(int entry)
            {
                for (var row = data.At(entry, "placement verification"); row.Opcode is not (0xfe or 0xff);
                    row = data.At(row.Next, "placement verification")) yield return row;
            }
            bool IsPlacement(NativeObjectInstruction row) => row.Opcode is 1 or 2 or 6 or 7 or 8 or 9 or 10;
            bool checkedAlternatingQueries = false;
            for (int group = 0; group < 8; group++)
            for (int room = 0; room < 256; room++)
            {
                var direct = Walk(data.Root(group, room)).ToArray();
                var children = direct.Where(row => row.Opcode is 3 or 4 or 5).SelectMany(row => Walk(row.Target)).ToArray();
                void Compare(int? order, int id, int subid, Vector2? position, int? var03)
                {
                    bool Matches(NativeObjectInstruction row) => IsPlacement(row) && row.Id == id && row.SubId == subid &&
                        (position is null || position == new Vector2(row.X, row.Y)) && (var03 is null || row.Var03 == var03);
                    var expected = order is int ordinal && (uint)ordinal < direct.Length && Matches(direct[ordinal])
                        ? new[] { direct[ordinal] } : (order.HasValue ? children : direct.Concat(children)).Where(Matches)
                            .GroupBy(row => row.Address).Select(rows => rows.First()).ToArray();
                    NativeObjectInstruction? actual = null;
                    string? error = null;
                    try { actual = data.PlacementInstruction(group, room, order, id, subid, position, var03); }
                    catch (InvalidOperationException failure) { error = failure.Message; }
                    FailIf(expected.Length == 1 ? !ReferenceEquals(actual, expected[0]) || error is not null :
                        actual is not null || error is null || !error.EndsWith($"found {expected.Length}.", StringComparison.Ordinal),
                        $"{assetRoot} room {group:x2}:{room:x2} placement lookup changed identity, order or ambiguity for ${id:x2}:${subid:x2}.");
                }
                foreach (var (instruction, order) in direct.Select((instruction, order) => (instruction, order)).Where(pair => IsPlacement(pair.instruction)))
                {
                    Compare(order, instruction.Id, instruction.SubId, null, null);
                    // Verify a warm block remains query-independent after an unmatched lookup.
                    if (!checkedAlternatingQueries)
                    {
                        Compare(null, 0xff, 0xff, null, null);
                        Compare(order, instruction.Id, instruction.SubId, null, null);
                        checkedAlternatingQueries = true;
                    }
                    Compare(null, instruction.Id, instruction.SubId, new(instruction.X, instruction.Y), instruction.Var03);
                }
                foreach (var instruction in children.Where(IsPlacement).DistinctBy(row => row.Address))
                    Compare(-1, instruction.Id, instruction.SubId, new(instruction.X, instruction.Y), instruction.Var03);
                Compare(null, 0xff, 0xff, null, null);
            }
            FailIf(!checkedAlternatingQueries, $"{assetRoot}: no direct placement to validate alternating cached queries.");
        }
    }
}
