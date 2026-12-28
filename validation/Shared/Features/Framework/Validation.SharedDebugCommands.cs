namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedDebugCommands()
    {
        foreach (OracleGame game in new[] { OracleGame.Ages, OracleGame.Seasons })
        {
            var root = new FrontendValidationRoot();
            AddChild(root);
            try
            {
                EnterGameplayCheckpoint(root, game, false);
                CheckDebugCommands(root, game);
            }
            finally { root.Free(); }
        }
    }

    private static void CheckDebugCommands(FrontendValidationRoot root, OracleGame game)
    {
        var app = new ApplicationValidationFixture(root);
        void Press(string action) => app.Step(1, Vector2.Zero, held: [action], pressed: [action]);
        void Idle(int updates) => app.Step(updates, Vector2.Zero);
        void Slot(bool save) => root._Input(new InputEventKey { Pressed = true, PhysicalKeycode = Key.Key3, ShiftPressed = save });
        var session = root._gameplaySession!;
        var rooms = session.Rooms;
        var player = root._scene.Player;
        var flags = root._scene.DebugFlagScreen;
        Idle(4);
        Press("debug_map_travel");
        for (int i = 0; i < 180 && !session.Menus.Map.IsOpen; i++) Idle(1);
        bool hasTarget = root._scene.MapScreen.TryGetFastTravelTarget(out int group, out int room);
        FailIf(!session.Menus.Map.IsOpen || !hasTarget, $"{game}: no current-room destination on the F map.");
        Press("attack");
        for (int i = 0; i < 180 && session.Menus.Map.IsActive; i++) Idle(1);
        var collision = root._seasonsGameplay?.Collision ?? root._collision;
        FailIf(session.Menus.Map.IsActive || rooms.ActiveGroup != group || rooms.CurrentRoom.Id != room ||
            player.PrecisePosition != DebugRoomTravel.RequireLanding(rooms.CurrentRoom, collision),
            $"{game}: the F-map command must land at the nearest clear tile in the destination.");
        var loaded = rooms.CurrentRoom;
        FailIf(session.DebugRooms.TryTravel(8, 0).RejectionReason is null || rooms.CurrentRoom != loaded,
            $"{game}: refusing an unavailable map destination must preserve the live room.");

        var blocked = new RoomCollision(() => rooms.CurrentRoom, (_, _) => true, rooms.RuntimeState, _ => false, true);
        var blockedTravel = new DebugRoomTravel(session, root._scene, blocked);
        var sourceRng = session.Entities.Random.CaptureState();
        var originalPosition = player.PrecisePosition;
        byte[] sourceFile = rooms.SaveData.Serialize();
        FailIf(blockedTravel.TryTravel(group, room).RejectionReason is null || rooms.CurrentRoom != loaded ||
            originalPosition != player.PrecisePosition || !sourceFile.SequenceEqual(rooms.SaveData.Serialize()) ||
            sourceRng.Calls != session.Entities.Random.Calls || session.Entities.ReconstructingDebugObjects,
            $"{game}: a destination with every landing occupied must restore the source room, file, RNG and player.");

        var collisionError = new NotSupportedException("Unexpected destination collision failure.");
        var brokenCollision = new RoomCollision(() => rooms.CurrentRoom, (_, _) => throw collisionError,
            rooms.RuntimeState, _ => false, true);
        try
        {
            new DebugRoomTravel(session, root._scene, brokenCollision).TryTravel(group, room);
            throw new InvalidOperationException($"{game}: an unexpected travel failure was consumed as a refusal.");
        }
        catch (NotSupportedException error) when (ReferenceEquals(error, collisionError)) { }
        FailIf(rooms.CurrentRoom != loaded || player.PrecisePosition != originalPosition ||
            !sourceFile.SequenceEqual(rooms.SaveData.Serialize()) || sourceRng.Calls != session.Entities.Random.Calls,
            $"{game}: an unexpected destination failure must roll back before reaching the command handler.");

        Press("debug_object_spawner");
        var picker = root._scene.DebugObjectSpawnerScreen;
        var catalog = session.Entities.DebugCatalog.Enemies;
        int previous = 0;
        foreach (int id in game == OracleGame.Ages ? new[] { EnemyId.GreatFairy } : new[] { 0x54, 0x5f })
        {
            int index = catalog.ToList().FindIndex(entry => entry.Id == id && entry.SubId == 0);
            FailIf(index < 0, $"{game}: F4 is missing enemy ${id:x2}.");
            picker.MoveObject(index - previous);
            previous = index;
            int calls = session.Entities.Random.Calls, count = session.Entities.Entities<Node2D>().Count;
            Press("attack");
            FailIf(picker.Selection.Supported || !picker.GetNode<Label>("Status").Text.Contains("no standalone") ||
                session.Entities.Random.Calls != calls || session.Entities.Entities<Node2D>().Count != count ||
                game == OracleGame.Seasons && picker.GetNode<TextureRect>("Preview").Texture is null,
                $"{game}: contextual enemy ${id:x2} must reject spawning and display its available artwork.");
        }
        Press("debug_object_spawner");
        int entries = 0;
        rooms.RoomChanged += (_, _) => entries++;
        player.WarpTo(new(72, 88));
        Vector2 position = player.PrecisePosition;
        rooms.SaveData.WriteField("wAnimalCompanion", 0);
        Press("debug_flags");
        flags.SelectTreasureForValidation(game == OracleGame.Ages ? "TREASURE_OBJECT_FLUTE_01" : "TREASURE_OBJECT_FLUTE_00");
        Press("attack"); Press("debug_flags");
        FailIf(session.Inventory.AnimalCompanion != SpecialObjectId.Dimitri || entries != 0 || player.PrecisePosition != position,
            $"{game}: selecting Dimitri in an ordinary room must preserve Link and avoid a room entry.");
        Idle(2);
        Press("debug_flags");
        flags.SelectLinkedGameForValidation();
        Press("attack"); Press("debug_flags");
        Idle(2);
        FailIf(!rooms.SaveData.IsLinkedGame || rooms.RuntimeState.ReadField("wIsLinkedGame") != 1,
            $"{game}: F1 must publish the linked switch to the file and script memory.");
        // older F1 slots could contain a stale live mirror.
        rooms.RuntimeState.SetField("wIsLinkedGame", 0);
        Slot(true); Slot(false);
        var restored = root._gameplaySession!;
        FailIf(root.DebugStateWrites != 1 || !restored.Active || session == restored ||
            !restored.Rooms.SaveData.IsLinkedGame || restored.Rooms.RuntimeState.ReadField("wIsLinkedGame") != 1,
            $"{game}: Shift+3 then 3 must restore the linked checkpoint through gameplay input.");

        if (game == OracleGame.Ages)
        {
            restored.Rooms.SaveData.WriteWramByte(AgesWramAddress.wEssencesObtained, 0x08);
            restored.Rooms.SaveData.SetGlobalFlag(AgesGlobalFlag.SavedNayru);
            root.LoadDebugRoom(1, 0x47);
            Idle(2);
            FailIf(restored.Entities.Entities<NpcCharacter>().Single(n => n.Record.Id == 0x3a).TextId != 0x1408,
                "The linked Ages villager in $1:47 must select TX_1408.");
            return;
        }
        var fountainSession = root._seasonsGameplay!;
        EnterSeasonsNpcRoom(fountainSession, 0, 0xe7);
        Idle(6);
        FailIf(fountainSession.Entities.EntityAdapters<NativeNpcRoomEntity>().Single(n => n.Npc.Record.Id == 0x3d).Npc.TextId != 0x1001,
            "The linked Seasons fountain script in $0:e7 must select TX_1001.");
        fountainSession.DebugTravel(0, 0xb6);
        Idle(3);
        Press("debug_flags");
        root._scene.DebugFlagScreen.SelectGlobalFlagForValidation(0x21);
        Press("attack"); Press("debug_flags");
        Slot(true);
        FailIf(root.DebugStateWrites != 1, "Seasons must preserve the slot when the edited file would restart the pregame.");
        var unsupportedCheckpoint = root.CaptureDebugSavestate();
        FailIf(root.TryRestoreDebugSavestate(unsupportedCheckpoint).RejectionReason is null,
            "The unsupported Seasons opening must return a restore refusal before replacing the session.");
        root.StoreDebugStateSlot(3, unsupportedCheckpoint);
        Slot(false);
        FailIf(root._gameplaySession != restored || !restored.Active || !root._scene.RoomDebug.Text.Contains("LOAD ERR"),
            "A Seasons slot with an unsupported opening must leave the running session playable.");
        restored.Rooms.SaveData.SetGlobalFlag(0x21);
        restored.Inventory.GiveTreasure(TreasureId.Essence, 1);
        int beforeRescue = root.DebugStateWrites;
        var sourceRoom = restored.Rooms.CurrentRoom;
        Vector2 sourcePosition = root._scene.Player.PrecisePosition;
        Slot(true);
        FailIf(root.DebugStateWrites != beforeRescue || restored.DebugRooms.TryTravel(0, 0xb6).RejectionReason is null ||
            restored.Rooms.CurrentRoom != sourceRoom || root._scene.Player.PrecisePosition != sourcePosition,
            "Linked Impa's pending rescue must refuse debug re-entry and preserve the slot, room and player position.");
        restored.Rooms.SaveData.SetGlobalFlag(SeasonsGlobalFlag.ImpaAskedToSaveZelda);
        var seasons = root._seasonsGameplay!;
        seasons.Save.WriteField("wAnimalCompanion", SpecialObjectId.Ricky);
        seasons.Memory.SetField("wRoomStateModifier", 1);
        seasons.DebugTravel(0, 0x46);
        int maturity = seasons.Save.GashaMaturity;
        Press("debug_flags");
        root._scene.DebugFlagScreen.SelectTreasureForValidation("TREASURE_OBJECT_FLUTE_00");
        Press("attack"); Press("debug_flags");
        FailIf(seasons.Memory.ReadField("wRoomStateModifier") != 2 || seasons.Room.TilesetStateModifier != 2 ||
            seasons.Save.GashaMaturity != maturity, "Pack $ff must select Dimitri's terrain without counting a visit.");

        seasons.DebugTravel(4, 0x0f);
        Vector2 start = new(56, 120);
        MinecartValidationView.PrepareMountedBody(seasons.Memory, start, 1);
        seasons.Memory.SetWramByte(0xd109, 8);
        seasons.Entities.BindNativeSpecialObjectPresentation(SpecialObjectId.Minecart, new MinecartBodySpawn());
        seasons.Link.WarpTo(start);
        seasons.Link.FinishMinecartMount(start, 1, 0);
        for (int i = 0; i < 10 && !MinecartRoomEntity.CanReconstruct(seasons.Memory, MinecartData.For(seasons.Rooms.AssetRoot)); i++) Idle(1);
        var large = seasons.Room;
        Vector2 far = new(216, 152);
        var terrain = new RoomCollision(() => large, (point, _) => point != far, seasons.Memory, _ => false, true);
        large.SetPackedTileCollision((byte)large.GetPackedPosition(far), 0);
        FailIf(DebugRoomTravel.FindLanding(large, terrain, new(80, 64)) != far,
            "The shared landing search must reach the playable bottom-right area of a large room.");
        large.SetPackedTileCollision((byte)large.GetPackedPosition(far), 0x0f);
        FailIf(DebugRoomTravel.FindLanding(large, terrain, new(80, 64)) != null,
            "The shared landing search must report a fully blocked room.");
        large.SetPackedTileCollision((byte)large.GetPackedPosition(far), null);
        var body = CompanionRuntimeState.Read(seasons.Memory);
        int writes = root.DebugStateWrites;
        Slot(true);
        app.StepLogicalUpdates(1, Vector2.Zero);
        var nextBody = CompanionRuntimeState.Read(seasons.Memory);
        Vector2 nextLink = seasons.Link.PrecisePosition;
        Slot(false);
        var ride = root._seasonsGameplay!;
        FailIf(ride == seasons || root.DebugStateWrites != writes + 1 || !ride.Link.MinecartRideActive ||
            CompanionRuntimeState.Read(ride.Memory).Position != body.Position ||
            ride.Entities.EntityAdapters<MinecartCollisionRoomEntity>().Count() != 1,
            "Seasons $4:0f must reconstruct the mounted $0a body and its $1d collision item.");
        app.StepLogicalUpdates(1, Vector2.Zero);
        FailIf(!ride.Link.MinecartRideActive || ride.Entities.Entities<MinecartRoomEntity>().Count != 1 ||
            CompanionRuntimeState.Read(ride.Memory).Position != nextBody.Position ||
            ride.Link.PrecisePosition != nextLink || nextBody.Position == body.Position,
            "The restored Seasons cart and rider must reproduce the uninterrupted ride's next movement.");
    }
}
