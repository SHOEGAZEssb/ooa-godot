namespace Oracle.Core;

/// <summary>One spinner's position and dungeon-wide color bit, straight from the room object table.</summary>
public readonly record struct DungeonSpinnerPlacement(byte Tile, byte Mask)
{
    public WalkingPosition Center => RoomTileState.CellCenter(Tile);
}

/// <summary>Shared turnstile interaction: snap to an entry, rotate with the arm, then force a step out.</summary>
public sealed class DungeonSpinner(DungeonSpinnerPlacement placement, DungeonSpinnerRules rules, bool red)
{
    private int _cooldown = rules.Cooldown;
    private int _arc, _frame, _frameUpdates, _exitAge;
    private byte _pendingOffset;

    public DungeonSpinnerPlacement Placement { get; } = placement;
    public bool Red { get; private set; } = red;
    public byte State { get; private set; } = 1;
    public int Pose => State >= 3 ? _frame + 1 : 0;
    internal bool Active => State >= 2;

    internal void Observe(WalkingPosition link, bool eligible)
    {
        if (State != 1)
            return;
        if (_cooldown != 0)
        {
            _cooldown--;
            return;
        }
        if (eligible && ContactGeometry.Overlaps(Placement.Center, link, rules.RadiusY + 6, rules.RadiusX + 6))
            State = 2;
    }

    internal WalkingPosition Advance(WalkingPosition position, ref int facing, out byte motionAngle)
    {
        motionAngle = 0xff;
        if (State == 2)
        {
            var entry = rules.Start(Red, DirectionFrom(position));
            facing = entry.Facing;
            _arc = entry.Arc;
            _frame = 0;
            (_frameUpdates, _pendingOffset) = rules.Pose(Red, _frame);
            State = 3;
            return AtOffset(position, entry.Y, entry.X);
        }

        if (State == 3)
        {
            if (_pendingOffset == byte.MaxValue)
            {
                State = 4;
                _exitAge = 0;
                return position;
            }
            if (_pendingOffset != 0)
            {
                var point = rules.Arc(_arc + _pendingOffset);
                position = AtOffset(position, point.Y, point.X);
                _pendingOffset = 0;
            }
            if (--_frameUpdates == 0)
                (_frameUpdates, _pendingOffset) = rules.Pose(Red, ++_frame);
            return position;
        }

        if (State != 4)
            return position;
        if (++_exitAge >= 2)
        {
            motionAngle = (byte)(facing << 3);
            // Native forced movement bypasses wall probes and advances at normal speed.
            var (dx, dy) = facing switch { 0 => (0, -256), 1 => (256, 0), 2 => (0, 256), _ => (-256, 0) };
            position = new(unchecked((ushort)(position.X + dx)), unchecked((ushort)(position.Y + dy)));
        }
        if (_exitAge == rules.ForcedExitUpdates)
        {
            State = 1;
            Red = !Red;
            _cooldown = rules.Cooldown;
        }
        return position;
    }

    private int DirectionFrom(WalkingPosition from)
    {
        var dx = (from.X >> 8) - (Placement.Center.X >> 8);
        var dy = (from.Y >> 8) - (Placement.Center.Y >> 8);
        return Math.Abs(dx) >= Math.Abs(dy) ? (dx >= 0 ? 1 : 3) : (dy >= 0 ? 2 : 0);
    }

    private WalkingPosition AtOffset(WalkingPosition from, int y, int x)
        => new(unchecked((ushort)(Placement.Center.X + (x << 8) + (from.X & 255))),
            unchecked((ushort)(Placement.Center.Y + (y << 8) + (from.Y & 255))));
}
