namespace Oracle.Core;

public enum MinecartPhase : byte { Parked, Boarding, LandingInCart, Riding, Dismounting }

/// <summary>One persistent native cart slot and its rider's mount and dismount motion.</summary>
public sealed class DungeonMinecart
{
    private readonly MinecartRules _rules;
    private readonly ActorMotion _actors;
    private short _vertical;
    private byte _riderAngle;

    public MinecartPhase Phase { get; private set; }
    public WalkingPosition Position { get; internal set; }
    public int Direction { get; internal set; }
    public short RiderElevation { get; private set; }
    public int PushTime { get; private set; }
    public int RideUpdates { get; private set; }
    public byte Room { get; internal set; }
    internal int? DoorAhead { get; private set; }

    internal DungeonMinecart(DungeonStaticObject placement, MinecartRules rules, ActorMotion actors)
    {
        (Room, Position, _rules, _actors) = (placement.Room, placement.Position, rules, actors);
        Direction = -1;
        PushTime = rules.PushUpdates;
    }

    internal WalkingPosition Push(WalkingPosition link, byte movementAngle, bool canBoard)
    {
        var reach = _rules.Radius + 6;
        if (!ContactGeometry.Overlaps(Position, link, reach, reach))
            return link;

        var separated = ContactGeometry.Separate(Position, link, reach, reach);
        var dx = (link.X >> 8) - (Position.X >> 8);
        var dy = (link.Y >> 8) - (Position.Y >> 8);
        if (!canBoard || Direction < 0 || movementAngle >= 32 || Math.Min(Math.Abs(dx), Math.Abs(dy)) > 4)
        {
            PushTime = _rules.PushUpdates;
            return separated;
        }
        if (--PushTime == 0)
        {
            _riderAngle = (byte)(ContactGeometry.AngleToward(Position, separated, _actors.ContactAngles) ^ 16);
            Phase = MinecartPhase.Boarding;
            RiderElevation = 0;
            _vertical = _rules.Impulse;
        }
        return separated;
    }

    internal WalkingPosition Advance(WalkingPosition link, MinecartTracks tracks)
    {
        DoorAhead = null;
        switch (Phase)
        {
            case MinecartPhase.Boarding:
                link = AdvanceJump(link);
                if (RiderElevation >= _rules.LandThreshold && _vertical >= 0)
                    Phase = MinecartPhase.LandingInCart;
                return link;
            case MinecartPhase.LandingInCart:
                RiderElevation = 0;
                Phase = MinecartPhase.Riding;
                RideUpdates = 0;
                return Position;
            case MinecartPhase.Riding:
                var (direction, dismount, door) = tracks.Route(Position, Direction);
                DoorAhead = door;
                if (dismount)
                {
                    _riderAngle = (byte)(Direction * 8);
                    Direction = tracks.InitialDirection(Position);
                    Phase = MinecartPhase.Dismounting;
                    PushTime = _rules.PushUpdates;
                    RiderElevation = _rules.LandThreshold;
                    _vertical = _rules.Impulse;
                    return AdvanceJump(Position with { Y = (ushort)(Position.Y + 0x500) });
                }
                Direction = direction;
                Position = _actors.Step(Position, Direction * 8, speed: 5);
                RideUpdates++;
                return Position;
            case MinecartPhase.Dismounting:
                link = AdvanceJump(link);
                if (RiderElevation == 0)
                    Phase = MinecartPhase.Parked;
                return link;
            default:
                return link;
        }
    }

    private WalkingPosition AdvanceJump(WalkingPosition link)
    {
        link = _actors.Step(link, _riderAngle, speed: 2);
        (RiderElevation, _vertical) = ObjectElevation.Advance(RiderElevation, _vertical, _rules.Gravity);
        return link;
    }
}
