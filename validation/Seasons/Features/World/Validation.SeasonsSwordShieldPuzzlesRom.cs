namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsSwordShieldPuzzlesRom()
    {
        WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            foreach (var (room, subid, signal, tile, terminalTile) in new (int, int, byte, int, int)[]
                { (0x7a, 0, 1, 0x3c, -1), (0x8e, 1, 1, 0x7b, -1),
                  (0x78, 9, 1, 0x88, -1), (0x6c, 4, 7, 0x7a, 0x44),
                  (0x86, 6, 1, 0x17, 0x45), (0x71, 0x0a, 7, 0x1c, 0x44),
                  (0x7d, 0x0b, 7, 0x47, ChestDatabase.ClosedTile) })
            {
                s.Save.SetRoomFlag(5, room, 0x80, false);
                s.Save.SetRoomFlag(5, room, 0x20, false);
                s.Memory.SetField("wToggleBlocksState", 0);
                s.Entities.WriteActiveTriggers(0);
                s.Memory.SetWramByte(0xcfc1, 0);
                s.DebugTravel(5, room);
                s.Link.WarpTo(new(120, 88));
                s.Memory.SetField("wDisabledObjects", 4);
                s.Memory.SetField("wToggleBlocksState", 0);
                s.Entities.WriteActiveTriggers(0);
                s.Memory.SetWramByte(0xcfc1, 0);
                var slots = s.Entities.InteractionSlots.OccupiedSlots().Where(x => x.Entity is SeasonsDungeonScriptRoomEntity).ToArray();
                FailIf(slots.Length != 1, $"D8 room {room:x2}, source script {subid:x2}: expected one actual interaction slot, got {slots.Length}, flag {s.Save.GetRoomFlags(5, room):x2}, trigger {s.Entities.ActiveTriggers:x2}.");
                var slot = slots.Single();
                int at = 0xd040 + slot.Index * 256;
                var native = new BraceletRom(s.Room, s.Link.Position, 0, s.Inventory.ActiveRing, game: OracleGame.Seasons);
                native.LoadSave(s.Save);
                native.LoadDungeon(8);
                native[0xcc49] = 5; native[0xcc4c] = (byte)room; native[0xcd00] = 1;
                if (subid == 0x0a) native.ParseObjectAddress(0x7a8c);
                else if (subid == 0x0b)
                    // Exact room $7d puzzle prefix, excluding the unrelated random Gibdo placement.
                    // The isolated reference has no random-enemy placement buffer.
                    native.ParseObjectStream([0xf2,0x20,0x0b,0x48,0x78,0xf8,0x0d,0x00,0x28,0x0d,0x01,0x48,0x0d,0x02,0x68,0xff]);
                else for (int i = 0; i < 64; i++) native[at + i] = s.Memory.ReadWramByte(at + i);
                native.SetNativeByte(s.Memory.FieldAddress("wToggleBlocksState"), 0);
                native.SetNativeByte(s.Memory.FieldAddress("wActiveTriggers"), 0);
                native[0xcfc1] = 0;
                for (int tick = 0; tick < 160; tick++)
                {
                    if (tick >= 8)
                    {
                        if (subid == 0) s.Memory.SetField("wToggleBlocksState", signal);
                        else if (subid == 4)
                        {
                            var torches = s.Entities.Entities<LightableTorchRoomEntity>();
                            FailIf(torches.Count != 7 || torches.Any(t => t.NativeSubId != 1 || t.NativeCounter2 != 0x30),
                                "D8 must allocate the seven source-timed torches.");
                            // The timed torch group owns the live lit count.
                            var state = SomariaPrivate<LightableTorchState>(torches[0], "_state");
                            state.InitializeNativeCounts(7, 7);
                            native.SetNativeByte(s.Memory.FieldAddress("wNumTorchesLit"), 7);
                        }
                        else if (subid == 6)
                            foreach (byte position in new byte[] { 0x4d, 0x5d, 0x6d })
                            {
                                s.Room.WritePackedLayoutWithoutCollision(position, 0x2f);
                                native[0xcf00 + position] = 0x2f;
                            }
                        else if (subid is 0x0a or 0x0b)
                        {
                            if (tick == 8)
                            {
                                var eyes = s.Entities.Entities<SeedShooterEyeStatueRoomEntity>();
                                FailIf(eyes.Count != 3,"D8 script must use all three slingshot eye producers.");
                                var seeds = SeedSatchelDatabase.For(SeasonsGameContent.AssetRoot);
                                FailIf(!seeds.TryGet(ItemId.EmberSeed,out var seed),"Missing slingshot seed.");
                                foreach (var eye in eyes) eye.ApplySeedCollision(eye.CollisionBounds,eye.Position,seed,0x1a,[]);
                                foreach (int address in Enumerable.Range(0,16).Select(i=>0xd0c0+256*i).Where(a=>native[a]!=0&&native[a+1]==0x0d)) native[address+0x2a]=0x9a;
                            }
                        }
                        else s.Entities.WriteActiveTriggers(signal);
                    }
                    native.SetNativeByte(s.Memory.FieldAddress("wToggleBlocksState"), s.Memory.ReadField("wToggleBlocksState"));
                    if (subid is not (0x0a or 0x0b)) native.SetNativeByte(s.Memory.FieldAddress("wActiveTriggers"), (byte)s.Entities.ActiveTriggers);
                    native.AdvanceParts();
                    native.AdvanceInteractions(s.FrameCounter + 1);
                    app.Step(1, Vector2.Zero, batched: batched);
                    FailIf(s.Room.Layout[tile] != native[0xcf00 + tile] ||
                        s.Save.GetRoomFlags(5, room) != native.ReadNativeByte(0xca00 + room),
                        $"D8 room {room:x2}, script {subid:x2}, update {tick}: tile {s.Room.Layout[tile]:x2}/{native[0xcf00 + tile]:x2}, flags {s.Save.GetRoomFlags(5, room):x2}/{native.ReadNativeByte(0xca00 + room):x2}.");
                }
                if (terminalTile >= 0)
                    FailIf(s.Room.Layout[tile] != terminalTile, $"D8 {room:x2} did not publish its source reward tile.");
                else FailIf(!s.Save.HasRoomFlag(5, room, 0x80), $"D8 {room:x2} did not complete its source bridge.");
            }
        });
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsSwordShieldEyeStatuesRom()
    {
        WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
        {
            var session = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            session.Save.SetRoomFlag(5,0x71,0x80,false);
            session.DebugTravel(5,0x71); session.Link.WarpTo(new(120,88));
            var eyes = session.Entities.Entities<SeedShooterEyeStatueRoomEntity>();
            FailIf(eyes.Count != 3,"D8 room $71 must construct the three native slingshot eyes.");
            var native = new BraceletRom(session.Room,session.Link.Position,0,session.Inventory.ActiveRing,game:OracleGame.Seasons);
            native.LoadSave(session.Save); native.LoadDungeon(8);
            native[0xcc49]=5; native[0xcc4c]=0x71; native[0xcd00]=1;
            native.ParseObjectAddress(0x7a8c);
            var seedData = SeedSatchelDatabase.For(SeasonsGameContent.AssetRoot);
            FailIf(!seedData.TryGet(ItemId.EmberSeed,out var seed),"Missing imported Ember Seed.");
            var eye = eyes.Single(x => x.Position == OracleRoomData.MetatileCenter(0x1d));
            int at = Enumerable.Range(0,16).Select(i=>0xd0c0 + 256*i).Single(a=>native[a]!=0 && native[a+1]==0x0d && native[a+2]==0);
            for (int tick=0;tick<48;tick++)
            {
                if (tick==2)
                {
                    var result = eye.ApplySeedCollision(eye.CollisionBounds,eye.Position,seed,0x1a,[]);
                    FailIf(!eye.PendingHit || result.Effect != SeedHitResult.Activate,"Original slingshot collision consumes its projectile and queues eye hit.");
                    native[at+0x2a]=0x9a;
                }
                native[0xcc00]=(byte)(session.FrameCounter+1); native.AdvanceParts();
                app.Step(1,Vector2.Zero,batched:batched);
                FailIf(eye.Counter != native[at+6] || eye.Visible != ((native[at+0x1a]&0x80)!=0) ||
                    (session.Entities.ActiveTriggers&1) != (native.ReadNativeByte(0xccba)&1),
                    $"D8 slingshot eye update {tick}: counter {eye.Counter}/{native[at+6]}, visibility {eye.Visible}/{(native[at+0x1a]&0x80)!=0}, trigger {session.Entities.ActiveTriggers:x2}/{native.ReadNativeByte(0xccba):x2}.");
            }
        });
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsSwordShieldFrozenLavaRom()
    {
        WithGameplayCheckpoint(OracleGame.Seasons, root =>
        {
            var session = root._seasonsGameplay!;
            int[] owners = [0x65, 0x66, 0x6a, 0x6b];
            foreach (int room in new[] { 0x65, 0x66, 0x67, 0x68, 0x6a, 0x6b })
            for (int mask = 0; mask < 16; mask++)
            {
                var native = new FrontendRom(OracleGame.Seasons);
                native[0xcc49] = 5; native[0xcc4c] = (byte)room;
                for (int bit = 0; bit < owners.Length; bit++)
                {
                    bool frozen = (mask & (1 << bit)) != 0;
                    session.Save.SetRoomFlag(5, owners[bit], 0x40, frozen);
                    native[0xca00 + owners[bit]] = (byte)(frozen ? 0x40 : 0);
                }
                session.LoadRoom(room, 0, spawn:false, group:5);
                for (int y = 0; y < session.Room.HeightInTiles; y++)
                for (int x = 0; x < session.Room.WidthInTiles; x++)
                {
                    byte pos = (byte)((y << 4) | x);
                    native[0xcf00 + pos] = session.Room.GetOriginalMetatile(OracleRoomData.MetatileCenter(pos));
                }
                native.Call(0x60ab, 4); // applyRoomSpecificTileChanges
                for (int y = 0; y < session.Room.HeightInTiles; y++)
                for (int x = 0; x < session.Room.WidthInTiles; x++)
                {
                    byte pos = (byte)((y << 4) | x);
                    FailIf(session.Room.GetPackedStorageMetatile(pos) != native[0xcf00 + pos],
                        $"D8 persisted lava $5:{room:x2}, flags {mask:x1}, tile {pos:x2}: {session.Room.GetPackedStorageMetatile(pos):x2}/{native[0xcf00+pos]:x2}.");
                }
            }
        });
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsSwordShieldFireKeeseRom()
    {
        WithGameplayCheckpoint(OracleGame.Seasons, root =>
        {
            var s = root._seasonsGameplay!;
            foreach (int subid in new[] { 0, 1 })
            {
                s.LoadRoom(0x65, 0, spawn: false, group: 5);
                s.Link.WarpTo(new(120, 88));
                var random = new OracleRandom();
                var actor = new FireKeeseCharacter();
                try
                {
                    actor.Initialize(EnemyDefinitionDatabase.For(s.Room.AssetRoot).Get(EnemyId.FireKeese, subid),
                        s.Room, new(80, 56), random);
                    var native = SharedNativeEnemyReference(s.Rooms, s.Link, EnemyId.FireKeese);
                    native.LoadDungeon(8); native[0xcc49] = 5; native[0xcc4c] = 0x65; native[0xcd00] = 1;
                    const int at = 0xd080;
                    native[at] = 1; native[at + 1] = EnemyId.FireKeese; native[at + 2] = (byte)subid;
                    native[at + 11] = 56; native[at + 13] = 80;
                    var seed = random.CaptureState();
                    native[0xff94] = seed.Rng1; native[0xff95] = seed.Rng2;
                    var states = new HashSet<int>();
                    for (int tick = 0; tick < 900; tick++)
                    {
                        bool fire = actor.UpdateFrame(s.Link.Position, tick);
                        native.AdvanceEnemies(tick);
                        bool nativeFire = Enumerable.Range(0, 16).Any(i => native[0xd0c0 + 256 * i] != 0 &&
                            native[0xd0c1 + 256 * i] == 0x20);
                        if (nativeFire)
                            for (int i = 0; i < 16; i++)
                                if (native[0xd0c1 + 256 * i] == 0x20) native[0xd0c0 + 256 * i] = 0;
                        Vector2 xy = new(native.Word(at + 12) / 256f, native.Word(at + 10) / 256f);
                        FailIf(actor.Position != xy || actor.State != native[at + 4] || actor.Counter != native[at + 6] ||
                            actor.Speed != native[at + 0x10] || actor.Angle != native[at + 9] ||
                            actor.ZFixed != unchecked((short)native.Word(at + 14)) || actor.Health != native[at + 0x29] ||
                            fire != nativeFire || random.CaptureState().Rng1 != native[0xff94] || random.CaptureState().Rng2 != native[0xff95],
                            $"D8 Fire Keese {subid:x2} update {tick}: state {actor.State}/{native[at+4]}, counter {actor.Counter}/{native[at+6]}, XY {actor.Position}/{xy}, angle {actor.Angle}/{native[at+9]}, speed {actor.Speed}/{native[at+0x10]}, fire {fire}/{nativeFire}.");
                        states.Add(actor.State);
                    }
                    FailIf(!states.Contains(12) || !states.Contains(13), $"D8 Fire Keese {subid:x2} must visit moving and recovery states.");
                }
                finally { actor.Free(); }
            }
        });
    }
}
