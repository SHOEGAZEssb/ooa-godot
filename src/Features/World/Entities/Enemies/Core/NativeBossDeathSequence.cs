namespace Oracles;

// commonBossCode.s:enemyBoss_dead. The actual death-owning native slot ticks
// the shared wait, flicker, and allocation retry; species own linked retirement.
internal static class NativeBossDeathSequence
{
    internal static int Advance(ref bool started, int counter, Action disableLink,
        Action playDeathSound, Action flicker, Func<bool> trySpawnExplosion, Action complete)
    {
        if (!started)
        {
            started = true;
            counter = 120;
            disableLink();
            playDeathSound();
        }
        if (--counter != 0)
        {
            flicker();
            return counter;
        }
        if (!trySpawnExplosion()) return 1;
        complete();
        return 1;
    }
}
