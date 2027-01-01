
namespace Oracles;

// include/structs.s: one live INTERACTION allocation, including script/native aliases.
internal sealed class NativeInteractionState(OracleRuntimeState memory, int slot)
{
    private readonly NativeObjectSlotBytes _bytes = NativeObjectSlotBytes.ForPool(memory, NativeObjectPool.Interaction, slot);
    // Publication knowledge follows the physical binding, not its NPC presenter.
    internal NativeInteractionObservation PublishedFields { get; private set; }
    internal bool HasPublished(NativeInteractionObservation fields) => (PublishedFields & fields) == fields;
    internal void Publish(NativeInteractionObservation fields) => PublishedFields |= fields;
    internal void ResetPublished(NativeInteractionObservation fields) => PublishedFields &= ~fields;
    internal byte Page => (byte)(_bytes.Address >> 8);
    internal int SlotAddress => _bytes.Address;
    internal int this[int offset]
    {
        get => _bytes.Read(offset - 0x40);
        set => _bytes.Write(offset - 0x40, value);
    }
    // Common producer header writes; do not clear retained position, scratch or observation bytes.
    internal void InitializeHeader(int id, int subid)
    { this[0x40] = 1; this[0x41] = id; this[0x42] = subid; }
    internal int Word(int offset) => _bytes.Word(offset - 0x40);
    internal void SetWord(int offset, int value) => _bytes.SetWord(offset - 0x40, value);
    internal Vector2 Position
    {
        get => _bytes.Position;
        set => _bytes.SetPosition(value);
    }
    // objectTakePositionWithOffset copies only yh/xh/zh, retaining destination fractions.
    internal void SetPositionHighBytes(Vector2 position, int? z = null) => _bytes.SetPositionHighBytes(position, z);
    internal void CopyPositionHighBytesFrom(NativeObjectSlotBytes source) => _bytes.CopyPositionHighBytesFrom(source);
    internal void Clear() => _bytes.Clear();
}

[Flags]
internal enum NativeInteractionObservation : byte
{
    None = 0,
    CollisionRadii = 1,
    Button = 2,
    TextId = 4,
    OamFlags = 8,
    ScriptFields = CollisionRadii | Button | TextId
}

// Read-only compatibility observation. An actor or its script owner exposes
// only state actually retained; missing logical position remains unknown.
internal interface INativeNpcObservationSource
{
    NativeNpcObservation? CaptureNativeNpcSlot();
}

internal readonly record struct NativeNpcObservation(
    int? State, OracleObjectPosition? Position, bool HasAnimation,
    int? ZFixed = null, int? Counter1 = null, int? Substate = null, int? ScriptCommandIndex = null,
    int? NativeSubid = null, int? Enabled = null, int? Counter2 = null, int? Angle = null, int? Speed = null,
    int? Direction = null, int? Var37 = null, int? Var38 = null, int? Var39 = null);
