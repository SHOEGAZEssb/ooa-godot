
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateCrownChestRewards()
    {
        // chestData.s: $9b/$54 boss key31:03, $a5/$53 Cane04:00,
        // $ad/$8b compass32:02, $be/$17 map33:02.
        foreach (var test in new[]
        {
            (Room: 0x9b, Position: 0x54, Treasure: 0x31, SubId: 3, SpawnMode: 3),
            (Room: 0xa5, Position: 0x53, Treasure: 0x04, SubId: 0, SpawnMode: 3),
            (Room: 0xad, Position: 0x8b, Treasure: 0x32, SubId: 2, SpawnMode: 6),
            (Room: 0xbe, Position: 0x17, Treasure: 0x33, SubId: 2, SpawnMode: 6)
        })
        {
            _saveData.SetRoomFlag(4, test.Room, OracleSaveData.RoomFlagItem, false);
            LoadValidationRoom(4, test.Room);
            Vector2 point = new((test.Position & 15) * 16 + 8, (test.Position >> 4) * 16 + 8);
            // isolate the reward consumer after puzzle completion. Pattern
            // creation is checked separately by CrownPatternChests.
            if (test.Room is 0x9b or 0xa5)
                _currentRoom.SetPositionTileAndCollision(point, 0xf1, null, (long)_animationTicks);
            FailIf(_currentRoom.GetMetatile(point) != 0xf1 || _rooms.CurrentDungeonIndex != 5,
                "Crown reward must use its source chest and dungeon index5.");
            _player.WarpTo(point + Vector2.Down * 16);
            FailIf(_currentRoom.IsSolid(_player.Position), "Chest approach must start on actual south-side floor.");
            StepGameplayUpdates(4, Vector2.Up, [], [], false);
            FailIf(_currentRoom.IsSolid(_player.Position), "Chest approach must not enter solid geometry.");
            bool Owns(int dungeon) => test.Treasure switch
            {
                0x31 => _inventory.HasDungeonBossKey(dungeon),
                0x32 => _inventory.HasDungeonCompass(dungeon),
                0x33 => _inventory.HasDungeonMap(dungeon),
                _ => _inventory.HasTreasure(TreasureId.CaneOfSomaria)
            };
            bool otherDungeon = Owns(4);
            int keys = _inventory.GetDungeonSmallKeys(5);
            FailIf(Owns(5), $"Crown reward${test.Treasure:x2} fixture must begin unowned.");
            ApproachTileWall();
            FailIf(!TryInteract(_player) || !_interactions.ChestRewardActive,
                $"Crown4:{test.Room:x2}/${test.Position:x2} chest must open from reachable floor.");
            Vector2 heldPosition = _player.Position;
            int pushCounter = _keyDoors.RemainingPushFrames;
            // treasure.s mode03 rises for 32 updates after two setup visits;
            // mode06 stays hidden for 15 updates after its load visit and
            // requests the source state04 hold on the grant. Both own the
            // input gate while the reserved interaction is active.
            var record = _treasures.GetObject(test.Treasure, test.SubId);
            FailIf(((record.NativeFlags >> 4) & 7) != test.SpawnMode,
                "Crown chest fixture must use its imported native reward mode.");
            int preGrantUpdates = test.SpawnMode == TreasureSpawnMode.FromChestB ? 15 : 33;
            StepGameplayUpdates(preGrantUpdates, Vector2.Down, [], [], true);
            FailIf(Owns(5) || _player.Position != heldPosition ||
                _keyDoors.RemainingPushFrames != pushCounter ||
                _interactions.ChestReward is not { } reward || reward.Visible != (test.SpawnMode == 3),
                $"Chest mode {test.SpawnMode} must retain reward ownership, visibility and Link's tile-input gate through update{preGrantUpdates}.");
            StepGameplayUpdates(1, Vector2.Down, [], [], false);
            FailIf(!Owns(5) || !_dialogue.IsOpen || !_saveData.HasRoomFlag(4, test.Room, OracleSaveData.RoomFlagItem) ||
                _inventory.GetDungeonSmallKeys(5) != keys || test.Treasure != 0x04 && Owns(4) != otherDungeon,
                $"Crown reward${test.Treasure:x2} must grant exactly its inventory entry and preserve other dungeon data.");
            if (test.SpawnMode == TreasureSpawnMode.FromChestB)
                FailIf(_runtimeState.ReadField("wLinkForceState") != 4 || _runtimeState.ReadField("wcc50") != 0x81,
                    "The delayed map/compass grant must request the native two-handed item-get pose.");
            StepGameplayUpdates(10, Vector2.Down, [], [], true);
            FailIf(_player.Position != heldPosition || !_interactions.ChestRewardActive ||
                _keyDoors.RemainingPushFrames != pushCounter,
                "Chest dialogue must retain the reward and block movement/tile dispatch.");
            _dialogue.Close();
            StepGameplayUpdates(1, Vector2.Down, [], [], false);
            FailIf(_interactions.ChestRewardActive || _player.Position != heldPosition ||
                _keyDoors.RemainingPushFrames != pushCounter,
                "The cleanup update must delete the reserved reward after Link's blocked update.");
            FailIf(TryInteract(_player), "An opened Crown chest must not grant its reward twice.");
            StepGameplayUpdates(1, Vector2.Down, [], [], false);
            FailIf(_player.Position.Y <= heldPosition.Y || _inventory.GetDungeonSmallKeys(5) != keys,
                "Link must resume normal input on the update after chest cleanup without consuming a key.");
            LoadValidationRoom(0, 0x60);
            LoadValidationRoom(4, test.Room);
            FailIf(!Owns(5) || _currentRoom.GetMetatile(point) != 0xf0,
                "Crown chest ownership and its opened tile must persist on re-entry.");
        }
        LoadValidationRoom(0, 0x60);
    }
}
