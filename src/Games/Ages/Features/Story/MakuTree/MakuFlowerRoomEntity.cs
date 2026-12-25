namespace Oracles;

// makuFlower.s: state zero loads graphics, state one selects animation
// from the related tree's var3b and subid on every native visit.
internal sealed class MakuFlowerRoomEntity : NativeNpcRoomEntity
{
    private readonly NpcCharacter _parent;
    private readonly Func<int> _parentMode, _parentSubId;
    private readonly RoomEventContext _context;

    internal MakuFlowerRoomEntity(RoomEventContext context, MakuTreeAdviceDatabase data,
        NpcCharacter parent, Func<int> parentMode, Func<int> parentSubId)
        : base(NpcCharacter.CreateFromRecord(data.Flower, AgesGameContent.AssetRoot),
            context.Entities.RuntimeState, context.Player,
            index => index switch { 0 => data.Flower.UpAnimation, 1 => data.FrowningFlower,
                3 => data.CreditsFlower, _ => throw new ArgumentOutOfRangeException(nameof(index)) },
            _ => string.Empty)
    {
        _context = context;
        _parent = parent;
        _parentMode = parentMode;
        _parentSubId = parentSubId;
        Npc.Position = parent.Position.Floor();
        Npc.SetBlocksLink(false);
        Npc.SetAnimationRate(0);
        SelectParentAnimation();
    }

    public override bool UpdatesDuringDialogue => true;
    public override bool UpdatesDuringRoomEntityFreeze => true;
    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        WriteByte(0x40, 0x81);
        int page = 0xd0 + _context.Entities.InteractionSlot(_parent);
        Npc.NativeState!.SetWord(0x58, (page << 8) | 0x40);
        _parent.NativeState?.SetWord(0x56, (Npc.NativeState.Page << 8) | 0x40);
        Npc.SetFixedDrawPriority(ObjectDrawPriority.BehindLinkZIndex);
        return true;
    }

    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        SelectParentAnimation();
        return true;
    }

    private void SelectParentAnimation() =>
        SetAnimation(_parentMode() == 4 ? 1 : _parentSubId() == 4 ? 3 : 0);
}
