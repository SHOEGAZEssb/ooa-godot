
namespace Oracles;

// script-created character interactions animate with the normal NPC renderer.
// Solidity and talking are opt-in because objectSetVisible82-only actors and
// followers do neither, while initialized NPC scripts call objectMarkSolidPosition.
internal class CutsceneNpcRoomEntity(NpcCharacter npc, bool talkable, bool solid,
    Func<NpcCharacter, NativeNpcObservation?>? observe = null)
    : NpcCharacterRoomEntityAdapter(npc, npc.SetTransitionDrawOffset),
        IVariableRoomEntity, IRoomBlocker, ITalkTarget, INativeNpcObservationSource
{
    NativeNpcObservation? INativeNpcObservationSource.CaptureNativeNpcSlot() => observe?.Invoke(Entity);
    public virtual void Update(double delta, Player player) => Entity.UpdateNpc(delta, player.Position);
    public bool BlocksLink(Vector2 linkCenter) => solid && Entity.BlocksLinkCenter(linkCenter);
    public NpcCharacter? FindTalkTarget(Player player) =>
        talkable && Entity.CanTalkTo(player) ? Entity : null;
}

// Native script-created interactions retain their animation and script visit
// together in the physical category. Ordinary visual-only scene actors keep
// the existing variable presentation path.
internal sealed class PhysicalCutsceneNpcRoomEntity(NpcCharacter npc, OracleRuntimeState memory,
    bool talkable, bool solid, Func<NpcCharacter, NativeNpcObservation?>? observe,
    Action<NpcCharacter> update, bool alwaysUpdate)
    : CutsceneNpcRoomEntity(npc, talkable, solid, observe), INativeInteractionRoomEntity,
      IFixedRoomEntity, IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze
{
    private NativeInteractionState? _allocation;
    bool INativeInteractionSlotBinding.ReleaseBindingOnNpcDeactivation => true;
    public void BindNativeInteractionSlot(int slot)
    {
        _allocation = new(memory, slot);
        _allocation[0x40] = alwaysUpdate ? 0x81 : 1;
        _allocation[0x41] = Entity.Record.Id;
        _allocation[0x42] = Entity.Record.SubId;
        _allocation[0x43] = Entity.Record.Var03;
        _allocation[0x44] = 1;
        _allocation.Position = Entity.Position;
    }
    public void ReleaseNativeInteractionSlot()
    {
        _allocation?.Clear();
        _allocation = null;
    }
    public bool UpdatesDuringDialogue => alwaysUpdate;
    public bool UpdatesDuringRoomEntityFreeze => alwaysUpdate;
    public override void Update(double delta, Player player) { }
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (!Entity.Active) return;
        Entity.UpdateNpc(FixedUpdateClock.UpdateDelta, frame.Player.Position, initializeVisibility: false);
        update(Entity);
        if (_allocation is { } allocation) allocation.Position = Entity.Position;
    }
}
