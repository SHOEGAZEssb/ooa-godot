
namespace Oracles;

internal sealed class VolcanoRockRoomEntity(VolcanoRock rock)
    : RoomEntityAdapter<VolcanoRock>(rock, rock.SetTransitionDrawOffset, NativeObjectPool.Part),
        IFixedRoomEntity, IRoomEntityLifetime, ILinkContactEntity,
        IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze, INativePartSlotRoomEntity
{
    public void BindPartSlot(int slot) => Entity.SetPartSlot(slot);
    public bool UpdatesDuringDialogue => Entity.State == 0;
    public bool UpdatesDuringRoomEntityFreeze => Entity.State == 0;
    public bool Finished => Entity.Finished;
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) => Entity.UpdateFrame(frame, spawns);
    public void HandleLinkContact(Player player) => Entity.HandleLinkContact(player);
}

internal enum VolcanoRockKind { Bouncing = 0, Falling = 1 }
internal sealed record VolcanoRockSpawn(Vector2 Position, VolcanoRockKind Kind = VolcanoRockKind.Falling) : PartSlotSpawn;
