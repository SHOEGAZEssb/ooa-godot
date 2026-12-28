namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsSatchelProducerRom() => CompareSeasonsStaticTreasureProducer(9, 1, 0x20, 0x19, 88, 104);

    [Godot.IgnoreMember]
    private void ValidateSeasonsGashaProducerRom()
    {
        CompareSeasonsStaticTreasureProducer(1, 0, 0x1f, 0x34, 72, 136);
        CompareSeasonsStaticTreasureProducer(0x66, 0xff, 0x1a, 0x34, 0x18, 0x48,
            group: 0, graphics: 0x5d, spawnMode: TreasureSpawnMode.FromUnderwater);
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsStaticGashaRom()
    {
        const int group = 7, room = 0xe3, child = 0xd440, textActive = 0xcba0;
        CompareSeasonsStaticTreasureProducer(room, 0xff, 0x19, 0x34, 0x98, 0x98, group);
        WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            s.Inventory.EquipA(0);
            s.Inventory.EquipB(0);
            int seeds = s.Inventory.GashaSeeds;
            // stage the lower floor west of the ladder. Walk left to the seed on the original collision map.
            Vector2 start = new(192, 153);
            s.DebugTravel(group, room);
            s.Link.WarpTo(start);
            s.Link.Face(Vector2I.Left);
            var rom = new BraceletRom(s.Room, start, ObjectDirection.Left, s.Inventory.ActiveRing, game: OracleGame.Seasons);
            rom.LoadSave(s.Save);
            rom.InitializeWalkingAnimation();
            rom[0xcc2d] = group;
            rom[0xcc2e] = 1;
            rom[0xcd00] = 1;
            rom.SetResidentObjectGraphics(1, 0x57);
            rom.SetResidentObjectGraphics(2, 0x5d);
            rom.ParseObjectAddress(0x702f); // bank $11 group5Mape3ObjectData
            var sounds = s.Sound.AttachPlayRequestAudit();
            int tick = 0;
            void Step(int count, bool walk = false) => app.Step(count, walk ? Vector2.Left : Vector2.Zero,
                batched: batched, afterUpdate: () =>
                {
                    rom.UpdateLinkItems(++tick, walk ? 0x20 : 0, interactions: true);
                    string context = $"Seasons $7:$e3 $6b:$19 batch={batched} update {tick}";
                    var pickup = s.Entities.Entities<GroundTreasurePickup>().SingleOrDefault();
                    FailIf(rom[0xd240] != 0 || rom[0xd341] != 0xa1 || (pickup != null) != (rom[child] != 0),
                        $"{context} producer, platform or seed lifetime differs.");
                    if (pickup != null)
                    {
                        FailIf(s.Entities.InteractionSlot(pickup) != 4 || rom[child + 1] != 0x60 ||
                            pickup.Record.TreasureObject != "TREASURE_OBJECT_GASHA_SEED_04" ||
                            (int)pickup.State != rom[child + 4] || pickup.Visible != ((rom[child + 0x1a] & 0x80) != 0) ||
                            pickup.Position != new Vector2(rom[child + 13], rom[child + 11]),
                            $"{context} seed {pickup.State} at {pickup.Position}, ROM {rom[child + 4]} at ({rom[child + 13]}, {rom[child + 11]}).");
                        if (tick == 1)
                        {
                            var (graphics, tileBase) = LoadSeasonsNpcGraphics(0x60, 0x0d);
                            CompareSeasonsInteractionPixels(rom, graphics, SomariaPrivate<Texture2D>(pickup, "_texture"),
                                SomariaPrivate<Vector2>(pickup, "_textureOffset"), child, context, tileBase);
                        }
                    }
                    FailIf(s.Link.PrecisePosition != new Vector2(rom.Word(0xd00c) / 256f, rom.Word(0xd00a) / 256f) ||
                        s.Save.GetRoomFlags(group, room) != rom[0xcae3] || s.Inventory.GashaSeeds != rom.ReadNativeByte(0xc6ba) ||
                        s.DisabledObjects != rom.ReadNativeByte(0xcca4) || s.Dialogue.IsOpen != (rom[textActive] != 0) ||
                        sounds.RequestsFor(SoundId.SndGetItem) != rom.Sounds.Count(id => id == SoundId.SndGetItem),
                        $"{context} Link {s.Link.PrecisePosition}, flags ${s.Save.GetRoomFlags(group, room):x2}/${rom[0xcae3]:x2}, seeds {s.Inventory.GashaSeeds}/{rom.ReadNativeByte(0xc6ba)}, disabled {s.DisabledObjects}/{rom.ReadNativeByte(0xcca4)}, text {s.Dialogue.IsOpen}/{rom[textActive]}.");
                });
            Step(2);
            for (int i = 0; i < 60 && !s.Dialogue.IsOpen; i++) Step(1, walk: true);
            Step(3);
            FailIf(s.Inventory.GashaSeeds != seeds + 1 || !s.Save.HasRoomFlag(5, room, 0x20) ||
                !s.Link.IsHoldingItemTwoHands || s.Dialogue.SourceTextId != 0x004b || rom.Word(0xcba2) != 0x044b,
                "$7:$e3 must grant one Gasha Seed, set the canonical $5:$e3 item flag and show TX_004b.");
            s.Dialogue.Close();
            rom[textActive] = 0;
            Step(5);
            FailIf(s.Link.IsHoldingItemTwoHands || s.DisabledObjects != 0, "$7:$e3 did not release Link after TX_004b.");
            s.DebugTravel(group, room);
            app.Step(3, Vector2.Zero, batched: batched);
            FailIf(s.Entities.Entities<GroundTreasurePickup>().Any() || s.Inventory.GashaSeeds != seeds + 1,
                "$7:$e3 must not respawn the collected seed.");

            // other canonical $6b:$19 rows in objects/seasons/mainData.s, with their live room groups.
            foreach (var (area, id, x, y) in new[] { (2, 0x1b, 80, 104), (2, 0x1d, 72, 72),
                (2, 0x3c, 104, 104), (3, 0x87, 56, 24), (3, 0xa1, 24, 24) })
            {
                s.DebugTravel(area, id);
                app.Step(1, Vector2.Zero, batched: batched);
                var pickup = s.Entities.Entities<GroundTreasurePickup>().Single();
                FailIf(pickup.Record.TreasureObject != "TREASURE_OBJECT_GASHA_SEED_04" || pickup.Position != new Vector2(x, y),
                    $"Seasons ${area:x}:${id:x2} missing static seed at ({x}, {y}).");
            }
        });
    }

    private void CompareSeasonsStaticTreasureProducer(int room, int dungeon, byte subId, byte treasureId, byte y, byte x,
        int group = 6, int grabMode = 2, int graphics = 0x5f, int spawnMode = 0)
    {
        foreach(bool batched in new[]{false,true})
        foreach(bool collected in new[]{false,true})
        foreach(bool full in new[]{false,true})
        {
            var root=StartSeasonsAfterImpa(batched);
            try
            {
                var s=root._seasonsGameplay!;var entities=s.Entities;var app=new ApplicationValidationFixture(root);
                s.Save.SetRoomFlag(group, room, OracleSaveData.RoomFlagItem, collected);
                s.DebugTravel(group, room);
                // The native reference below executes only updateInteractions.
                // Retire the separate enemy category in this fixture.
                foreach (var actor in entities.EntityAdapters<PeahatRoomEntity>().ToArray()) entities.RetireEntity(actor);
                s.Link.WarpTo(group == 6 ? new(40, 136) : new(40, 88));
                s.Inventory.EquipA(0);s.Inventory.EquipB(0);
                var producer=entities.EntityAdapters<SeasonsStaticTreasureRoomEntity>().Single();
                int parentSlot=entities.InteractionSlots.RequireIndex(producer),parentAt=0xd040+parentSlot*256;
                var seed=entities.Random.CaptureState();var native=new BraceletRom(s.Room,s.Link.Position,2,0xff,game:OracleGame.Seasons);
                native.LoadSave(s.Save);native.SetResidentObjectGraphics(1,graphics);
                if (spawnMode == TreasureSpawnMode.FromUnderwater) native.SetResidentObjectGraphics(2, 0x7d);
                foreach(var field in new[]{("wActiveGroup",group),("wActiveRoom",room),("wDungeonIndex",dungeon),("wScrollMode",1),("wDisabledObjects",2)})
                    native.SetNativeByte(s.Memory.FieldAddress(field.Item1),(byte)field.Item2);
                native[0xff94]=seed.Rng1;native[0xff95]=seed.Rng2;
                if (group is 0 or 7)
                {
                    // $d8 also allocates $8a:$04 before the producer can request a child.
                    // $7:$e3 allocates $a1:$02 between the producer and its $60:$34 child.
                    if (group == 7)
                    {
                        native.SetResidentObjectGraphics(2, 0x57);
                        native.SetResidentObjectGraphics(3, 0x5d);
                    }
                    native.ParseObjectAddress(NativeObjectStreamDatabase.For(s.Rooms.AssetRoot).Root(group, room));
                    FailIf(native[parentAt+1] != 0x6b || native[parentAt+2] != subId ||
                        native[parentAt+11] != y || native[parentAt+13] != x,
                        $"Seasons ${group:x}:${room:x2} static treasure placement or slot differs.");
                }
                else
                {
                    native[parentAt]=1;native[parentAt+1]=0x6b;native[parentAt+2]=subId;native[parentAt+11]=y;native[parentAt+13]=x;
                }
                var fillers=new List<IRoomEntity>();
                if(full)
                    while(entities.InteractionSlotAvailable)
                    {
                        var effect=new StationaryDebrisEffect();effect.Initialize(SeasonsGameContent.AssetRoot,new(24,24),0);
                        var filler=new InteractionSlotValidationEntity(effect,static _=>{});entities.AddEntity(filler);fillers.Add(filler);
                        int at=0xd040+entities.InteractionSlots.RequireIndex(filler)*256;
                        native[at]=1;native[at+1]=0x48;native[at+4]=1;
                    }
                s.Memory.SetField("wDisabledObjects",2);
                int updates=0;
                void Compare()
                {
                    updates++;native.AdvanceInteractions(entities.FrameCounter);
                    FailIf(producer.Finished!=(native[parentAt]==0),$"$6b:${subId:x2} must delete on its first visit, including failed allocation.");
                    var child=entities.Entities<GroundTreasurePickup>().SingleOrDefault();
                    int nativeSlot=Enumerable.Range(0,16).FirstOrDefault(slot=>native[0xd040+slot*256]!=0&&native[0xd041+slot*256]==0x60,-1);
                    FailIf((child is not null)!=(nativeSlot>=0),$"$6b:${subId:x2} full{full}/collected{collected}/update{updates}: checked child admission differs.");
                    if(child is not null)
                    {
                        int at=0xd040+nativeSlot*256;
                        FailIf(native[at+0x30]!=treasureId || entities.Treasures.GetObject(child.Record.TreasureObject).TreasureId!=treasureId ||
                            entities.InteractionSlot(child)!=nativeSlot||child.State!=PickupState.Spawning||native[at+4]!=1||
                            child.Position!=new Vector2(native[at+13],native[at+11])||child.ZFixed!=native.Word(at+14)||
                            child.Visible!=((native[at+0x1a]&128)!=0)||child.Record.SpawnMode!=spawnMode||child.Record.GrabMode!=grabMode,
                            $"The producer must retain its slot during allocation and initialize the later $60:${treasureId:x2} child in the same pass.");
                    }
                    var random=entities.Random.CaptureState();
                    FailIf(random.Rng1!=native[0xff94]||random.Rng2!=native[0xff95]||random.Calls-seed.Calls!=native.RandomCalls,
                        $"Static treasure $6b:${subId:x2} must preserve shared RNG ordering.");
                }
                app.Step(1,Vector2.Zero,batched:batched,afterUpdate:Compare);
                if(full)
                {
                    var filler=fillers[0];int at=0xd040+entities.InteractionSlots.RequireIndex(filler)*256;
                    entities.RetireEntity(filler);for(int index=0;index<64;index++)native[at+index]=0;
                }
                app.Step(2,Vector2.Zero,batched:batched,afterUpdate:Compare);
                FailIf(entities.Entities<GroundTreasurePickup>().Any()!=(!collected&&!full),
                    $"An obtained item or failed allocation must remain absent after capacity is released for $6b:${subId:x2}.");
                s.DebugTravel(4,0x0a);
                FailIf(entities.Entities<GroundTreasurePickup>().Count!=0||s.Link.IsHoldingItemTwoHands,
                    "Room replacement must retire an uncollected static treasure without granting or retaining its presentation.");
            }
            finally {root.Free();}
        }
    }
}
