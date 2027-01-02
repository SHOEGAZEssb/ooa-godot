namespace Oracles;

internal sealed class SeasonsDungeonScriptRoomEntity(RoomEntityManager owner, RoomSession rooms,
    NativeObjectInstruction source, OracleRoomData room, SeasonsDungeonScriptDispatch scripts,
    SeasonsDungeonScriptDispatch.Entry entry, CommonRoomEntityFactory common, LightableTorchState torches,
    SeasonsGameplaySession session, Func<NativeObjectInstruction, IRoomEntity> createInteraction,
    Func<int,int,Vector2,IRoomEntity> createPoe)
    : DungeonScriptRoomEntity(owner, new(room.Group, room.Id, source.Address, DungeonObjectKind.SharedDungeonScript,
        source.Id, source.SubId, source.Y, source.X, DungeonObjectCondition.Always, source.Source), scripts.Commands(entry), torches)
{
    private const byte Floor = 0xa0, Upstairs = 0x44, Downstairs = 0x45, EssenceDoorPosition = 0x07;
    private const byte SouthStairs = 0x50, WallUpstairs = 0x46;
    // scriptHelp.D4spawnBridgeB2 passes BC=$0601 and E=$59 to createBridgeSpawner.
    private static readonly BridgeSpawnerSpawn BasementBridge = new(0x59, 6, 1);
    public override bool MemoryEquals(string binding, int value) => binding switch
    {
        "wActiveTriggers" => Owner.ActiveTriggers == value,
        "wToggleBlocksState" => Owner.RuntimeState.ReadField("wToggleBlocksState") == value,
        _ => base.MemoryEquals(binding, value)
    };

    public override int ReadMemory(string binding) => binding switch
    {
        "$cfc1" => Owner.RuntimeState.ReadWramByte(0xcfc1),
        "$49" => ScriptAngle,
        "wActiveTriggers" => Owner.ActiveTriggers,
        _ => base.ReadMemory(binding)
    };

    public override void ShowText(int textId, string message) => session.ShowText(textId, message);
    public override void SetDisabledObjects(int value) => session.DisabledObjects = checked((byte)value);

    public override void WriteMemory(string binding, int value)
    {
        if (binding == "PitSpreaderStart") Owner.RuntimeState.SetWramByte(HallwayFloorTrap.StartSignal, checked((byte)value));
        else base.WriteMemory(binding, value);
    }

    protected override (RoomSession Rooms, RoomEntityManager Entities) ScriptTileRoom => (rooms, Owner);

    public override void SpawnItem(CutsceneSpawnItemCommand item)
    {
        var treasure = Owner.Treasures.GetObject(item.TreasureId, item.Parameter);
        Owner.TryCreateGroundTreasure(GroundTreasureGrantRequest.FromNativeObject(room, source.Address,
            (int)ScriptPosition.Y, (int)ScriptPosition.X, treasure, source.Source));
    }

    public override void RunNativeHandler(string handler)
    {
        if (handler.StartsWith("SpawnPoe:", StringComparison.Ordinal))
        {
            var args=handler.Split(':').Skip(1).Select(value=>Convert.ToInt32(value,16)).ToArray();
            Owner.TryAllocateEnemy(_=>createPoe(args[0],args[1],new(args[3],args[2])),1);
            return;
        }
        if (handler.StartsWith("SpawnCrystalTrapInteraction:", StringComparison.Ordinal))
        {
            var args = handler.Split(':').Skip(1).Select(value => Convert.ToInt32(value, 16)).ToArray();
            if (!Owner.InteractionSlotAvailable) return;
            var instruction = source.FreshInteraction(args[0], args[1], args[2], args[3]);
            Owner.AddEntity(instruction.Id == 0x65
                ? new AncientRuinsCrystalTrap(Owner, room, instruction.SubId)
                : common.TryCreateStreamInteraction(instruction, room, default, TorchState ?? throw UnsupportedCommand(handler))
                    ?? throw UnsupportedCommand(handler));
            return;
        }
        switch (handler)
        {
            case "D9forceRoomClearsOnDungeonEntry":
                // The native helper clears only the three gauntlet clear flags.
                for (int target = 0x93; target <= 0x95; target++) rooms.SaveData.SetRoomFlag(room.Group, target, 0x40, false);
                break;
            case "D8VerticalBridgeUnlockedByOrb":
                SpawnSolvedBridge(new(0x3c, 12, 2));
                break;
            case "D8VerticalBridgeInLava":
                SpawnSolvedBridge(new(0x7b, 14, 0));
                break;
            case "D8HorizontalBridgeByMoldorms":
                SpawnSolvedBridge(new(0x88, 14, 3));
                break;
            case "D8armosCheckIfWillMove":
                if (Owner.RuntimeState.ReadField("wLinkUsingItem1") != 0)
                { SetScriptAngle(1); break; }
                if ((Owner.FrameCounter & 1) != 0) break;
                SetScriptDirection((ScriptDirection - 1) & 255);
                if (ScriptDirection != 0) break;
                if (Owner.TryAllocateEnemy(_ => new ArmosSpawnerRoomEntity(room, 0x27, 0xa0,
                    Owner.Random, Owner.CanAllocateEnemies), 1) is not null)
                {
                    Owner.RuntimeState.SetField("wcca2", 0x45);
                    OrRoomFlag(OracleSaveData.RoomFlag80);
                    PlaySound(SoundId.SndSolvePuzzle);
                }
                SetScriptAngle(1);
                break;
            case "D8createFiresGoingOut":
            case "D8createFiresGoingOut, $a0":
                for (int tile = room.Layout.Length - 1; tile >= 0; tile--)
                    if (room.Layout[tile] == 8)
                        Owner.TryCreatePart(new LightableTorchSpawn(TorchState ?? throw UnsupportedCommand(handler), tile, 1, 0x30));
                break;
            case "D8setSpawnAtLavaHole":
                int hole = Array.LastIndexOf(room.Layout, (byte)0xd0);
                if (hole < 0) throw UnsupportedCommand(handler);
                Vector2 center = OracleRoomData.MetatileCenter(hole);
                SetActorCoordinates("DungeonScript", (int)center.Y, (int)center.X);
                break;
            case "D8SpawnLimitedFireKeese":
                if (session.DisabledObjects != 0 || Owner.Entities<FireKeeseCharacter>().Count >= 4 ||
                    Owner.Random.Next().Value < 0x40) break;
                var fireKeeseSource = new EnemyCombatSourceDescriptor(room.AssetRoot, EnemyId.FireKeese, 1,
                    ObjectCollisionDatabase.For(room.AssetRoot).EnemyMode(EnemyId.FireKeese), 0, 0, "scriptHelp.D8SpawnLimitedFireKeese");
                Owner.TryAllocateEnemy(slot => common.CreateNativeEnemy(fireKeeseSource, room, ScriptPosition, $"FireKeese_{slot}"), 1);
                break;
            case "D8checkAllIceBlocksInPlace":
                Owner.RuntimeState.SetWramByte(0xcfc1, (byte)(new[]{0x4d, 0x5d, 0x6d}.All(tile => room.GetPackedStorageMetatile((byte)tile) == 0x2f) ? 1 : 0));
                break;
            case "D7spawnDarknutBridge":
                PlaySound(SoundId.SndSolvePuzzle);
                Owner.TryCreateBridgeSpawner(new(0x77, 8, 1));
                break;
            case "D7randomlyPlaceNonEnemyArmos_body":
                byte armosTile = scripts.RandomArmosPositions[Owner.Random.Next().Value & 7];
                room.WritePackedLayoutWithoutCollision(armosTile, 0x25);
                room.SetUnderlyingStorageMetatile(armosTile, 0x25);
                // getFreeEnemySlot is counted, with Y/X carrying the source and replacement tiles.
                Owner.TryAllocateEnemy(_ => new ArmosSpawnerRoomEntity(room, 0x27, 0xa0,
                    Owner.Random, Owner.CanAllocateEnemies), 1);
                break;
            case "D7MagnetBallRoom_removeChest":
                if (room.GetPackedStorageMetatile(ScriptTilePosition) != 0xa3)
                { SetTileHere(0xa3); Owner.TryCreatePuzzlePuff(ScriptPosition); }
                break;
            case "D7MagnetBallRoom_addChest":
                if (room.GetPackedStorageMetatile(ScriptTilePosition) is not (ChestDatabase.ClosedTile or ChestDatabase.OpenedTile))
                {
                    SetTileHere(ChestDatabase.ClosedTile);
                    PlaySound(SoundId.SndSolvePuzzle);
                    Owner.TryCreatePuzzlePuff(ScriptPosition);
                }
                break;
            case "D7dropKeyDownAFloor":
                if (Owner.TryCreateGroundTreasure(CommonRoomEntityFactory.FallingSmallKey(Record)))
                {
                    OrRoomFlag(OracleSaveData.RoomFlag40);
                    rooms.SaveData.SetRoomFlag(room.Group, 0x45, OracleSaveData.RoomFlag80);
                    PlaySound(SoundId.SndSolvePuzzle);
                }
                break;
            case "checkFirstPoeBeaten":
            case "checkSecondPoeBeaten":
                Owner.RuntimeState.SetWramByte(0xcfc1, (byte)(rooms.SaveData.HasRoomFlag(room.Group,
                    handler == "checkFirstPoeBeaten" ? 0x56 : 0x4e, OracleSaveData.RoomFlag40) ? 1 : 0));
                break;
            case "interactionSetAlwaysUpdateBit": SetAlwaysUpdate(); break;
            case "createD7Trampoline":
                if (Owner.InteractionSlotAvailable)
                    Owner.AddEntity(createInteraction(source.FreshInteraction(0x7c, ScriptAngle,
                        (int)ScriptPosition.Y, (int)ScriptPosition.X)));
                break;
            case "darkenRoomLightly": session.Transitions.BeginNativeLightRoomDarkening(); break;
            case "darkenRoom": session.Transitions.BeginNativeRoomDarkening(-16); break;
            case "warpToD7Entrance":
                session.Transitions.RequestNativeFadeOutWarp(new(room.Group, room.Id, ScriptTilePosition, 0,
                    0, 5, 0x5b, 0x57, 0, 3, DirectFadeOut:true, NativeSource:"scriptHelp.warpToD7Entrance"));
                break;
            case "EnableAllObjects": SetDisabledObjects(0); break;
            case "WriteFloor": SetTileHere(Floor); break;
            case "WriteWallUpstairs": SetTileHere(WallUpstairs); break;
            case "D6setFlagBit7InRoomWithLowIndexInAngle":
                rooms.SaveData.SetRoomFlag(4, ScriptAngle, OracleSaveData.RoomFlag80);
                break;
            case "D6setFlagBit7InFirst4FRoom":
                rooms.SaveData.SetRoomFlag(4, 0xd4, OracleSaveData.RoomFlag80);
                break;
            case "D6getRandomButtonResult":
                Owner.RuntimeState.SetWramByte(0xcfc1, (byte)(Owner.ActiveTriggers == 0 ? 0 : (Owner.FrameCounter & 1) + 1));
                break;
            case "D6RandomButtonSpawnRopes": SpawnRandomRopes(); break;
            case "D6spawnFloorDestroyerAndEscapeBridge":
                if (Owner.PartSlotAvailable)
                {
                    Owner.AddEntity(new AncientRuinsFloorTrap(Owner, rooms));
                    Owner.TryCreateBridgeSpawner(new(0x14, 6, 3));
                }
                break;
            case "D6spawnChestAfterCrystalTrapRoom_body":
                Owner.RuntimeState.SetWramByte(0xcfd0, 0);
                rooms.SaveData.SetRoomFlag(room.Group, (room.Id + 1) & 0xff, OracleSaveData.RoomFlagItem, false);
                break;
            case "D6setFlagBit7InLast4FRoom":
                rooms.SaveData.SetRoomFlag(4, 0xd3, OracleSaveData.RoomFlag80);
                break;
            case "toggleBlocksInAngleBitsHit":
                Owner.WriteActiveTriggers((byte)((Owner.RuntimeState.ReadField("wToggleBlocksState") & ScriptAngle) == ScriptAngle ? 1 : 0));
                break;
            case "WriteUpstairs": SetTileHere(Upstairs); break;
            case "WriteDownstairs": SetTileHere(Downstairs); break;
            case "WriteSouthStairs": SetTileHere(SouthStairs); break;
            case "WriteChest": SetTileHere(ChestDatabase.ClosedTile); break;
            case "SpawnSmallKey":
                Owner.TryCreateGroundTreasure(CommonRoomEntityFactory.FallingSmallKey(Record));
                break;
            case "SpawnBossKey":
            case "SpawnSubmergedBossKey":
                Owner.TryCreateGroundTreasure(GroundTreasureGrantRequest.FromPlacedObject(room, source,
                    Owner.Treasures.GetObject(handler == "SpawnBossKey" ? "TREASURE_OBJECT_BOSS_KEY_00" : "TREASURE_OBJECT_BOSS_KEY_02")));
                break;
            case "D4spawnBridgeB2":
                OrRoomFlag(OracleSaveData.RoomFlag80);
                PlaySound(SoundId.SndSolvePuzzle);
                Owner.TryCreateBridgeSpawner(BasementBridge);
                break;
            case "D3spawnPitSpreader":
                if (Owner.PartSlotAvailable) Owner.AddEntity(new HallwayFloorTrap(Owner, rooms, room));
                break;
            case "D3StatuePuzzleCheck":
                Owner.WriteActiveTriggers(0);
                foreach (var (position, tile) in scripts.Statues)
                    if (room.GetPackedStorageMetatile(position) != tile) return;
                Owner.WriteActiveTriggers(1);
                break;
            case "D3openEssenceDoorIfBossBeat_body":
                if (rooms.SaveData.HasRoomFlag(room.Group, MothulaCharacter.BossRoom, OracleSaveData.RoomFlag80)
                    && Owner.InteractionSlotAvailable)
                {
                    var door = source with { Id = InteractionId.DoorController, SubId = 0, Y = EssenceDoorPosition, X = 0 };
                    Owner.AddEntity(common.TryCreateStreamInteraction(door, room, default, TorchState ?? throw UnsupportedCommand(handler))
                        ?? throw UnsupportedCommand(handler));
                }
                break;
            default: base.RunNativeHandler(handler); break;
        }
    }

    private void SpawnSolvedBridge(BridgeSpawnerSpawn bridge)
    {
        OrRoomFlag(OracleSaveData.RoomFlag80);
        PlaySound(SoundId.SndSolvePuzzle);
        Owner.TryCreateBridgeSpawner(bridge);
    }

    private void SpawnRandomRopes()
    {
        var source = new EnemyCombatSourceDescriptor(room.AssetRoot, EnemyId.Rope, 1,
            ObjectCollisionDatabase.For(room.AssetRoot).EnemyMode(EnemyId.Rope), 0, 0, "scriptHelp.D6RandomButtonSpawnRopes");
        for (int i = 0; i < 6; i++)
        {
            if (Owner.TryAllocateEnemy(slot =>
            {
                // The native helper draws Y first; rejected row 8 consumes
                // no X draw. Only a clear collision byte admits the spawn.
                byte position;
                do
                {
                    int y;
                    do y = (Owner.Random.Next().Value & 7) + 1; while (y == 8);
                    int x = (Owner.Random.Next().Value & 7) + 3;
                    position = (byte)(y << 4 | x);
                } while (room.ReadNativeCollisionByte(position, Owner.RuntimeState) != 0);
                return common.CreateNativeEnemy(source, room, OracleRoomData.MetatileCenter(position), $"D6Rope_{slot}");
            }, 1) is null) return;
        }
    }

    private void SetTileHere(byte tile) => common.SetPuzzleTile(room, (byte)room.GetPackedPosition(ScriptPosition), tile);
}
