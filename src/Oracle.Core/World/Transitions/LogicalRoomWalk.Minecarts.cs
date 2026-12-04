namespace Oracle.Core;

public sealed partial class LogicalRoomWalk
{
    private DungeonStaticObjects? _staticDungeonObjects;
    private MinecartRules? _minecartRules;
    private ActorMotion? _cartActors;
    private Func<LogicalRoomGround, RoomLayout?>? _findCartLayout;
    private readonly List<DungeonMinecart> _dungeonCarts = [];
    private DungeonMinecart[] _roomCarts = [];
    private MinecartTracks? _minecartTracks;
    private int _riderAimFacing;
    private bool CanFireFromMinecart => _transition is null && ActiveMinecart is { Phase: MinecartPhase.Riding };

    public IReadOnlyList<DungeonMinecart> Minecarts => _roomCarts;
    public DungeonMinecart? ActiveMinecart { get; private set; }

    /// <summary>Admit minecarts from dungeon-static slots, not the room interaction stream.</summary>
    public void EnableMinecarts(DungeonStaticObjects placements, MinecartRules rules, ActorMotion actors,
        Func<LogicalRoomGround, RoomLayout?> findLayout)
    {
        (_staticDungeonObjects, _minecartRules, _cartActors, _findCartLayout) = (placements, rules, actors, findLayout);
        EnterMinecartRoom(reset: true);
    }

    private void EnterMinecartRoom(bool reset)
    {
        if (reset)
        {
            _dungeonCarts.Clear();
            ActiveMinecart = null;
            if (_staticDungeonObjects is { } placements && _minecartRules is { } rules && _cartActors is { } actors)
                foreach (var placement in placements.ForDungeon(Room.DungeonIndex))
                    if (placement is { Kind: 3, Id: 0x16 })
                        _dungeonCarts.Add(new(placement, rules, actors));
        }
        _minecartTracks = _minecartRules is { } motion && !Room.SideView && _findCartLayout?.Invoke(Room) is { } layout
            ? new(motion, layout, _tiles) : null;
        _roomCarts = _minecartTracks is null ? [] : _dungeonCarts.Where(cart => cart.Room == Room.Address.Index).ToArray();
        if (ActiveMinecart is { Phase: MinecartPhase.Riding } rider && _minecartTracks is not null)
        {
            rider.Room = Room.Address.Index;
            rider.Position = Position;
            if (!_roomCarts.Contains(rider))
                _roomCarts = [.. _roomCarts, rider];
        }
        foreach (var cart in _roomCarts)
            if (cart.Phase == MinecartPhase.Parked)
                cart.Direction = _minecartTracks!.InitialDirection(cart.Position);
    }

    private void PushMinecarts(byte requestedAngle, ItemButtons items)
    {
        foreach (var cart in _roomCarts)
        {
            Position = cart.Push(Position, requestedAngle, items == ItemButtons.None && !ControlsLocked &&
                Vitality.Health > 0 && Vitality.Knockback == 0 && !Sword.LocksMovement && _bracelet?.OwnsAction != true);
            if (cart.Phase != MinecartPhase.Boarding)
                continue;
            ActiveMinecart = cart;
            ControlsLocked = true;
            _riderAimFacing = Facing;
            break;
        }
    }

    private bool TickMinecartMotion()
    {
        if (ActiveMinecart is not { } cart || _minecartTracks is not { } tracks)
        {
            _railDoors?.Tick(Position);
            return false;
        }
        ControlsLocked = true;
        PoseAngle = 0xff;
        var previouslyRiding = cart.Phase == MinecartPhase.Riding;
        Position = cart.Advance(Position, tracks);
        _railDoors?.Tick(Position);
        if (cart.DoorAhead is int door)
            _railDoors?.QueueOpen(door);
        if (cart.Phase == MinecartPhase.Riding)
        {
            Facing = cart.Direction;
            if (!previouslyRiding)
                PegasusTime = 0;
            var edge = RoomBoundary.Check(warps.Game, Room.Address.Index, Room.Large, Room.Outdoors,
                Position, (byte)(Facing * 8), delay: 0);
            if (edge.Request is { } direction)
            {
                (Position, cart.Position) = (edge.Position, edge.Position);
                TryScrollMinecart(direction);
            }
        }
        else if (cart.Phase == MinecartPhase.Parked)
            ActiveMinecart = null;
        return true;
    }

    private void TryScrollMinecart(ScreenEdge direction)
    {
        if (DungeonNeighbor(direction) is not { } address || admit(address) is not { Large: true } next ||
            next.Outdoors || next.SideView || next.DungeonIndex != Room.DungeonIndex || next.Tileset != Room.Tileset)
            return;
        var landing = DungeonScroll.AtTick(Position, DungeonScroll.DurationFor(direction), direction, _dungeonVramOriginY).Position;
        var staged = PrepareDoors(next, new RoomTileState(next.Collision), direction, landing);
        StageIncomingRailDoor(next, staged.Tiles, landing, direction);
        _transition = new(direction, next, Position, staged, PrepareNpcs(next));
        _scrollTick = 0;
        LargeScrollFrame = DungeonScroll.AtTick(Position, 0, direction, _dungeonVramOriginY);
    }
}
