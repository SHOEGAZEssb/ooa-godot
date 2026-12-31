
namespace Oracles;

/// <summary>Original 8.8 enemy Z position and speed integration with a fixed gravity.</summary>
internal sealed class EnemyVerticalMotion(Node2D entity, int gravity)
{
    private int _zFixed;
    private int _speedZ;

    public int ZFixed
    {
        get => _zFixed;
        set => _zFixed = value;
    }

    public int SpeedZ
    {
        get => _speedZ;
        set => _speedZ = value;
    }

    public bool Update()
    {
        bool landed = OracleObjectMath.UpdateSpeedZ(
            ref _zFixed, ref _speedZ, gravity);
        // objectUpdateSpeedZ_paramC clamps Z, but retains the actual
        // impact velocity until the next handler replaces it.
        entity.QueueRedraw();
        return landed;
    }
}
