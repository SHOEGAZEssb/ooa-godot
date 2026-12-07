
namespace Oracles;

public abstract partial class EnemyCharacter
{
    private OracleRuntimeState? _movementMemory;

    internal void BindMovementMemory(OracleRuntimeState memory) => _movementMemory = memory;

    // ecom_setZAboveScreen writes zh only. On byte overflow it discards the camera offset.
    protected int ZAboveScreen(int cameraY, int clearance, int zFixed = 0)
    {
        int offset = (-(OracleObjectPosition.HighByte(Position.Y) + clearance)) & 0xff;
        int height = (cameraY & 0xff) + offset;
        if (height > 0xff) height = offset;
        if (height < 0x80) height = 0x80;
        return ((height - 0x100) << 8) | (zFixed & 0xff);
    }

    protected byte ReadMovementWramByte(int address) =>
        (_movementMemory ?? throw new System.InvalidOperationException(
            $"Native enemy read ${address:x4} requires the room's shared WRAM owner.")).ReadWramByte(address);

    // Executed getPositionOffsetForVelocity, distinct from pure geometry and
    // presentation lookups. Standalone character fixtures have no room WRAM.
    internal OracleObjectVelocity MovementVelocity(int speed, int angle) =>
        NativeObjectMovement.Velocity(_movementMemory, speed, angle);

    internal Vector2I MovementCircleArcOffset(int distance, int angle) =>
        NativeObjectMovement.CircleArcOffset(_movementMemory, distance, angle);

    protected Vector2 MovementDelta(int speed, int angle)
    {
        OracleObjectVelocity velocity = MovementVelocity(speed, angle);
        return new(velocity.XFixed / 256.0f, velocity.YFixed / 256.0f);
    }

    internal OracleObjectPosition ApplyMovementSpeed(OracleObjectPosition position, int speed, int angle)
    {
        OracleObjectVelocity velocity = MovementVelocity(speed, angle);
        return position.Add(velocity.YFixed, velocity.XFixed);
    }

    protected Vector2 ApplyMovementSpeed(ref Vector2 precisePosition, int speed, int angle)
    {
        OracleObjectPosition position = ApplyMovementSpeed(
            OracleObjectPosition.FromPixels(precisePosition), speed, angle);
        precisePosition = position.PrecisePosition;
        return position.PixelPosition;
    }
}
