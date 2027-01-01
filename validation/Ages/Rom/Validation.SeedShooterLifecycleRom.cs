using System.Reflection;

namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeedShooterSwordPriorityRom()
    {
        foreach (bool batched in new[] { false, true })
        foreach (bool fired in new[] { false, true })
        {
            ReinitializeGameplayForValidation(); LoadValidationRoom(0, 0x33); _entities.Clear();
            FillValidationRoom(0xa0, width: 10, height: 8);
            _inventory.GiveTreasure(TreasureId.Shooter, 1);
            _inventory.GiveTreasure(TreasureId.Sword, 1);
            _inventory.GiveTreasure(ItemId.EmberSeed, 0x20);
            _inventory.SelectShooterSeeds(0);
            _inventory.EquipA(TreasureId.Sword); _inventory.EquipB(TreasureId.Shooter);
            _player.WarpTo(new(80, 72)); _player.Face(Vector2I.Left);
            StepGameplayUpdates(1, Vector2.Zero, batched: batched);
            var native = new SomariaRom(_saveData, _random.CaptureState(), _currentRoom, 3, 80, 72)
                { NativeGameKeysEnabled = true };
            native.InitializeLinkGameplay(); native.InitializeLinkWalkingAnimation(); native[0xd009] = 0xff;
            int previous = 0, update = 0;
            void Step(int keys)
            {
                int edge = keys & ~previous; previous = keys;
                int angle = (keys & 16) != 0 ? 8 : 0xff;
                Vector2 input = angle == 8 ? Vector2.Right : Vector2.Zero;
                StepGameplayUpdates(1, input, MenuRomActions(keys), MenuRomActions(edge), batched, () =>
                {
                    native.UpdateGameplay(edge, keys, angle, _entities.FrameCounter);
                    Vector2 expected = new Vector2(native.Word(0xd00c),native.Word(0xd00a))/256;
                    FailIf(_player.PrecisePosition != expected ||
                        OracleObjectMath.StrictCardinalDirectionIndex(_player.FacingVector) != native[0xd008] ||
                        _player.IsUsingSeedShooter != (native[0xd200] != 0 && native[0xd201] == ItemId.Shooter) ||
                        _player.IsAttacking != (native[0xd200] != 0 && native[0xd201] == ItemId.Sword),
                        $"Shooter/sword priority fired={fired} update {++update}: native parent ${native[0xd201]:x2}, " +
                        $"XY {_player.PrecisePosition}/{expected}, facing {_player.FacingVector}/{native[0xd008]}.");
                    // Parent replacement must not delete, reallocate, or
                    // restart an already-fired child. Observe every physical
                    // page, including the first update after retirement.
                    var seeds = _entities.Entities<EmberSeedEffect>();
                    var children = Enumerable.Range(0xd7, 5).Select(page => page << 8)
                        .Where(slot => native[slot] != 0 && native[slot + 1] == ItemId.EmberSeed).ToArray();
                    FailIf(seeds.Count != children.Length ||
                        _entities.HasActiveShooterSeed != (native[0xccda] != 0),
                        $"Sword priority fired={fired}: seed allocation/owner differs.");
                    foreach (var seed in seeds)
                    {
                        int slot = _entities.DynamicItemPageOfPresentation(seed) << 8;
                        FailIf(!children.Contains(slot) || seed.NativeState != native[slot+4] ||
                            seed.PrecisePosition != new Vector2(native.Word(slot+12)/256f,native.Word(slot+10)/256f) ||
                            (seed.ZFixed & 0xffff) != native.Word(slot+14) ||
                            seed.FlameCounter != native[slot+6] ||
                            seed.CollisionEnabled != ((native[slot+0x24]&0x80)!=0),
                            $"Sword priority fired={fired}: physical child at ${slot:x4} differs.");
                    }
                });
            }
            Step(2);
            if (fired) Step(0);
            FailIf(!_player.IsUsingSeedShooter || native[0xd201] != ItemId.Shooter,
                "Stage actual lower-priority Shooter before sword admission.");
            Step(fired ? 0x11 : 0x13);
            FailIf(!_player.IsAttacking || _player.IsUsingSeedShooter ||
                native[0xd601] != ItemId.Sword || !_player.NativeSwordChildAllocated ||
                _player.NativeShooterChildActive ||
                _entities.Entities<EmberSeedEffect>().Count != (fired ? 1 : 0) ||
                _saveData.ReadWramByte(0xc6b9) != native[0xc6b9] ||
                native[0xc6b9] != (fired ? 0x19 : 0x20),
                $"A higher-priority sword must replace Shooter before its handler, retaining fired seeds and ammo: " +
                $"fired={fired}, sword={_player.NativeSwordChildAllocated}/${native[0xd601]:x2}, " +
                $"shooter={_player.NativeShooterChildActive}, projectiles={_entities.Entities<EmberSeedEffect>().Count}, " +
                $"ammo=${_saveData.ReadWramByte(0xc6b9):x2}/${native[0xc6b9]:x2}.");
            for (int i=0; i<180 && (_player.IsAttacking || _entities.HasActiveShooterSeed); i++) Step(0);
            FailIf(_player.IsAttacking || _entities.HasActiveShooterSeed ||
                _entities.Entities<EmberSeedEffect>().Count != 0,
                "Replaced Shooter's actual child and sword must retire.");
            Step(0);
        }
    }

    [Godot.IgnoreMember]
    private void ValidateSeedShooterWalkLockRom()
    {
        foreach (bool batched in new[] { false, true })
        {
            ReinitializeGameplayForValidation(); LoadValidationRoom(0, 0x33); _entities.Clear();
            FillValidationRoom(0xa0, width: 10, height: 8);
            _inventory.GiveTreasure(TreasureId.Shooter, 1);
            _inventory.GiveTreasure(ItemId.EmberSeed, 0x20);
            _inventory.SelectShooterSeeds(0); _inventory.EquipA(TreasureId.Shooter); _inventory.EquipB(0);
            var start = new Vector2(80, 72);
            _player.WarpTo(start); _player.Face(Vector2I.Up);
            StepGameplayUpdates(1, Vector2.Zero, batched: batched);
            var rom = new SomariaRom(_saveData, _random.CaptureState(), _currentRoom, 0, (int)start.X, (int)start.Y)
                { NativeGameKeysEnabled = true };
            rom.InitializeLinkGameplay(); rom.InitializeLinkWalkingAnimation(); rom[0xd009] = 0xff;
            int visit = 0;
            void Step(int held, int pressed, Vector2 movement)
            {
                int angle = movement == Vector2.Zero ? 0xff : 0;
                StepGameplayUpdates(1, movement, MenuRomActions(held), MenuRomActions(pressed), batched,
                    afterUpdate: () => rom.UpdateGameplay(pressed, held, angle, _entities.FrameCounter));
                visit++;
                FailIf(_player.PrecisePosition != new Vector2(rom.Word(0xd00c) / 256f, rom.Word(0xd00a) / 256f) ||
                    _runtimeState.ReadWramByte(0xd030) != rom[0xd030] ||
                    _runtimeState.ReadWramByte(0xd031) != rom[0xd031] || _player.LinkAnimationCounter != rom[0xd020],
                    $"Shooter walk-lock visit {visit}, batch={batched}: XY {_player.PrecisePosition}/{rom.Word(0xd00c)/256f},{rom.Word(0xd00a)/256f}, walk {_player.LinkAnimationCounter}/{rom[0xd020]}, graphic {_runtimeState.ReadWramByte(0xd031):x2}/{rom[0xd031]:x2}.");
            }
            // Walk into a stationary aim, then steer without translation.
            Step(0x40, 0x40, Vector2.Up);
            Step(0x40, 0, Vector2.Up);
            Step(1, 1, Vector2.Zero);
            Step(0x41, 0x40, Vector2.Up);
            for (int i = 0; i < 7; i++) Step(0x41, 0, Vector2.Up);
            Step(0x40, 0, Vector2.Up);
            for (int i = 0; i < 14; i++) Step(0x40, 0, Vector2.Up);
        }
    }

    [Godot.IgnoreMember]
    private void ValidateSeedShooterFeatherDuringAimRom()
    {
        foreach (bool primary in new[] { false, true })
        foreach (bool release in new[] { false, true })
        foreach (bool batched in new[] { false, true })
        {
            ReinitializeGameplayForValidation(); LoadValidationRoom(0,0x33); _entities.Clear();
            FillValidationRoom(0xa0,width:10,height:8);
            _inventory.GiveTreasure(TreasureId.Shooter,1);
            _inventory.GiveTreasure(TreasureId.Feather,1);
            _inventory.GiveTreasure(ItemId.EmberSeed,0x20);
            _inventory.SelectShooterSeeds(0);
            _inventory.EquipA(primary ? TreasureId.Shooter : TreasureId.Feather);
            _inventory.EquipB(primary ? TreasureId.Feather : TreasureId.Shooter);
            int shooter = primary ? 1 : 2, feather = primary ? 2 : 1;
            var point = new Vector2(80,72);
            _player.WarpTo(point); _player.Face(Vector2I.Up);
            StepGameplayUpdates(1,Vector2.Zero,batched:batched);
            var rom = new SomariaRom(_saveData,_random.CaptureState(),_currentRoom,0,80,72)
                { NativeGameKeysEnabled=true };
            rom.InitializeLinkGameplay(); rom.InitializeLinkWalkingAnimation(); rom[0xd009]=0xff;
            var sounds = _sound.AttachPlayRequestAudit();
            int visit=0;
            void Step(int held,int pressed,Vector2 movement)
            {
                int angle = movement==Vector2.Zero ? 0xff : movement == Vector2.Up ? 0 : 0x10;
                int directions = movement == Vector2.Up ? 0x40 : movement == Vector2.Down ? 0x80 : 0;
                StepGameplayUpdates(1,movement,MenuRomActions(held|directions),MenuRomActions(pressed),batched,
                    afterUpdate:()=>rom.UpdateGameplay(pressed,held|directions,angle,_entities.FrameCounter));
                string context = $"Feather beside Shooter: A={primary}, release={release}, batch={batched}, visit={++visit}";
                FailIf(_player.PrecisePosition!=new Vector2(rom.Word(0xd00c)/256f,rom.Word(0xd00a)/256f) ||
                    _player.TopDownAirborne!=(rom[0xcc5c]!=0) ||
                    (_player.ItemCreationZFixed&0xffff)!=rom.Word(0xd00e) ||
                    (_player.TopDownAirSpeedZ&0xffff)!=rom.Word(0xd014) ||
                    OracleObjectMath.StrictCardinalDirectionIndex(_player.FacingVector)!=rom[0xd008] ||
                    _player.LinkAnimationCounter!=rom[0xd020] ||
                    _runtimeState.ReadWramByte(0xd031)!=rom[0xd031],
                    context+$": Link XY/Z/animation differs; clone Z={_player.ItemCreationZFixed}, ROM Z={unchecked((short)rom.Word(0xd00e))}.");
                FailIf(_player.NativeShooterChildActive!=(rom[0xd600]!=0),
                    context+": reserved Shooter weapon lifetime differs.");
                if(_player.NativeShooterChildActive)
                    FailIf(_runtimeState.ReadWramByte(0xd60f)!=rom[0xd60f],
                        context+": weapon must copy the live airborne Link Z high byte.");
                FailIf(!sounds.Requests.Where(cue=>cue!=SoundId.SndText).SequenceEqual(rom.Sounds),
                    context+": original sound order differs.");
            }
            Step(shooter,shooter,Vector2.Up);
            Step((release ? 0 : shooter)|feather,feather,Vector2.Zero);
            FailIf(!_player.TopDownAirborne || !_player.IsUsingSeedShooter,
                "Feather must start while the Shooter parent remains active.");
            if(!release)
            {
                for(int i=0;i<4;i++) Step(shooter,0,Vector2.Down);
                Step(0,0,Vector2.Down);
            }
            for(int i=0;i<15;i++) Step(0,0,Vector2.Down);
            for(int i=0;i<25;i++) Step(0,0,Vector2.Zero);
            FailIf(_player.TopDownAirborne || _player.NativeShooterChildActive,
                "Shooter and Feather must complete their independent lifetimes.");
        }
    }

    [Godot.IgnoreMember]
    private void ValidateSeedShooterLifecycleRom() => ValidateSeedShooterGameplayRom(false);

    [Godot.IgnoreMember]
    private void ValidateSeedShooterCapacityRom() => ValidateSeedShooterGameplayRom(true);

    [Godot.IgnoreMember]
    private void ValidateSeedShooterEyeRom() => ValidateSeedShooterGameplayRom(false, eyes: true);

    [Godot.IgnoreMember]
    private void ValidateSeedShooterAmmoRom() => ValidateSeedShooterGameplayRom(false, ammunition: true);

    [Godot.IgnoreMember]
    private void ValidateSeedShooterGalePegasusRom() => ValidateSeedShooterGameplayRom(false, otherSeeds: true);

    [Godot.IgnoreMember]
    private void ValidateSeedShooterExclusiveAndClearRom() => ValidateSeedShooterGameplayRom(false, exclusive: true);

    [Godot.IgnoreMember]
    private void ValidateSeedShooterReflectorRom() => ValidateSeedShooterGameplayRom(false, reflectors: true);

    [Godot.IgnoreMember]
    private void ValidateRaftSeedShooterRom() => ValidateSeedShooterGameplayRom(false, raft: true);

    [Godot.IgnoreMember]
    private void ValidateMinecartSeedShooterRom() => ValidateSeedShooterGameplayRom(false, minecart: true);

    [Godot.IgnoreMember]
    private void ValidateMinecartShooterPostShotTurnRom() => ValidateSeedShooterGameplayRom(false, minecart: true, mountedTurn: true);

    [Godot.IgnoreMember]
    private void ValidateSeedShooterAirborneRom() => ValidateSeedShooterGameplayRom(false, airborne: true);

    [Godot.IgnoreMember]
    private void ValidateSeedShooterGameplayRom(bool capacity, bool eyes = false, bool ammunition = false, bool otherSeeds = false, bool exclusive = false, bool reflectors = false, bool raft = false, bool minecart = false, bool airborne = false, bool mountedTurn = false)
    {
        int airborneReleases = 0;
        int hostCase1 = 0;
        foreach (bool primary in new[] { false, true })
        foreach (int initialAngle in eyes || exclusive ? new[] { 0 } : capacity || ammunition ? new[] { 0, 2 } : Enumerable.Range(0, 8))
        foreach (int seedItem in airborne || minecart || raft || exclusive || reflectors ? new[] { 0x20, 0x21, 0x22, 0x23, 0x24 } : otherSeeds ? new[] { 0x22, 0x23 } : capacity ? new[] { 0x20 } : new[] { 0x20, 0x21, 0x24 })
        foreach (bool walls in eyes || exclusive ? new[] { true } : airborne || minecart || raft || capacity || ammunition || reflectors ? new[] { false } : new[] { false, true })
        foreach (int initialCount in ammunition ? new[] { 0, 1 } : new[] { 0x20 })
        foreach (int cartDirection in minecart ? Enumerable.Range(0, 4) : new[] { 0 })
        foreach (int jumpUpdates in airborne ? new[] { 1, 15, 29 } : new[] { 0 })
        foreach (bool batched in RomHostSchedules(hostCase1++))
        {
            // aim/seed have separate dispatch regressions. Ride/jump
            // interactions retain each value through orthogonal cases.
            bool canonical = initialAngle == 0 && seedItem == 0x20 && cartDirection == 0 &&
                jumpUpdates == (airborne ? 1 : 0);
            if (minecart && cartDirection != (initialAngle / 2 + seedItem - 0x20) % 4) continue;
            if (mountedTurn && (initialAngle != 0 || seedItem != 0x21 || cartDirection != 1)) continue;
            if (airborne && !canonical && initialAngle % 4 != (seedItem - 0x20 + jumpUpdates / 14) % 4) continue;
            ReinitializeGameplayForValidation();
            if (raft) _saveData.SetGlobalFlag(0x26);
            LoadValidationRoom(raft ? 1 : minecart || eyes || reflectors ? 4 : 0, raft ? 0xa7 : minecart ? 0x00 : eyes ? 0xba : reflectors ? 0xa6 : 0x33); _entities.Clear();
            _inventory.GiveTreasure(TreasureId.Shooter, 1);
            if (airborne) _inventory.GiveTreasure(TreasureId.Feather, 1);
            _inventory.GiveTreasure(seedItem, initialCount);
            if (exclusive)
                _inventory.GiveTreasure(0x20 + (seedItem - 0x20 + 1) % 5, 0x20);
            _inventory.SelectShooterSeeds(seedItem - 0x20);
            _inventory.EquipA(primary ? TreasureId.Shooter : airborne ? TreasureId.Feather : 0);
            _inventory.EquipB(primary ? airborne ? TreasureId.Feather : 0 : TreasureId.Shooter);
            ConfigureValidationRoomTiles((x, y) =>
            {
                bool wall = walls && (x is 2 or 7 || y is 1 or 6);
                bool water = raft && y is >= 3 and <= 6 && x is > 0 and < 9;
                return (
                    wall ? (byte)0x2e : water ? (byte)0xfc : (byte)0xa0,
                    wall ? (byte)0x0f : water ? (byte)0x10 : (byte)0);
            }, width: reflectors ? _currentRoom.WidthInTiles : 10, height: reflectors ? _currentRoom.HeightInTiles : 8);
            RaftRoomEntity? raftEntity = null;
            if (raft)
            {
                _entities.AddEntity(new RaftInteractionRoomEntity(new RaftInteractionSpawn(new(80, 56), 1, 0xa7, SubId: 1),
                    _currentRoom, new RaftDatabase().Behavior, _saveData, _runtimeState, _entities));
                _entities.UpdateNativeInteractionPass(_player, _entities.FrameCounter);
            }
            MinecartRoomEntity? cart = null;
            Vector2I[] cartDirections = [Vector2I.Up, Vector2I.Right, Vector2I.Down, Vector2I.Left];
            if (minecart)
            {
                Vector2 center = new(88, 72);
                byte track = (byte)(cartDirection % 2 == 0 ? 0x5e : 0x5d);
                _currentRoom.SetPositionTileAndCollision(center, track, 0, 0);
                _currentRoom.SetPositionTileAndCollision(center + (Vector2)cartDirections[cartDirection] * 16, track, 0, 0);
                _currentRoom.SetPositionTileAndCollision(center - (Vector2)cartDirections[cartDirection] * 16, 0x5f, 0, 0);
                ResetMinecartsForValidation(_runtimeState, []);
                MinecartValidationView.PrepareMountedBody(_runtimeState, center, cartDirection);
                cart = new MinecartRoomEntity(new ActiveMinecart(-1, 0x00, 72, 88, cartDirection, true),
                    _currentRoom, _runtimeState,
                    new DungeonInteractionVisualDatabase(AgesGameContent.AssetRoot).Visual("minecart"), _sound.PlaySound, _entities);
                _entities.AddEntity(cart);
            }
            SeedShooterEyeStatueRoomEntity? eye = null;
            if (eyes)
            {
                var data = new SeedShooterEyeStatueDatabase();
                var record = data.GetRoomRecords(4, 0xba).Single(row => row.PackedPosition == 0x37);
                eye = new(record, data, new DungeonInteractionVisualDatabase(AgesGameContent.AssetRoot).Visual("seed-shooter-eye-statue"), _entities.SetTrigger);
                _entities.AddEntity(eye);
            }
            RotatableSeedThingRoomEntity? reflector = null;
            if (reflectors)
            {
                var data = new DungeonMechanicDatabase();
                var record = data.GetRoomRecords(4, 0xa6).Single(row => row.Id == 0x33 && row.SubId == 0x08);
                reflector = new(record, data, new DungeonInteractionVisualDatabase(AgesGameContent.AssetRoot).Visual("rotatable-seed-thing"),
                    _currentRoom, _runtimeState, () => _entities.FrameCounter, _entities.TryCreateSeedReflectorChild, () => _entities.ActiveTriggers);
                _entities.AddEntity(reflector);
            }
            Vector2 linkPosition = new(80.25f, raft ? 40.5f : eyes ? 51.5f : 64.5f);
            if (minecart) linkPosition = new(88.25f, 72.5f);
            if (reflectors)
            {
                // seeds.s @shooterPositionOffsets, independently of the
                // generated offsets consumed by production item creation.
                Vector2[] offsets = [new(-4, -14), new(11, -4), new(12, 5), new(11, 9),
                    new(3, 13), new(-8, 10), new(-13, 5), new(-8, -8)];
                int releasedAngle = initialAngle;
                Vector2 approach = OracleObjectMovement.Shared.Direction(releasedAngle * 4);
                Vector2 separation = new(System.Math.Sign(approach.X), System.Math.Sign(approach.Y));
                separation *= (releasedAngle & 1) == 0 ? 14 : 10;
                linkPosition = new Vector2(104.25f, 40.5f) - separation - offsets[releasedAngle];
            }
            _player.WarpTo(linkPosition); _player.Face(Vector2I.Up);
            if (minecart)
            {
                _player.Face(cartDirections[cartDirection]);
                // A real boarding arc may leave a non-cardinal Link angle.
                // Keep it through multiple Shooter parent lifecycles.
                _player.BeginMinecartJump(linkPosition, 1, 0);
                _player.FinishMinecartMount(new(88, 72), cartDirection, 0);
            }
            var seed = _random.CaptureState();
            var rom = new SomariaRom(_saveData, seed, _currentRoom, minecart ? cartDirection : 0, (int)linkPosition.X, (int)linkPosition.Y)
                { HostilePartsEnabled = eyes || reflectors, CompanionDispatchEnabled = raft || minecart, NativeGameKeysEnabled = true };
            rom[0xd00a] = 0x80; rom[0xd00c] = 0x40;
            // WarpTo declares a fresh stationary pose rather than executing
            // a native room reload. Stage the same prior no-motion angle;
            // itemCreateChild copies it before the new aim input is applied.
            rom[0xd009] = 0xff; rom.InitializeLinkGameplay();
            if (raft)
            {
                rom[0xd004] = 0; rom[0xd009] = 0xff;
                rom[0xd240] = 1; rom[0xd241] = 0xe6; rom[0xd242] = 1;
                rom[0xd24b] = 56; rom[0xd24d] = 80;
                rom.UpdateGameplay(0, 0, 0xff, _entities.FrameCounter);
                FailIf(rom[0xd244] != 1, "Raft Shooter fixture must initialize native INTERAC$e6:$01 placement.");
            }
            if (minecart)
            {
                rom[0xd004] = 0; rom[0xd009] = 1;
                rom[0xd100] = 3; rom[0xd101] = 0x0a;
                rom[0xd108] = (byte)cartDirection; rom[0xd109] = (byte)(cartDirection * 8);
                rom[0xd10b] = 72; rom[0xd10d] = 88;
                rom.UpdateGameplay(0, 0, 0xff, _entities.FrameCounter);
                MinecartValidationView.CopyMountedBodyFromRom(_entities, rom);
            }
            if (eyes)
            {
                // Crown $4:$ba's eye at packed $37 is PART $46, subid $00.
                rom[0xd0c0] = 1; rom[0xd0c1] = 0x46; rom[0xd0c2] = 0;
                rom[0xd0cb] = 56; rom[0xd0cd] = 120;
            }
            if (reflectors)
            {
                // Crown $4:$a6's first parent is PART$33:$08 at packed $26.
                rom[0xd0c0] = 1; rom[0xd0c1] = 0x33; rom[0xd0c2] = 0x08;
                rom[0xd0cb] = 40; rom[0xd0cd] = 104;
            }
            var sounds = _sound.AttachPlayRequestAudit();
            int button = primary ? 1 : 2, update = 0, hits = 0;
            bool lastWeaponActive = false;
            if (capacity)
            {
                var bombs = BombDatabase.For(AgesGameContent.AssetRoot).Data;
                for (int index = 0; index < 5; index++)
                {
                    _entities.Spawn<BombEffect>(new BombSpawn(_player, bombs, 0, _ => { }));
                    int slot = 0xd700 + index * 0x100;
                    rom[slot] = 1; rom[slot + 1] = 3;
                    rom[slot + 0x0b] = 64; rom[slot + 0x0d] = 80;
                }
            }
            void Step(int count = 1, bool held = false, bool press = false, int angle = 0xff, bool directionEdge = false, bool feather = false)
            {
                Vector2 movement = angle == 0xff ? Vector2.Zero : OracleObjectMovement.Shared.Direction(angle);
                int directions = (movement.X > 0 ? 0x10 : movement.X < 0 ? 0x20 : 0) |
                    (movement.Y > 0 ? 0x80 : movement.Y < 0 ? 0x40 : 0);
                int itemsHeld = (held || press ? button : 0) | (feather ? primary ? 2 : 1 : 0);
                int edge = (press ? button : 0) | (feather ? primary ? 2 : 1 : 0) | (directionEdge ? directions : 0);
                StepGameplayUpdates(count, movement, MenuRomActions(itemsHeld | directions), MenuRomActions(edge), batched, () =>
                {
                    rom.UpdateGameplay(edge, itemsHeld | directions, angle, _entities.FrameCounter - (raft || minecart ? 1 : 0)); edge = 0;
                    string context = $"Shooter ITEM${seedItem:x2} A={primary} angle={initialAngle} walls={walls} raft={raft} minecart={minecart}/{cartDirection} jumpUpdates={jumpUpdates} update={++update}";
                    CompareParentAnimationPublicationRom(_player, address => rom[address], context);
                    int parent = Enumerable.Range(0xd2, 4).Select(page => page << 8)
                        .SingleOrDefault(slot => rom[slot] != 0 && rom[slot + 1] == 0x0f);
                    bool nativeWeaponActive = rom[0xd600] != 0 && rom[0xd601] == ItemId.Shooter;
                    FailIf(_player.IsUsingSeedShooter != (parent != 0) || nativeWeaponActive != _player.NativeShooterChildActive,
                        context + ": parent/reserved weapon lifecycle differs.");
                    if (parent != 0)
                    {
                        var parentSlot = TasObjectSlots.Capture(_gameplaySession!, _player, true)
                            .Slots["special"].Single(sample => sample.address == parent);
                        foreach (var (field, offset) in new (string, int)[] { ("enabled", 0), ("id", 1),
                            ("subid", 2), ("var03", 3), ("state", 4), ("counter2", 7), ("angle", 9), ("var31", 0x31), ("var3f", 0x3f) })
                            FailIf(!parentSlot.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != rom[parent + offset],
                                $"{context}: real Shooter parent {field}: {value}/{rom[parent + offset]}.");
                        FailIf(Convert.ToInt32(parentSlot.fields["related_obj2"]) != rom.Word(parent + 0x18),
                            $"{context}: Shooter's actual reserved or emitted child page differs.");
                    }
                    if (nativeWeaponActive)
                        foreach (int offset in new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 0x0a, 0x0b, 0x0c, 0x0d, 0x0e, 0x0f, 0x10, 0x1a, 0x20, 0x21, 0x24, 0x26, 0x27, 0x28, 0x29, 0x30 })
                            FailIf(_runtimeState.ReadWramByte(0xd600 + offset) != rom[0xd600 + offset],
                                $"{context}: real Shooter weapon byte ${0xd600 + offset:x4} differs: clone=${_runtimeState.ReadWramByte(0xd600 + offset):x2}, native=${rom[0xd600 + offset]:x2}.");
                    if (nativeWeaponActive && rom[0xd604] != 0)
                    {
                        var weapon = TasObjectSlots.Capture(_gameplaySession!, _player, true)
                            .Slots["item"].Single(sample => sample.address == 0xd600);
                        foreach(var (field,offset) in new (string,int)[] { ("oam_flags",0x1c),("oam_flags_backup",0x1b) })
                            FailIf(!weapon.fields.TryGetValue(field,out var value) || Convert.ToInt32(value) != rom[0xd600+offset],
                                $"{context}: real Shooter render {field} {value}/{rom[0xd600+offset]}.");
                    }
                    if (nativeWeaponActive != lastWeaponActive)
                    {
                        var physical = TasObjectSlots.CaptureSlot(_gameplaySession!, _player, true, "item", 0);
                        FailIf(physical.occupied != nativeWeaponActive || nativeWeaponActive &&
                            (Convert.ToInt32(physical.fields["id"]) != ItemId.Shooter ||
                             Convert.ToInt32(physical.fields["state"]) != rom[0xd604] ||
                             Convert.ToInt32(physical.fields["collision_type"]) != rom[0xd624] ||
                             Convert.ToInt32(physical.fields["damage"]) != rom[0xd628] ||
                             Convert.ToInt32(physical.fields["related_obj1"]) != rom.Word(0xd616) ||
                             Convert.ToInt32(physical.fields["collision_radius_y"]) != rom[0xd626] ||
                             Convert.ToInt32(physical.fields["collision_radius_x"]) != rom[0xd627] ||
                             Convert.ToInt32(physical.fields["x_fixed"]) != rom.Word(0xd60c) ||
                             Convert.ToInt32(physical.fields["y_fixed"]) != rom.Word(0xd60a)),
                            context + ": physical TAS weapon slot must expose real admission and retirement, not infer from the parent pose.");
                    }
                    lastWeaponActive = nativeWeaponActive;
                    if (eye is not null)
                    {
                        FailIf(eye.Counter != rom[0xd0c6] || eye.Invincibility != unchecked((sbyte)rom[0xd0eb]) ||
                            eye.PendingHit != ((rom[0xd0ea] & 0x80) != 0) ||
                            eye.Visible != ((rom[0xd0da] & 0x80) != 0) || _entities.ActiveTriggers != rom[0xcca0],
                            $"{context}: PART$46 hit/lockout/activation differs: runtime={eye.Counter}/{eye.Invincibility}/{eye.PendingHit}/{eye.Visible}/{_entities.ActiveTriggers:x2}, native={rom[0xd0c6]}/{unchecked((sbyte)rom[0xd0eb])}/{rom[0xd0ea]:x2}/{rom[0xd0da]:x2}/{rom[0xcca0]:x2}.");
                        if (eye.PendingHit) hits++;
                    }
                    if (reflector is not null)
                    {
                        FailIf(reflector.Counter != rom[0xd0c6] || reflector.Orientation != rom[0xd0c8] ||
                            reflector.CollisionRadii != new Vector2(rom[0xd0e7], rom[0xd0e6]) ||
                            reflector.SeedBounceOrientation != rom[0xd0e1],
                            context + ": PART$33 parent timer/orientation/radii/animation parameter differs.");
                        var child = _entities.Entities<SeedReflectorChildRoomEntity>().Single();
                        FailIf(child.Position != new Vector2(rom.Word(0xd1cc) / 256f, rom.Word(0xd1ca) / 256f) ||
                            child.CollisionRadii != new Vector2(rom[0xd1e7], rom[0xd1e6]) ||
                            child.SeedBounceOrientation != rom[0xd1e1] || child.Visible || rom[0xd1cf] != 0xf2,
                            $"{context}: PART$33:$03 child runtime={child.Position}/{child.CollisionRadii}/{child.SeedBounceOrientation}, native={rom.Word(0xd1cc) / 256f},{rom.Word(0xd1ca) / 256f}/{rom[0xd1e7]},{rom[0xd1e6]}/{rom[0xd1e1]}/z{rom[0xd1cf]:x2}, id={rom[0xd1c1]:x2}/{rom[0xd1c2]:x2}.");
                    }
                    if (parent != 0)
                        FailIf(_seedShooter.ShooterAngle != rom[parent + 9] ||
                            (rom[parent + 4] == 1 ? _seedShooter.ShooterAimCounter : _seedShooter.ShooterPostShotCounter) != rom[parent + 7],
                            context + ": eight-way aim counter/angle or post-shot counter differs.");
                    FailIf(_player.PrecisePosition != new Vector2(rom.Word(0xd00c) / 256.0f, rom.Word(0xd00a) / 256.0f) ||
                        OracleObjectMath.StrictCardinalDirectionIndex(_player.FacingVector) != rom[0xd008],
                        context + ": Link movement/facing differs.");
                    if (airborne)
                    {
                        FailIf(_player.TopDownAirborne != (rom[0xcc5c] != 0) ||
                            (_player.ItemCreationZFixed & 0xffff) != rom.Word(0xd00e) ||
                            (_player.TopDownAirSpeedZ & 0xffff) != rom.Word(0xd014),
                            $"{context}: Link gravity/landing differs: runtime=air{_player.TopDownAirborne}/Z${_player.ItemCreationZFixed & 0xffff:x4}/Vz${_player.TopDownAirSpeedZ & 0xffff:x4}, native=air${rom[0xcc5c]:x2}/Z${rom.Word(0xd00e):x4}/Vz${rom.Word(0xd014):x4}.");
                        FailIf(!sounds.Requests.Where(id => id != SoundId.SndText).SequenceEqual(rom.Sounds),
                            context + ": full Feather/Shooter sound order differs.");
                    }
                    raftEntity = _entities.Entities<RaftRoomEntity>().SingleOrDefault();
                    if (raftEntity is not null)
                    {
                        FailIf(_player.RaftRideActive != (rom[0xcc2c] == 0xd1) || _player.TopDownSwimming || _player.IsDrowning,
                            context + ": raft ownership/swimming/hazard differs.");
                        if (rom[0xd100] != 0 && rom[0xd104] != 0)
                            FailIf(raftEntity.PrecisePosition != new Vector2(rom.Word(0xd10c) / 256.0f, rom.Word(0xd10a) / 256.0f) ||
                                raftEntity.Angle != rom[0xd109] || raftEntity.Direction != rom[0xd108],
                                context + ": fixed raft motion/angle/facing differs.");
                        FailIf(!sounds.Requests.Where(id => id != SoundId.SndText).SequenceEqual(rom.Sounds),
                            context + ": full raft/seed sound order differs.");
                    }
                    if (minecart)
                    {
                        FailIf(_player.MinecartRideActive != (rom[0xcc2c] == 0xd1) ||
                            _player.TopDownAirborne != (rom[0xcc5c] != 0) ||
                            (_player.SwitchHookZFixed & 0xffff) != rom.Word(0xd00e),
                            context + ": cart rider/air/Z differs.");
                        for (int address = 0xcd80; address < 0xcdc0; address++)
                            FailIf(_runtimeState.ReadWramByte(address) != rom[address], $"{context}: static byte ${address:x4} differs.");
                        FailIf(!sounds.Requests.Where(id => id != SoundId.SndText).SequenceEqual(rom.Sounds),
                            context + ": full cart/seed sound order differs.");
                    }
                    var items = _entities.Entities<EmberSeedEffect>();
                    int[] children = Enumerable.Range(0xd7, 5).Select(page => page << 8)
                        .Where(slot => rom[slot] != 0 && rom[slot + 1] == seedItem).ToArray();
                    FailIf(items.Count != children.Length, context + ": shot allocation/deletion differs.");
                    FailIf(_entities.HasActiveShooterSeed != (rom[0xccda] != 0),
                        context + ": shared Shooter child-in-use signal differs.");
                    for (int index = 0; index < items.Count; index++)
                    {
                        var item = items[index]; int slot = children[index];
                        var physicalSeed = TasObjectSlots.Capture(_gameplaySession!, _player, true)
                            .Slots["item"].Single(sample => sample.address == slot);
                        FailIf(_entities.DynamicItemPageOfPresentation(item) != slot >> 8 ||
                            !physicalSeed.fields.TryGetValue("enabled", out var enabled) || Convert.ToInt32(enabled) != rom[slot],
                            context + ": actual Shooter seed allocation enabled differs.");
                        FailIf(!physicalSeed.fields.TryGetValue("ages_seed_shooter_origin", out var origin) ||
                            origin is not bool shotOrigin || shotOrigin != (rom[slot+2] != 0),
                            context + ": actual native seed launch identity differs.");
                        if (item.NativeState != 0)
                            foreach (var (field,offset) in new (string,int)[]
                                { ("state",4), ("oam_flags",0x1c), ("visible_flags",0x1a) })
                                FailIf(!physicalSeed.fields.TryGetValue(field,out var render) || Convert.ToInt32(render)!=rom[slot+offset],
                                    $"{context}: real seed {field} {render}/{rom[slot+offset]:x2}.");
                        if (item.NativeState == 1)
                        {
                            FailIf(!physicalSeed.fields.TryGetValue("var34",out var bounce)||Convert.ToInt32(bounce)!=rom[slot+0x34],
                                context+" actual active seed bounce count differs.");
                            if (item.NativePlanarSpeed.HasValue)
                                FailIf(!physicalSeed.fields.TryGetValue("speed",out var speed)||Convert.ToInt32(speed)!=rom[slot+0x10],
                                    context+" actual active seed movement speed differs.");
                        }
                        if (reflectors && (rom[slot + 0x2a] & 0x10) != 0) hits++;
                        int state = item.State == EmberState.Flying ? 1 : item.State == EmberState.Scent ? 2 : 3;
                        FailIf(state != rom[slot + 4] || item.PrecisePosition != new Vector2(rom.Word(slot + 0x0c) / 256.0f, rom.Word(slot + 0x0a) / 256.0f) ||
                            (item.ZFixed & 0xffff) != rom.Word(slot + 0x0e) || (item.SpeedZ & 0xffff) != rom.Word(slot + 0x14) ||
                            item.Angle * 4 != rom[slot + 9] || item.Visible != ((rom[slot + 0x1a] & 0x80) != 0) ||
                            item.CollisionEnabled != ((rom[slot + 0x24] & 0x80) != 0) ||
                            item.BouncesRemaining != rom[slot + 0x34] || item.ShooterElevation != rom[slot + 0x3e],
                            $"{context}: shot state/fixed XY/Z/angle/bounce/collision differs: runtime={state}/{item.PrecisePosition}/z{item.ZFixed}/vz{item.SpeedZ}/a{item.Angle * 4}/b{item.BouncesRemaining}/e{item.ShooterElevation}/visible{item.Visible}/collision{item.CollisionEnabled}, native={rom[slot + 4]}/{rom.Word(slot + 0x0c) / 256.0f},{rom.Word(slot + 0x0a) / 256.0f}/z{rom.Word(slot + 0x0e)}/vz{rom.Word(slot + 0x14)}/a{rom[slot + 9]}/b{rom[slot + 0x34]}/e{rom[slot + 0x3e]}/visible{(rom[slot + 0x1a] & 0x80) != 0}/collision{(rom[slot + 0x24] & 0x80) != 0}.");
                        int animationCounter = (int)typeof(EmberSeedEffect).GetField("_frameCounter", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(item)!;
                        FailIf(animationCounter != rom[slot + 0x20] || state > 1 && item.FlameCounter != rom[slot + 6] ||
                            seedItem == 0x24 && item.MysteryEffect != rom[slot + 3],
                            context + ": shot animation/effect counter or mystery selection differs.");
                        if (seedItem == 0x23 && state > 1)
                            FailIf(item.GaleSubstate != rom[slot + 5] || item.GaleCounter2 != rom[slot + 7] || item.GalePalette != rom[slot + 0x1c],
                                context + ": Gale state/counter/palette differs.");
                    }
                    for (int address = 0xc6b9; address <= 0xc6bd; address++)
                        FailIf(_saveData.ReadWramByte(address) != rom[address], $"{context}: seed byte ${address:x4} differs.");
                    FailIf(RandomDiffers(seed, rom[0xff94], rom[0xff95], rom.RandomCalls),
                        context + ": shot RNG differs.");
                    FailIf(!sounds.Requests.Where(id => id is 0x52 or 0x72 or 0x85 or 0x7b or 0x90 or 0xd0 or 0xcb)
                        .SequenceEqual(rom.Sounds.Where(id => id is 0x52 or 0x72 or 0x85 or 0x7b or 0x90 or 0xd0 or 0xcb)),
                        context + ": shot/bounce/effect sounds differ.");
                });
            }
            if (mountedTurn)
            {
                Step(1,true,true,0);
                Step(); // release the real Scent Seed while still riding.
                FailIf(!_player.MinecartRideActive||_seedShooter.ShooterPostShotCounter!=12,
                    "Mounted turning fixture did not enter the real post-shot state.");
                Step(1,angle:24,directionEdge:true);
                FailIf(_player.FacingVector!=Vector2I.Left||!_player.IsUsingSeedShooter,
                    "The minecart must update Link's facing even while the post-shot parent locks translation.");
                Step(2,angle:16); Step(1,angle:8);
                continue;
            }
            if (raftEntity is not null)
            {
                for (int approach = 0; !raftEntity.LinkRiding && approach < 32; approach++) Step(angle: 0x10);
                FailIf(!raftEntity.LinkRiding || rom[0xcc2c] != 0xd1,
                    "Raft Shooter must reach and mount from actual dry-shore geometry.");
                Step(24);
            }
            if (capacity)
            {
                Step(1, true, true, initialAngle * 4);
                Step();
                Step(12);
                foreach (var bomb in _entities.Entities<BombEffect>()) bomb.Discard();
                for (int slot = 0xd700; slot <= 0xdb00; slot += 0x100) rom.DeleteDynamicItem(slot);
                Step(2);
            }
            if (ammunition)
            {
                Step(1, true, true, initialAngle * 4);
                Step(4, true);
                if (initialCount == 0)
                {
                    FailIf(_player.IsUsingSeedShooter, "Empty Shooter entered aiming.");
                    Step();
                    _inventory.GiveTreasure(seedItem, 1);
                    rom[0xc6b9 + seedItem - 0x20] = 1;
                    Step(1, true, true, initialAngle * 4);
                    Step(4, true);
                }
                // change the authoritative ammo owner while aiming; state 1
                // must recheck clearSelfIfNoSeeds before angle/button handling.
                FailIf(!_inventory.TryConsumeSelectedShooterSeed(out int consumed) || consumed != seedItem,
                    "Shooter ammo fixture could not consume its remaining seed.");
                rom[0xc6b9 + seedItem - 0x20] = 0;
                Step(1, true);
                FailIf(_player.IsUsingSeedShooter || _entities.Entities<EmberSeedEffect>().Count != 0,
                    "Shooter did not cancel aim when selected ammo became empty.");
                Step();
                _inventory.GiveTreasure(seedItem, 0x20);
                rom[0xc6b9 + seedItem - 0x20] = 0x20;
            }
            for (int repeat = 0; repeat < 2; repeat++)
            {
                int hitsBefore = hits;
                if (airborne)
                {
                    Step(jumpUpdates, feather: true);
                    FailIf(!_player.TopDownAirborne || rom[0xcc5c] == 0,
                        "Airborne Shooter must launch through the opposite equipped Feather before aiming.");
                }
                Step(1, true, true, initialAngle * 4);
                if (airborne)
                    FailIf(!_player.IsUsingSeedShooter, "Ordinary Feather air state must permit fresh Shooter aiming.");
                if (raftEntity is not null)
                    FailIf(!_player.IsUsingSeedShooter, "Raft must permit a fresh Shooter aiming parent.");
                if (cart is not null && repeat == 0)
                {
                    Step(32, true, angle: initialAngle * 4);
                    FailIf(!cart.Finished || !_player.IsUsingSeedShooter,
                        "Cart must reach its platform while retaining the held aiming parent across dismount.");
                }
                Step(4, true, angle: (reflectors ? initialAngle : (initialAngle + 2) & 7) * 4);
                _dialogue.ShowMessage("Shooter aim pause.", _player.Position.Y); rom[0xcba0] = 1;
                Step(6, true);
                _dialogue.Close(); rom[0xcba0] = 0;
                Step(12, true, angle: (reflectors ? initialAngle : (initialAngle + 2) & 7) * 4);
                Step(1, true, angle: (eyes ? 2 : reflectors ? initialAngle : (initialAngle + 4) & 7) * 4, directionEdge: true);
                FailIf(eyes && _seedShooter.ShooterAngle != 2, "Eye contact must release rightward through the source $37 collision geometry.");
                Step(); // release creates the selected projectile.
                FailIf(_seedShooter.ShooterPostShotCounter != 12, "Shooter release did not begin its twelve-update post-shot wait.");
                if (cart is not null && repeat == 0)
                {
                    FailIf(!_player.MinecartJumpActive || _entities.Entities<EmberSeedEffect>().Count != 1,
                        "Retained minecart Shooter parent must create its physical child before dismount landing.");
                    airborneReleases++;
                }
                if (airborne && jumpUpdates == 1)
                {
                    FailIf(!_player.TopDownAirborne || _entities.Entities<EmberSeedEffect>().Count != 1,
                        "Early Feather aiming must release a physical Shooter child before Link lands.");
                    airborneReleases++;
                }
                Step(3);
                _dialogue.ShowMessage("Shooter flight pause.", _player.Position.Y); rom[0xcba0] = 1;
                Step(6);
                _dialogue.Close(); rom[0xcba0] = 0;
                if (!capacity && !eyes && !ammunition && !otherSeeds && !exclusive && !reflectors && !raft && !minecart && !airborne && !walls && canonical)
                {
                    Vector2 beforeRelease = _player.PrecisePosition;
                    Step(9, angle: 12);
                    FailIf(_player.IsUsingSeedShooter || _player.NativeShooterChildActive || _player.PrecisePosition == beforeRelease,
                        "Shooter terminal parent visit must release the physical child and admit movement on the same update.");
                }
                if (exclusive && repeat == 0)
                {
                    Step(9);
                    FailIf(_player.IsUsingSeedShooter || _entities.Entities<EmberSeedEffect>().Count != 1,
                        "Shooter exclusivity fixture did not retain a child after retiring its parent.");
                    int selected = (seedItem - 0x20 + 1) % 5;
                    _inventory.SelectShooterSeeds(selected); rom[0xc6c5] = (byte)selected;
                    Step(1, true, true, initialAngle * 4);
                    Step();
                    FailIf(_player.IsUsingSeedShooter || _saveData.ReadWramByte(0xc6b9 + selected) != 0x20,
                        "A different selected seed bypassed the shared Shooter cap or consumed ammo.");
                    _player.ClearNativeItemParents();
                    _entities.ClearPhysicalPlayerItems();
                    rom.ClearPhysicalItems();
                    _inventory.SelectShooterSeeds(seedItem - 0x20); rom[0xc6c5] = (byte)(seedItem - 0x20);
                    Step(3);
                }
                int began = update;
                while ((_player.IsUsingSeedShooter || _entities.Entities<EmberSeedEffect>().Count != 0) && update - began < 180) Step(3);
                FailIf(_player.IsUsingSeedShooter || _entities.Entities<EmberSeedEffect>().Count != 0,
                    "Shooter did not retire its parent and bounded projectile/effect.");
                FailIf(airborne && _player.TopDownAirborne, "Shooter completion must not leave its Feather jump frozen in the air.");
                FailIf(eyes && hits - hitsBefore < (seedItem == 0x20 ? 2 : 1),
                    "PART$46 fixture did not exercise contact and the Ember flame's later reactivation.");
                FailIf(reflectors && repeat == 0 && hits == 0,
                    $"PART$33 ITEM${seedItem:x2} angle={initialAngle} Link={linkPosition}: fixture did not contact or reflect the first Shooter seed through its actual collision geometry.");
                Step(eyes ? 48 : 4);
                FailIf(eye is not null && (eye.Visible || eye.Counter != 0 || _entities.ActiveTriggers != 0),
                    "PART$46 did not expire after the final seed contact.");
            }
        }
        FailIf((minecart || airborne) && !mountedTurn && airborneReleases == 0, "Shooter comparison did not release any physical children while airborne.");
        GD.Print($"Validated clean-US Shooter gameplay: capacity={capacity}, eye={eyes}, ammo={ammunition}, Gale/Pegasus={otherSeeds}, exclusivity/clear={exclusive}, PART$33 reflector={reflectors}, raft={raft}, minecart={minecart}, Feather airborne={airborne}, airborne releases={airborneReleases}; native per-update parent/child position/counters/collision, ammo/RNG/sounds, dialogue and repeat through split/batched updates.");
    }
}
