namespace Oracles;

public sealed partial class ValidationRoot
{
    private void ValidateSharedFallingTreasureRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        foreach (bool smallKey in new[] { false, true })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                bool ages = game == OracleGame.Ages;
                if (ages) root.LoadDebugRoom(smallKey ? 4 : 0, smallKey ? 0x1e : 0x33);
                else root._seasonsGameplay!.DebugTravel(smallKey ? 4 : 0, smallKey ? 0x25 : 0x97);
                var session = root._gameplaySession!;
                var room = session.Rooms.CurrentRoom;
                var player = root._scene.Player;
                var entities = session.Entities;
                entities.Clear();
                player.ClearNativeItemParents();
                player.Inventory.EquipA(0);
                player.Inventory.EquipB(0);
                player.Inventory.SetScriptedActiveRing(0xff);
                Vector2 floor = Enumerable.Range(2, 6)
                    .SelectMany(row => Enumerable.Range(2, 6).Select(col => new Vector2(col * 16 + 8, row * 16 + 8)))
                    .First(point => !room.IsSolid(point) && room.GetTerrainInfo(point).Type == TerrainType.Normal &&
                        !room.IsSolid(point + Vector2.Left * 16));
                player.WarpTo(floor);
                var rom = new BraceletRom(room, floor, ObjectDirection.Down, 0xff, game: game);
                rom.LoadSave(session.Rooms.SaveData);
                rom.InitializeWalkingAnimation();
                rom[0xcd00] = 1;

                var request = smallKey
                    ? CommonRoomEntityFactory.FallingSmallKey(new DungeonObjectRecord(room.Group, room.Id, 0,
                        DungeonObjectKind.EnemySmallKey, InteractionId.DungeonStuff, 1, (int)floor.Y, (int)floor.X,
                        DungeonObjectCondition.ItemClear, "dungeonStuff.s:dropSmallKeyWhenNoEnemiesScript"))
                    : new GroundTreasureGrantRequest(room.Group, room.Id, 0, (int)floor.Y, (int)floor.X,
                    ages ? "TREASURE_OBJECT_GRAVEYARD_KEY_00" : "TREASURE_OBJECT_GNARLED_KEY_00",
                    "treasure.s:@spawnMode2 contact before gravity")
                {
                    SpawnMode = TreasureSpawnMode.FromScreenTop,
                    GrabMode = TreasureGrabMode.OneHand,
                    SpawnDelayFrames = 40,
                    InitialZAboveScreen = true,
                    BounceCount = 2,
                    Gravity = 0x10,
                    BounceSpeed = -0xaa,
                    SpawnSound = SoundId.SndSolvePuzzle,
                    ExpectedTreasureId = TreasureId.GraveyardKey,
                    ExpectedSubId = 0
                };
                var pickup = entities.SpawnGroundTreasure(request);
                int address = 0xd040 + 0x100 * entities.InteractionSlot(pickup);
                rom[address] = 1;
                rom[address + 1] = 0x60;
                rom[address + 2] = (byte)(smallKey ? 0x30 : TreasureId.GraveyardKey);
                rom[address + 3] = smallKey ? (byte)1 : (byte)0;
                var memory = session.Rooms.RuntimeState;
                int dungeon = session.Rooms.CurrentDungeonIndex;
                int keysBefore = smallKey ? player.Inventory.GetDungeonSmallKeys(dungeon) : 0;
                if (smallKey)
                    rom.SetNativeByte(memory.FieldAddress("wDungeonIndex"), (byte)dungeon);
                rom[address + 0x0b] = (byte)floor.Y;
                rom[address + 0x0d] = (byte)floor.X;

                var app = new ApplicationValidationFixture(root);
                bool crossedWithoutContact = false;
                for (int visit = 0; visit < 130; visit++)
                {
                    app.Step(1, Vector2.Zero, batched: batched, afterUpdate: () =>
                    {
                        int beforeState = rom[address + 4];
                        int beforeSubstate = rom[address + 5];
                        int beforeZ = unchecked((sbyte)rom[address + 0x0f]);
                        rom.UpdateLinkItems(entities.FrameCounter, 0, interactions: true);
                        int afterZ = unchecked((short)rom.Word(address + 0x0e));
                        bool nativeCollected = rom[address + 4] == 3;
                        if (beforeState == 1 && beforeSubstate == 2 && beforeZ <= -7 && afterZ >> 8 > -7)
                            crossedWithoutContact = !nativeCollected;
                        FailIf((int)pickup.State != rom[address + 4] || pickup.ZFixed != afterZ,
                            $"{game}/batch{batched}/visit{visit}: falling key runtime {pickup.State}/{pickup.ZFixed}, " +
                            $"ROM {rom[address + 4]}/{afterZ}, starting height {beforeZ}.");
                    });
                    if (rom[address + 4] != 3) continue;
                    FailIf(!crossedWithoutContact, $"{game}: test did not cover entry into the Z contact band.");
                    if (smallKey)
                    {
                        FailIf(pickup.Record.GrabMode != TreasureGrabMode.NoChange ||
                            player.Inventory.GetDungeonSmallKeys(dungeon) != keysBefore + 1 ||
                            rom.ReadNativeByte(memory.FieldAddress("wDungeonSmallKeys", dungeon)) != keysBefore + 1,
                            $"{game}: falling small key must grant exactly one key without a held pose.");
                        app.Step(1, Vector2.Left, batched: batched, afterUpdate: () =>
                            rom.UpdateLinkItems(entities.FrameCounter, 0x20, interactions: true));
                        FailIf(!pickup.Finished || rom[address] != 0 ||
                            memory.ReadField("wLinkForceState") != 0 ||
                            rom.ReadNativeByte(memory.FieldAddress("wLinkForceState")) != 0 ||
                            player.PrecisePosition != new Vector2(rom.Word(0xd00c), rom.Word(0xd00a)) / 256 ||
                            player.Position.X >= floor.X,
                            $"{game}: grab-mode-zero falling key must delete while Link continues moving.");
                    }
                    return;
                }
                FailIf(true, $"{game}: falling key never reached Link.");
            });
    }
}
