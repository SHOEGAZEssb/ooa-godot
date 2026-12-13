
namespace Oracles;

internal static class MainThreadClock
{
    /// <summary>Publishes the low playtime byte before runGameLogic, including menus and cutscenes.</summary>
    internal static void Advance(OracleSaveData save, OracleRuntimeState state)
    {
        if (save.Game != state.Game)
            throw new ArgumentException("The main-thread clock requires the active game's save and runtime state.");
        save.AdvancePlaytime();
        state.FrameCounter = save.ReadField("wPlaytimeCounter");
    }
}
