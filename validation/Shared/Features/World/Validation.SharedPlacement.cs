using System.Reflection;

namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedShutterEntryGateRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, root =>
            {
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var entities = session.Entities;
                // Subrosia $1:39 uses $7b for lava, not a shutter. The other
                // non-dungeon and dungeon rows stage the same numeric tile IDs
                // to compare the original outer caller and dungeon-index gates.
                var cases = game == OracleGame.Ages
                    ? new[] { (0,0x33,false), (4,0xa6,true) }
                    : new[] { (1,0x39,false), (4,0xe0,false), (4,0x5f,true) };
                foreach (var (group, id, eligible) in cases)
                {
                    if (game == OracleGame.Ages) root.LoadDebugRoom(group,id);
                    else root._seasonsGameplay!.DebugTravel(group,id);
                    var room = rooms.CurrentRoom;
                    int dungeon = rooms.CurrentDungeonIndex;
                    const int packed = 0x30;
                    var tilePosition = OracleRoomData.MetatileCenter(packed);
                    foreach (byte tile in new byte[] {0x7b,0x7f})
                    {
                        if (game == OracleGame.Seasons && group == 1 && tile == 0x7b)
                            FailIf(room.GetMetatile(tilePosition) != tile || room.IsSolid(tilePosition),
                                "Subrosia temple's actual lava $7b must be present before entering.");
                        else room.SetPositionTileAndCollision(tilePosition,tile,null,0);
                        var native = new BraceletRom(room,new(154,59),1,0xff,game:game);
                        native.LoadSave(rooms.SaveData);
                        native[0xcc2d] = (byte)group;
                        native[0xcc39] = unchecked((byte)dungeon);
                        native[0xcd00] = 8; native[0xcd02] = 1;
                        native.CopyRoom(room);
                        native.ApplyRoomTileSubstitutions();
                        entities.Clear();
                        entities.LoadRoom(group,room,EnemyPlacementContext.Scrolling(Vector2I.Right,packed));
                        byte expected = eligible ? tile == 0x7b ? (byte)0xa0 : (byte)0x5d : tile;
                        FailIf(native[0xcf00+packed] != expected || room.GetMetatile(tilePosition) != expected,
                            $"{game} ${group:x1}:{id:x2} dungeon={dungeon}, tile ${tile:x2}: ROM ${native[0xcf00+packed]:x2}, clone ${room.GetMetatile(tilePosition):x2}, expected ${expected:x2}.");
                        if (eligible && tile == 0x7b)
                        {
                            // The tile substitution is separate from the
                            // placed close-after-entry controller. Isolate
                            // the same source $1e:$13 adapter in both games.
                            entities.Clear();
                            var data=DungeonPuzzleDatabase.For(rooms.AssetRoot);
                            var record=new DungeonMechanicDatabaseRecord(group,id,0,0x1e,0x13,packed,0,TriggerPredicate.None,true);
                            int entryScratch=rooms.RuntimeState.FieldAddress("wTmpcfc0");
                            var door=new DungeonDoorRoomEntity(rooms.RuntimeState,record,room,data,()=>0,entities.TriggerIsActive,
                                entities.ToScreen,entities.AnimationTick,entities.OnSoundRequested,EnemyPlacementContext.Scrolling(Vector2I.Right,packed),
                                true,rooms.TrySetTile,entities.UpdateBossShutterSignal,entities.IsScriptTextActive,entities.IsOutgoingEntity,
                                ()=>entities.DoorPaletteFadeActive,flipEntryScratch:()=>rooms.RuntimeState.SetWramByte(entryScratch,
                                    (byte)(rooms.RuntimeState.ReadWramByte(entryScratch)^data.DoorEntryScratchMask)));
                            entities.AddEntity(door);
                            // The shared entry script fixture starts after
                            // the original tile substitution, on open floor.
                            room.SetPositionTileAndCollision(tilePosition,0xa0,0,0);
                            native.CopyRoom(room);
                            for(int page=0xd0;page<=0xdf;page++)native[page*256+0x40]=0;
                            native.ParseObjectStream([0xf2,0x1e,0x13,packed,0,0xff]);
                            int slot=entities.InteractionSlots.RequireIndex(door), at=0xd040+slot*256;
                            var player=root._scene.Player;
                            player.WarpTo(new(154,59),recordSafe:false);
                            rooms.RuntimeState.SetField("wScrollMode",1); native[0xcd00]=1;
                            rooms.RuntimeState.SetField("wDisabledObjects",0); native[0xcc8a]=0;
                            int scratch=rooms.RuntimeState.FieldAddress("wTmpcfc0");
                            rooms.RuntimeState.SetWramByte(scratch,0xa4); native.SetNativeByte(scratch,0xa4);
                            for(int visit=0;visit<24;visit++)
                            {
                                entities.UpdateNativeInteractionPass(player,entities.FrameCounter+visit);
                                native.AdvanceInteractions(entities.FrameCounter+visit);
                                FailIf(door.Finished != (native[at]==0),$"{game}: entry shutter script retirement differs at visit {visit}.");
                                if(door.Finished)break;
                                var fields=TasObjectSlots.CaptureSlot(session,player,true, "interaction", slot).fields;
                                foreach(var (name,offset) in new (string,int)[] { ("state",4),("substate",5) })
                                    FailIf(!fields.TryGetValue(name,out var value)||Convert.ToInt32(value)!=native[at+offset],
                                        $"{game}: entry shutter {name} {value}/{native[at+offset]} differs at visit {visit}, cursor {door.NativeScriptCursor:x4}/{native.Word(at+0x18):x4}, tile {room.Layout[packed]:x2}/{native[0xcf00+packed]:x2}.");
                                FailIf(!fields.TryGetValue("related_obj2",out var cursor)||Convert.ToInt32(cursor)!=native.Word(at+0x18),
                                    $"{game}: actual entry shutter continuation differs at visit {visit}.");
                            }
                            FailIf(!door.Finished || rooms.RuntimeState.ReadWramByte(scratch)!=native.ReadNativeByte(scratch),
                                $"{game}: source entry shutter must flip actual scratch and retire.");
                        }
                    }
                }
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedDungeonTitleActorRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, root =>
            {
                bool ages = game == OracleGame.Ages;
                // Both original room streams start with
                // obj_Interaction $12 $00 $88 $78.
                if (ages) root.LoadDebugRoom(4, 0xbb);
                else root._seasonsGameplay!.DebugTravel(4, 0x1c);
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var world = session.Entities;
                var memory = rooms.RuntimeState;
                var player = root._scene.Player;
                player.WarpTo(new(120, 160));
                memory.SetField("wScrollMode", 2);
                world.LoadRoom(4, rooms.CurrentRoom, EnemyPlacementContext.FromWarpDestination(0xff));
                var entrance = world.EntityAdapters<DungeonEntranceRoomEntity>().Single();
                foreach (var actor in world.EntityAdapters<IRoomEntity>().Where(entity => entity != entrance).ToArray())
                    world.RetireEntity(actor);
                var native = new BraceletRom(rooms.CurrentRoom, player.PrecisePosition, 0, 0xff, game: game);
                native.LoadSave(rooms.SaveData);
                native.SetNativeByte(memory.FieldAddress("wDungeonIndex"), (byte)rooms.CurrentDungeonIndex);
                native.SetNativeByte(memory.FieldAddress("wScrollMode"), 2);
                native.ParseObjectStream([0xf2, 0x12, 0, 0x88, 0x78, 0xff]);
                int slot = world.InteractionSlots.RequireIndex(entrance);
                int at = 0xd040 + slot * 256;
                for (int visit = 0; visit < 2; visit++)
                {
                    var captured = TasObjectSlots.CaptureSlot(session, player, true, "interaction", slot);
                    foreach (var (field, offset) in new (string, int)[] { ("enabled",0), ("id",1), ("subid",2), ("state",4) })
                        FailIf(!captured.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != native[at + offset],
                            $"{game}: dungeon title source {field} differs.");
                    FailIf(Convert.ToInt32(captured.fields["x_fixed"]) != native.Word(at + 12) ||
                        Convert.ToInt32(captured.fields["y_fixed"]) != native.Word(at + 10),
                        $"{game}: dungeon title must retain source collision position.");
                    if (visit == 1)
                    {
                        FailIf(entrance.NativeState != 1 ||
                            Convert.ToInt32(captured.fields["collision_radius_y"]) != native[at + 0x26] ||
                            Convert.ToInt32(captured.fields["collision_radius_x"]) != native[at + 0x27],
                            $"{game}: initialized dungeon title radii differ from ROM.");
                        break;
                    }
                    native.AdvanceInteractions(world.FrameCounter);
                    world.UpdateNativeInteractionPass(player, world.FrameCounter, lcdDisabled: true);
                }
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedShutterSourceLayoutRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, root =>
            {
                bool ages = game == OracleGame.Ages;
                const int group = 4;
                int roomId = ages ? 0x9d : 0x6a, packed = ages ? 0xa7 : 0x05;
                int subid = ages ? 0x0a : 0x08;
                if (ages) root.LoadDebugRoom(group, roomId);
                else root._seasonsGameplay!.DebugTravel(group, roomId);
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var room = rooms.CurrentRoom;
                var world = session.Entities;
                var player = root._scene.Player;
                var memory = rooms.RuntimeState;
                var data = DungeonPuzzleDatabase.For(rooms.AssetRoot);
                var point = OracleRoomData.MetatileCenter(packed);
                if (!ages)
                    FailIf(room.GetMetatile(point) != data.OpenTile || room.IsSolid(point),
                        "Seasons D4's actual source north door is already open and must survive object parsing.");
                foreach (bool initiallyOpen in new[] { true, false })
                foreach (int initialEnemyCount in new[] { 0, 1 })
                {
                    int enemyCount = initialEnemyCount;
                    world.Clear(); root._scene.Dialogue.Close();
                    player.WarpTo(new(120, 80));
                    byte tile = (byte)(initiallyOpen ? data.OpenTile : data.ClosedTile(subid));
                    room.SetPositionTileAndCollision(point, tile, null, 0);
                    var record = new DungeonMechanicDatabaseRecord(group, roomId, 0, InteractionId.DoorController,
                        subid, packed, 0, TriggerPredicate.None, true);
                    var native = new BraceletRom(room, player.PrecisePosition, 0, 0xff, game: game);
                    native.LoadSave(rooms.SaveData);
                    native[0xcd00] = 1;
                    native.SetNativeByte(memory.FieldAddress("wNumEnemies"), (byte)enemyCount);
                    var door = new DungeonDoorRoomEntity(memory, record, room, data, () => enemyCount, _ => false,
                        world.ToScreen, world.AnimationTick, world.OnSoundRequested, default, true, rooms.TrySetTile,
                        world.UpdateBossShutterSignal, world.IsScriptTextActive, world.IsOutgoingEntity, () => world.DoorPaletteFadeActive);
                    world.AddEntity(door);
                    FailIf(room.GetMetatile(point) != tile, $"{game}: an INTERAC$1e allocation must preserve the layout it observes.");
                    int at = 0xd040 + world.InteractionSlots.RequireIndex(door) * 0x100;
                    native.SetNativeByte(at, 1); native.SetNativeByte(at + 1, InteractionId.DoorController);
                    native.SetNativeByte(at + 2, (byte)subid); native.SetNativeByte(at + 0x0b, (byte)packed);
                    bool visitedCall = false, visitedWait = false;
                    void CompareCapture()
                    {
                        var captured = TasObjectSlots.CaptureSlot(session, player, true, "interaction", (at >> 8) & 15);
                        foreach (var (field, offset) in new (string, int)[] {
                            ("enabled", 0), ("id", 1), ("subid", 2), ("state", 4), ("substate", 5),
                            ("counter1", 6), ("counter2", 7), ("angle", 9), ("speed", 0x10) })
                            FailIf(captured.fields[field] is not int value || value != native.ReadNativeByte(at + offset),
                                $"{game}: shutter {field} differs from ROM, state {door.NativeState}.");
                        if (door.NativeState != 0)
                        {
                            FailIf(!captured.fields.TryGetValue("related_obj2", out var scriptCursor) ||
                                Convert.ToInt32(scriptCursor) != native.Word(at + 0x18),
                                $"{game}: enemy shutter live script continuation {door.NativeScriptCursor:x4}/{native.Word(at + 0x18):x4} differs.");
                            if (door.NativeScriptReturn is int returnAddress)
                            {
                                visitedCall = true;
                                FailIf(returnAddress != native.Word(at + 0x35) ||
                                    Convert.ToInt32(captured.fields["var35"]) != native[at + 0x35] ||
                                    Convert.ToInt32(captured.fields["var36"]) != native[at + 0x36],
                                    $"{game}: enemy shutter active script return differs.");
                            }
                            visitedWait |= door.NativeState == 1 && door.NativeCounter > 0;
                            FailIf(Convert.ToInt32(captured.fields["var3e"]) != native.ReadNativeByte(at + 0x3e),
                                $"{game}: shutter packed tile selector differs from ROM.");
                            FailIf(Convert.ToInt32(captured.fields["collision_radius_y"]) != native.ReadNativeByte(at + 0x26) ||
                                Convert.ToInt32(captured.fields["collision_radius_x"]) != native.ReadNativeByte(at + 0x27),
                                $"{game}: shutter script's contact radii differ from ROM.");
                            FailIf(Convert.ToInt32(captured.fields["x_fixed"]) != native.Word(at + 12) ||
                                Convert.ToInt32(captured.fields["y_fixed"]) != native.Word(at + 10),
                                $"{game}: shutter's converted position differs from ROM.");
                        }
                    }
                    CompareCapture();
                    int finish = 0;
                    for (int visit = 1; visit <= 48; visit++)
                    {
                        if (initialEnemyCount != 0 && visit == 20)
                        {
                            enemyCount = 0;
                            native.SetNativeByte(memory.FieldAddress("wNumEnemies"), 0);
                        }
                        native.AdvanceInteractions(world.FrameCounter);
                        world.UpdateNativeInteractionPass(player, world.FrameCounter);
                        FailIf(door.Finished != (native.ReadNativeByte(at) == 0) ||
                            room.GetMetatile(point) != native.ReadNativeByte(0xcf00 + packed),
                            $"{game}: source layout {tile:x2}, enemy-shutter visit {visit} differs from native lifetime/tile.");
                        if (door.Finished)
                        {
                            FailIf(memory.ReadWramByte(at) != 0,
                                $"{game}: native shutter deletion must clear the physical page.");
                            finish = visit; break;
                        }
                        CompareCapture();
                    }
                    if (initialEnemyCount == 0)
                        FailIf(finish != (initiallyOpen ? 5 : 11),
                            $"{game}: already-open shutter must delete without an invented six-update animation.");
                    else
                        FailIf(finish <= 20 || !visitedCall || !visitedWait,
                            $"{game}: enemy shutter must run the shared respawn call, wait for the real count, and execute its solve delay.");
                }
                // Shared rail shutters use the same physical dispatcher in
                // both originals. Stage each layer's real tile input, then
                // execute opening or closing to retirement.
                foreach (bool opener in new[] { true, false })
                foreach (int closedTile in new[] { 0x7c, 0x7d, 0x7e, 0x7f })
                {
                    world.Clear(); root._scene.Dialogue.Close();
                    player.WarpTo(new(120, 80));
                    int tile = opener ? closedTile : DungeonShutterEntry.MinecartOpenTile(closedTile);
                    room.SetPositionTileAndCollision(point, (byte)tile, null, 0);
                    var native = new BraceletRom(room, player.PrecisePosition, 0, 0xff, game: game);
                    native.LoadSave(rooms.SaveData);
                    native[0xcd00] = 1;
                    var door = new MinecartShutterRoomEntity(packed, closedTile, opener, room, data,
                        world.ToScreen, world.AnimationTick, world.OnSoundRequested, rooms.TrySetTile,
                        world.UpdateBossShutterSignal, () => world.DoorPaletteFadeActive, world.IsScriptTextActive);
                    world.AddEntity(door);
                    int index = world.InteractionSlots.RequireIndex(door), at = 0xd040 + index * 256;
                    native[at] = 1; native[at+1] = InteractionId.DoorController;
                    native[at+2] = (byte)(opener ? 0 : closedTile - 0x70);
                    native[at+0x0b] = (byte)packed;
                    if (opener) native[at+9] = (byte)((closedTile - 0x70) * 2);
                    for (int visit = 0; visit < 24; visit++)
                    {
                        FailIf(door.Finished != (native[at] == 0),
                            $"{game}: rail shutter lifetime at visit {visit} differs.");
                        if (door.Finished) break;
                        var captured = TasObjectSlots.CaptureSlot(session, player, true, "interaction", index);
                        foreach (var (field, offset) in new (string, int)[] {
                            ("enabled", 0), ("id", 1), ("subid", 2), ("state", 4), ("substate", 5),
                            ("counter1", 6), ("angle", 9), ("collision_radius_y", 0x26),
                            ("collision_radius_x", 0x27), ("var3e", 0x3e) })
                            if (captured.fields.TryGetValue(field, out var value))
                                FailIf(Convert.ToInt32(value) != native[at + offset],
                                    $"{game}: rail shutter {field} at visit {visit}: {value}/{native[at + offset]}.");
                        FailIf(captured.occupied != true || !captured.fields.ContainsKey("id") ||
                            !captured.fields.ContainsKey("state"),
                            $"{game}: physical rail shutter identity is missing.");
                        if (door.NativeState != 0)
                            FailIf(Convert.ToInt32(captured.fields["x_fixed"]) != native.Word(at+12) ||
                                Convert.ToInt32(captured.fields["y_fixed"]) != native.Word(at+10),
                                $"{game}: rail shutter actual position differs.");
                        native.AdvanceInteractions(world.FrameCounter);
                        world.UpdateNativeInteractionPass(player, world.FrameCounter);
                        FailIf(room.GetMetatile(point) != native[0xcf00+packed],
                            $"{game}: rail shutter layout at visit {visit} differs.");
                    }
                    FailIf(!door.Finished || native[at] != 0,
                        $"{game}: rail shutter must finish and release its physical allocation.");
                }
                // Trigger-controlled doors consume var3d; enemy-count doors
                // do not, although the original allocator writes both.
                foreach (int trigger in new[] { 0, 3, 7 })
                {
                    world.Clear(); root._scene.Dialogue.Close();
                    int triggerSubid = 4;
                    bool triggerActive = true;
                    room.SetPositionTileAndCollision(point, (byte)data.ClosedTile(triggerSubid), null, 0);
                    var record = new DungeonMechanicDatabaseRecord(group, roomId, 0, InteractionId.DoorController,
                        triggerSubid, packed, trigger, TriggerPredicate.None, true);
                    var door = new DungeonDoorRoomEntity(memory, record, room, data, () => 1,
                        bit => triggerActive && bit == trigger, world.ToScreen, world.AnimationTick, world.OnSoundRequested,
                        default, true, rooms.TrySetTile);
                    world.AddEntity(door);
                    int index = world.InteractionSlots.RequireIndex(door), at = 0xd040 + index * 256;
                    var native = new BraceletRom(room, player.PrecisePosition, 0, 0xff, game: game);
                    native.LoadSave(rooms.SaveData);
                    native[0xcd00] = 1;
                    native[at] = 1; native[at+1] = InteractionId.DoorController;
                    native[at+2] = (byte)triggerSubid; native[at+0x0b] = (byte)packed;
                    native[at+0x0d] = (byte)trigger;
                    native.SetNativeByte(memory.FieldAddress("wActiveTriggers"), (byte)(1 << trigger));
                    native.SetNativeByte(memory.FieldAddress("wTmpcfc0") + 1, 0);
                    memory.SetField("wTmpcfc0", 0, 1);
                    native.AdvanceInteractions(world.FrameCounter);
                    world.UpdateNativeInteractionPass(player, world.FrameCounter);
                    var observed = TasObjectSlots.CaptureSlot(session, player, true, "interaction", index);
                    FailIf(door.NativeState == 0 || observed.fields["var3d"] is not int mask ||
                        mask != native[at+0x3d] || mask != (1 << trigger),
                        $"{game}: trigger shutter must use the original state-zero trigger mask.");
                    FailIf(Convert.ToInt32(observed.fields["var3e"]) != native[at + 0x3e],
                        $"{game}: trigger shutter must retain the packed tile selector.");
                    FailIf(Convert.ToInt32(observed.fields["collision_radius_y"]) != native[at + 0x26] ||
                        Convert.ToInt32(observed.fields["collision_radius_x"]) != native[at + 0x27],
                        $"{game}: trigger shutter must publish the original contact radii.");
                    bool sawCall = false, sawOpen = false, sawClose = false;
                    for (int visit = 0; visit < 48; visit++)
                    {
                        var capture = TasObjectSlots.CaptureSlot(session, player, true, "interaction", index);
                        FailIf(door.Finished || native[at] == 0 || door.NativeState != native[at + 4] ||
                            door.NativeSubstate != native[at + 5] || door.NativeCounter != native[at + 6] ||
                            door.NativeScriptCursor != native.Word(at + 0x18) ||
                            Convert.ToInt32(capture.fields["related_obj2"]) != native.Word(at + 0x18) ||
                            memory.ReadField("wTmpcfc0", 1) != native.ReadNativeByte(memory.FieldAddress("wTmpcfc0") + 1) ||
                            room.GetMetatile(point) != native[0xcf00+packed],
                            $"{game}: trigger shutter {trigger} actual script continuation, decision, or tile differs at visit {visit}.");
                        if (door.NativeScriptReturn is int returnAddress)
                        {
                            sawCall = true;
                            FailIf(returnAddress != native.Word(at + 0x35) ||
                                Convert.ToInt32(capture.fields["var35"]) != native[at + 0x35] ||
                                Convert.ToInt32(capture.fields["var36"]) != native[at + 0x36],
                                $"{game}: trigger shutter actual return address differs at visit {visit}.");
                        }
                        if (!sawOpen && door.NativeState == 1 && !room.IsSolid(point))
                        {
                            sawOpen = true;
                            triggerActive = false;
                            native.SetNativeByte(memory.FieldAddress("wActiveTriggers"), 0);
                        }
                        else if (sawOpen && door.NativeState == 1 && room.IsSolid(point))
                        {
                            sawClose = true;
                            break;
                        }
                        native.AdvanceInteractions(world.FrameCounter);
                        world.UpdateNativeInteractionPass(player, world.FrameCounter);
                    }
                    FailIf(!sawCall || !sawOpen || !sawClose,
                        $"{game}: trigger shutter must call the source respawn helper and open/close via the real interpreter.");
                }
            });
    }

    private static void CheckSharedPlacement(FrontendValidationRoot root, bool batched)
    {
        var rooms=root._gameplaySession!.Rooms;
        var entities=root._gameplaySession!.Entities;
        var memory=rooms.RuntimeState; var player=root._scene.Player;
        var app=new ApplicationValidationFixture(root); var game=rooms.SaveData.Game;
        var initialRandom=entities.Random.CaptureState();
        int originalGroup=rooms.ActiveGroup, originalRoom=rooms.CurrentRoom.Id;
        byte originalModifier=memory.ReadField("wRoomStateModifier");
        void Load(int group,int room)
        {
            root._scene.Dialogue.Close(); memory.SetField("wDisabledObjects",0);
            if (game==OracleGame.Ages) root.LoadDebugRoom(group,room);
            else root._seasonsGameplay!.DebugTravel(group,room);
            entities.Clear(); entities.DisableLinkCollisionsAndMenu(); player.BeginCutsceneControl();
            player.Inventory.EquipA(0); player.Inventory.EquipB(0); player.WarpTo(new(120,24));
        }
        try
        {
            Load(0,game==OracleGame.Ages?0x98:0xc9);
            var room=rooms.CurrentRoom;
            // Pure source comparisons are identical for the two host schedules.
            // Retain every original case once per game; both schedules still run the live placement matrix below.
            if (!batched)
            {
                var reference=SharedNativeEnemyReference(rooms,player,0x0c);
                var tiles=new EnemySpawnTileDatabase(rooms.AssetRoot);
                FailIf(tiles.RecordCount!=(game==OracleGame.Ages?63:52),$"{game}: native placement tile-list extent differs.");
                for (int mode=0; mode<6; mode++)
                for (int tile=0; tile<256; tile++)
                foreach (byte collision in new byte[] {0,1})
                    FailIf(tiles.IsValid(mode,new((byte)tile,collision,TerrainType.Normal,HazardType.None))!=
                        reference.TileAllowsEnemyPlacement(mode,(byte)tile,collision),
                        $"{game}: native placement mode${mode:x2}/tile${tile:x2}/collision${collision:x2} differs.");
                CheckSharedObjectConditions(entities,reference);
                CheckNativeObjectStreams(root);
            }

            EnemyPlacementContext[] contexts=[
                EnemyPlacementContext.Scrolling(Vector2I.Up),EnemyPlacementContext.Scrolling(Vector2I.Right),
                EnemyPlacementContext.Scrolling(Vector2I.Down),EnemyPlacementContext.Scrolling(Vector2I.Left),
                EnemyPlacementContext.Warp(0x23),EnemyPlacementContext.Warp(0x45),EnemyPlacementContext.FromWarpDestination(0xf0)];
            (int Terrain,int Flags,int Killed,int Occupied,int Modifier,int Mask)[] scenarios=[
                (0,0,0,0,0,0xff),(0,0,2,0,0,0xff),(1,0,0,0,0,0xff),(1,4,0,0,0,0xff),
                (0,2,0,0,0,0xff),(0,1,2,0,0,0xff),(0,0,0,16,0,0xff),(0,0,0,15,0,0xff),
                (0,0,0,0,1,1),(0,0,0,0,2,4),(0,0,0,0,7,0x80),(0,0,0,0,0,0)];
            var slots=entities.EnemySlots;
            int cases=0;
            for (int context=0; context<contexts.Length; context++)
            foreach (var scenario in scenarios)
            {
                entities.Clear(); memory.SetField("wDisabledObjects",4);
                memory.SetField("wRoomStateModifier",(byte)scenario.Modifier);
                byte floor=game==OracleGame.Ages?(byte)0xa0:(byte)0x04;
                for (int y=0; y<room.HeightInTiles; y++)
                for (int x=0; x<room.WidthInTiles; x++)
                    room.SetPositionTileAndCollision(new(x*16+8,y*16+8),floor,scenario.Terrain==0?(byte)0:(byte)0x0f,0);
                var seed=initialRandom with {Rng1=0x37,Rng2=0x0d,Calls=0};
                entities.Random.RestoreState(seed);
                EnemyPlacementReservations.BeginRoomParse(memory);
                memory.SetWramByte(EnemyPlacementMemory.KilledEnemies,(byte)scenario.Killed);
                entities.Random.BeginRoomParse();
                var native=SharedNativeEnemyReference(rooms,player,0x0c);
                native.SetResidentObjectGraphics(3,game==OracleGame.Ages?0x9d:0x84);
                native[0xff94]=seed.Rng1; native[0xff95]=seed.Rng2;
                native.GeneratePlacementBuffer(); native[0xcdd1]=0; native[0xcc8a]=4;
                native[0xcc32]=(byte)scenario.Modifier;
                native[0xcd00]=(byte)(context<4?8:0); native[0xcd02]=(byte)(context<4?context:3);
                native[0xcc4a]=(byte)(context==4?0x23:context==5?0x45:0xf0);
                for (int address=0xcec0; address<0xcee0; address++) native[address]=0;
                native[0xcec9]=(byte)scenario.Killed;
                for (int slot=0; slot<scenario.Occupied; slot++)
                {
                    entities.EnemySlots.Bind(null,slot);
                    // initialized dummy slots remain frozen; no native handler is replaced.
                    native[0xd080+slot*256]=1; native[0xd084+slot*256]=8;
                }
                string source=$"declared native object stream/{game}/context{context}/terrain{scenario.Terrain}/flags${scenario.Flags:x2}/killed${scenario.Killed:x2}/occupied{scenario.Occupied}/modifier${scenario.Modifier:x2}/mask${scenario.Mask:x2}/batch{batched}";
                RoomObjectRecord Row(RoomObjectKind kind,int id,int count,int y,int x,int flags,int mask=0xff) =>
                    new(rooms.ActiveGroup,room.Id,0,kind,id,0,flags,count,y,x,0x22,mask) {SourceOverride=source,Var03=kind==RoomObjectKind.ParameterEnemy?9:0};
                var rows=new[] {
                    Row(RoomObjectKind.FixedEnemy,0x0c,1,40,40,scenario.Flags,scenario.Mask),
                    Row(RoomObjectKind.RandomEnemy,0x32,3,-1,-1,scenario.Flags,scenario.Mask),
                    Row(RoomObjectKind.ParameterEnemy,0x32,1,88,104,0)};
                byte[] bytes=[0xf0,(byte)scenario.Mask,0xf7,(byte)scenario.Flags,0x0c,0,40,40,
                    0xf6,(byte)(0x60|scenario.Flags),0x32,0,
                    0xf0,0xff,0xf9,1,0x32,0,9,88,104,0xff];
                void Place(RoomObjectRecord row)
                {
                    foreach (var entity in entities.PlaceEnemies(row,room,contexts[context])) entities.AddEntity(entity);
                }
                void Compare(bool initialized)
                {
                    FailIf(entities.RoomEnemyCount!=native[0xcdd1],source+$": room count {entities.RoomEnemyCount}/${native[0xcdd1]:x2} differs.");
                    var rng=entities.Random.CaptureState();
                    FailIf(rng.Rng1!=native[0xff94] || rng.Rng2!=native[0xff95] || rng.Calls!=native.RandomCalls,
                        source+$": placement/dispatch changed native RNG order: initialized={initialized}, " +
                        $"rng={rng.Rng1:x2},{rng.Rng2:x2}/{native[0xff94]:x2},{native[0xff95]:x2}, calls={rng.Calls}/{native.RandomCalls}, mask=${memory.ReadField("wDisabledObjects"):x2}, " +
                        $"states={string.Join(',',slots.OccupiedSlots().Select(pair=>$"{pair.Index}:{((EnemyCharacter)pair.Entity.PresentationNode!).InitializationPending}/{native[0xd084+pair.Index*256]:x2}"))}.");
                    for (int slot=0; slot<16; slot++)
                    {
                        int at=0xd080+slot*256;
                        FailIf(slots.IsReserved(slot)!=(native[at]!=0),source+$": physical enemy slot${slot:x2} differs.");
                        var entity=slots.At(slot);
                        if (entity is null) continue;
                        var actor=(EnemyCharacter)entity.PresentationNode!;
                        int index=(int)entity.GetType().GetProperty("KillableEnemyIndex",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(entity)!;
                        if (entity is KeeseRoomEntity or ArrowMoblinRoomEntity)
                            FailIf(!slots.NativeEnabledKnown(slot) || memory.ReadWramByte(at) != native[at],
                                source + $": actual ENEMY enabled register at slot {slot} differs.");
                        FailIf(native[at]!=(1|(index<<4)) || actor.Position!=new Vector2(native.Word(at+12)/256f,native.Word(at+10)/256f),
                            source+$": enemy slot${slot:x2} kill index or declared/random XY differs.");
                        if (!initialized) continue;
                        int state=actor is ArrowMoblinCharacter moblin?(int)moblin.State:(int)((KeeseCharacter)actor).State;
                        FailIf(state!=native[at+4] || actor.Health!=native[at+0x29] || actor.Visible!=((native[at+0x1a]&128)!=0),
                            source+$": enemy slot${slot:x2} state-zero admission/hold differs.");
                    }
                }
                void Scratch()
                {
                    for (int address=0xcec0; address<0xcee0; address++)
                        FailIf(memory.ReadWramByte(address)!=native[address],source+$": placement scratch ${address:x4} differs (${memory.ReadWramByte(address):x2}/${native[address]:x2}).");
                }
                foreach (var row in rows) Place(row);
                native.ParseObjectStream(bytes); Compare(false); Scratch();
                void Step()=>app.Step(3,Vector2.Zero,batched:batched,afterUpdate:()=>
                {
                    native.AdvanceEnemies(entities.FrameCounter); native.AdvanceParts(); Compare(true);
                });
                Step();
                // parseGivenObjectData does not clear the movement/placement
                // alias. Declare an intervening velocity scratch write in both.
                byte[] scratch=[0xff,1,0x12,0];
                for (int index=0; index<4; index++)
                {
                    memory.SetWramByte(0xcec0+index,scratch[index]); native[0xcec0+index]=scratch[index];
                }
                Place(Row(RoomObjectKind.RandomEnemy,0x32,1,-1,-1,6));
                native.ParseObjectStream([0xf6,0x26,0x32,0,0xff]); Compare(false); Scratch();
                Step();
                // Compare native room deletion mask and final retirement for
                // the same actually parsed physical slots before reuse.
                int[] enabledSlots = slots.ReservedSlots().Where(slots.NativeEnabledKnown).ToArray();
                native.BeginScroll(); NativeObjectEnabledState.MarkRoomObjectsForDeletion(memory);
                foreach (int slot in enabledSlots)
                    FailIf(memory.ReadWramByte(0xd080 + slot * 256) != native[0xd080 + slot * 256],
                        source + $": outgoing enemy enabled at slot {slot} differs.");
                native.FinishScroll(); entities.Clear();
                foreach (int slot in enabledSlots)
                    FailIf(slots.NativeEnabledKnown(slot) || memory.ReadWramByte(0xd080 + slot * 256) != native[0xd080 + slot * 256],
                        source + $": retired enemy enabled at slot {slot} differs.");
                cases++;
            }
            // Exercise the common fixed-placement producer for each reviewed
            // handler family, including a nonzero checked index and bypass.
            foreach (int id in new[] { EnemyId.Tektite, EnemyId.WaterTektite, EnemyId.GopongaFlower,
                EnemyId.Rope, EnemyId.Octorok, EnemyId.Peahat, EnemyId.Wizzrobe, EnemyId.Whisp,
                EnemyId.ArmMimic, EnemyId.Zol, EnemyId.Gel, EnemyId.Moldorm, EnemyId.RiverZora,
                EnemyId.LikeLike, EnemyId.SpinyBeetle, EnemyId.Buzzblob, EnemyId.SwordShroudedStalfos,
                EnemyId.SwordMaskedMoblin, EnemyId.Leever, EnemyId.Crow, EnemyId.BladeTrap,
                EnemyId.SpikedBeetle, EnemyId.HardhatBeetle, EnemyId.PolsVoice, EnemyId.BoomerangMoblin, EnemyId.SandCrab }
                .Concat(game == OracleGame.Ages ? new[] { EnemyId.SwordMoblin, EnemyId.Gibdo, EnemyId.Bubble,
                    EnemyId.ArrowDarknut, 0x55 /* ENEMY_CANDLE */ } : new[] { EnemyId.BlueCrow }))
            foreach (int flags in new[] { 0, 1 })
            {
                entities.Clear();
                EnemyPlacementReservations.BeginRoomParse(memory);
                var native = SharedNativeEnemyReference(rooms, player, id);
                foreach (int address in Enumerable.Range(0xcec0,0x20)) native[address] = 0;
                var source = new RoomObjectRecord(rooms.ActiveGroup, room.Id, 0, RoomObjectKind.FixedEnemy,
                    id, 0, flags, 1, 72, 80, room.GetPackedPosition(new(80,72)), 0xff);
                foreach (var actor in entities.PlaceEnemies(source, room, EnemyPlacementContext.Unrestricted))
                    entities.AddEntity(actor);
                native.ParseObjectStream([0xf7,(byte)flags,(byte)id,0,72,80,0xff]);
                const int at = 0xd080;
                FailIf(!slots.NativeEnabledKnown(0) || memory.ReadWramByte(at) != native[at] ||
                    native[at] != (flags == 0 ? 0x11 : 1),
                    $"{game}: placed ENEMY {id:x2} flags {flags} actual enabled differs.");
                native.BeginScroll(); NativeObjectEnabledState.MarkRoomObjectsForDeletion(memory);
                FailIf(memory.ReadWramByte(at) != native[at], $"{game}: ENEMY {id:x2} outgoing enabled differs.");
                native.FinishScroll(); entities.Clear();
                FailIf(slots.NativeEnabledKnown(0) || memory.ReadWramByte(at) != native[at],
                    $"{game}: ENEMY {id:x2} released enabled differs.");
            }
            GD.Print($"Compared {game} shared enemy placement in {cases} declared native streams, all1536 tile/mode cells with solid rejection, both dispatch schedules and parseGiven scratch reuse.");
            if (game==OracleGame.Ages)
            {
                CheckAgesRoomObjectConditions(root,batched);
                CheckAgesNativeItemStreamBinding(root,batched);
            }
            else CheckSeasonsAfterEventObjects(root,batched);
            CheckSharedDropProducerBinding(root,batched);
        }
        finally
        {
            root._scene.Dialogue.Close(); memory.SetField("wDisabledObjects",0);
            memory.SetField("wRoomStateModifier",originalModifier);
            player.EndCutsceneControl(); Load(originalGroup,originalRoom); player.EndCutsceneControl();
            entities.EnableLinkCollisionsAndMenu(); entities.Random.RestoreState(initialRandom);
        }
    }
}
