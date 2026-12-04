namespace Oracle.Core;

/// <summary>Original worn-ring overrides on supported collisions.</summary>
internal static class RingContactEffects
{
    internal const byte GreenLuck = 0x1a;

    internal static LinkHit BladeTrap(LinkHit hit, byte? active)
        // The native collision effect shifts signed damage and leaves recoil unchanged.
        => active == GreenLuck ? hit with { RawDamage = unchecked((byte)((sbyte)hit.RawDamage >> 1)) } : hit;
}
