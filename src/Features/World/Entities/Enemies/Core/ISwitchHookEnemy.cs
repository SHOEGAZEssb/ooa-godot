
namespace Oracles;

/// <summary>The weapon controls position during exchange. Enemy dispatch owns the swap and release substates.</summary>
internal interface ISwitchHookEnemy
{
    bool SwitchHookHeld { get; }
    Vector2 SwitchHookPosition { get; }
    void BeginSwitchHook(Vector2 linkPosition);
    /// <summary>Copies only the high X, Y and Z bytes so the target retains its subpixels.</summary>
    void CopySwitchHookPosition(Vector2 position, int zHigh);
    void SwapSwitchHook();
    void ReleaseSwitchHook();
}
