
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedFairyCollisionPageRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                bool ages = game == OracleGame.Ages;
                if (ages) root.LoadDebugRoom(5, 0x18);
                else root._seasonsGameplay!.DebugTravel(4, 0x6e);
                var session = root._gameplaySession!;
                var world = session.Entities;
                var rooms = session.Rooms;
                var player = root._scene.Player;
                world.Clear(); player.WarpTo(new(40, 40));
                // Stage the source collision page's untouched row E and
                // permanent boundary row F, identically in both runtimes.
                var memory = rooms.RuntimeState;
                var room = rooms.CurrentRoom;
                const int address = 0xd0c0;
                var native = new BraceletRom(room, player.PrecisePosition, 0, 0xff, game: game);
                native.LoadSave(rooms.SaveData);
                native.LoadNativeRoomCollisions(room);
                for (int i = 0; i < 16; i++)
                {
                    memory.SetWramByte(0xcee0 + i, 0);
                    memory.SetWramByte(0xcef0 + i, 0xff);
                    native.SetNativeByte(0xcee0 + i, 0);
                    native.SetNativeByte(0xcef0 + i, 0xff);
                }
                // Choose a deterministic initial rightward flight so the
                // native bounce finishes on the padded boundary before the
                // grounded handler eventually chooses an inward angle.
                var seed = world.Random.CaptureState();
                var probe = new OracleRandom();
                for (int i = 1; i < 256; i++)
                {
                    seed = seed with { Rng1 = (byte)i, Rng2 = 0x37 };
                    probe.RestoreState(seed); probe.Next(); probe.Next();
                    if ((probe.Next().Value & 0x1e) == 8) break;
                }
                world.Random.RestoreState(seed);
                native[0xff94] = seed.Rng1; native[0xff95] = seed.Rng2;
                native[0xcd00] = 1;
                var at = new Vector2(212, 243);
                native[address] = 1; native[address + 1] = PartId.ItemDrop;
                native.Word(address + 10, (int)at.Y * 256);
                native.Word(address + 12, (int)at.X * 256);
                var fairy = world.Spawn<ItemDropEffect>(new ItemDropSpawn(ItemDropDatabase.Fairy, at));
                var app = new ApplicationValidationFixture(root);
                bool movedOffscreen = false;
                for (int tick = 0; tick < 100; tick++)
                {
                    Vector2 prior = fairy.PrecisePosition;
                    app.StepLogicalUpdates(1, Vector2.Zero, batched: batched);
                    // Only the native PART pass is relevant to this fixture.
                    native[0xcc00] = (byte)world.FrameCounter;
                    native.AdvanceParts();
                    var now = world.Random.CaptureState();
                    FailIf(fairy.Finished || native[address] == 0 || (int)fairy.State != native[address+4] ||
                        fairy.PrecisePosition != new Vector2(native.Word(address+12), native.Word(address+10))/256 ||
                        fairy.Angle != native[address+9] || fairy.Speed != native[address+16] ||
                        fairy.Counter != native[address+6] || fairy.FairyMovementCounter != native[address+7] ||
                        fairy.ZFixed != unchecked((short)native.Word(address+14)) ||
                        now.Rng1 != native[0xff94] || now.Rng2 != native[0xff95] || now.Calls-seed.Calls != native.RandomCalls,
                        $"{game}: native fairy tick {tick}, state {fairy.State}/{native[address+4]}, XY {fairy.PrecisePosition}/{native.Word(address+12)/256f},{native.Word(address+10)/256f}, angle {fairy.Angle}/{native[address+9]}, speed {fairy.Speed}/{native[address+16]}, RNG {now.Rng1:x2}{now.Rng2:x2}/{native[0xff94]:x2}{native[0xff95]:x2}.");
                    if (fairy.Visible && fairy.State != DropState.Initializing)
                    {
                        var physical=TasObjectSlots.Capture(session,player,true).Slots["part"][(address-0xd0c0)/256];
                        foreach(var (field,offset) in new (string,int)[] {("visible_flags",0x1a),("oam_flags",0x1c)})
                            FailIf(!physical.fields.TryGetValue(field,out var render)||Convert.ToInt32(render)!=native[address+offset],
                                $"{game}: fairy actual {field} differs at tick {tick}.");
                    }
                    movedOffscreen |= fairy.State == DropState.Grounded && prior.Y >= room.Height && fairy.PrecisePosition != prior;
                    if (movedOffscreen) break;
                }
                FailIf(!movedOffscreen, $"{game}: native fairy must move despite its offscreen position when the wrapped forward collision byte is not $ff.");
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedBoomerangDropRelatedRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var world = session.Entities;
                var rooms = session.Rooms;
                var player = root._scene.Player;
                var app = new ApplicationValidationFixture(root);
                var room = rooms.CurrentRoom;
                world.Clear();
                player.ClearNativeItemParents();
                player.Inventory.EquipA(0); player.Inventory.EquipB(0);
                for (int y = 1; y < room.HeightInTiles - 1; y++)
                for (int x = 1; x < room.WidthInTiles - 1; x++)
                    room.SetPositionTileAndCollision(new(x*16+8,y*16+8),
                        game == OracleGame.Ages ? (byte)0x3a : (byte)4,0,0);
                player.WarpTo(new(40,40));
                var drop = world.Spawn<ItemDropEffect>(new ItemDropSpawn(ItemDropDatabase.OneRupee,new(104,56)));
                app.StepLogicalUpdates(70, Vector2.Zero, batched:batched);
                FailIf(drop.State != DropState.Grounded || !drop.CollisionEnabled || drop.Finished,
                    $"{game}: declared drop must be grounded away from Link.");
                var adapter = world.EntityAdapters<ItemDropRoomEntity>().Single();
                int slot = world.PartSlots.IndexOf(adapter);
                int address = 0xd0c0 + slot * 256;
                var item = world.Spawn<BoomerangItem>(new BoomerangSpawn(drop.Position,ObjectAngle.Right));
                var carrier = world.EntityAdapters<BoomerangRoomEntity>().Single();
                int itemAddress = world.DynamicItemSlotOf(carrier) << 8;
                // This is a declared contact, not a second flight timing
                // oracle. Execute the clean ROM collision walk on the same
                // live grounded page and ITEM geometry.
                app.StepLogicalUpdates(1,Vector2.Zero,batched:batched);
                FailIf(!drop.NativeHitPending || drop.State != DropState.Grounded || itemAddress < 0xd700,
                    $"{game}: effect24 must publish attachment before the next PART visit.");
                var native = new BraceletRom(room,player.PrecisePosition,0,0xff,game:game);
                native.LoadSave(rooms.SaveData);
                native[0xd024] = 0;
                native[address] = 1; native[address+1] = PartId.ItemDrop; native[address+2] = (byte)drop.SubId;
                native[address+4] = 2; native[address+6] = (byte)drop.Counter;
                native[address+0x24] = 0x81; native[address+0x25] = 1;
                native[address+0x26] = native[address+0x27] = 4;
                native[address+0x29] = 1;
                native.Word(address+0x0a,(int)(drop.PrecisePosition.Y*256));
                native.Word(address+0x0c,(int)(drop.PrecisePosition.X*256));
                native.Word(address+0x0e,drop.ZFixed);
                native[itemAddress] = 1; native[itemAddress+1] = ItemId.Boomerang;
                native[itemAddress+0x24] = (byte)(0x80 | item.CollisionType);
                native[itemAddress+0x26] = (byte)(item.CollisionBounds.Size.Y/2);
                native[itemAddress+0x27] = (byte)(item.CollisionBounds.Size.X/2);
                void PublishItemPosition()
                {
                    native[itemAddress+0x0b] = (byte)item.Position.Y;
                    native[itemAddress+0x0d] = (byte)item.Position.X;
                    native[itemAddress+0x0f] = unchecked((byte)item.ZHigh);
                }
                PublishItemPosition();
                native.CheckEnemyAndPartCollisions();
                var capture = TasObjectSlots.Capture(session,player,true).Slots["part"][slot];
                FailIf((native[address+0x2a]&0x80)==0 || native.Word(address+0x16)!=itemAddress ||
                    capture.fields["related_obj1"] is not int pointer || pointer != native.Word(address+0x16),
                    $"{game}: native collisionEffect24 must publish the full actual carrier address.");
                app.StepLogicalUpdates(1,Vector2.Zero,batched:batched);
                PublishItemPosition();
                native.AdvanceParts();
                capture = TasObjectSlots.Capture(session,player,true).Slots["part"][slot];
                FailIf(drop.State != DropState.Attached || native[address+4]!=3 ||
                    capture.fields["related_obj1"] is not int retained || retained != native.Word(address+0x16) ||
                    capture.fields["substate"] is not int substate || substate != native[address+5] ||
                    capture.fields["var30"] is not int itemId || itemId != native[address+0x30],
                    $"{game}: first state3 visit must retain the pointer and cache the actual carrier ID.");
            });
    }

    private static void CheckSharedItemDrops(ApplicationValidationFixture app, Player player, RoomSession rooms,
        RoomEntityManager entities, OracleSoundEngine sound, bool batched)
    {
        var memory = rooms.RuntimeState;
        bool seasons = memory.Game == OracleGame.Seasons;
        string context = $"{memory.Game}, batched={batched}";
        var data = entities.ItemDrops;
        var save = rooms.SaveData;
        foreach (var (id, expected) in new (int,int)[] { (0x0f,seasons ? 0xff : 0x85), (0x3c,seasons ? 0xae : 0x60),
            (0x42,seasons ? 0x44 : 0x85), (0x64,seasons ? 0xff : 0xe0), (0x7e,seasons ? 0xef : 0xff) })
            FailIf(data.EnemyTableRecord(id) != expected, $"{context}: native itemDropTables row ${id:x2} changed.");
        var detached = OracleSaveData.CreateStandardGame(memory.Game);
        FailIf(data.ChooseDrop(0x81,3,0,saveData:detached) != ItemDropDatabase.Heart ||
            data.ChooseDrop(0x81,0,0,saveData:detached) is not null,
            $"{context}: native breakable table $81 / probability2 / set1 boundaries changed.");
        detached.SetMinimapLocation(1,0);
        FailIf(data.ResolveAvailableDrop(ItemDropDatabase.Fairy,saveData:detached) != (seasons ? 1 : 0) ||
            data.ResolveAvailableDrop(ItemDropDatabase.Heart,saveData:detached) != (seasons ? 0x0c : 1) ||
            data.ResolveAvailableDrop(ItemDropDatabase.FiftyOreChunks,saveData:detached) != (seasons ? 0x0e : null),
            $"{context}: Subrosia remapping must precede native availability checks; Ages must retain its own rules.");
        detached.SetMinimapLocation(3,0);
        FailIf(data.ResolveAvailableDrop(ItemDropDatabase.Heart,saveData:detached) != 1 ||
            data.ResolveAvailableDrop(ItemDropDatabase.OneOreChunk,saveData:detached) != (seasons ? 0x0c : null),
            $"{context}: ore availability tests minimap bit0, while remapping requires group $01 exactly.");
        FailIf(data.Rule(1).Parameter != 4 || data.Rule(1).DoubledParameter != 8 ||
            data.Rule(0x0e).Treasure != 0x37 || data.Rule(0x0e).Parameter != 0x0b || data.Rule(0x0e).DoubledParameter != 0x0c ||
            data.GetVisual(15).Animation != "127@8,0,0,0;8,8,2,0",
            $"{context}: native heart/ore rewards or two-cell $0f OAM changed.");
        if (seasons)
        {
            var withoutLocation = new InventoryState(TreasureDatabase.For(rooms.AssetRoot));
            withoutLocation.GiveTreasure(0x37,1);
            FailIf(data.ResolveAvailableDrop(0x0c,withoutLocation) is not null,
                "An obtained ore treasure flag must not substitute for native Subrosia minimap availability.");
        }

        Vector2? dry = FindDryItemDropApproach(player);
        FailIf(dry is null,$"{context}: pickup fixture requires a native dry walking approach.");
        var audit = sound.AttachPlayRequestAudit();
        var inventory = player.Inventory;
        int originalRing = inventory.ActiveRing;
        inventory.SetScriptedActiveRing(0xff);
        player.WarpTo(dry!.Value);
        inventory.SetScriptedHealth(4);
        int maturity = save.GashaMaturity;
        var heart = entities.Spawn<ItemDropEffect>(new ItemDropSpawn(1,dry.Value + Vector2.Right * 24));
        Step(1);
        FailIf(heart.State != DropState.Bouncing || heart.SpeedZ != -0x160 || heart.ZFixed != 0 || audit.Requests.Count != 0,
            $"{context}: PART$01 must initialize before integrating height, enabling collection or emitting a cue.");
        AwaitGround(heart);
        WalkToCollect(heart);
        Step(16); // the HUD fills four quarters on global four-update boundaries before its cue.
        FailIf(inventory.HealthQuarters != 8 || save.GashaMaturity != maturity + 4 ||
            !inventory.HasTreasure(TreasureId.HeartRefill) || audit.RequestsFor(SoundId.SndGainHeart) != 1,
            $"{context}: real heart collection must use native giveTreasure, including obtained flags and Gasha maturity: " +
            $"health={inventory.HealthQuarters}, maturity={save.GashaMaturity}/{maturity}, obtained={inventory.HasTreasure(TreasureId.HeartRefill)}, cues={string.Join(',',audit.Requests)}.");
        entities.Clear();
        // a full PART pool still consumes the native probability/item rolls.
        var randomProbe = new OracleRandom(); randomProbe.RestoreState(entities.Random.CaptureState());
        int roll = randomProbe.Next().Value & 63;
        byte[] probability = [0x08,0x10,0x08,0x20,0x80,0x01,0x80,0x10];
        int expectedCalls = 1 + ((probability[roll / 8] & (1 << (roll & 7))) != 0 ? 1 : 0);
        for (int slot = 0; slot < 16; slot++)
            entities.Spawn<ItemDropEffect>(new ItemDropSpawn(1,dry.Value + Vector2.Right * 24));
        int calls = entities.Random.Calls;
        entities.SpawnBreakableDrop(1,dry.Value + Vector2.Right * 24);
        FailIf(entities.PartSlotAvailable || entities.Entities<ItemDropEffect>().Count != 16 || entities.Random.Calls != calls + expectedCalls,
            $"{context}: drop selection must consume source RNG before the failed PART allocation.");
        entities.Clear();
        audit.Clear();
        entities.AddEntity(new QueuedDropHazardProbe(dry.Value));
        for (int slot = 0; slot < 13; slot++) entities.Spawn<GrassDebrisEffect>(new GrassDebrisSpawn(dry.Value));
        Step(1);
        FailIf(entities.Entities<FallingDownHoleEffect>().Count != 0 || entities.Entities<SplashEffect>().Count != 0 ||
            audit.RequestsFor(SoundId.SndFallInHole) != 0 || audit.RequestsFor(SoundId.SndSplash) != 0,
            $"{context}: committing queued drop hazard requests must honor a full native INTERACTION pool without effects or cues.");
        entities.Clear();

        if (seasons)
        {
            inventory.SetScriptedActiveRing((int)RingId.GreenJoy);
            int ore = inventory.OreChunks, rupees = inventory.Rupees;
            save.SetRoomFlag(rooms.ActiveGroup,rooms.CurrentRoom.Id,0x20,false);
            player.WarpTo(dry.Value);
            var drop = entities.Spawn<ItemDropEffect>(new ItemDropSpawn(0x0e,dry.Value + Vector2.Right * 24));
            AwaitGround(drop);
            WalkToCollect(drop);
            FailIf(inventory.OreChunks != ore + 100 || inventory.Rupees != rupees ||
                !save.HasRoomFlag(rooms.ActiveGroup,rooms.CurrentRoom.Id,0x20),
                "Seasons native $0e with Green Joy must grant 100 ore, retain rupees and set room flag$20.");
            entities.Clear();
            inventory.SetScriptedActiveRing(0xff);
            player.WarpTo(dry.Value);
            memory.SetField("wMagnetGloveState",1);
            var pulled = entities.Spawn<ItemDropEffect>(new ItemDropSpawn(0x0c,dry.Value + Vector2.Right * 24));
            Step(2);
            FailIf(pulled.PrecisePosition != dry.Value + Vector2.Right * 21.5f,
                $"Seasons ore Magnet pull must apply native SPEED_280 in its first bounce update: {pulled.PrecisePosition}.");
            memory.SetField("wDisabledObjects",8);
            Vector2 frozen = pulled.PrecisePosition;
            Step(4);
            FailIf(pulled.PrecisePosition != frozen,"Seasons ore movement must respect the shared initialized PART freeze gate.");
            memory.SetField("wDisabledObjects",0);
            memory.SetField("wMagnetGloveState",0);
            Step(1);
            FailIf(pulled.PrecisePosition != frozen,"Clearing native Magnet state must stop ore pulling before the next eligible update.");
            entities.Clear();
        }
        inventory.SetScriptedActiveRing(originalRing);

        // shared drop retirement requests its own checked splash, with no
        // game-specific terrain event subscription.
        player.WarpTo(dry.Value);
        audit.Clear();
        entities.OnItemDropEnteredHazard(dry.Value + Vector2.Right * 24,HazardType.Water);
        Step(1);
        FailIf(entities.Entities<SplashEffect>().Count != 1 || audit.RequestsFor(SoundId.SndSplash) != 1,
            $"{context}: the common drop hazard owner must dispatch one native splash.");
        entities.Clear();
        var hole = entities.Spawn<FallingDownHoleEffect>(new FallingDownHoleSpawn(dry.Value + Vector2.Right * 24));
        Step(34);
        FailIf(!hole.Finished || entities.Entities<FallingDownHoleEffect>().Count != 0,
            $"{context}: common falling-hole construction and terminal retirement must work in both packs.");
        entities.Clear();

        void Step(int count) => app.Step(count,Vector2.Zero,batched:batched);
        void AwaitGround(ItemDropEffect drop)
        {
            for (int update = 0; update < 64 && drop.State != DropState.Grounded; update++) Step(1);
            FailIf(drop.State != DropState.Grounded || !drop.CollisionEnabled,$"{context}: a native dry drop failed to finish bouncing.");
        }
        void WalkToCollect(ItemDropEffect drop)
        {
            for (int update = 0; update < 32 && !drop.Collected; update++) app.Step(1,Vector2.Right,batched:batched);
            FailIf(!drop.Collected,$"{context}: native drop was not collectible through actual dry-room geometry.");
        }
    }

    private sealed class QueuedDropHazardProbe(Vector2 position) : INativeInteractionRoomEntity, IFixedRoomEntity
    {
        public Node2D? PresentationNode => null;
        public void SetTransitionDrawOffset(Vector2 offset) { }
        public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
        {
            spawns.Add(new FallingDownHoleSpawn(position));
            spawns.Add(new EnemySplashSpawn(position,HazardType.Water));
        }
    }
    [Godot.IgnoreMember]
    private void ValidateSharedSwordDropCollectionRom()
    {
        ValidateSharedNativeItemDropSlotStateRom();
        ValidateSharedBreakableDropDirectionRom();
        foreach(OracleGame game in new[]{OracleGame.Ages,OracleGame.Seasons})
            WithGameplayCheckpoint(game, (root,batched) =>
            {
                var app=new ApplicationValidationFixture(root);
                var session=root._gameplaySession!;
                var entities=session.Entities;
                var player=root._scene.Player;
                entities.Clear();
                Vector2? dry=FindDryItemDropApproach(player);
                FailIf(dry is null,"Sword-drop fixture requires native dry floor.");
                player.WarpTo(dry!.Value);
                // native XYZ collision includes the negative summed-radius edge, not the positive edge.
                foreach(var (dx,expected) in new(int,bool)[]{(0,true),(-10,true),(10,false),(-11,false)})
                {
                    entities.Clear();
                    var drop=entities.Spawn<ItemDropEffect>(new ItemDropSpawn(ItemDropDatabase.FiveRupees,
                        dry.Value+Vector2.Right*24));
                    for(int update=0;update<64 && drop.State!=DropState.Grounded;update++)
                        app.Step(1,Vector2.Zero,batched:batched);
                    FailIf(drop.State!=DropState.Grounded || !drop.CollisionEnabled,"Sword-drop fixture requires an eligible PART.");
                    var center=drop.Position+Vector2.Right*dx;
                    var bounds=new Rect2(center-new Vector2(6,6),new Vector2(12,12));
                    var native=new ObjectCollisionRom(game);
                    const int part=0xd0c0,item=0xd600;
                    native[part]=1;native[part+1]=PartId.ItemDrop;native[part+2]=ItemDropDatabase.FiveRupees;
                    native[part+0xb]=(byte)drop.Position.Y;native[part+0xd]=(byte)drop.Position.X;
                    native[part+0x24]=0x81;native[part+0x25]=1;
                    native[part+0x26]=native[part+0x27]=4;native[part+0x29]=1;
                    native[item]=3;native[item+1]=ItemId.Sword;
                    native[item+0xb]=(byte)center.Y;native[item+0xd]=(byte)center.X;native[item+0xf]=0xfe;
                    native[item+0x24]=0x80|ItemCollisionType.L1Sword;native[item+0x26]=native[item+0x27]=6;
                    int before=player.Inventory.Rupees;
                    SwordContactFlags contact=0;
                    entities.ApplySwordHit(bounds,player.Position,2,EnemyKnockbackStrength.Low,collectItemDrops:true,
                        deferredContact:flags=>contact|=flags);
                    // Object update precedes the native item collision scan.
                    drop.UpdateFrame(player,entities.FrameCounter+1);
                    FailIf(drop.Finished || player.Inventory.Rupees!=before,
                        $"{game}: a pending sword request must not collect the drop in the current PART update.");
                    native.Call(native.ScanAddress);
                    entities.ResolvePostObjectCollisions(player);
                    FailIf(native[part+0x29]!=(expected?0:1) || native[item+0x2a]!=0 || contact!=0 || drop.Finished ||
                        player.Inventory.Rupees!=before,
                        $"{game} dx={dx}: native collisionEffect23 clears health after PART update without collecting or reporting contact.");
                    drop.UpdateFrame(player,entities.FrameCounter+2);
                    FailIf(drop.Collected!=expected || player.Inventory.Rupees!=before+(expected?5:0),
                        $"{game} dx={dx}: sword-hit item drop must collect exactly once on the next PART visit.");
                }
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedBreakableDropDirectionRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var entities = session.Entities;
                var player = root._scene.Player;
                var rooms = session.Rooms;
                entities.Clear();
                var point = FindDryItemDropApproach(player) ?? throw new InvalidOperationException("Breakable drop needs native floor.");
                var baseline = entities.Random.CaptureState();
                var probe = new OracleRandom();
                OracleRandomState? selected = null;
                for (int seed = 0; seed < 256; seed++)
                {
                    var candidate = baseline with { Rng1 = (byte)seed, Rng2 = 1 };
                    probe.RestoreState(candidate);
                    if (entities.ItemDrops.DecideBreakableDrop(1, probe, player.Inventory, rooms.SaveData) is int subId && subId != ItemDropDatabase.Fairy)
                    { selected = candidate; break; }
                }
                FailIf(selected is null, $"{game}: no admitted native nonfairy drop seed.");
                foreach (int direction in Enumerable.Range(0, 4))
                foreach (bool dugUp in new[] { false, true })
                {
                    entities.Clear();
                    player.Face((Vector2I)OracleObjectMath.StrictCardinalVector(direction * 8));
                    entities.Random.RestoreState(selected!.Value);
                    var native = new FrontendRom(game);
                    for (int address = 0xc5b0; address < 0xcb00; address++) native[address] = rooms.SaveData.ReadWramByte(address);
                    native[0xff94] = selected.Value.Rng1;
                    native[0xff95] = selected.Value.Rng2;
                    native[0xd008] = (byte)direction;
                    native[0xff8f] = (byte)(dugUp ? BreakableTileDatabase.SourceShovel : BreakableTileDatabase.SourceEmberSeed);
                    native[0xff90] = (byte)point.Y; native[0xff91] = (byte)point.X;
                    int entry = game == OracleGame.Ages ? 0x483d : 0x47ef;
                    byte[] caller = [0x3e, 0x81, 0xcd, (byte)entry, (byte)(entry >> 8), 0xc9];
                    for (int i = 0; i < caller.Length; i++) native[0xc100 + i] = caller[i];
                    native.Call(0xc100, 6);
                    const int at = 0xd0c0;
                    FailIf(native[at] == 0 || native[at + 1] != PartId.ItemDrop, $"{game}: native producer failed to allocate.");
                    entities.SpawnBreakableDrop(1, point, dugUp);
                    var drop = entities.Entities<ItemDropEffect>().Single();
                    var owner = entities.EntityAdapters<ItemDropRoomEntity>().Single();
                    FailIf(entities.PartSlots.ReadPublishedEnabled(owner) != native[at] ||
                        drop.Angle != native[at + 9] || drop.SubId != native[at + 2] ||
                        drop.NativeVar03 != native[at + 3] || drop.Speed != native[at + 0x10] ||
                        entities.Random.CaptureState().Rng1 != native[0xff94] || entities.Random.CaptureState().Rng2 != native[0xff95] ||
                        entities.Random.Calls - selected.Value.Calls != native.RandomCalls,
                        $"{game}: breakable drop angle/subid/var03/speed/RNG must come from the live Link direction and producer byte.");
                    if (!dugUp)
                    {
                        entities.Random.RestoreState(selected.Value);
                        var spawns = new List<RoomEntitySpawn>();
                        var record = new BreakableTileRecord(0, 0, 0, 0, 1, 0, 0, 0, 0);
                        var broken = new BreakableTileBreak(record, 0, rooms.CurrentRoom.GetPackedPosition(point), point, 0);
                        broken.ApplyCommonEffects(_ => { }, value => entities.ItemDrops.DecideBreakableDrop(value, entities.Random, player.Inventory, rooms.SaveData), spawns, rooms.RuntimeState);
                        var queued = spawns.OfType<ItemDropSpawn>().Single();
                        FailIf(!queued.AllocatedByGetFreePartSlot || queued.Angle != native[at + 9] || queued.SubId != native[at + 2],
                            $"{game}: queued breakable producer must use the same direction as direct allocation.");
                    }
                }
                entities.Clear();
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedNativeItemDropSlotStateRom()
    {
        foreach(var game in new[]{OracleGame.Ages,OracleGame.Seasons})
            WithGameplayCheckpoint(game, (root,batched) =>
            {
                var session=root._gameplaySession!;
                var entities=session.Entities;
                var rooms=session.Rooms;
                var player=root._scene.Player;
                var app=new ApplicationValidationFixture(root);
                entities.Clear();
                var dry=FindDryItemDropApproach(player);
                FailIf(dry is null,"Item drop diagnostics require dry native floor.");
                player.WarpTo(dry!.Value);
                var point=dry.Value+Vector2.Right*24;
                var drop=entities.Spawn<ItemDropEffect>(new ItemDropSpawn(ItemDropDatabase.Heart,point));
                var native=new BraceletRom(rooms.CurrentRoom,player.PrecisePosition,0,player.Inventory.ActiveRing,game:game);
                native.LoadSave(rooms.SaveData);
                const int at=0xd0c0;
                native[at]=1;native[at+1]=PartId.ItemDrop;native[at+2]=ItemDropDatabase.Heart;
                native.Word(at+0xa,(int)(point.Y*256));native.Word(at+0xc,(int)(point.X*256));
                for(int visit=0;visit<=48;visit++)
                {
                    var data=TasObjectSlots.Capture(session,player,true).Slots["part"][0];
                    var expected=new Dictionary<string,int>{["id"]=native[at+1],["subid"]=native[at+2],
                        ["state"]=native[at+4],["var03"]=native[at+3],["counter1"]=native[at+6],
                        ["angle"]=native[at+9],["speed"]=native[at+0x10],["x_fixed"]=native.Word(at+0xc),
                        ["y_fixed"]=native.Word(at+0xa),["z_fixed"]=unchecked((short)native.Word(at+0xe)),
                        ["speed_z"]=unchecked((short)native.Word(at+0x14)),
                        ["health"]=native[at+0x29],["invincibility_counter"]=native[at+0x2b],
                        ["hit_pending"]=(native[at+0x2a]&0x80)!=0?1:0,["visible"]=(native[at+0x1a]&0x80)!=0?1:0};
                    FailIf(data.occupied!=true || drop.Finished,"Native test drop must remain allocated through its bounce.");
                    foreach(var (field,value) in expected)
                        FailIf(Convert.ToInt32(data.fields[field])!=value,
                            $"{game}: native PART$01 visit {visit} {field} {data.fields[field]}/{value}.");
                    if(visit==48)break;
                    app.Step(1,Vector2.Zero,batched:batched);
                    native[0xcc00]=(byte)entities.FrameCounter;
                    native.AdvanceParts();
                }
                FailIf(drop.State!=DropState.Grounded,"Native item drop trace must include grounded state after bouncing.");
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedMinecartDropCollectionRom()
    {
        foreach (OracleGame game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, CheckMinecartDropCollection);
    }

    private static void CheckMinecartDropCollection(FrontendValidationRoot root, bool batched)
    {
        var app = new ApplicationValidationFixture(root);
        var engine = root._gameplaySession!;
        var rooms = engine.Rooms;
        var entities = engine.Entities;
        var memory = rooms.RuntimeState;
        var player = root._scene.Player;
        var inventory = player.Inventory;
        string context = $"{memory.Game}, batched={batched}";
        entities.Clear();
        Vector2? dry = FindDryItemDropApproach(player);
        FailIf(dry is null, $"{context}: cart pickup fixture requires dry native floor.");
        player.WarpTo(dry!.Value);
        foreach (var (dx, z, expected) in new (int, int, bool)[]
            { (10, 0, false), (0, -7, false), (-10, 7, true), (-5, 0, true) })
        {
            entities.Clear();
            var drop = entities.Spawn<ItemDropEffect>(new ItemDropSpawn(ItemDropDatabase.FiveRupees,
                dry.Value + Vector2.Right * 24));
            for (int update = 0; update < 64 && drop.State != DropState.Grounded; update++)
                app.Step(1, Vector2.Zero, batched: batched);
            FailIf(drop.State != DropState.Grounded || !drop.CollisionEnabled,
                $"{context}: cart pickup fixture requires an initialized collidable part.");

            // stage the physical weapon, then use the real post-object collision pass.
            var cartItem = entities.TryCreateNativeItem(() =>
                new MinecartCollisionRoomEntity(memory, MinecartData.For(rooms.AssetRoot)));
            FailIf(cartItem is null, $"{context}: cart pickup fixture requires a free ITEM slot.");
            cartItem!.UpdateFrame(new RoomEntityFrame(player, 0, false), []);
            memory.SetWramByte(0xd101, SpecialObjectId.Minecart);
            memory.SetWramByte(0xd10b, (byte)drop.Position.Y);
            memory.SetWramByte(0xd10d, (byte)(drop.Position.X + dx));
            memory.SetWramByte(0xd10f, unchecked((byte)z));
            cartItem.UpdateItemPost();
            int itemAddress = cartItem.Address;
            var native = new ObjectCollisionRom(memory.Game);
            // PART $01 centered on the initialized drop, with its native $04 radii.
            native[0xd2c0] = 3;
            native[0xd2c1] = PartId.ItemDrop;
            native[0xd2c2] = ItemDropDatabase.FiveRupees;
            native[0xd2cb] = (byte)drop.Position.Y;
            native[0xd2cd] = (byte)drop.Position.X;
            native[0xd2e4] = 0x81;
            native[0xd2e5] = 1;
            native[0xd2e6] = native[0xd2e7] = 4;
            native[0xd2e9] = 1;
            for (int i = 0; i < 0x40; i++)
                native[itemAddress + i] = memory.ReadWramByte(itemAddress + i);
            int before = inventory.Rupees;
            if (dx == -5)
            {
                // The rider is offset from the cart, and the active D1 object's
                // radius bytes are zero. At this edge the cart weapon can hit
                // the part, but its direct PART update must not collect it.
                Vector2 cartPosition = drop.Position + Vector2.Right * dx;
                player.SetMinecartRidePosition(cartPosition, ObjectDirection.Left, 0, Vector2.Zero);
                memory.SetField("wLinkObjectIndex", 0xd1);
                memory.SetWramByte(0xd126, 0); memory.SetWramByte(0xd127, 0);
                native[memory.FieldAddress("wLinkObjectIndex")] = 0xd1;
                native[0xd100] = 3; native[0xd101] = SpecialObjectId.Minecart;
                native[0xd10b] = (byte)cartPosition.Y; native[0xd10d] = (byte)cartPosition.X;
                int overlap = memory.Game == OracleGame.Ages ? ObjectCollisionRom.LinkOverlap : 0x1c07;
                FailIf(native.Call(overlap, 0xd2c0) || player.NativeActiveLinkOverlaps(drop.CollisionBounds, 0),
                    $"{context}: direct PART pickup must use the active cart's zero radii.");
                drop.UpdateFrame(player, entities.FrameCounter);
                FailIf(drop.Collected || drop.NativeHealth != 1 || inventory.Rupees != before,
                    $"{context}: native cart body missed; collection must wait for the weapon and next part visit.");
            }
            native.Call(native.ScanAddress);
            entities.ResolvePostObjectCollisions(player);
            FailIf(native[itemAddress + 0x2a] != 0 || memory.ReadWramByte(itemAddress + 0x2a) != 0 ||
                before != inventory.Rupees || drop.Collected,
                $"{context}: collisionEffect23 must not report item contact or collect before the next part visit.");

            drop.UpdateFrame(player, entities.FrameCounter + 1);
            bool nativeHit = native[0xd2e9] == 0;
            FailIf(nativeHit != expected || drop.Collected != nativeHit ||
                (nativeHit && !native.Dispatches.Contains((0xd2c0,4,0x23))) ||
                inventory.Rupees != before + (nativeHit ? 5 : 0),
                $"{context}: next-visit cart pickup at XY delta {dx}, Z {z} disagreed with the ROM.");
            for (int i = 0; i < 0x40; i++) memory.SetWramByte(0xd100 + i, 0);
        }
    }

    private static Vector2? FindDryItemDropApproach(Player player)
    {
        for (int y = 32; y < 104; y += 8)
        for (int x = 24; x < 104; x += 8)
        {
            var start = new Vector2(x,y);
            bool clear = true;
            for (int step = 0; step <= 32; step++)
                clear &= !player.World.Collides(start + Vector2.Right * step) &&
                    player.World.GetActiveTerrain(start + Vector2.Right * step).Terrain.Hazard == HazardType.None;
            if (clear) return start;
        }
        return null;
    }
}
