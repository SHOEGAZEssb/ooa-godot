namespace Oracles;

public sealed partial class ValidationRoot
{
    private void ValidateSharedMountedPackArrivalRom()
    {
        foreach (var game in new[] { OracleGame.Seasons, OracleGame.Ages })
            WithGameplayCheckpoint(game, CheckMountedPackArrival);
    }

    private static void CheckMountedPackArrival(FrontendValidationRoot root, bool batched)
    {
        var session = root._gameplaySession!;
        var rooms = session.Rooms;
        var memory = rooms.RuntimeState;
        var player = root._scene.Player;
        var game = rooms.SaveData.Game;
        bool ages = game == OracleGame.Ages;
        int source = ages ? 0x38 : 0x5c;
        if (ages)
        {
            rooms.SaveData.SetMakuTreeState(3);
            rooms.SaveData.SetGlobalFlag(AgesGlobalFlag.MakuTreeDisappeared);
            rooms.SaveData.SetGlobalFlag(AgesGlobalFlag.MakuTreeSaved);
            root.LoadDebugRoom(0, source);
        }
        else root._seasonsGameplay!.LoadRoom(source, 0);
        // stage Moosh near the east edge, with distinct Link and D1 low bytes.
        var start = new Vector2(151.5f, (ages ? 48 : 72) + 0.25f);
        player.WarpTo(new(151, start.Y - 16.25f));
        player.Inventory.AssignAnimalCompanion(0x0d);
        session.Entities.Spawn(new MooshCompanionSpawn(start, 1, 0, source, Riding: true));
        CompanionRuntimeState.BeginAnimalRide(memory, rooms.SaveData, 0x0d, start, 1);
        var app = new ApplicationValidationFixture(root);
        for (int i = 0; i < 32 && !session.Transitions.IsTransitioning; i++) app.Step(1, Vector2.Right);
        var edge = CompanionRuntimeState.Read(memory).Position;
        FailIf(!session.Transitions.RoomPackTransitionActive || edge != new Vector2(154.5f, start.Y),
            $"{game} failed mounted pack approach at {edge}, room {rooms.CurrentRoom.Id:x2}, mode {memory.ReadField("wScrollMode")}, blocked {memory.ReadField("wDisableScreenTransitions")}, phase {session.Transitions.PhaseName}.");

        // bank1.func_4493 enters with screenTransitionState2's clamped xh=$9a.
        var rom = new LinkCollisionRom(bankedStack: true, game: game);
        rom[ages ? 0xcc2c : 0xcc48] = 0xd1;
        rom[0xcd02] = 1; rom[0xd100] = 3; rom[0xd101] = 0x0d; rom[0xd108] = 1;
        rom.Word(0xd10a, (int)(start.Y * 256)); rom.Word(0xd10c, 0x9a80);
        rom.Call(ages ? 0x4493 : 0x4464, bank: 1);
        app.Step(31, Vector2.Zero, batched: batched);
        FailIf(rooms.CurrentRoom.Id != source, $"{game} mounted pack fade replaced the source early.");
        app.Step(1, Vector2.Zero);
        var arrival = CompanionRuntimeState.Read(memory);
        FailIf(rooms.CurrentRoom.Id != source + 1 || arrival.XFixed != rom.Word(0xd10c) ||
            arrival.YFixed != rom.Word(0xd10a) || rooms.SaveData.LastAnimalMountY != rom[0xc638] ||
            rooms.SaveData.LastAnimalMountX != rom[0xc639],
            $"{game} mounted pack arrival {arrival.Position} vs ROM {rom.Word(0xd10c)/256f},{rom.Word(0xd10a)/256f}.");
        app.Step(1, Vector2.Zero);
        FailIf(CompanionRuntimeState.Read(memory).Position != arrival.Position,
            $"{game} mounted position changed during destination fade.");
    }
}
