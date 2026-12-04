namespace Oracle.Core;

/// <summary>One ranged Ember Seed, from launch through terrain or torch impact.</summary>
public sealed class RangedEmber
{
    private readonly RangedEmberRules _rules;
    private readonly EmberSeedRules _ember;
    private readonly ActorMotion _motion;
    private short _verticalSpeed;
    private int _impactsRemaining;
    private int _elevation;
    private int _lastSolid = -1;
    private byte? _target;
    private int _flameRemaining;

    public WalkingPosition Position { get; private set; }
    public short Z { get; private set; }
    public int Angle { get; private set; }
    public byte State { get; private set; } = 1;
    public bool Burning => State == 3;
    internal bool Visible => State != 0;

    internal RangedEmber(WalkingPosition origin, int angle, RangedEmberRules rules, EmberSeedRules ember, ActorMotion motion)
    {
        (_rules, _ember, _motion, Angle) = (rules, ember, motion, angle);
        (Position, Z) = rules.Launch(origin, angle);
        _verticalSpeed = ember.LaunchVerticalSpeed;
        _impactsRemaining = rules.ImpactsUntilBurn;
    }

    internal void Scan(RoomTorches? torches) => _target = torches?.FindContact(Position, Z, _ember);

    internal void Tick(RoomTileState tiles, RoomMetatileMap room, RoomCamera camera, RoomTorches? torches)
    {
        if (Burning)
        {
            if (--_flameRemaining == 0)
                State = 0;
            else if (Z != 0)
                (Z, _verticalSpeed) = ObjectElevation.Advance(Z, _verticalSpeed, _ember.Gravity);
            return;
        }

        if (_target is byte target && torches?.Ignite(target) == true)
        {
            Burn(4); // A torch contact consumes the Ember during its first flame cycle.
            return;
        }

        var profile = room.CollisionIndex;
        var tile = TileAt(Position, tiles, room.Layout);
        if (_rules.BurnsOn(profile, tile))
        {
            Burn(_rules.FlameDuration);
            return;
        }

        var diagonal = _rules.CanAim && (Angle & 4) != 0;
        var collision = 0;
        if (diagonal)
        {
            if (DiagonalBlocked(vertical: true))
                collision |= 2;
            if (DiagonalBlocked(vertical: false))
                collision |= 1;
            _ = PassSolid(Position, tile);
        }
        else if (IsSolid(Position) && !PassSolid(Position, tile))
            collision = 3;

        if (collision != 0)
        {
            if (!_rules.CanAim || --_impactsRemaining <= 0)
            {
                Burn(_rules.FlameDuration);
                return;
            }
            Angle = _rules.Bounce(Angle, collision);
        }

        var (x, y) = (Position.X >> 8, Position.Y >> 8);
        var inRange = _rules.CanAim
            ? x < room.Layout.Width * 16 && y < (room.Layout.Height + (room.Layout.Width > 10 ? 1 : 0)) * 16
            : unchecked((byte)(x - camera.X + 7)) < 0xaf && unchecked((byte)(y - camera.Y + 7)) < 0x8f;
        if (!inRange)
        {
            State = 0;
            return;
        }

        Position = _rules.Step(Position, Angle);
        Scan(torches);

        bool IsSolid(WalkingPosition at)
            => _motion.BlocksProjectile(at, ActorMotion.TileCollision(at, tiles.Collisions));

        bool DiagonalBlocked(bool vertical)
        {
            var at = _rules.DiagonalProbe(Position, Angle, vertical);
            if (!IsSolid(at))
                return false;
            var checkedTile = TileAt(at, tiles, room.Layout);
            if (_rules.BurnsOn(profile, checkedTile))
                return false;
            var shift = _rules.TerrainElevation(profile, Angle, checkedTile);
            return shift == sbyte.MinValue || _elevation + shift < 0;
        }

        bool PassSolid(WalkingPosition at, byte metatile)
        {
            var identity = (RoomTerrain.TileAt(at) << 8) | metatile;
            if (_lastSolid == identity)
                return true;
            var shift = _rules.TerrainElevation(profile, Angle, metatile);
            if (shift == sbyte.MinValue)
            {
                _lastSolid = -1;
                return false;
            }
            _elevation += shift;
            var canPass = _elevation >= 0;
            _lastSolid = canPass ? identity : -1;
            return canPass;
        }
    }

    private void Burn(int duration)
    {
        State = 3;
        _flameRemaining = duration;
    }

    private static byte TileAt(WalkingPosition at, RoomTileState tiles, RoomLayout layout)
    {
        var index = RoomTerrain.TileAt(at);
        var (x, y) = (index & 15, index >> 4);
        return (uint)x < layout.Width && (uint)y < layout.Height
            ? tiles.MetatileOr(index, layout.TileAt(x, y)) : (byte)0;
    }
}
