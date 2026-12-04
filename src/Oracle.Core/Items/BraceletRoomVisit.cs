namespace Oracle.Core;

/// <summary>Imported room floor and material data for the Power Bracelet.</summary>
public sealed record BraceletRoomSetup(RoomLayout Layout, byte CollisionProfile, MetatileProperties Metatiles);

/// <summary>Runs a bracelet action against the actual mutable room floor.</summary>
internal sealed class BraceletRoomVisit(BraceletRoomSetup setup, BreakableTiles rules, LinkWalkSprite link, int startFacing)
{
    private readonly BraceletAction _action = new();
    private readonly LinkWalkPose _pose = new(link, startFacing);
    private StoneFlight? _flight;
    private LiftableTile? _gripped;
    private byte? _heldMetatile;
    private byte? _thrownMetatile;
    private BraceletStep _step;
    private byte _angle;
    private byte _walls;
    private int _revision = -1;
    private readonly byte[] _metatiles = new byte[192];

    private readonly record struct LiftableTile(byte Cell, byte Metatile, byte Replacement);

    internal BraceletStage Stage => _action.Stage;
    internal int? ThrowFrame => _action.ThrowFrame;
    internal int LiftPose => _action.LiftPose;
    internal int WalkFrame => _pose.Frame;
    internal sbyte StoneHeight(int facing) => _action.StoneHeight(facing, _pose.Frame);
    internal byte? GrippedMetatile => _gripped?.Metatile;
    internal byte? HeldMetatile => Stage is BraceletStage.Lifting or BraceletStage.Carrying ? _heldMetatile : null;
    internal byte? ThrownMetatile => Flight is not null || Debris is not null ? _thrownMetatile : null;
    internal StoneFlightFrame? Flight => _flight?.Airborne;
    internal (byte X, byte Y)? Debris => _flight?.Debris;
    internal int DebrisFrame => _flight?.DebrisAge ?? 0;
    internal bool OwnsAction => Stage != BraceletStage.Free || ThrowFrame is not null;

    internal bool Begin(GroundWalking motion, RoomTileState tiles, WalkingPosition position, ref int facing, DPad buttons, bool held)
    {
        _angle = motion.AngleFor(buttons);
        _walls = motion.ScanWalls(position, tiles.Collisions);
        var carryHeight = StoneHeight(facing);
        var keepsGrip = Stage == BraceletStage.Grabbing && _gripped is { } heldStone &&
            FindLiftableTile(position, facing, tiles, _walls) == heldStone;
        // The current native art/reference covers a north-facing pull and hoist.
        // Carrying and throwing have independently verified poses for all four facings.
        _step = _action.Advance(held, (buttons & DPad.Down) != 0, keepsGrip);
        if (_step == BraceletStep.Lift && _gripped is { } lifted)
        {
            tiles.Replace(lifted.Cell, lifted.Replacement, setup.Metatiles.CollisionFor(lifted.Replacement));
            _heldMetatile = lifted.Metatile;
            _gripped = null;
        }
        else if (_step == BraceletStep.Throw)
        {
            facing = LinkWalkPose.FacingFromAngle(facing, _angle);
            _flight = new StoneFlight(position, carryHeight, facing, moving: (_angle & 0x80) == 0);
            _thrownMetatile = _heldMetatile;
            _heldMetatile = null;
        }
        return (_step & BraceletStep.Walk) != 0;
    }

    internal void Finish(RoomTileState tiles, WalkingPosition position, int facing, DPad buttons)
    {
        if ((_step & BraceletStep.TryGrab) != 0 && FindLiftableTile(position, facing, tiles, _walls) is { } target)
        {
            _gripped = target;
            _action.GrabAfterWalk();
        }

        _pose.Tick(_angle, scrolling: false, buttons, _walls);
        _pose.SetFacing(facing);
        if (_flight is null)
            return;
        if (_revision != tiles.Revision)
        {
            _revision = tiles.Revision;
            for (var y = 0; y < setup.Layout.Height; y++)
            for (var x = 0; x < setup.Layout.Width; x++)
            {
                var cell = y * setup.Layout.Stride + x;
                _metatiles[cell] = tiles.MetatileOr(cell, setup.Layout.TileAt(x, y));
            }
        }
        _flight.Tick(tiles.Collisions, _metatiles);
    }

    private LiftableTile? FindLiftableTile(WalkingPosition position, int facing, RoomTileState tiles, byte walls)
    {
        if (facing != 0 || (walls & 0xc0) != 0xc0)
            return null;
        var x = position.X >> 12;
        var y = ((position.Y >> 8) - 5) >> 4;
        if ((uint)y >= setup.Layout.Height || x >= setup.Layout.Width)
            return null;
        var index = y * setup.Layout.Stride + x;
        var collision = tiles.Collisions[index];
        var tile = tiles.MetatileOr(index, setup.Layout.TileAt(x, y));
        // These ordinary breakable objects share the native piece-scattering effect.
        if (collision == 0 || rules.Find(setup.CollisionProfile, tile, source: 0) is not { Effect: 6, Replacement: not 0 } rule)
            return null;
        return new((byte)index, tile, rule.Replacement);
    }
}
