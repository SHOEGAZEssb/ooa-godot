namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedMountedPackArrivalRom()
    {
        foreach (var game in new[] { OracleGame.Seasons, OracleGame.Ages })
        foreach (var direction in new[] { ObjectDirection.Right, ObjectDirection.Left, ObjectDirection.Down })
            WithGameplayCheckpoint(game, (root, batched) => CheckMountedPackArrival(root, batched, direction));
    }

    private static void CheckMountedPackArrival(FrontendValidationRoot root, bool batched, int direction)
    {
        var session = root._gameplaySession!;
        var rooms = session.Rooms;
        var memory = rooms.RuntimeState;
        var player = root._scene.Player;
        var game = rooms.SaveData.Game;
        bool ages = game == OracleGame.Ages;
        int west = ages ? 0x38 : 0x5c;
        float y = ages ? 48.25f : 72.25f;
        var (source, destination, input, boundary) = direction switch
        {
            ObjectDirection.Right => (west, west + 1, Vector2.Right, new Vector2(154.5f, y)),
            ObjectDirection.Left => (west + 1, west, Vector2.Left, new Vector2(6.5f, y)),
            ObjectDirection.Down => (ages ? 0x28 : 0x6c, ages ? 0x38 : 0x7c, Vector2.Down,
                new Vector2(ages ? 72.5f : 56.5f, 121.25f)),
            _ => throw new ArgumentOutOfRangeException(nameof(direction))
        };
        if (ages)
        {
            rooms.SaveData.SetMakuTreeState(3);
            rooms.SaveData.SetGlobalFlag(AgesGlobalFlag.MakuTreeDisappeared);
            rooms.SaveData.SetGlobalFlag(AgesGlobalFlag.MakuTreeSaved);
            root.LoadDebugRoom(0, source);
            // fixture only. The Maku Tree's north approach is solid and its south exit is a warp.
            if (direction == ObjectDirection.Down)
                rooms.CurrentRoom.SetPositionTileAndCollision(boundary, 0x3a, 0, 0);
        }
        else root._seasonsGameplay!.LoadRoom(source, 0);
        var app = new ApplicationValidationFixture(root);
        // let the Sunken City arrival script sample an on-foot entry before staging Moosh.
        if (!ages && source == 0x5d) app.Step(1, Vector2.Zero);
        var start = boundary - input * 3;
        player.WarpTo(new((int)start.X + 0.125f, (int)start.Y - 16 + 0.25f));
        player.Inventory.AssignAnimalCompanion(SpecialObjectId.Moosh);
        session.Entities.Spawn(new MooshCompanionSpawn(start, direction, 0, source, Riding: true));
        CompanionRuntimeState.BeginAnimalRide(memory, rooms.SaveData, SpecialObjectId.Moosh, start, direction);
        LinkNativeAnimationDatabase.For(rooms.AssetRoot).Set(memory, 0x18);
        memory.SetWramByte(0xd020, 0x7c);
        if (direction == ObjectDirection.Left)
        {
            // stage the keep's state $08 request on a rider in both games.
            var rider = new BraceletRom(rooms.CurrentRoom, start, direction, 0xff, game: game);
            rider.LoadSave(rooms.SaveData);
            rider[0xcc2c] = 0xd1; rider[0xd001] = 9;
            rider[0xd100] = 3; rider[0xd101] = SpecialObjectId.Moosh; rider[0xd104] = AnimalCompanionState.Riding;
            rider[0xd108] = (byte)direction;
            rider.Word(0xd10a, (int)(start.Y * 256)); rider.Word(0xd10c, (int)(start.X * 256));
            rider[0xd126] = rider[0xd127] = 6;
            app.Step(1, Vector2.Zero);
            rider.UpdateLinkItems(1, 0);
            player.RequestNativeState08Control(session);
            rider[0xcc4f] = 8;
            app.Step(1, input);
            rider.UpdateLinkItems(2, 0x20);
            FailIf(player.CutsceneControlled || rider[0xcc4f] != 8 || memory.ReadField("wLinkForceState") != rider[0xcc4f] ||
                CompanionRuntimeState.Read(memory).XFixed != rider.Word(0xd10c),
                $"{game} mounted state $08 request interrupted westward motion {CompanionRuntimeState.Read(memory).Position}/{rider.Word(0xd10c)/256f}.");
        }
        for (int i = 0; i < 32 && !session.Transitions.IsTransitioning; i++) app.Step(1, input);
        var edge = CompanionRuntimeState.Read(memory).Position;
        FailIf(!session.Transitions.RoomPackTransitionActive || edge != boundary,
            $"{game} failed mounted pack approach at {edge}, room {rooms.CurrentRoom.Id:x2}, mode {memory.ReadField("wScrollMode")}, blocked {memory.ReadField("wDisableScreenTransitions")}, phase {session.Transitions.PhaseName}.");

        // bank1.func_4493 enters with screenTransitionState2's clamped high byte.
        var rom = new LinkCollisionRom(bankedStack: true, game: game);
        int linkIndex = ages ? 0xcc2c : 0xcc48;
        rom[linkIndex] = 0xd1;
        rom[0xcd02] = (byte)direction; rom[0xd100] = 3; rom[0xd101] = SpecialObjectId.Moosh; rom[0xd108] = (byte)direction;
        rom.Word(0xd10a, (int)(boundary.Y * 256)); rom.Word(0xd10c, (int)(boundary.X * 256));
        Vector2 linkBefore = player.PrecisePosition;
        rom.Word(0xd00a, (int)(linkBefore.Y * 256)); rom.Word(0xd00c, (int)(linkBefore.X * 256));
        rom.Call(ages ? 0x4493 : 0x4464, bank: 1);
        // cutscene05 sets both packed fields from w1Link, not the adjusted
        // companion (setEnteredWarpPosition calls getShortPositionFromDE).
        rom.Call(ages ? 0x5c82 : 0x5a6f, bank: 1);
        byte packed = rom[memory.FieldAddress("wEnteredWarpPosition")];
        app.Step(31, Vector2.Zero, batched: batched);
        FailIf(rooms.CurrentRoom.Id != source, $"{game} mounted pack fade replaced the source early.");
        app.Step(1, Vector2.Zero);
        var arrival = CompanionRuntimeState.Read(memory);
        FailIf(player.PrecisePosition != new Vector2(rom.Word(0xd00c), rom.Word(0xd00a)) / 256 ||
            memory.ReadField("wWarpDestPos") != packed || memory.ReadField("wEnteredWarpPosition") != packed,
            $"{game} mounted cutscene05 must retain the native Link object and publish its source packed position until the next object visit.");
        FailIf(rooms.CurrentRoom.Id != destination || arrival.XFixed != rom.Word(0xd10c) ||
            arrival.YFixed != rom.Word(0xd10a) || (arrival.XFixed & 0xff) != 0x80 || (arrival.YFixed & 0xff) != 0x40 ||
            rooms.SaveData.LastAnimalMountY != rom[0xc638] || rooms.SaveData.LastAnimalMountX != rom[0xc639],
            $"{game} mounted pack arrival {arrival.Position} vs ROM {rom.Word(0xd10c)/256f},{rom.Word(0xd10a)/256f}.");
        app.Step(1, Vector2.Zero);
        FailIf(CompanionRuntimeState.Read(memory).Position != arrival.Position,
            $"{game} mounted position changed during destination fade.");
        FailIf(player.PrecisePosition == linkBefore,
            $"{game} the next object-tail rider copy must publish wrapped Link coordinates.");
        // The palette release does not reinitialize Link. Capture the native
        // rider low bytes and animation from the object pass before it releases.
        for (int i = 0; i < 40 && session.Transitions.RoomPackTransitionActive; i++)
            app.Step(1, Vector2.Zero, batched: batched);
        FailIf(session.Transitions.RoomPackTransitionActive, $"{game} mounted room pack did not finish its fade.");
        // the native cutscene05 wrap leaves wLinkObjectIndex on D1. Execute
        // the following bank5 func_410d rider tail; it copies the companion's
        // high position bytes but preserves the Link fractions and animation.
        rom[0xd030] = 0x18;
        if (rom[linkIndex] == 0xd1)
            rom.Call(ages ? 0x410d : 0x40f1, bank: 5, objectPage: 0xd1);
        FailIf(rom[linkIndex] != 0xd1 || memory.ReadField("wLinkObjectIndex") != rom[linkIndex] ||
                !player.CompanionRideActive || !CompanionRuntimeState.ControlsLink(memory) ||
                memory.ReadWramByte(0xd030) != rom[0xd030] ||
                ((int)(player.PrecisePosition.X * 256) & 0xff) != (rom.Word(0xd00c) & 0xff) ||
                ((int)(player.PrecisePosition.Y * 256) & 0xff) != (rom.Word(0xd00a) & 0xff),
                $"{game} mounted room pack release must retain native rider pose and fractions: active {player.CompanionRideActive}, " +
                $"mode {memory.ReadWramByte(0xd030):x2}, XY {player.PrecisePosition} from {linkBefore}.");
    }
}
