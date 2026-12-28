namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedMapFirstInputRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                bool ages = game == OracleGame.Ages;
                if (ages) root.LoadDebugRoom(0, 0x33);
                else root._seasonsGameplay!.DebugTravel(0, 0x97);
                var session = root._gameplaySession!;
                var world = session.Entities;
                world.Clear(); root._scene.Dialogue.Close();
                var player = root._scene.Player;
                player.WarpTo(new(80, 72));
                var native = new MenuRom(session.Rooms.SaveData, session.Rooms.CurrentRoom);
                var app = new ApplicationValidationFixture(root);
                int step = 0;
                void Step(int key, string? action = null)
                {
                    app.StepLogicalUpdates(1, Vector2.Zero, action is null ? [] : [action], action is null ? [] : [action], batched,
                        () => { if (step++ != 0) native.AdvancePalette(); native.Update(key, key, world.FrameCounter); });
                }
                Step(4, "map");
                for (int visit = 0; visit < 40 && !(native[0xcbcc] == 1 && native[0xc4ab] != 0 && native[0xc2ff] <= 3); visit++) Step(0);
                FailIf(native[0xcbcc] != 1 || native[0xc4ab] == 0 || native[0xc2ff] > 3 ||
                    root._menuLifecycle.CurrentPhase != Phase.OpeningFadeIn,
                    $"{game}: map must be on the last fade-in visit before first input.");
                Step(2, "item");
                FailIf(native[0xcbcc] != 2 || root._menuLifecycle.CurrentPhase != Phase.ClosingFadeOut,
                    $"{game}: B on the terminal opening palette visit must start closing the map (native state={native[0xcbcc]}, clone={root._menuLifecycle.CurrentPhase}).");
            });
    }
}
