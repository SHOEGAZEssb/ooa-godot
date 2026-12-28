
namespace Oracles;

public sealed partial class ValidationRoot
{
    private async System.Threading.Tasks.Task ValidateSeasonsMysteryTreeArrivalRom()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var session = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            session.DebugTravel(0, 0x9d);
            session.Link.WarpTo(new(150, 88));
            for (int i = 0; i < 30 && !session.Scrolling; i++) app.Step(1, Vector2.Right);
            FailIf(!session.Transitions.RoomPackTransitionActive, "Crossing east from $0:9d must start CUTSCENE_05.");
            for (int i = 0; i < 60 && session.RoomId == 0x9d; i++) app.Step(1, Vector2.Zero);
            FailIf(session.RoomId != 0x9e || !session.Fading || session.Memory.ReadField("wRoomStateModifier") != 1 ||
                session.Entities.Entities<SeedOnTree>().Count != 0,
                "The summer $0:9e room load must precede the tree's first object update.");

            var rom = new BraceletRom(session.Room, session.Link.Position, 1, 0xff, game: OracleGame.Seasons);
            rom.SetNativeByte(0xcc4e, 1); // Summer in Seasons.
            rom.SetNativeByte(0xcc69, 0xfc);
            // group0Map9eObjectData places ENEMY $5a:$01 at Y=$30, X=$50.
            rom[0xd080] = 1; rom[0xd081] = 0x5a; rom[0xd082] = 1;
            rom[0xd08b] = 0x30; rom[0xd08d] = 0x50;
            rom[0xc4ab] = 2; // fadeinFromWhite, before cutscene00 calls updateAllObjects.
            rom.AdvanceEnemies(1);
            rom.AdvanceParts();
            app.StepLogicalUpdates(1, Vector2.Zero);
            var seeds = CheckVisibleSeedParts(session.Entities, address => rom[address]);
            app.Step(16, Vector2.Zero);
            FailIf(!session.Fading || !seeds.All(seed => seed.IsVisibleInTree()), "Mystery Seeds must be visible during the destination fade.");
            await CaptureSeasonsOpeningScreen("mystery-tree-fade", root.GetViewport());
            app.Step(32, Vector2.Zero);
            FailIf(session.Scrolling || !seeds.SequenceEqual(session.Entities.Entities<SeedOnTree>()),
                "Finishing the $0:9e fade must retain the same three seeds.");
        }
        finally { root.Free(); }
    }

    private static List<SeedOnTree> CheckVisibleSeedParts(RoomEntityManager entities, Func<int, byte> readRom)
    {
        var seeds = entities.Entities<SeedOnTree>();
        FailIf(seeds.Count != 3, $"First destination update during fade: expected three PART $10 children, found {seeds.Count}.");
        for (int i = 0; i < seeds.Count; i++)
        {
            int at = 0xd0c0 + 0x100 * i;
            FailIf(readRom(at + 1) != 0x10 || readRom(at + 4) != 1 || readRom(at + 0x1a) != 0xc3 ||
                !seeds[i].IsVisibleInTree() || seeds[i].State != SeedOnTreeState.Perched ||
                seeds[i].SeedType != readRom(at + 2) || seeds[i].Position != new Vector2(readRom(at + 13), readRom(at + 11)),
                $"Seed {i} during fade: port type={seeds[i].SeedType}, XY={seeds[i].Position}, visible={seeds[i].IsVisibleInTree()}; ROM slot ${at:x4} ID=${readRom(at + 1):x2}:${readRom(at + 2):x2}, state={readRom(at + 4)}, XY=({readRom(at + 13)}, {readRom(at + 11)}), visible=${readRom(at + 0x1a):x2}.");
        }
        return seeds;
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsSeedTreesRom()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var session = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            int refillAddress = session.Memory.FieldAddress("wSeedTreeRefilledBitset");
            int seasonAddress = session.Memory.FieldAddress("wRoomStateModifier");
            (int Room, int Season, int X, int Y)[] trees =
                [(0xf8,3,80,32), (0x9e,1,80,48), (0x67,0,80,48),
                 (0x72,2,80,48), (0x5f,1,64,48), (0x10,1,80,32)];
            for (int id = 0; id < trees.Length; id++)
            {
                var tree = trees[id];
                foreach ((int season, byte bits) in new (int, byte)[]
                    { ((tree.Season + 1) & 3, 0xfc), (tree.Season, 0), (tree.Season, 0xfc) })
                {
                    session.Memory.SetField("wSeedTreeRefilledBitset", bits);
                    session.LoadRoom(tree.Room, season);
                    var native = new BraceletRom(session.Room, session.Link.Position, 0, 0xff, game: OracleGame.Seasons);
                    native.SetNativeByte(refillAddress, bits);
                    native.SetNativeByte(seasonAddress, (byte)season);
                    native[0xd080] = 1;
                    native[0xd081] = 0x5a;
                    native[0xd082] = (byte)id;
                    native[0xd08b] = (byte)tree.Y;
                    native[0xd08d] = (byte)tree.X;
                    native.AdvanceEnemies(1);
                    app.Step(1, Vector2.Zero);
                    var seeds = session.Entities.Entities<SeedOnTree>();
                    var slots = Enumerable.Range(0, 8).Select(slot => 0xd0c0 + slot * 256)
                        .Where(at => native[at] != 0 && native[at+1] == 0x10).ToArray();
                    int expected = bits != 0 && tree.Season == season ? 3 : 0;
                    FailIf(seeds.Count != expected || slots.Length != expected ||
                        session.Entities.Entities<SeedTreeController>().Count != (native[0xd080] == 0 ? 0 : 1),
                        $"Seasons ENEMY $5a:${id:x2} room ${tree.Room:x2} season {season} bits ${bits:x2}: expected {expected} children, clone {seeds.Count}, ROM {slots.Length}.");
                    for (int index = 0; index < slots.Length; index++)
                    {
                        int at = slots[index];
                        FailIf(seeds[index].Position != new Vector2(native[at+13], native[at+11]) ||
                            seeds[index].AssetRoot != SeasonsGameContent.AssetRoot ||
                            seeds[index].SeedType != native[at+2],
                            $"Seasons PART $10 child {index} differs from its clean US placement or species.");
                    }
                }
            }

            session.LoadRoom(0xf8, 3);
            app.Step(1, Vector2.Zero);
            var first = session.Entities.Entities<SeedOnTree>()[0];
            session.Entities.ApplySwordHit(first.CollisionBounds, session.Link.Position);
            session.Entities.ResolvePostObjectCollisions(session.Link);
            app.StepLogicalUpdates(1, Vector2.Zero);
            FailIf(!session.Dialogue.IsOpen || first.CollisionEnabled ||
                session.Memory.ReadField("wSeedTreeRefilledBitset") != 0xfc,
                "Without a Satchel the slash must show TX_0035 and retain the Ember refill bit.");
            session.Dialogue.Close();
            session.Link.Inventory.GiveTreasure(TreasureId.SeedSatchel, 1);
            for (int i = 0; i < 18; i++) session.Link.Inventory.TryConsumeSelectedSatchelSeed(out _);
            session.LoadRoom(0xf8, 3);
            session.Link.WarpTo(new(80, 65));
            app.Step(1, Vector2.Zero);
            foreach (var seed in session.Entities.Entities<SeedOnTree>().ToArray())
            {
                session.Entities.ApplySwordHit(seed.CollisionBounds, session.Link.Position);
                session.Entities.ResolvePostObjectCollisions(session.Link);
                app.StepLogicalUpdates(90, Vector2.Zero);
            }
            FailIf(session.Link.Inventory.EmberSeeds != 0x20 || session.Entities.Entities<SeedOnTree>().Count != 0 ||
                session.Memory.ReadField("wSeedTreeRefilledBitset") != 0x7c,
                "Collecting all three Ember fruits must grant BCD 18 and consume only refill bit $80.");
        }
        finally { root.Free(); }
    }

    [Godot.IgnoreMember]
    private void ValidateSeedTrees()
    {
        var database = new SeedTreeDatabase(AgesGameContent.AssetRoot);
        SeedTreePlacementRecord canonical =
            database.GetRoomRecords(0, 0x78).Single();
        FailIf(
            database.PlacementCount != 10 ||
            canonical is not
                { Order: 0, Id: 0x5a, SubId: 0x06,
                  SeedType: 0, RefillIndex: 6 } ||
            database.Type(0) is not
                { TreasureId: TreasureId.EmberSeeds,
                  TileBase: 0x12, Palette: 2, IntroTextId: 0x0029 },
            "The imported 0:78 Ember Seed tree record is incomplete.");

        var runtime = OracleRuntimeState.CreateInitialized(OracleGame.Ages);
        FailIf(
            runtime.ReadWramByte(
                AgesWramAddress.wSeedTreeRefilledBitset) != 0xf0 ||
            runtime.ReadWramByte(
                AgesWramAddress.wSeedTreeRefilledBitset + 1) != 0xff ||
            !database.IsRefilled(runtime, canonical.RefillIndex),
            "initializeSeedTreeRefillData did not restore Ages' `$f0,$ff bitset.");

        OracleSaveData save = OracleSaveData.CreateStandardGame(OracleGame.Ages);
        var treasures = new TreasureDatabase(AgesGameContent.AssetRoot);
        var rooms = AgesRoomContent.CreateSession(0, 0x78, static () => 0, static () => { }, save);
        OracleRoomData room = rooms.CurrentRoom;
        FailIf(
            !database.TryFindTreeCenter(room, out Vector2 center) ||
            room.GetMetatile(center - new Vector2(16, 16)) !=
                database.TreeTopLeftTile,
            "Room 0:78 does not contain the imported mystical-tree top-left metatile.");

        var noSatchelInventory = new InventoryState(treasures);
        var noSatchelRoot = new Node { Name = "SeedTreeNoSatchelValidation" };
        AddChild(noSatchelRoot);
        using var noSatchelFixture = RoomEntityValidationFixture.ForRoot(
            noSatchelRoot, new()
            {
                SaveData = save,
                RuntimeState = runtime,
                Inventory = noSatchelInventory,
                AnimationTick = static () => 0,
                Treasures = treasures,
                Rooms = rooms
            });
        RoomEntityManager noSatchelManager = noSatchelFixture.Manager;
        var messages = new List<(int TextId, string Message, Vector2 Position)>();
        noSatchelManager.SeedTreeMessageRequested +=
            (textId, message, position) =>
                messages.Add((textId, message, position));
        noSatchelManager.LoadRoom(0, rooms.GetRoom(0, 0x00));
        Vector2 incomingOffset = Vector2.Left * room.Width;
        noSatchelManager.BeginScreenTransition(0, room, incomingOffset);
        noSatchelManager.AdvanceEntityFrames(FixedUpdateClock.UpdateDelta, _player);

        List<SeedOnTree> perched = noSatchelManager.Entities<SeedOnTree>();
        Vector2[] expectedPositions =
        [
            center + new Vector2(0, -8),
            center + new Vector2(-8, 0),
            center + new Vector2(8, 0)
        ];
        FailIf(
            perched.Count != 3 ||
            !perched.Select(seed => seed.Position).SequenceEqual(expectedPositions) ||
            perched.Any(seed => seed.State != SeedOnTreeState.Perched ||
                !seed.CollisionEnabled || !seed.Visible ||
                !seed.TransitionDrawOffset.IsEqualApprox(incomingOffset)),
            "Room 0:78 did not preload three visible seed parts at the incoming scroll offset.");
        noSatchelManager.AdvanceEntityFrames(1.0, _player);
        FailIf(
            perched.Any(seed =>
            seed.State != SeedOnTreeState.Perched ||
            !seed.CollisionEnabled ||
            !seed.TransitionDrawOffset.IsEqualApprox(incomingOffset)),
            "Destination seed parts advanced while the screen transition was active.");
        noSatchelManager.FinishScreenTransition();
        _player.WarpTo(center + new Vector2(0, 24), recordSafe: false);
        noSatchelManager.AdvanceEntityFrames(1.0 / 60.0, _player);

        SeedOnTree blockedSeed = perched[0];
        bool contact = noSatchelManager.ApplySwordHit(blockedSeed.CollisionBounds, _player.Position);
        noSatchelManager.ResolvePostObjectCollisions(_player);
        FailIf(messages.Count != 0, "The item post pass must mark the seed without executing its handler.");
        noSatchelManager.AdvanceEntityFrames(FixedUpdateClock.UpdateDelta, _player);
        FailIf(
            contact || messages.Count != 1 ||
            messages[0].TextId != database.NoSatchelTextId ||
            messages[0].Message != database.Visual.NoSatchelMessage ||
            blockedSeed.CollisionEnabled ||
            blockedSeed.State != SeedOnTreeState.Perched ||
            !database.IsRefilled(runtime, canonical.RefillIndex),
            "A no-satchel seed slash did not show TX_0035 while retaining the tree bit.");
        noSatchelManager.Clear();
        noSatchelManager.Dispose();
        RemoveChild(noSatchelRoot);
        noSatchelRoot.QueueFree();

        var collectionRuntime = OracleRuntimeState.CreateInitialized(OracleGame.Ages);
        var collectionInventory = new InventoryState(treasures);
        collectionInventory.GiveTreasure(
            TreasureId.SeedSatchel, 1);
        for (int index = 0; index < 14; index++)
        {
            FailIf(
                !collectionInventory.TryConsumeSelectedSatchelSeed(out _),
                "Could not prepare a partially depleted Ember Seed count.");
        }
        FailIf(
            collectionInventory.EmberSeeds != 0x06,
            "Seed-tree validation did not begin with six Ember Seeds.");

        var collectionRoot = new Node { Name = "SeedTreeCollectionValidation" };
        AddChild(collectionRoot);
        using var collectionFixture = RoomEntityValidationFixture.ForRoot(
            collectionRoot, new()
            {
                SaveData = save,
                RuntimeState = collectionRuntime,
                Inventory = collectionInventory,
                AnimationTick = static () => 0,
                Treasures = treasures,
                Rooms = rooms
            });
        RoomEntityManager collectionManager = collectionFixture.Manager;
        var sounds = new List<int>();
        collectionManager.SoundRequested += sounds.Add;
        collectionManager.LoadRoom(0, room);
        FailIf(collectionManager.EnemySlots.At(0) is not SeedTreeControllerRoomEntity ||
            collectionManager.Entities<SeedOnTree>().Count != 0,
            "parseObjectData must admit ENEMY $5a before its state-zero PART children.");
        _player.WarpTo(center + new Vector2(0, 30), recordSafe: false);
        collectionManager.AdvanceEntityFrames(1.0 / 60.0, _player);
        SeedOnTree falling = collectionManager.Entities<SeedOnTree>()[0];
        collectionManager.ApplySwordHit(
            falling.CollisionBounds,
            _player.Position);
        collectionManager.ResolvePostObjectCollisions(_player);
        FailIf(falling.State != SeedOnTreeState.Perched, "The item post pass cannot begin part flight itself.");
        collectionManager.AdvanceEntityFrames(FixedUpdateClock.UpdateDelta, _player);
        FailIf(
            falling.State != SeedOnTreeState.Fallen ||
            falling.SpeedZ != database.InitialSpeedZ ||
            falling.Angle != OracleObjectMovement.Shared.RelativeAngle(
                falling.Position, _player.Position),
            "A satchel-owned seed did not begin its traced knock-off motion.");

        collectionManager.AdvanceEntityFrames(1.0 / 60.0, _player);
        // declared grounded Link lies directly below the centre nut. The
        // missed catch executes SPEED_100 at angle $10 through the PART owner.
        AssertMovementPublication(collectionRuntime, 256, 0, "PART $10 seed flight");

        for (int update = 0;
             update < 90 &&
             database.IsRefilled(collectionRuntime, canonical.RefillIndex);
             update++)
        {
            collectionManager.AdvanceEntityFrames(1.0 / 60.0, _player);
        }
        FailIf(
            database.IsRefilled(collectionRuntime, canonical.RefillIndex) ||
            collectionInventory.EmberSeeds != 0x12 ||
            sounds.Count(sound =>
                sound == SoundId.SndGetSeed) != 1 ||
            collectionManager.Entities<SeedOnTree>().Count != 2,
            "A collected 0:78 seed did not grant BCD six, play SND_GETSEED, " +
            "notify its controller, and leave its siblings active.");

        collectionManager.LoadRoom(0, room);
        var alias = new NativeInteractionState(collectionRuntime, 0);
        alias[0x7f] = 0xa5;
        collectionManager.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(
            collectionManager.Entities<SeedOnTree>().Count != 0 || alias[0x7f] != 0 ||
            collectionManager.EnemySlots.At(0) is not SeedTreeControllerRoomEntity,
            "Depleted ENEMY $5a must clear its matching INTERACTION page and retain its ENEMY slot.");
        collectionManager.Clear();
        collectionManager.Dispose();
        RemoveChild(collectionRoot);
        collectionRoot.QueueFree();

        // duplicates do not fill the eight-entry history, and entering the
        // tree screen clears an incomplete history.
        for (int roomId = 1; roomId <= 7; roomId++)
            database.UpdateRefillState(collectionRuntime, 2, roomId);
        database.UpdateRefillState(collectionRuntime, 3, 1);
        database.UpdateRefillState(collectionRuntime, 0, 0x78);
        FailIf(
            database.IsRefilled(collectionRuntime, canonical.RefillIndex),
            "A duplicate room incorrectly completed the seed-tree refill history.");

        for (int roomId = 1; roomId <= 8; roomId++)
            database.UpdateRefillState(collectionRuntime, 2, roomId);
        FailIf(
            database.IsRefilled(collectionRuntime, canonical.RefillIndex),
            "The seed-tree refill bit was set before revisiting its screen.");
        database.UpdateRefillState(collectionRuntime, 0, 0x78);
        FailIf(
            !database.IsRefilled(collectionRuntime, canonical.RefillIndex) ||
            Enumerable.Range(
                0, OracleRuntimeState.SeedTreeRefillRoomsPerLocation).Any(
                slot => collectionRuntime.ReadSeedTreeRefillRoom(
                    canonical.RefillIndex, slot) != 0),
            "Eight unique room bytes did not refill 0:78 and clear its history.");

        GD.Print(
            "Validated room 0:78's ENEMY_SEEDS_ON_TREE `$5a:$06 controller, " +
            "three transition-preloaded PART_SEED_ON_TREE offsets/visuals, " +
            "TX_0035 no-satchel branch, " +
            "satchel knock-off/bounce, BCD-six Ember grant, sibling lifetime, " +
            "depletion, and eight-unique-room outdoor refill state.");
    }
}
