namespace Oracles;

// both encounters enter Enemy.state $02 via the same reserved ITEM_BRACELET slot.
internal abstract partial class CarryableBossCharacter : EnemyCharacter
{
    internal int State { get; private protected set; }
    internal int Substate { get; private protected set; }
    private int _z;
    internal int ZFixed => _z;
    protected override Vector2 AnimationDrawOffset => base.AnimationDrawOffset + Vector2.Down * (_z >> 8);

    private protected bool UpdateHeight(ref int speedZ, int gravity)
    {
        int previousHeight = _z >> 8;
        bool landed = OracleObjectMath.UpdateSpeedZ(ref _z, ref speedZ, gravity);
        // Godot caches the draw offset even when the animation holds its pose.
        if ((_z >> 8) != previousHeight) QueueRedraw();
        return landed;
    }

    internal abstract bool Grabbable { get; }
    internal abstract int Weight { get; }
    internal virtual bool OrdinaryDeath => false;
    internal virtual void AcceptedSwordHit(Vector2 origin, EnemyKnockbackStrength strength) { }
    internal abstract void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns, Action publish, Action drop);
    internal void BeginGrab() { State = 2; Substate = 0; }
    internal virtual void Release(int angle) => Substate = 2;
    internal void Land() => Substate = 3;
    internal void CopyHeld(Vector2 xy, int z)
    {
        Position = xy.Floor() + Position - Position.Floor();
        _z = (z << 8) | (_z & 255);
        QueueRedraw();
    }
}

internal sealed record BossBraceletData(BraceletGrabGeometry Grab, BraceletWeightDatabase Weights,
    BraceletDatabaseRecord Bracelet, BombRecord Bomb)
{
    internal BossBraceletData(string root) : this(new(root), new(root), new BraceletDatabase(root).Data, new BombDatabase(root).Data) { }
}
