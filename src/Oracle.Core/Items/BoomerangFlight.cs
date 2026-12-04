namespace Oracle.Core;

/// <summary>Ordinary returning projectile, independent of which room or game spawned it.</summary>
public sealed class BoomerangFlight
{
    private readonly BoomerangRules _rules;
    private readonly ActorMotion _actors;
    private readonly ProjectileTerrain _terrain = new();
    private bool _hit;

    public WalkingPosition Position { get; private set; }
    public int Angle { get; private set; }
    public byte State { get; private set; } = 1;
    public int Remaining { get; private set; }
    public int AnimationTick { get; private set; }
    public bool Visible => State is > 0 and < 4;

    internal BoomerangFlight(WalkingPosition position, int angle, BoomerangRules rules, ActorMotion actors)
    {
        (Position, Angle, _rules, _actors) = (position, angle, rules, actors);
        Remaining = rules.OutboundUpdates;
    }

    internal void NotifyContact() => _hit = true;

    internal void Tick(WalkingPosition link, RoomTileState tiles, RoomMetatileMap room, ProjectileTerrainRules terrainRules)
    {
        switch (State)
        {
            case 0:
                return;
            case 1:
                if (!_hit && ProjectileTerrain.IsSolid(Position, tiles, _actors))
                {
                    var metatile = ProjectileTerrain.TileAt(Position, tiles, room.Layout);
                    if (!_terrain.PassSolid(Position, metatile, terrainRules.Elevation(room.CollisionIndex, Angle, metatile)))
                    {
                        Angle ^= 16;
                        State = 2;
                        break;
                    }
                }
                var (x, y) = (Position.X >> 8, Position.Y >> 8);
                if (_hit || x >= room.Layout.Width * 16 || y >= (room.Layout.Height + (room.Layout.Width > 10 ? 1 : 0)) * 16 || --Remaining == 0)
                {
                    var target = Toward(link);
                    if (x > 0xf0 || y > 0xf0 || ((target - Angle + 8) & 255) > 16)
                        Angle = target;
                    State = 2;
                }
                break;
            case 2:
                var difference = (Angle - Toward(link)) & 31;
                if (difference != 0)
                    Angle = (Angle + (difference < 16 ? -1 : 1)) & 31;
                if (InRange(link, _rules.HomingRadius))
                    State = 3;
                break;
            case 3:
                Angle = Toward(link);
                if (InRange(link, _rules.CatchRadius))
                {
                    State = 4;
                    Remaining = _rules.CatchUpdates;
                    return;
                }
                break;
            case 4:
                if (--Remaining == 0)
                    State = 0;
                else
                    Position = new((ushort)((link.X & 0xff00) | (Position.X & 0xff)),
                        (ushort)((link.Y & 0xff00) | (Position.Y & 0xff)));
                return;
        }

        Position = _rules.Step(Position, Angle);
        AnimationTick++;
    }

    private int Toward(WalkingPosition link)
        => ContactGeometry.AngleToward(Position, link, _actors.ContactAngles);

    private bool InRange(WalkingPosition link, int radius)
        => ContactGeometry.Overlaps(link, Position, radius, radius);
}
