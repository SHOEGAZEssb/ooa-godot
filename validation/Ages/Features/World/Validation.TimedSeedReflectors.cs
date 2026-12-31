
namespace Oracles;

public partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateTimedSeedReflectors()
    {
        var data = new DungeonMechanicDatabase();
        var records = data.GetRoomRecords(4,0xa6).Where(r=>r.Id==0x33).ToArray();
        FailIf(records.Length!=2 || records[0].Order!=2 || records[0].SubId!=0x08 || records[0].PackedPosition!=0x26 ||
            records[1].Order!=3 || records[1].SubId!=0x88 || records[1].PackedPosition!=0x86 || data.SeedBouncerPeriod!=60,
            "Crown timed reflectors require source PART$33:$08/$88 at $26/$86 and period$3c.");
        foreach (bool batch in new[] { false,true })
        {
            void Step(int count=1) =>
                StepGameplayUpdates(count, Vector2.Zero, [], [], batched: batch);
            LoadValidationRoom(4,0xa6);
            _player.WarpTo(new(56,88));
            FailIf(_currentRoom.IsSolid(_player.Position),"Timed-reflector fixture must place Link on floor.");
            var parents = _entities.Entities<RotatableSeedThingRoomEntity>().OrderBy(p=>p.Position.Y).ToArray();
            FailIf(parents.Length!=2 || parents.Any(p=>p.Initialized),"Timed reflectors must wait for their first PART dispatch.");
            Step();
            var children = _entities.Entities<SeedReflectorChildRoomEntity>().OrderBy(p=>p.Position.Y).ToArray();
            FailIf(children.Length!=2 || children[0].Position!=new Vector2(104,52) || children[1].Position!=new Vector2(104,148) ||
                children.Any(c=>!c.Initialized || c.CollisionRadii!=Vector2.Zero) ||
                parents.Any(p=>!p.Initialized || p.Counter!=60 || p.Orientation!=2),
                "Parent initialization must allocate children that initialize later in the same native PART pass with zero radii.");
            Step();
            FailIf(children.Any(c=>c.CollisionRadii!=new Vector2(6,4) || c.SeedBounceOrientation!=2),
                "The next child dispatch must copy parent collision radii and animation parameter.");
            var empty = new List<RoomEntitySpawn>();
            Rect2 bounds = new(children[0].Position-Vector2.One*2,Vector2.One*4);
            FailIf(children[0].ApplySeedHitAtHeight(bounds,Vector2.Zero,0,ItemId.Dust,empty)!=SeedHitResult.None ||
                children[0].ApplySeedHitAtHeight(bounds,Vector2.Zero,-14,ItemId.Dust,empty)!=SeedHitResult.Bounce,
                "PART$33:03 at Z$f2 must reflect a height-matched seed but not a ground-level shooter seed.");
            var shooter = SeedShooterRecord.Load(AgesGameContent.AssetRoot);
            var ember = new SeedSatchelDatabase(AgesGameContent.AssetRoot).Ember;
            Vector2 edge = parents[0].Position+Vector2.Left*10;
            var seed = _entities.Spawn<EmberSeedEffect>(new EmberSeedSpawn(edge-shooter.Offsets[3],Vector2I.Up,ember,4,SeedLaunchKind.Shooter,3));
            Step(2);
            FailIf(seed.State!=EmberState.Flying || seed.Angle!=1 || seed.BouncesRemaining!=2,
                "Crown's timed reflector must reflect the real shooter projectile at its asymmetric left boundary.");
            seed.OnCollision(SeedHitResult.Consume);
            // vanilla seedItemState1 calls func_50f4 on reflector contact
            // without a subid gate. Satchel seeds retain their speed/Z and
            // skip gravity on that update, then resume their normal arc.
            for (int repeat = 0; repeat < 2; repeat++)
            {
                Vector2 satchelPoint = parents[0].Position + Vector2.Up * 6;
                var satchel = _entities.Spawn<EmberSeedEffect>(new EmberSeedSpawn(
                    satchelPoint - ember.Offset(Vector2I.Down), Vector2I.Down, ember, 4));
                Step(2);
                FailIf(satchel.State != EmberState.Flying || satchel.Angle != 0 ||
                    satchel.BouncesRemaining != 2 || satchel.SpeedZ != ember.SpeedZ,
                    "Vanilla Satchel reflector contact must bounce and bypass gravity through the gameplay loop.");
                Step();
                FailIf(satchel.State != EmberState.Flying || satchel.SpeedZ == ember.SpeedZ,
                    "Satchel reflection must resume its normal arc on the following update.");
                satchel.OnCollision(SeedHitResult.Consume);
            }
            Step(parents[0].Counter-1);
            FailIf(parents.Any(p=>p.Counter!=1 || p.Orientation!=2),"Timed reflectors rotated before update60.");
            var text = _entities.TextActiveSource;
            try { _entities.TextActiveSource=()=>true; Step(8); FailIf(parents.Any(p=>p.Counter!=1),"Text must freeze initialized reflector counters."); }
            finally { _entities.TextActiveSource=text; }
            Step();
            FailIf(parents[0].Orientation!=3 || parents[1].Orientation!=1 || parents.Any(p=>p.Counter!=60) ||
                children[0].SeedBounceOrientation!=3 || children[1].SeedBounceOrientation!=1,
                "Update60 must rotate $08 forward/$88 backward and update child parameters in the same PART pass.");
            Step(60);
            FailIf(parents.Any(p=>p.Orientation!=0 || p.Counter!=60),"Second timed quarter-turn must wrap both parents to orientation0.");

            bool allocate=false; int attempts=0;
            var isolated = new RotatableSeedThingRoomEntity(records[0],data,
                new DungeonInteractionVisualDatabase(AgesGameContent.AssetRoot).Visual("rotatable-seed-thing"),_currentRoom,_runtimeState,
                ()=>0,(_,_,_)=>{ attempts++; return allocate; }, () => _entities.ActiveTriggers);
            var frame = new RoomEntityFrame(_player,0,false);
            for(int i=0;i<4;i++) isolated.UpdateFrame(frame,empty);
            FailIf(isolated.Initialized || isolated.Counter!=60 || attempts!=4 || isolated.Orientation!=2,
                "A full child pool must retry state0, reloading its initial timer and orientation each update.");
            allocate=true; isolated.UpdateFrame(frame,empty);
            FailIf(!isolated.Initialized || isolated.Counter!=60 || attempts!=5,"Successful child allocation alone may complete parent initialization.");
            isolated.Free();
            // isolate incoming-room initialization; no dungeon traversal.
            // Do not also leave two uninitialized source parents in the part
            // pool: the native restricted pass admits outgoing state-zero parts.
            LoadValidationRoom(4,0xa6);
            _entities.Clear();
            _player.WarpTo(new(56,88));
            _entities.BeginScreenTransition(4,_currentRoom,new(240,0),_player);
            _entities.AdvanceEntityFrames(FixedUpdateClock.UpdateDelta, _player);
            parents = _entities.Entities<RotatableSeedThingRoomEntity>().OrderBy(p=>p.Position.Y).ToArray();
            children = _entities.Entities<SeedReflectorChildRoomEntity>().OrderBy(p=>p.Position.Y).ToArray();
            FailIf(parents.Length!=2 || children.Length!=2 ||
                parents.Any(p=>!p.Initialized || !p.Visible || p.Counter!=60 || p.Orientation!=2) ||
                children.Any(c=>!c.Initialized || c.Visible || c.CollisionRadii!=Vector2.Zero) ||
                children[0].Position!=new Vector2(104,52) || children[1].Position!=new Vector2(104,148),
                "Scrolling preload must initialize visible PART$33 parents and hidden zero-radius children in source order.");
            Step(32);
            FailIf(parents.Any(p=>p.Counter!=60 || p.Orientation!=2) ||
                children.Any(c=>c.CollisionRadii!=Vector2.Zero),
                "Initialized reflector parents and children must freeze throughout scrolling.");
            _entities.FinishScreenTransition();
            Step();
            FailIf(parents.Any(p=>p.Counter!=59 || p.Orientation!=2) ||
                children.Any(c=>c.CollisionRadii!=new Vector2(6,4) || c.SeedBounceOrientation!=2),
                "First post-scroll dispatch must decrement the parent and copy child collisions without reinitializing.");
            LoadValidationRoom(0,0x60);
            FailIf(_entities.Entities<SeedReflectorChildRoomEntity>().Count!=0,"Room departure must remove reflector children.");
        }
    }

    [Godot.IgnoreMember]
    private void ValidateTriggerSeedReflectorsRom()
    {
        foreach (bool timed in new[] { false, true })
        foreach (bool batch in new[] { false, true })
        {
            ReinitializeGameplayForValidation();
            int room = timed ? 0xa6 : 0x53;
            LoadValidationRoom(4, room);
            var placed = _entities.Entities<RotatableSeedThingRoomEntity>().OrderBy(p => p.Position.X).ThenBy(p => p.Position.Y).ToArray();
            Vector2 first = timed ? new(104, 40) : new(200, 56);
            Vector2 second = timed ? new(104, 136) : new(216, 56);
            FailIf(placed.Length != 2 || placed[0].Position != first ||
                placed[1].Position != second, "The original room must import both actual $33 parent placements.");
            // Isolate the source parents in the first two slots, so their children
            // are reached later in this same native PART pass.
            _entities.Clear();
            var data = new DungeonMechanicDatabase();
            var visual = new DungeonInteractionVisualDatabase(AgesGameContent.AssetRoot).Visual("rotatable-seed-thing");
            foreach (var record in data.GetRoomRecords(4, room).Where(r => r.Id == PartId.RotatableSeedThing))
                _entities.AddEntity(new RotatableSeedThingRoomEntity(record, data, visual, _currentRoom, _runtimeState,
                    () => _entities.FrameCounter, _entities.TryCreateSeedReflectorChild, () => _entities.ActiveTriggers));
            var parents = _entities.Entities<RotatableSeedThingRoomEntity>().OrderBy(p => p.Position.X).ToArray();
            int linkX = timed ? 56 : 120;
            _player.WarpTo(new(linkX, 88));
            var rom = new SomariaRom(_saveData, _random.CaptureState(), _currentRoom, 0, linkX, 88);
            // The common PART dispatcher loads partData's graphics before
            // the handler. Cold parents and their children share one lease.
            _entities.ObjectGraphics.ClearResidentHeaders();
            int headers = _runtimeState.FieldAddress("wLoadedObjectGfx");
            _runtimeState.SetWramByte(headers-2,0); rom[headers-2]=0;
            for (int i=0;i<16;i++) rom[headers+i]=0;
            byte header = PartGraphicsHeaders.For(AgesGameContent.AssetRoot).Get(PartId.RotatableSeedThing);
            foreach (var parent in parents)
            {
                int address = 0xd0c0 + 256 * _entities.PartSlots.RequireIndex(parent);
                rom[address] = 1; rom[address + 1] = PartId.RotatableSeedThing; rom[address + 2] = (byte)parent.NativeSubId;
                rom[address + 3] = (byte)parent.ToggleMask; rom[address + 11] = (byte)parent.Position.Y; rom[address + 13] = (byte)parent.Position.X;
            }
            foreach (int mask in timed ? Enumerable.Repeat(0, 125) : new[] { 0, 0, 2, 1, 1, 3, 0, 1, 0 })
            {
                if (!timed)
                {
                    // The trigger fixture deliberately distinguishes both
                    // source bytes. The timed room has a separate floor-toggle
                    // controller: changing its bit in only the application
                    // starts a freeze not present in the isolated native PART
                    // pass. Leave that independent input untouched for timed
                    // motion, just as in the actual timed gameplay fixture.
                    _runtimeState.SetWramByte(AgesGameContent.ToggleBlocksStateAddress, (byte)(mask ^ 1));
                    _entities.WriteActiveTriggers((byte)mask);
                    rom[0xcca0] = (byte)mask;
                    rom[AgesGameContent.ToggleBlocksStateAddress] = (byte)(mask ^ 1);
                }
                else FailIf(_entities.FloorToggle?.Active == true,
                    "Timed reflector native comparison must not start an unrelated floor-toggle cutscene.");
                Application.StepLogicalUpdates(1, Vector2.Zero, batched: batch,
                    afterUpdate: () => rom.AdvanceParts(_entities.FrameCounter));
                FailIf(!Enumerable.Range(0,8).Any(slot =>
                    _runtimeState.ReadWramByte(headers+slot*2)==header &&
                    _runtimeState.ReadWramByte(headers+slot*2+1)!=0),
                    "Cold reflector parents and children must lease their native PART graphics.");
                for (int i=0;i<16;i++)
                    FailIf(_runtimeState.ReadWramByte(headers+i)!=rom[headers+i],
                        $"Reflector graphics residency byte {i} differs from original ROM.");
                var captured = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["part"];
                foreach (var parent in parents)
                {
                    int index = _entities.PartSlots.RequireIndex(parent);
                    int address = 0xd0c0 + 256 * index;
                    foreach (var (field, offset) in new (string, int)[]
                    {
                        ("enabled", 0), ("id", 1), ("subid", 2), ("state", 4),
                        ("direction", 8), ("visible_flags", 0x1a), ("anim_parameter", 0x21), ("collision_radius_y", 0x26),
                        ("collision_radius_x", 0x27), ("var31", 0x31),
                        (timed ? "counter1" : "var03", timed ? 6 : 3),
                        (timed ? "var30" : "var32", timed ? 0x30 : 0x32)
                    })
                        FailIf(!captured[index].fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != rom[address + offset],
                            $"Trigger reflector actual {field} differs: {value}/{rom[address + offset]}.");
                    if (!timed)
                        FailIf(!captured[index].fields.TryGetValue("related_obj2", out var triggerSource) ||
                            Convert.ToInt32(triggerSource) != rom.Word(address + 0x18),
                            "Trigger reflector must use the actual native trigger source address.");
                    FailIf(!parent.Initialized || parent.Counter != rom[address + 6] ||
                        parent.Orientation != rom[address + 8] || parent.SeedBounceOrientation != rom[address + 0x21] ||
                        parent.CollisionRadii != new Vector2(rom[address + 0x27], rom[address + 0x26]),
                        $"Trigger reflector mask {mask:x2}, slot {address:x4}: native state, timer, orientation or collision differs.");
                }
                var children = _entities.Entities<SeedReflectorChildRoomEntity>();
                FailIf(children.Count != 2, "Both native reflector parents must allocate their own child slots.");
                foreach (var child in children)
                {
                    int index = _entities.PartSlots.RequireIndex(child);
                    int address = 0xd0c0 + 256 * index;
                    foreach (var (field, offset) in new (string, int)[]
                    {
                        ("enabled", 0), ("id", 1), ("subid", 2), ("state", 4),
                        ("anim_parameter", 0x21), ("collision_radius_y", 0x26), ("collision_radius_x", 0x27)
                    })
                        FailIf(!captured[index].fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != rom[address + offset],
                            $"Trigger reflector child actual {field} differs: {value}/{rom[address + offset]}.");
                    FailIf(!captured[index].fields.TryGetValue("related_obj1", out var relation) ||
                        Convert.ToInt32(relation) != rom.Word(address + 0x16) ||
                        child.NativeZFixed != unchecked((short)rom.Word(address + 14)),
                        "Trigger reflector child must retain the actual parent address and collision height.");
                    FailIf(rom[address + 1] != PartId.RotatableSeedThing || rom[address + 2] != 3 ||
                        child.Position != new Vector2(rom.Word(address + 12) / 256f, rom.Word(address + 10) / 256f) ||
                        child.CollisionRadii != new Vector2(rom[address + 0x27], rom[address + 0x26]) ||
                        child.SeedBounceOrientation != rom[address + 0x21] || child.Visible,
                        $"Trigger reflector child mask {mask:x2}, slot {address:x4}: native allocation or collision differs.");
                }
            }
        }
    }

}
