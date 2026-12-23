
namespace Oracles;

internal sealed class EnemyPlacementReservations
{
    private readonly OracleRuntimeState _runtime;
    private readonly OracleRoomData? _room;

    internal EnemyPlacementReservations(OracleRuntimeState runtime, OracleRoomData? room = null)
    {
        _runtime = runtime;
        _room = room;
    }

    private bool IsLiveLayout(int address) => address is >= 0xcf00 and < 0xcfc0 &&
        _room?.HasPackedLayoutStorage((byte)address) == true;

    private byte Read(int address) => IsLiveLayout(address)
        ? _room!.GetPackedStorageMetatile((byte)address) : _runtime.ReadWramByte(address);

    internal int Count => _runtime.ReadWramByte(EnemyPlacementMemory.Count);

    internal static void BeginRoomParse(OracleRuntimeState runtime)
    {
        // parseObjectData clears this block; parseGivenObjectData does not.
        for (int address = EnemyPlacementMemory.RandomBufferIndex;
            address < EnemyPlacementMemory.RandomBufferIndex + EnemyPlacementMemory.ResetByteCount; address++)
            runtime.SetWramByte(address, 0);
        runtime.SetField("wTmpcfc0", 0);
    }

    internal bool Contains(int packedPosition)
    {
        for (int index = 0; index < Count; index++)
        {
            if (Read(EnemyPlacementMemory.Positions + index) == packedPosition)
                return true;
        }
        return false;
    }

    internal void Add(int packedPosition)
    {
        if (packedPosition is < 0 or > 0xff)
            throw new ArgumentOutOfRangeException(nameof(packedPosition));
        int count = Count;
        // addPositionToPlacedEnemyPositions adds the full old count to HL
        // before masking its increment. A stale count can therefore write
        // past the ordinary sixteen-byte reservation area.
        int address = EnemyPlacementMemory.Positions + count;
        if (IsLiveLayout(address))
            _room!.WritePackedLayoutWithoutCollision((byte)address, (byte)packedPosition);
        else
            _runtime.SetWramByte(address, (byte)packedPosition);
        _runtime.SetWramByte(EnemyPlacementMemory.Count, (byte)((count + 1) & 0x0f));
    }
}
