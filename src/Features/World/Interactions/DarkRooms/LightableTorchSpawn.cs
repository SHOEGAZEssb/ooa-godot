namespace Oracles;

internal sealed record LightableTorchSpawn(LightableTorchState State, int PackedPosition, int SubId = 0, int Counter2 = 0)
    : RoomEntitySpawn(UpdateThisFrame:true);
