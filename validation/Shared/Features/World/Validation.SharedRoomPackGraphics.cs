namespace Oracles;

public sealed partial class ValidationRoot
{
    private void ValidateSharedRoomPackGraphics()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, CheckRoomPackGraphics);
    }

    private static void CheckRoomPackGraphics(FrontendValidationRoot root, bool batched)
    {
        var session = root._gameplaySession!;
        var rooms = session.Rooms;
        var save = rooms.SaveData;
        bool ages = save.Game == OracleGame.Ages;
        int source = ages ? 0x38 : 0xb6, destination = ages ? 0x39 : 0xc6;
        var input = ages ? Vector2.Right : Vector2.Down;
        if (ages)
        {
            save.SetMakuTreeState(3);
            save.SetGlobalFlag(GlobalFlag.IntroDone);
            save.SetGlobalFlag(AgesGlobalFlag.MakuTreeDisappeared);
            save.SetGlobalFlag(AgesGlobalFlag.RalphEnteredPortal, false);
            root.LoadDebugRoom(0, source);
        }
        else
        {
            save.SetGlobalFlag(GlobalFlag.IntroDone);
            save.SetGlobalFlag(SeasonsGlobalFlag.SeasonAlwaysSpring, false);
            save.SetGlobalFlag(SeasonsGlobalFlag.ImpaAskedToSaveZelda);
            root._seasonsGameplay!.LoadRoom(source, 2);
            // Fixture only: clean Seasons ROM hRng1/hRng2 before Horon's
            // checkRoomPack draw at game update 8839, yielding autumn.
            var random = session.Entities.Random;
            random.RestoreState(random.CaptureState() with { Rng1 = 0x5d, Rng2 = 0xac });
        }
        save.SetGlobalFlag(ages ? 0x16 : 0x2f, false); // native banner suppression
        root._scene.Player.WarpTo(ages ? new(150, 48) : new(76, 115));
        var fixture = new ApplicationValidationFixture(root);
        for (int i = 0; i < 16 && !session.Transitions.IsTransitioning; i++)
            fixture.Step(1, input, batched: batched);
        FailIf(!session.Transitions.RoomPackTransitionActive,
            $"{save.Game}: fixture did not cross the room pack boundary through ordinary movement.");
        for (int i = 0; i < 40 && rooms.CurrentRoom.Id != destination; i++)
            fixture.Step(1, input, batched: batched);
        FailIf(rooms.CurrentRoom.Id != destination || session.ObjectPassSuspended,
            $"{save.Game}: destination interactions ran before the loader returned.");
        FailIf(!ages && rooms.RuntimeState.ReadField("wRoomStateModifier") != 2,
            "The staged Horon approach must select the ROM's autumn actor set.");
        fixture.Step(1, input, batched: batched);
        byte playtime = save.ReadField("wPlaytimeCounter");
        Vector2 position = root._scene.Player.PrecisePosition;
        // Independently traced clean ROM cutscene00 first destination updates:
        // Ages $39 (17607), Seasons $c6 (8872) each has four cold graphics requests.
        int waits = 0;
        for (; waits < 8 && session.ObjectPassSuspended; waits++)
        {
            fixture.Step(1, input, batched: batched);
            FailIf(save.ReadField("wPlaytimeCounter") != playtime ||
                root._scene.Player.PrecisePosition != position,
                $"{save.Game}: a VBlank continuation dispatched new game input or Link movement.");
        }
        FailIf(waits != 4 || session.ObjectPassSuspended,
            $"{save.Game}: destination object pass yielded {waits} times; native cold request count is 4.");
        fixture.Step(1, Vector2.Zero, batched: batched);
        FailIf(save.ReadField("wPlaytimeCounter") != unchecked((byte)(playtime + 1)),
            $"{save.Game}: the main thread did not resume after the last graphics transfer.");
    }
}
