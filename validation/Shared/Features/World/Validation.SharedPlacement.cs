using System.Reflection;

namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedShutterEntryGateRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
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
                    }
                }
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedShutterSourceLayoutRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, _) =>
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
                var data = new DungeonPuzzleDatabase(rooms.AssetRoot);
                var point = OracleRoomData.MetatileCenter(packed);
                if (!ages)
                    FailIf(room.GetMetatile(point) != data.OpenTile || room.IsSolid(point),
                        "Seasons D4's actual source north door is already open and must survive object parsing.");
                foreach (bool initiallyOpen in new[] { true, false })
                {
                    world.Clear(); root._scene.Dialogue.Close();
                    player.WarpTo(new(120, 80));
                    byte tile = (byte)(initiallyOpen ? data.OpenTile : data.ClosedTile(subid));
                    room.SetPositionTileAndCollision(point, tile, null, 0);
                    var record = new DungeonMechanicDatabaseRecord(group, roomId, 0, InteractionId.DoorController,
                        subid, packed, 0, TriggerPredicate.None, true);
                    var native = new BraceletRom(room, player.PrecisePosition, 0, 0xff, game: game);
                    native.LoadSave(rooms.SaveData);
                    native[0xcd00] = 1;
                    native.SetNativeByte(memory.FieldAddress("wNumEnemies"), 0);
                    var door = new DungeonDoorRoomEntity(memory, record, room, data, () => 0, _ => false,
                        world.ToScreen, world.AnimationTick, world.OnSoundRequested, default, true, rooms.TrySetTile,
                        world.UpdateBossShutterSignal, world.IsScriptTextActive, world.IsOutgoingEntity, () => world.DoorPaletteFadeActive);
                    world.AddEntity(door);
                    FailIf(room.GetMetatile(point) != tile, $"{game}: an INTERAC$1e allocation must preserve the layout it observes.");
                    int at = 0xd040 + world.InteractionSlots.RequireIndex(door) * 0x100;
                    native.SetNativeByte(at, 1); native.SetNativeByte(at + 1, InteractionId.DoorController);
                    native.SetNativeByte(at + 2, (byte)subid); native.SetNativeByte(at + 0x0b, (byte)packed);
                    int finish = 0;
                    for (int visit = 1; visit <= 12; visit++)
                    {
                        native.AdvanceInteractions(world.FrameCounter);
                        world.UpdateNativeInteractionPass(player, world.FrameCounter);
                        FailIf(door.Finished != (native.ReadNativeByte(at) == 0) ||
                            room.GetMetatile(point) != native.ReadNativeByte(0xcf00 + packed),
                            $"{game}: source layout {tile:x2}, enemy-shutter visit {visit} differs from native lifetime/tile.");
                        if (door.Finished) { finish = visit; break; }
                    }
                    FailIf(finish != (initiallyOpen ? 5 : 11),
                        $"{game}: already-open shutter must delete without an invented six-update animation.");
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
                Step(); cases++;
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
