
namespace Oracles;

// parentItemCheckButtonPressed and updateParentItemButtonAssignment_body.
internal static class ParentItemButtons
{
    internal static int Read(OracleRuntimeState memory, int slot) => NativeObjectSlotBytes.ForParentItem(memory, slot).Read(3);
    internal static void Set(OracleRuntimeState memory, int slot, int buttons) => NativeObjectSlotBytes.ForParentItem(memory, slot).WriteChecked(3, buttons);
    internal static void SetAction(OracleRuntimeState memory, int slot, string? action) => Set(memory, slot, action switch
    {
        null => 0, "attack" => 1, "item" => 2,
        _ => throw new NotSupportedException($"Parent${slot:x2}: unsupported item button '{action}'.")
    });
    internal static bool IsHeld(OracleRuntimeState memory, int slot, bool primary, bool secondary) =>
        (Read(memory, slot) & ((primary ? 1 : 0) | (secondary ? 2 : 0))) != 0;
    internal static void Reassign(OracleRuntimeState memory, ReadOnlySpan<ParentItemSlotState> parents, int primary, int secondary)
    {
        if (parents.Length != 4) throw new ArgumentException("Supply native ParentItem2 through ParentItem5.", nameof(parents));
        for (int index = 0; index < parents.Length; index++)
        {
            var parent = parents[index];
            Set(memory, index + 2, parent.Enabled == 0 ? 0 : parent.Id == secondary ? 2 : parent.Id == primary ? 1 : 0);
        }
    }

}
