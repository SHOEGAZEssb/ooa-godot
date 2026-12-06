namespace Oracles;

internal static class DekuScrubAnimation
{
    internal static bool Advance(NpcCharacter scrub, Player player, bool shown, Action<int> setAnimation)
    {
        scrub.AnimateAsNpcOneUpdate(player);
        Vector2 delta = OracleObjectMath.ToPixelPosition(player.Position) - OracleObjectMath.ToPixelPosition(scrub.Position);
        bool close = Math.Abs(delta.X) + Math.Abs(delta.Y) < 0x20;
        if (shown != close) setAnimation(close ? 1 : 3);
        return close;
    }
}
