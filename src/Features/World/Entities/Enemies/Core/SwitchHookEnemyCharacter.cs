namespace Oracles;

/// <summary>Common state-$03 exchange for enemies using the native recoil and high-byte copy rules.</summary>
public abstract partial class SwitchHookEnemyCharacter : EnemyCharacter, ISwitchHookEnemy
{
    internal int SwitchHookSubstate { get; private protected set; }
    private protected abstract bool HookStateActive { get; }
    private protected abstract int HookZFixed { get; set; }
    private protected abstract void EnterSwitchHookState();
    private protected virtual bool RetainsSwitchHook => !DiedInHazard;
    private protected virtual void ClearSwitchHookStun() { }

    public bool SwitchHookHeld => GodotObject.IsInstanceValid(this) && !IsDead &&
        RetainsSwitchHook && HookStateActive && SwitchHookSubstate < 3;
    public Vector2 SwitchHookPosition => Position;

    public virtual void BeginSwitchHook(Vector2 linkPosition)
    {
        // collisionEffect2e clears recoil and enters the common state/substate.
        KnockbackCounter = 0;
        ClearSwitchHookStun();
        KnockbackAngle = OracleObjectMovement.Shared.RelativeAngle(Position.Floor(), linkPosition.Floor()) ^ ObjectAngle.HalfTurn;
        EnterSwitchHookState();
        SwitchHookSubstate = 0;
    }

    public void CopySwitchHookPosition(Vector2 position, int zHigh)
    {
        // The item copies only the high bytes; the enemy retains its fractions.
        Position = OracleObjectMath.CopyPositionHighRetainingFraction(position, Position);
        HookZFixed = (zHigh << 8) | (HookZFixed & 0xff);
        QueueRedraw();
    }

    // ecom_incSubstate, then ecom_fallToGroundAndSetState with the actor's recovery.
    private protected bool AdvanceHookLanding(ref int speedZ, int gravity = 0x20)
    {
        if (SwitchHookSubstate == 0) SwitchHookSubstate = 1;
        if (SwitchHookSubstate != 3) return false;
        int z = HookZFixed;
        bool landed = OracleObjectMath.UpdateSpeedZ(ref z, ref speedZ, gravity);
        HookZFixed = z;
        return landed;
    }

    public void SwapSwitchHook() => SwitchHookSubstate = 2;
    public void ReleaseSwitchHook()
    {
        if (SwitchHookHeld) SwitchHookSubstate = 3;
    }
}
