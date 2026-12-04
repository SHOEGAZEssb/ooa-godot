namespace Oracle.Core;

public enum OracleBombStage : byte { Ground = 1, Airborne = 2, Burst = 0xff }

/// <summary>One virtual Oracle inventory bomb held or dropped onto ordinary dry ground.</summary>
public sealed class OracleBomb
{
    internal const int BurstUpdate = 116;
    internal const int EndUpdate = 151;
    internal const int HoistUpdates = 10;
    private readonly OracleBombRules _rules;
    private short _verticalSpeed;
    public int Update { get; private set; } = 1;
    public WalkingPosition Position { get; private set; }
    public short Z { get; private set; }
    public bool Held { get; private set; } = true;
    public OracleBombStage Stage { get; private set; } = OracleBombStage.Airborne;

    private bool _hitLink;
    internal bool Bounced { get; private set; }

    internal BombBlast? Blast => Stage == OracleBombStage.Burst &&
        _rules.RadiusAt(Update - BurstUpdate) is > 0 and var radius ? new(Position, Z, radius) : null;

    internal void TryHitLink(WalkingPosition position, short elevation, LinkVitality link)
    {
        if (_hitLink || Update <= BurstUpdate || !link.CanBeHit || Blast is not { } blast ||
            !blast.Overlaps(position, elevation, radiusY: 6, radiusX: 6))
            return;

        _hitLink = true;
        link.ApplyBombRecoil(ContactGeometry.AngleToward(Position, position, _rules.ContactAngles));
    }

    internal OracleBomb(WalkingPosition position, int facing, OracleBombRules rules)
    {
        _rules = rules;
        Follow(position, facing);
    }

    internal void Follow(WalkingPosition position, int facing, int walkFrame = 0)
    {
        if (!Held)
            return;
        Position = position;
        Z = (short)((Update < 5 ? -8 : Update < 9 ? -6 : BraceletAction.CarryHeight(facing, walkFrame)) << 8);
    }

    internal void Drop(int facing)
    {
        Position = _rules.Release(Position, facing);
        Held = false;
        _verticalSpeed = 0;
    }

    internal bool Advance(WalkingPosition link, int facing, int walkFrame)
    {
        Bounced = false;
        Update++;
        if (Update >= EndUpdate)
            return false;
        if (Update == BurstUpdate)
        {
            Held = false;
            Stage = OracleBombStage.Burst;
        }
        else if (Held)
            Follow(link, facing, walkFrame);
        else if (Stage == OracleBombStage.Airborne)
            TickBounce();
        return true;
    }

    private void TickBounce()
    {
        var (z, speed, settled) = ObjectElevation.Bounce(Z, _verticalSpeed, _rules.Gravity);
        (Z, _verticalSpeed) = (z, speed);
        Bounced = z == 0;
        if (settled)
            Stage = OracleBombStage.Ground;
    }
}
