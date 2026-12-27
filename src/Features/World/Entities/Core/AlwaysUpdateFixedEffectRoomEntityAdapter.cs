namespace Oracles;

// INTERACTION enabled bit 7 admits this effect during text and category masks.
internal sealed class AlwaysUpdateFixedEffectRoomEntityAdapter<T>(T effect, NativeObjectPool nativePool,
    Func<byte?> pendingGraphicsHeader)
    : FixedEffectRoomEntityAdapter<T>(effect, nativePool),
        IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze, INativeObjectGraphicsInitialization
    where T : FixedEffectNode2D
{
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => pendingGraphicsHeader();
}
