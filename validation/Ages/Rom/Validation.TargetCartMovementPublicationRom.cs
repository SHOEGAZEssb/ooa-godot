
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateTargetCrystalPublicationRom()
    {
        foreach (var (configuration, subId) in new[] { (0, 0), (1, 4), (2, 0), (2, 11) })
        foreach (bool batched in new[] { false, true })
        {
            ReinitializeGameplayForValidation(); LoadValidationRoom(0, 0x33); _entities.Clear();
            _player.WarpTo(new(40, 112)); _player.BeginCutsceneControl();
            _runtimeState.SetWramByte(AgesWramAddress.wDisabledObjects, 1);
            _runtimeState.SetWramByte(0xcfd4, (byte)configuration); _runtimeState.SetWramByte(0xcfdf, 0);
            FailIf(!_entities.TrySpawnEnemy(0x63, subId, new(72, 64), "Target crystal publication fixture", out string error), error);
            var crystal = _entities.EntityAdapters<TargetCartCrystalRoomEntity>().Single();
            var native = new SomariaRom(_saveData, _random.CaptureState(), _currentRoom, 0, 40, 112)
                { CompanionDispatchEnabled = true, HostileEnemiesEnabled = true };
            native.InitializeLinkGameplay(); native[0xcc8a] = 1; native[0xcfd4] = (byte)configuration; native[0xcfdf] = 0;
            const int at = 0xd080;
            native[at] = 1; native[at + 1] = 0x63; native[at + 2] = (byte)subId;
            byte[] observed = new byte[4], expected = new byte[4];
            int probes = 0, movements = 0, update = 0;
            var probe = new PartMovementScratchProbe(() =>
            { probes++; for (int i = 0; i < 4; i++) observed[i] = _runtimeState.ReadWramByte(0xcec0 + i); });
            _entities.EnemySlots.Bind(probe, 15); _entities.AddEntity(probe);
            void Seed() { for (int i = 0; i < 4; i++) { byte value = (byte)(0xa5 + i); native[0xcec0 + i] = value; _runtimeState.SetWramByte(0xcec0 + i, value); } }
            void Step(int count) => StepGameplayUpdates(count, Vector2.Zero, batched: batched, afterUpdate: () =>
            {
                bool initialized = native[at + 4] != 0;
                native.UpdateGameplay(0, 0, 0xff, _entities.FrameCounter, beforeParts: () =>
                { for (int i = 0; i < 4; i++) expected[i] = native[0xcec0 + i]; }); update++;
                bool live = native[at] != 0;
                FailIf(crystal.Finished == live || live &&
                    (SomariaPrivate<Vector2>(crystal, "_position") != new Vector2(native.Word(at + 12) / 256f, native.Word(at + 10) / 256f) ||
                        crystal.NativeCounter != native[at + 6] || crystal.NativeAngle != native[at + 9] ||
                        crystal.NativeSpeed != native[at + 0x10] || crystal.NativeBehaviour != native[at + 3]),
                    $"ENEMY$63 config={configuration}/sub=${subId:x2} visit{update}: source movement/turn/stop differs.");
                if (initialized && native[0xcba0] == 0)
                {
                    FailIf(probes != 1 || !observed.SequenceEqual(expected), $"Target crystal config={configuration}/sub=${subId:x2} visit{update}: native movement publication differs before PART dispatch: runtime=[{string.Join(',', observed)}], source=[{string.Join(',', expected)}], probe={probes}.");
                    if (configuration != 0 && live) movements++;
                }
                probes = 0; Seed();
            });
            Seed(); Step(10);
            // enemyLoadGraphicsAndProperties must make the shared $78 header
            // resident on the crystal's own visit, not when a later seed fires.
            byte header=EnemyDefinitionDatabase.For(AgesGameContent.AssetRoot).GraphicsHeader(AgesEnemyId.TargetCartCrystal);
            FailIf(header!=0x78||!Enumerable.Range(0,8).Any(slot=>native[0xcc08+slot*2]==header),
                "Original target crystal did not load its native graphics header.");
            _ = _entities.ObjectGraphics.ResidentTileBase(header);
            _dialogue.ShowMessage("Target crystal hold.", _player.Position.Y); native[0xcba0] = 1;
            Step(3); _dialogue.Close(); native[0xcba0] = 0;
            Step(94); // exercise both $20 and subsequent $40 counter reversals.
            _runtimeState.SetWramByte(0xcfdf, 1); native[0xcfdf] = 1; Step(3);
            FailIf(configuration != 0 && movements < 100 || crystal.Finished != (subId < 5),
                "Target crystal fixture must exercise both turns and the source subid<$05 stop distinction.");
            _entities.Clear();
        }
    }

    [Godot.IgnoreMember]
    private void ValidateTargetCrystalSeedImpactRom()
    {
        ValidateTargetCrystalLiveSeedImpact();
        var seeds=new SeedSatchelDatabase(AgesGameContent.AssetRoot);
        foreach(var seed in new[]{seeds.Ember,seeds.Scent,seeds.Pegasus,seeds.Gale,seeds.Mystery})
        foreach(int side in new[]{-1,1})
        foreach(bool outside in new[]{false,true})
        {
            ReinitializeGameplayForValidation(); LoadValidationRoom(0,0x33); _entities.Clear();
            _player.WarpTo(new(40,112)); _player.BeginCutsceneControl();
            _runtimeState.SetWramByte(0xcfd4,0); _runtimeState.SetWramByte(0xcfdf,0);
            FailIf(!_entities.TrySpawnEnemy(0x63,0,new(72,64),"Target crystal impact fixture",out string error),error);
            StepGameplayUpdates(1,Vector2.Zero);
            var crystal=_entities.EntityAdapters<TargetCartCrystalRoomEntity>().Single();
            var pos=crystal.NativePosition;
            var center=pos+new Vector2(side*(6+seed.CollisionRadiusX+(outside?(side<0?1:0):(side>0?-1:0))),0);
            var radii=new Vector2(seed.CollisionRadiusX,seed.CollisionRadiusY);
            var bounds=new Rect2(center-radii,radii*2);
            int column=seed.Collision&ObjectCollisionFlags.TypeMask;
            const int enemy=0xd080,item=0xd700;
            var rom=new ObjectCollisionRom();
            rom[enemy]=1; rom[enemy+1]=0x63; rom[enemy+0x24]=0xe3; rom[enemy+0x25]=2;
            rom[enemy+0x26]=rom[enemy+0x27]=6; rom[enemy+0x29]=127; rom[enemy+0x3e]=1;
            rom[enemy+0x0b]=(byte)pos.Y; rom[enemy+0x0d]=(byte)pos.X;
            rom[item]=1; rom[item+1]=(byte)seed.SeedItem; rom[item+0x24]=(byte)(0x80|column);
            rom[item+0x26]=(byte)radii.Y; rom[item+0x27]=(byte)radii.X;
            rom[item+0x0b]=(byte)center.Y; rom[item+0x0d]=(byte)center.X;
            rom.Call(ObjectCollisionRom.Scan);
            bool contacted=rom.Dispatches.Contains((enemy,column,0x20));
            var actual=crystal.ApplySeedCollision(bounds,center,seed,column,new List<RoomEntitySpawn>());
            FailIf(contacted==outside||actual.Contact!=contacted||
                actual.DisableCollision!=((rom[item+0x24]&0x80)==0)||
                crystal.NativeHitPending!=((rom[enemy+0x2a]&0x80)!=0)||
                actual.Effect!=(!contacted?SeedHitResult.None:seed.SeedItem==ItemId.MysterySeed?SeedHitResult.ActivateRandomSeed:SeedHitResult.Activate),
                $"Target crystal seed ${seed.SeedItem:x2}, edge={side}, outside={outside}: native effect20 must retain item impact lifecycle and latch crystal hit.");
        }
    }

    [Godot.IgnoreMember]
    private void ValidateTargetCrystalLiveSeedImpact()
    {
        var seeds = new SeedSatchelDatabase(AgesGameContent.AssetRoot);
        foreach (var record in new[] { seeds.Ember,seeds.Scent,seeds.Pegasus,seeds.Gale,seeds.Mystery })
        {
            ReinitializeGameplayForValidation(); LoadValidationRoom(0,0x33); _entities.Clear();
            _player.WarpTo(new(40,112)); _player.BeginCutsceneControl();
            FillValidationRoom(0xa0,width:10,height:8);
            _runtimeState.SetWramByte(0xcfd4,0); _runtimeState.SetWramByte(0xcfdf,0);
            FailIf(!_entities.TrySpawnEnemy(AgesEnemyId.TargetCartCrystal,0,new(72,64),
                "Target real seed impact fixture",out string error),error);
            var native = SharedNativeEnemyReference(_gameplaySession!.Rooms,_player,AgesEnemyId.TargetCartCrystal);
            const int enemy=0xd080,item=0xd700;
            native[0xcd00]=1; native[enemy]=1; native[enemy+1]=AgesEnemyId.TargetCartCrystal;
            native[0xcfd4]=native[0xcfdf]=0;
            StepGameplayUpdates(1,Vector2.Zero,afterUpdate:()=>native.AdvanceEnemies(_entities.FrameCounter));
            var crystal = _entities.EntityAdapters<TargetCartCrystalRoomEntity>().Single();
            var pos = crystal.NativePosition;
            var expected = new Vector2(native[enemy+13],native[enemy+11]);
            FailIf(pos!=expected,"Target crystal must initialize independently to its original configuration position.");
            // The target-cart weapon is the Shooter. Its downwards
            // source offset is ($03,$0d), with -2Z for every seed type,
            // including Gale (satchel Gale instead starts at -8Z).
            var shooter=SeedShooterRecord.Load(AgesGameContent.AssetRoot);
            var origin = pos-(Vector2)shooter.Offsets[4]-Vector2.Right;
            var nativeOrigin = expected-new Vector2(3,13)-Vector2.Right;
            _random.RestoreState(_random.CaptureState() with {Rng1=1,Rng2=0});
            var seed = _entities.Spawn<EmberSeedEffect>(new EmberSeedSpawn(origin,Vector2I.Down,record,0,
                SeedLaunchKind.Shooter,Angle:4));
            var spawns = new List<RoomEntitySpawn>();
            native.InitializeSeedItem((byte)record.SeedItem,nativeOrigin,2,1,0,shooter:true);
            seed.UpdateFrame(spawns);
            FailIf(seed.Position!=new Vector2(native[item+13],native[item+11])||
                seed.CollisionType!=(native[item+0x24]&0x7f),
                $"Target ITEM${record.SeedItem:x2}: source state zero XY={seed.Position}/{native[item+13]},{native[item+11]}, column={seed.CollisionType:x2}/{native[item+0x24]:x2}, angle={seed.NativeAngle}/{native[item+9]}.");
            native[0xcbca]=0; native.CheckEnemyAndPartCollisions();
            var response=crystal.ApplySeedCollision(seed.CollisionBounds,seed.Position,record,seed.CollisionType,spawns);
            FailIf(!response.Contact||native[item+0x2a]==0||!crystal.NativeHitPending||
                (native[enemy+0x2a]&0x80)==0,
                $"Target ITEM${record.SeedItem:x2}: real seed must contact the original source target.");
            seed.QueueNativeCollision(response); seed.UpdateFrame(spawns); native.AdvanceSeedItem();
            void Compare()
            {
                bool live = native[item]!=0;
                FailIf(seed.Finished==live ||
                    (live && (seed.SeedItem!=native[item+1] ||
                       _entities.InspectDynamicItemSlot(item>>8)?.Id!=native[item+1] ||
                       seed.NativeState!=native[item+4] || seed.FlameCounter!=native[item+6] ||
                       seed.CollisionEnabled!=((native[item+0x24]&0x80)!=0))),
                    $"Target ITEM${record.SeedItem:x2}: actual physical seed impact identity/counter/lifetime differs.");
            }
            Compare();
            for(int visit=0;native[item]!=0&&visit<180;visit++)
            {
                seed.UpdateFrame(spawns); native.AdvanceSeedItem(); Compare();
            }
            FailIf(!seed.Finished||native[item]!=0,
                $"Target ITEM${record.SeedItem:x2}: original impact must retire in its bounded lifetime.");
        }
    }

    [Godot.IgnoreMember]
    private void ValidateTargetDebrisPublicationRom()
    {
        foreach (int direction in new[] { 0, 1, 2, 3 })
        foreach (bool batched in new[] { false, true })
        {
            ReinitializeGameplayForValidation(); LoadValidationRoom(0, 0x33); _entities.Clear();
            _player.WarpTo(new(40, 112)); _player.BeginCutsceneControl(); _runtimeState.SetWramByte(AgesWramAddress.wDisabledObjects, 1);
            FailIf(!_entities.TryCreateFallingRock(3,0,new(72,64),0,direction),"Falling-rock twinkle allocation failed.");
            var debris = _entities.EntityAdapters<FallingRockRoomEntity>().Single();
            var native = new SomariaRom(_saveData, _random.CaptureState(), _currentRoom, 0, 40, 112) { CompanionDispatchEnabled = true };
            native.InitializeLinkGameplay(); native[0xcc8a] = 1;
            int at = 0xd040 + _entities.InteractionSlot(debris.Node) * 256;
            native[at] = 1; native[at + 1] = 0x92; native[at + 2] = 3; native[at + 9] = (byte)direction;
            native.Word(at + 10, 0x4000); native.Word(at + 12, 0x4800);
            int movements = 0, update = 0; byte[] expected = new byte[4];
            void Step(int count) => StepGameplayUpdates(count, Vector2.Zero, batched: batched, afterUpdate: () =>
            {
                int beforeX = native.Word(at + 12), beforeY = native.Word(at + 10);
                native.UpdateGameplay(0, 0, 0xff, _entities.FrameCounter, afterInteractions: () =>
                { for (int i = 0; i < 4; i++) expected[i] = native[0xcec0 + i]; }); update++;
                bool live = native[at] != 0;
                if (live && (beforeX != native.Word(at + 12) || beforeY != native.Word(at + 10))) movements++;
                FailIf(debris.Finished == live || live && (debris.PrecisePosition != new Vector2(native.Word(at+12)/256f,native.Word(at+10)/256f) ||
                        debris.State!=native[at+4] || debris.Angle!=native[at+9] ||
                        debris.Speed!=native[at+0x10] || debris.AnimationCounter!=native[at+0x20] ||
                        debris.AnimationParameter!=native[at+0x21]) ||
                    Enumerable.Range(0, 4).Any(i => _runtimeState.ReadWramByte(0xcec0 + i) != expected[i]),
                    $"Target debris $92:$03 dir={direction} visit{update}: native motion/animation retirement/publication differs: live={!debris.Finished}/{live}, XY={debris.Node.Position}/{native[at + 13]},{native[at + 11]}, scratch=[{string.Join(',', Enumerable.Range(0,4).Select(i => _runtimeState.ReadWramByte(0xcec0+i)))}]/[{string.Join(',', expected)}].");
                for (int i = 0; i < 4; i++) { native[0xcec0 + i] = (byte)(0xa5 + i); _runtimeState.SetWramByte(0xcec0 + i, (byte)(0xa5 + i)); }
            });
            for (int i = 0; i < 4; i++) { native[0xcec0 + i] = (byte)(0xa5 + i); _runtimeState.SetWramByte(0xcec0 + i, (byte)(0xa5 + i)); }
            Step(4); _dialogue.ShowMessage("Target debris continues.", _player.Position.Y); native[0xcba0] = 1;
            Step(3); _dialogue.Close(); native[0xcba0] = 0;
            for (int limit = 0; !debris.Finished && limit < 100; limit += 2) Step(2);
            Step(2); FailIf(!debris.Finished || movements < 8, "Target debris must complete its source animation with real motion observations.");
            _entities.Clear();
        }
    }
}
