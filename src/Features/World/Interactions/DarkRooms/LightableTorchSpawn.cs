namespace Oracles;

internal sealed record LightableTorchSpawn(LightableTorchState State,int PackedPosition, int? LitQuarterTicks = null)
    : RoomEntitySpawn(UpdateThisFrame:true);
