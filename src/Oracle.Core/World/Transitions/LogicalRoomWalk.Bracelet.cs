namespace Oracle.Core;

public sealed partial class LogicalRoomWalk
{
    private Func<LogicalRoomGround, RoomFloorMap?>? _braceletSetup;
    private BreakableTiles? _braceletRules;
    private LinkWalkSprite? _braceletLink;
    private BraceletRoomVisit? _bracelet;

    public BraceletStage BraceletStage => _bracelet?.Stage ?? BraceletStage.Free;
    public int? BraceletThrowFrame => _bracelet?.ThrowFrame;
    public int BraceletLiftPose => _bracelet?.LiftPose ?? 0;
    public int BraceletWalkFrame => _bracelet?.WalkFrame ?? 0;
    public sbyte BraceletStoneHeight => _bracelet?.StoneHeight(Facing) ?? 0;
    public byte? GrippedBraceletMetatile => _bracelet?.GrippedMetatile;
    public byte? HeldBraceletMetatile => _bracelet?.HeldMetatile;
    public byte? ThrownBraceletMetatile => _bracelet?.ThrownMetatile;
    public StoneFlightFrame? ThrownStone => _bracelet?.Flight;
    public (byte X, byte Y)? StoneDebris => _bracelet?.Debris;
    public int StoneDebrisFrame => _bracelet?.DebrisFrame ?? 0;

    public void EnableBracelet(LinkWalkSprite link, BreakableTiles rules, Func<LogicalRoomGround, RoomFloorMap?> setup)
    {
        (_braceletRules, _braceletLink, _braceletSetup) = (rules, link, setup);
        EnterBraceletRoom();
    }

    private void EnterBraceletRoom()
        => _bracelet = Room is { Large: true, Outdoors: false, SideView: false } &&
            _braceletSetup?.Invoke(Room) is { } setup && _braceletRules is { } rules && _braceletLink is { } link
            ? new(setup, rules, link, Facing) : null;

    private bool BeginBraceletAction(DPad buttons, ItemButtons items)
    {
        if (_bracelet is not { } action)
            return true;
        var facing = Facing;
        var held = Inventory.IsHeld(InventoryItem.Bracelet, items) &&
            Vitality.Knockback == 0 && Vitality.Health > 0 && !Sword.LocksMovement && ShovelFrame is null && !BombOwnsAction &&
            (Restrictions & LinkRestrictions.Movement) == 0;
        var moves = action.Begin(walking, _tiles, Position, ref facing, buttons, held);
        Facing = facing;
        return moves;
    }
}
