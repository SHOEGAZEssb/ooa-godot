namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedRewardReentrySlotsRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, _) =>
            {
                bool ages = game == OracleGame.Ages;
                int roomId = ages ? 0x18 : 0x0b, scriptSlot = ages ? 4 : 2;
                if (ages) root.LoadDebugRoom(4, roomId);
                else root._seasonsGameplay!.DebugTravel(4, roomId);
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var world = session.Entities;
                var player = root._scene.Player;
                var room = rooms.GetRoom(4, roomId);
                rooms.SaveData.SetRoomFlag(4, roomId, OracleSaveData.RoomFlag80);
                world.Clear();
                world.BeginScreenTransition(4, room, Vector2.Right * room.Width, player);
                var script = world.EntityAdapters<DungeonScriptRoomEntity>().Single();
                var portal = world.EntityAdapters<MinibossPortalRoomEntity>().Single();
                FailIf(world.InteractionSlots.IndexOf(script) != scriptSlot ||
                    world.InteractionSlots.IndexOf(portal) != scriptSlot + 1,
                    $"{game}: imported defeated miniboss placement must allocate its script before the portal.");
                foreach (var entity in world.EntityAdapters<IRoomEntity>().Where(e => e != script && e != portal).ToArray())
                    world.RetireEntity(entity);
                var native = new BraceletRom(room, player.PrecisePosition, ObjectDirection.Up, session.Inventory.ActiveRing, game: game);
                native.LoadSave(rooms.SaveData); native.LoadDungeon(1);
                native.SetNativeByte(rooms.RuntimeState.FieldAddress("wActiveGroup"), 4);
                native.SetNativeByte(rooms.RuntimeState.FieldAddress("wActiveRoom"), (byte)roomId);
                native.SetNativeByte(rooms.RuntimeState.FieldAddress("wScrollMode"), 8);
                rooms.RuntimeState.SetField("wScrollMode", 8);
                int at = 0xd040 + scriptSlot * 256, portalAt = at + 256;
                native[at] = native[portalAt] = 1;
                native[at + 1] = InteractionId.DungeonScript;
                native[at + 2] = (byte)(ages ? 2 : 0);
                native[at + 11] = (byte)(ages ? 0x58 : 0x68);
                native[at + 13] = (byte)(ages ? 0x78 : 0x80);
                native[portalAt + 1] = 0x7e;
                native[portalAt + 11] = 0x58; native[portalAt + 13] = 0x78;
                for (int visit = 1; visit <= 3; visit++)
                {
                    if (visit == 3)
                    {
                        world.FinishScreenTransition();
                        rooms.RuntimeState.SetField("wScrollMode", 1);
                        native.SetNativeByte(rooms.RuntimeState.FieldAddress("wScrollMode"), 1);
                    }
                    native.AdvanceInteractions(visit);
                    using (var pass = world.RunObjectPass(FixedUpdateClock.UpdateDelta, player))
                        while (pass.MoveNext()) { }
                    FailIf(script.Finished != (native[at] == 0) ||
                        world.InteractionSlots.IndexOf(portal) != scriptSlot + 1 || native[portalAt] == 0,
                        $"{game}: reentry visit {visit} differs in reward retirement or resident portal slot.");
                }
                FailIf(!script.Finished, $"{game}: original completed reward script must retire without reallocating its portal.");
                var memory = rooms.RuntimeState;
                // Stage identical off-portal position and collision admission;
                // execute the actual interaction to leave state2, then contact
                // the portal on the same physical slot.
                player.WarpTo(portal.Node.Position + Vector2.Down * 24);
                void PlaceNative(Vector2 position)
                {
                    native.Word(0xd00a, (int)(position.Y * 256));
                    native.Word(0xd00c, (int)(position.X * 256));
                }
                PlaceNative(player.PrecisePosition);
                world.EnableLinkCollisionsAndMenu();
                foreach (string field in new[] { "wDisabledObjects", "wMenuDisabled", "wDisableLinkCollisionsAndMenu", "wLinkDeathTrigger", "wcc95", "wLinkInAir" })
                {
                    memory.SetField(field, 0);
                    native.SetNativeByte(memory.FieldAddress(field), 0);
                }
                native[0xd024] = 0x80;
                void StepPortal(int visit)
                {
                    native.AdvanceInteractions(visit);
                    using var pass = world.RunObjectPass(FixedUpdateClock.UpdateDelta, player);
                    while (pass.MoveNext()) { }
                    var captured = TasObjectSlots.Capture(session, player, true).Slots["interaction"][scriptSlot + 1];
                    foreach (var (field, expected) in new (string, int)[]
                    {
                        ("enabled", native[portalAt]), ("id", native[portalAt + 1]), ("subid", native[portalAt + 2]),
                        ("state", native[portalAt + 4]), ("x_fixed", native.Word(portalAt + 12)),
                        ("y_fixed", native.Word(portalAt + 10)), ("visible_flags", native[portalAt + 0x1a]),
                        ("collision_radius_y", native[portalAt + 0x26]), ("collision_radius_x", native[portalAt + 0x27]),
                        ("anim_counter", native[portalAt + 0x20]), ("anim_parameter", native[portalAt + 0x21])
                    })
                        FailIf(!captured.fields.TryGetValue(field, out object? observed) || observed is null ||
                            Convert.ToInt32(observed) != expected, $"{game}: actual miniboss portal {field} differs.");
                    if (native[portalAt + 4] == 3)
                        FailIf(!captured.fields.TryGetValue("counter1", out object? counter) ||
                            Convert.ToInt32(counter) != native[portalAt + 6], $"{game}: actual portal spin countdown differs.");
                }
                StepPortal(4);
                FailIf(native[portalAt + 4] != 1 || !player.CanEnterMinibossPortal,
                    $"{game}: staged off-portal position must admit the original portal's waiting state.");
                player.SetScriptedPosition(portal.Node.Position);
                PlaceNative(player.PrecisePosition);
                memory.SetWramByte(0xd01a, 0xc1);
                native[0xd01a] = 0xc1;
                StepPortal(5);
                FailIf(native[portalAt + 4] != 3 || native[0xd01a] != 0x82 ||
                    !player.NativeLinkVisibilityPublished || memory.ReadWramByte(0xd01a) != native[0xd01a] ||
                    memory.ReadField("wLinkForceState") != native.ReadNativeByte(memory.FieldAddress("wLinkForceState")),
                    $"{game}: portal interaction must publish the actual $82 visibility byte on contact, before Link state08.");
                for (int visit = 6; visit <= 9; visit++) StepPortal(visit);

            });
    }

    [Godot.IgnoreMember]
    private void ValidateAgesDungeonRewardsRom()
    {
        const int group = 4, flags = 0xc900, enemyCount = 0xcdd1, control = 0xcbca;
        const int wing = 0x2b, miniboss = 0x34, boss = 0x13;
        const int portal = 0x7e, heartY = 0x58, wingHeartY = 0x98;
        foreach (bool batched in new[] { false, true })
        foreach (var (room, dungeon, subId) in new[] { (miniboss, 2, 2), (boss, 1, 3), (wing, 2, 3) })
        foreach (bool reentry in new[] { false, true })
        {
            if (room == miniboss && reentry) continue;
            ReinitializeGameplayForValidation();
            _saveData.SetRoomFlag(group, room, OracleSaveData.RoomFlag80, reentry);
            LoadValidationRoom(room == wing ? 6 : group, room);
            _player.WarpTo(new(24, 88));
            var reward = _entities.EntityAdapters<DungeonScriptRoomEntity>().Single();
            // Stage the counted death handoff, keeping the real parser's reward slot and tile layout.
            foreach (var entity in _entities.EntityAdapters<IRoomEntity>().Where(e => e != reward).ToArray())
                _entities.RetireEntity(entity);
            int slot = _entities.InteractionSlots.RequireIndex(reward);
            int at = 0xd040 + slot * 256;
            _entities.DisableLinkCollisionsAndMenu();
            _entities.SetNativeRoomEnemyCount(1);
            var native = new BraceletRom(_currentRoom, _player.Position, 0, 0xff);
            native.LoadSave(_saveData);
            native.LoadDungeon(dungeon);
            native[0xcc2d] = (byte)_currentRoom.Group;
            native[0xcc30] = (byte)room;
            native[0xcd00] = 1;
            native[control] = native[enemyCount] = 1;
            native[at] = 1;
            native[at + 1] = InteractionId.DungeonScript;
            native[at + 2] = (byte)subId;
            native[at + 11] = 0x58;
            native[at + 13] = 0x78;
            if (room == wing && !reentry)
            {
                // Head Thwomp normally closes the left ladder on initialization.
                _currentRoom.SetPositionTileAndCollision(new(0x48, 0xa8), 0x3d, null, 0);
                native[0xcfa4] = 0x3d;
            }
            int tick = 0;
            void Compare()
            {
                native.AdvanceInteractions(_entities.FrameCounter);
                tick++;
                string context = $"Ages INTERAC $20:${subId:x2} room ${room:x2}, reentry={reentry}, batch={batched}, update {tick}";
                var children = Enumerable.Range(2, ObjectSlotPool.Capacity - 2).Select(i => 0xd040 + i * 256)
                    .Where(address => native[address] != 0).ToArray();
                var child = children.SingleOrDefault(address => native[address + 1] == (room == miniboss ? portal : InteractionId.Treasure));
                bool spawned = room == miniboss ? _entities.Entities<MinibossPortal>().Any() : _entities.Entities<GroundTreasurePickup>().Any();
                bool retired = native[at] == 0 || native[at + 1] != InteractionId.DungeonScript;
                if (native[at] == 0)
                    FailIf(_runtimeState.ReadWramByte(at) != 0, $"{context}: retired page ${at:x4} is still enabled.");
                FailIf(reward.Finished != retired || spawned != (child != 0) ||
                    _saveData.GetRoomFlags(group, room) != native[flags + room] ||
                    _entities.LinkCollisionsAndMenuDisabled != (native[control] != 0),
                    $"{context}: finished {reward.Finished}/{retired}, reward {spawned}/${child:x4}, " +
                    $"flags ${_saveData.GetRoomFlags(group, room):x2}/${native[flags + room]:x2}, lock {_entities.LinkCollisionsAndMenuDisabled}/{native[control]}.");
                if (!retired)
                    foreach (int offset in new[] { 1, 2, 4, 6, 7, 11, 13 })
                        FailIf(_runtimeState.ReadWramByte(at + offset) != native[at + offset],
                            $"{context}: ${at + offset:x4} = ${_runtimeState.ReadWramByte(at + offset):x2}/${native[at + offset]:x2}.");
                if (room == wing)
                {
                    foreach (int tile in new[] { 0xa4, 0xaa })
                        FailIf(_currentRoom.Layout[tile] != native[0xcf00 + tile],
                            $"{context}: stair ${tile:x2} = ${_currentRoom.Layout[tile]:x2}/${native[0xcf00 + tile]:x2}.");
                    // The treasure puff can reuse the script's lower page after the two stair puffs.
                    var expected = children.Where(address => native[address + 1] == InteractionId.Puff)
                        .Select(address => (address, new Vector2(native[address + 13], native[address + 11])));
                    var actual = _entities.InteractionSlots.OccupiedSlots()
                        .Where(pair => pair.Entity.PresentationNode is StationaryDebrisEffect)
                        .Select(pair => (0xd040 + pair.Index * 256, pair.Entity.Node.Position));
                    FailIf(!actual.SequenceEqual(expected),
                        $"{context}: puffs [{string.Join(", ", actual)}] / [{string.Join(", ", expected)}].");
                }
            }
            StepGameplayUpdates(3, Vector2.Zero, batched: batched, afterUpdate: Compare);
            if (!reentry)
            {
                _entities.SetNativeRoomEnemyCount(0);
                native[enemyCount] = 0;
                int updates = room == miniboss ? 24 : room == wing ? 9 : 5;
                StepGameplayUpdates(updates, Vector2.Zero, batched: batched, afterUpdate: Compare);
            }
            FailIf(!reward.Finished || _entities.LinkCollisionsAndMenuDisabled ||
                !_saveData.HasRoomFlag(group, room, OracleSaveData.RoomFlag80),
                $"Ages room ${room:x2}: reward must publish flag $80 and release Link.");
            if (room != miniboss)
            {
                var heart = _entities.Entities<GroundTreasurePickup>().Single();
                FailIf(heart.Position != new Vector2(0x78, room == wing ? wingHeartY : heartY) ||
                    heart.Record.TreasureObject != "TREASURE_OBJECT_HEART_CONTAINER_00",
                    $"Ages room ${room:x2}: expected heart container, got {heart.Record.TreasureObject} at {heart.Position}.");
            }
        }
    }
}
