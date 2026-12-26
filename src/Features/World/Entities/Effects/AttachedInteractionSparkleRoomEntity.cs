namespace Oracles;

// $84:$0c snapshots the related physical slot's identity, follows its
// high position bytes, and flickers independently of the event script.
internal interface IAttachedSparkleParent
{
    int SparkleParentId { get; }
    Vector2 SparkleParentPosition { get; }
    int SparkleParentZHigh { get; }
}

internal sealed class AttachedInteractionSparkleRoomEntity : NativeNpcRoomEntity,
    IAlwaysUpdateDuringScreenTransitionRoomEntity
{
    private readonly RoomEntityManager _entities;
    private readonly int _parentSlot;

    internal AttachedInteractionSparkleRoomEntity(NpcCharacter npc, RoomEntityManager entities, Player player,
        IRoomEntity parent)
        : base(npc, entities.RuntimeState, player, _ => npc.Record.DownAnimation,
            _ => throw new InvalidOperationException("Attached interaction sparkle has no dialogue."))
    {
        _entities = entities;
        _parentSlot = entities.InteractionSlots.RequireIndex(parent);
        npc.SetScriptVisible(false);
        npc.SetBlocksLink(false);
        InitializationGraphicsOnlyOnRoomArrival = false;
        InitializationGraphics = () => InteractionGraphicsHeaders.For(AssetRoot).Get(InteractionId.Sparkle, 0x0c);
    }

    private IAttachedSparkleParent? Parent =>
        _entities.InteractionSlots.At(_parentSlot) is IRoomEntityLifetime { Finished: true }
            ? null : _entities.InteractionSlots.At(_parentSlot) as IAttachedSparkleParent;
    public override bool UpdatesDuringDialogue => true;
    public override bool UpdatesDuringRoomEntityFreeze => true;
    public void UpdateDuringScreenTransition(RoomEntityFrame frame) =>
        UpdateFrame(frame, Array.Empty<RoomEntitySpawn>());

    public override void BindNativeInteractionSlot(int slot)
    {
        base.BindNativeInteractionSlot(slot);
        WriteByte(0x56, 0x40);
        WriteByte(0x57, 0xd0 + _parentSlot);
    }

    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        WriteByte(0x40, 0x81);
        WriteByte(0x78, Parent?.SparkleParentId ?? 0);
        Entity.SetFixedDrawPriority(ObjectDrawPriority.BehindLinkZIndex);
        Entity.SetScriptVisible(true);
        return false;
    }

    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        var related = Parent;
        if (related is null || related.SparkleParentId != ReadByte(0x78))
        {
            Delete();
            return true;
        }

        WriteByte(0x4b, (byte)related.SparkleParentPosition.Y);
        WriteByte(0x4d, (byte)related.SparkleParentPosition.X);
        SetZHigh(related.SparkleParentZHigh);
        if ((_entities.RuntimeState.ReadField("wTmpcfc0") & 1) != 0)
        {
            Delete();
            return true;
        }

        Entity.AdvanceAnimationUpdates(1);
        Entity.SetScriptVisible((frame.Counter & 1) == 0);
        return true;
    }
}
