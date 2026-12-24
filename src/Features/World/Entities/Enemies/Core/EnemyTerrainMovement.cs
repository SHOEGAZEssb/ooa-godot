
namespace Oracles;

/// <summary>
/// Shared adjacent-wall enemy movement. Species state machines still choose
/// the angle, speed, hole policy, and source collision-box variant.
/// </summary>
internal sealed class EnemyTerrainMovement(EnemyCharacter entity, OracleRoomData room)
{
    // fish_updatePosition and both swimmers' recoil probes wrap byte coordinates
    // before indexing wRoomLayout. Cleared non-room bytes are outside the water range.
    internal bool IsWaterWall(Vector2I point, int firstWaterTile, int waterTileCount)
    {
        int packed = (point.Y & 0xf0) | ((point.X & 0xff) >> 4);
        if ((packed & 15) >= room.WidthInTiles || (packed >> 4) >= room.HeightInTiles)
            return true;
        int tile = room.GetPackedStorageMetatile((byte)packed);
        return ((tile - firstWaterTile) & 0xff) >= waterTileCount;
    }

    // ecom_bounceOffWallsAndHoles followed by objectApplySpeed uses the
    // reflected angle immediately, without a second collision or slide pass.
    internal void MoveBouncingOffWallsAndHoles(ref int angle, int speed)
    {
        angle = EnemyAdjacentWallResolver.Shared.BounceAngle(entity.Position, angle,
            point => IsAdjacentWallCollision(room, point, allowHoles: false));
        entity.Position = entity.ApplyMovementSpeed(
            OracleObjectPosition.FromPixels(entity.Position), speed, angle).PrecisePosition;
    }

    public bool MoveAtAngle(int angle, int speed, bool allowHoles, int? nativeSpeed = null) =>
        MoveUsingAdjacentWalls(
            angle,
            speed,
            allowHoles,
            topDown: false,
            nativeSpeed);

    /// <summary>
    /// Applies ecom_applyGivenVelocityGivenAdjacentWalls with either the
    /// side-view or top-down cumulative probe table. A one-sided collision
    /// contributes the source's signed $0060 wall-slide component.
    /// </summary>
    internal bool MoveUsingAdjacentWalls(
        int angle,
        int speed,
        bool allowHoles,
        bool topDown,
        int? nativeSpeed = null)
    {
        EnemyAdjacentWallProbe walls = topDown
            ? EnemyAdjacentWallResolver.Shared.ProbeTopDown(
                entity.Position,
                angle,
                point => IsAdjacentWallCollision(room, point, allowHoles))
            : EnemyAdjacentWallResolver.Shared.Probe(
                entity.Position,
                angle,
                point => IsAdjacentWallCollision(room, point, allowHoles));
        return MoveGivenAdjacentWalls(angle, speed, walls, nativeSpeed);
    }

    // ecom_applyGivenVelocityGivenAdjacentWalls returns hFF8D, not whether
    // the coordinates changed. In particular, a slide at SPEED_140 or above
    // still moves the enemy but does not keep a blocked charge running.
    internal bool MoveGivenAdjacentWalls(
        int angle,
        int speed,
        EnemyAdjacentWallProbe walls,
        int? nativeSpeed = null)
    {
        Vector2 position = entity.Position;
        bool moved = ApplyGivenAdjacentWalls(ref position, angle,
            entity.MovementVelocity(speed, angle), walls, nativeSpeed ?? speed);
        entity.Position = position;
        entity.QueueRedraw();
        return moved;
    }

    internal static bool ApplyGivenAdjacentWalls(
        ref Vector2 position, int angle, OracleObjectVelocity velocity, EnemyAdjacentWallProbe walls, int statusSpeed)
    {
        // velocity comes from B, but hFF8D's thresholds read Enemy.speed.
        // Knockback can supply a different velocity without changing that byte.
        bool moved = false;

        int yWalls = walls.Bitset & 0x0c;
        if (yWalls == 0)
        {
            moved |= ApplySpeedComponent(ref position.Y, velocity.YFixed, statusSpeed);
        }
        else if (yWalls != 0x0c)
        {
            bool firstProbeBlocked = (yWalls & 0x08) != 0;
            int testedAngle = firstProbeBlocked ? angle : angle ^ ObjectAngle.HalfTurn;
            if (testedAngle < 0x11)
            {
                ApplyComponent(ref position.X, firstProbeBlocked ? 0x60 : -0x60);
                moved |= statusSpeed < 0x32;
            }
        }

        int xWalls = walls.Bitset & 0x03;
        if (xWalls == 0)
        {
            moved |= ApplySpeedComponent(ref position.X, velocity.XFixed, statusSpeed);
        }
        else if (xWalls != 0x03)
        {
            bool lastProbeBlocked = (xWalls & 0x01) != 0;
            int testedAngle =
                ((lastProbeBlocked ? angle - 0x10 : angle) + 0x08) & ObjectAngle.Mask;
            if (testedAngle < 0x11)
            {
                ApplyComponent(ref position.Y, lastProbeBlocked ? -0x60 : 0x60);
                moved |= statusSpeed < 0x32;
            }
        }

        return moved;
    }

    private static bool ApplySpeedComponent(ref float position, int component, int speed)
    {
        int before = Mathf.FloorToInt(position);
        ApplyComponent(ref position, component);
        // @applySpeedComponent tests the change to the high byte first, then
        // the unsigned LOW byte of the velocity against $20/$60. The sign of
        // a fractional component therefore matters even without a pixel carry.
        return ((Mathf.FloorToInt(position) - before) & 0xff) != 0 ||
            (component & 0xff) >= (speed < 0x32 ? 0x20 : 0x60);
    }

    private static void ApplyComponent(ref float position, int component)
    {
        position = ((Mathf.FloorToInt(position * 256) + component) & 0xffff) / 256.0f;
    }

    // ecom_updateMovingPlatform uses ecom_applyGivenVelocity's shared
    // side-view adjacent wall probes, with the half-pixel SPEED_80.
    internal static Vector2 ApplyConveyor(EnemyCharacter entity, OracleRoomData room, Vector2 position, int angle)
    {
        var walls = EnemyAdjacentWallResolver.Shared.Probe(position, angle,
            point => IsAdjacentWallCollision(room, point, allowHoles: true));
        ApplyGivenAdjacentWalls(ref position, angle,
            entity.MovementVelocity(ObjectSpeed.Speed80, angle), walls, ObjectSpeed.Speed80);
        return position;
    }

    private static bool IsAdjacentWallCollision(
        OracleRoomData room, Vector2I point,
        bool allowHoles)
    {
        if (point.X < 0 || point.X >= room.Width ||
            point.Y < 0 || point.Y >= room.Height ||
            room.IsSolidForEnemyMovement(
                point,
                holesAreWalls: !allowHoles))
        {
            return true;
        }
        return false;
    }
}
