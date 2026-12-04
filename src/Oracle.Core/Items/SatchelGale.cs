namespace Oracle.Core;

public enum GaleSeedPhase : byte { Inactive, Falling, Tornado, HoldingLink, LiftingLink, ChoosingDestination }

/// <summary>Ordinary satchel drop and the resulting native tornado motion.</summary>
public sealed class SatchelGale
{
    private readonly byte _gravity;
    private short _verticalSpeed;
    private int _remaining;

    public WalkingPosition Position { get; private set; }
    public short Z { get; private set; } = -0x800;
    public GaleSeedPhase Phase { get; private set; } = GaleSeedPhase.Falling;
    public bool CarriesLink => Phase >= GaleSeedPhase.HoldingLink;

    internal SatchelGale(WalkingPosition position, EmberSeedRules rules)
        => (Position, _gravity, _verticalSpeed) = (position, rules.Gravity, rules.LaunchVerticalSpeed);

    internal void Tick(WalkingPosition link, bool canCatch)
    {
        switch (Phase)
        {
            case GaleSeedPhase.Falling:
                (Z, _verticalSpeed) = ObjectElevation.Advance(Z, _verticalSpeed, _gravity);
                if (Z == 0)
                {
                    Phase = GaleSeedPhase.Tornado;
                    _remaining = 180;
                }
                break;
            case GaleSeedPhase.Tornado:
                if (canCatch && ContactGeometry.Overlaps(Position, link, 8, 8))
                {
                    Position = link;
                    Phase = GaleSeedPhase.HoldingLink;
                    _remaining = 60;
                }
                else if (--_remaining == 0)
                    Phase = GaleSeedPhase.Inactive;
                break;
            case GaleSeedPhase.HoldingLink:
                if (--_remaining != 0)
                    break;
                Phase = GaleSeedPhase.LiftingLink;
                goto case GaleSeedPhase.LiftingLink;
            case GaleSeedPhase.LiftingLink:
                if (Z == short.MinValue)
                    Phase = GaleSeedPhase.ChoosingDestination;
                else
                    Z -= 0x200;
                break;
        }
    }
}
