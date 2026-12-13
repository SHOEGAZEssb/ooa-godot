
namespace Oracles;

/// <summary>
/// ecom_updateAngleToScentSeed refreshes aim every 16 attraction updates from the species' wrapping var3d
/// counter.
/// </summary>
internal sealed class ScentSeedAttraction
{
    private readonly ScentSeedAttractionBehaviorProfile _behavior =
        CommonEnemyBehavior.Shared.ScentSeedAttraction;
    private int _counter;

    internal int Counter => _counter;

    internal void Initialize(int counter) => _counter = counter & 0xff;

    internal int UpdateAngle(
        Vector2 enemyPosition,
        Vector2 scentPosition,
        int currentAngle,
        bool cardinal)
    {
        _counter = (_counter - 1) & 0xff;
        int angle = currentAngle;
        if ((_counter & _behavior.AngleRefreshMask) == 0)
        {
            angle = OracleObjectMovement.Shared.RelativeAngle(
                enemyPosition, scentPosition);
        }
        return cardinal
            ? (angle + _behavior.CardinalRounding) &
                _behavior.CardinalMask
            : angle;
    }
}
