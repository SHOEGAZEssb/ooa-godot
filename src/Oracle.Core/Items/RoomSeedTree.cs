namespace Oracle.Core;

public enum TreeSeedPhase : byte { Gone = 0, Hanging = 1, Falling = 3, Collecting = 4 }

/// <summary>One native seed item part, independently of the tree and its room.</summary>
public sealed class TreeSeed
{
    private const byte Radius = 3;
    private bool _struck;
    private byte _angle;
    private short _verticalSpeed;
    public WalkingPosition Position { get; private set; }
    public short Z { get; private set; }
    public TreeSeedPhase Phase { get; private set; } = TreeSeedPhase.Hanging;
    internal int Slot { get; }

    internal TreeSeed(WalkingPosition position, int slot) => (Position, Slot) = (position, slot);

    internal void Strike(SwordBlade blade, bool hasSatchel)
    {
        if (Phase == TreeSeedPhase.Hanging && hasSatchel && blade.HitsActor(Position, Radius, Radius))
            _struck = true;
    }

    internal bool Tick(ActorMotion motion, WalkingPosition link, bool canCollect)
    {
        if (Phase == TreeSeedPhase.Hanging && _struck)
        {
            Phase = TreeSeedPhase.Falling;
            _verticalSpeed = -0x140;
            _angle = ContactGeometry.AngleToward(Position, link, motion.ContactAngles);
            return false;
        }
        if (Phase == TreeSeedPhase.Falling)
        {
            if (canCollect && ContactGeometry.Overlaps(Position, link, Radius + 6, Radius + 6) &&
                ContactGeometry.OverlapsHeight(0, Z >> 8))
            {
                Phase = TreeSeedPhase.Collecting;
                return false;
            }
            Position = motion.Step(Position, _angle, speed: 5);
            (Z, _verticalSpeed) = ObjectElevation.Advance(Z, _verticalSpeed, 0x20);
            if (Z == 0 && _verticalSpeed > 0)
            {
                if (_verticalSpeed < 0x100)
                    Phase = TreeSeedPhase.Collecting;
                else
                    _verticalSpeed = (short)(-_verticalSpeed >> 1);
            }
            return false;
        }
        if (Phase != TreeSeedPhase.Collecting)
            return false;
        Phase = TreeSeedPhase.Gone;
        return true;
    }
}

/// <summary>A room's seed tree uses the same part slots as other fruit, items, and projectiles.</summary>
internal sealed class RoomSeedTree(byte refillIndex, TreeSeed[] fruit, RoomPartSlots slots)
{
    internal byte RefillIndex { get; } = refillIndex;
    internal IReadOnlyList<TreeSeed> Fruit { get; } = fruit;
    internal bool PickedLastUpdate { get; private set; }

    internal int Tick(ActorMotion motion, WalkingPosition link, bool canCollect)
    {
        var picked = 0;
        foreach (var seed in fruit)
            if (seed.Tick(motion, link, canCollect))
            {
                slots.Release(seed.Slot);
                picked++;
            }
        PickedLastUpdate = picked != 0;
        return picked;
    }

    internal void Clear()
    {
        foreach (var seed in fruit)
            if (seed.Phase != TreeSeedPhase.Gone)
                slots.Release(seed.Slot);
    }
}
