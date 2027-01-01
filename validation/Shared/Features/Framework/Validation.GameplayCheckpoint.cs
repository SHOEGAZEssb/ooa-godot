namespace Oracles;

public sealed partial class ValidationRoot
{
    // A check without a schedule parameter runs once. Its boot path is the
    // same checkpoint exercised by the separate split/batched entry fixtures.
    private void WithGameplayCheckpoint(OracleGame game, Action<FrontendValidationRoot> check) =>
        RunGameplayCheckpoint(game, check, batched: false, waitForReveal: true);

    private void WithGameplayCheckpoint(OracleGame game, Action<FrontendValidationRoot, bool> check, bool waitForReveal = true)
    {
        foreach (bool batched in new[] { false, true })
            RunGameplayCheckpoint(game, root => check(root, batched), batched, waitForReveal);
    }

    private void RunGameplayCheckpoint(OracleGame game, Action<FrontendValidationRoot> check, bool batched, bool waitForReveal)
    {
        var root = new FrontendValidationRoot();
        AddChild(root);
        try
        {
            EnterGameplayCheckpoint(root, game, batched, waitForReveal);
            check(root);
        }
        finally { root.Free(); }
    }

    private static void EnterGameplayCheckpoint(FrontendValidationRoot root, OracleGame game, bool batched, bool waitForReveal = true)
    {
        var save = OracleSaveData.CreateStandardGame(game);
        save.SetLinkName("LINK"); save.SetGlobalFlag(0x21); save.SetGlobalFlag(0x0a);
        save.SetDeathRespawnPoint(0,game == OracleGame.Ages ? 0x45 : 0xb6,3,2,0x48,0x78);
        if (game == OracleGame.Ages)
        {
            root.Initialize(save);
            root.Step(241,batched); root.Step(1,batched,"inventory"); root.Step(9,batched);
            root.Step(1,batched,"inventory"); root.Step(32,batched);
            root.Step(1,batched,"inventory"); root.Step(1,batched);
            root.Step(1,batched,"inventory"); root.Step(32,batched);
            root.CompleteSavedGameLoading(batched);
        }
        else
        {
            save.SetRoomFlag(0,0xb6,0x50);
            var selector = root.InitializeGameSelect(); root.SeedFileSlot(0,save);
            selector.RequestPointerSelection(game,true); root.Step(1,batched); root.OpenFileSelectFromBoot(batched);
            root.Step(1,batched,"attack"); root.Step(1,batched); root.Step(1,batched,"attack"); root.Step(32,batched);
        }
        if (waitForReveal) root.CompleteCheckpointReveal(batched);
    }
}
