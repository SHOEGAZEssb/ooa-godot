namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsDancingDragonReturn()
    {
        foreach (bool linked in new[] { false, true })
        {
            var root = StartSeasonsAfterImpa(false);
            try
            {
                var s = root._seasonsGameplay!;
                var app = new ApplicationValidationFixture(root);
                for (int i = 0; i < 3; i++) s.Inventory.GiveTreasure(TreasureId.Essence, i);
                s.Save.SetLinkedGame(linked);
                s.Memory.SetField("wIsLinkedGame", (byte)(linked ? 1 : 0));
                s.DebugTravel(4, 0x60);
                s.Link.WarpTo(new(120, 88));
                for (int i = 0; i < 200 && !s.Dialogue.IsOpen; i++) app.Step(1, Vector2.Up);
                FailIf(!s.Dialogue.IsOpen || s.Dialogue.SourceTextId != 0x0011 ||
                    !s.Save.HasRoomFlag(4, 0x60, 0x20) || s.Inventory.Essences != 0x0f,
                    $"Soothing Rain expected TX_0011 and mask $0f, got {s.Dialogue.SourceTextId:x4} and {s.Inventory.Essences:x2}.");
                s.Dialogue.Close();
                for (int i = 0; i < 1500 && !s.Dialogue.IsOpen; i++) app.Step(1, Vector2.Zero);
                int advice = linked ? 0x1726 : 0x170b;
                FailIf(s.Rooms.ActiveGroup != 0 || s.RoomId != 0x1d || !s.Dialogue.IsOpen ||
                    s.Dialogue.SourceTextId != advice || !s.Save.HasRoomFlag(0, 0x1d, 0x40),
                    $"Expected $0:1d and TX_{advice:x4}, got {s.Rooms.ActiveGroup}:{s.RoomId:x2} and TX_{s.Dialogue.SourceTextId:x4}.");
                s.Dialogue.Close();
                app.Step(180, Vector2.Zero);
                FailIf(s.DisabledObjects != 0 || s.Hud.StatusBarHidden || s.Fading, "D4 Maku must release controls and HUD.");
                s.DebugTravel(4, 0x60);
                app.Step(4, Vector2.Zero);
                FailIf(s.Entities.Entities<DungeonEssence>().Any(e => e.Visible), "Soothing Rain returned after collection.");
            }
            finally { root.Free(); }
        }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsDancingDragonKeys()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            s.Inventory.GiveTreasure(TreasureId.Flippers, 0);
            s.DebugTravel(4, 0x6c);
            s.Link.WarpTo(new(0x88, 0x58));
            app.Step(12, Vector2.Zero);
            FailIf(!s.Link.TopDownSwimming || s.Inventory.HasDungeonBossKey(4) ||
                s.Entities.Entities<GroundTreasurePickup>().Single().Visible, "D4 Boss Key must stay submerged.");
            app.Step(1, Vector2.Zero, MenuRomActions(2));
            FailIf(!s.Inventory.HasDungeonBossKey(4) || s.Inventory.HasDungeonBossKey(3) ||
                !s.Save.HasRoomFlag(4, 0x6c, 0x20) || !s.Dialogue.IsOpen,
                $"Expected D4 Boss Key on dive, got Link {s.Link.Position}, diving={s.Link.TopDownDiving}, flags={s.Save.GetRoomFlags(4,0x6c):x2}.");
            s.Dialogue.Close();
            app.Step(30, Vector2.Zero);
            s.DebugTravel(4, 0x6c);
            app.Step(4, Vector2.Zero);
            FailIf(s.Entities.Entities<GroundTreasurePickup>().Any(), "D4 Boss Key respawned.");
        }
        finally { root.Free(); }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsDancingDragonEntrance()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            s.Inventory.GiveTreasure(TreasureId.Flippers, 0);
            s.Save.SetRoomFlag(0, 0x1d, 0x80);
            s.Memory.SetField("wRoomStateModifier", 1);
            s.LoadRoom(0x1d, 1);
            s.Link.WarpTo(new(0x38, 0x48));
            for (int i = 0; i < 300 && !s.Dialogue.IsOpen; i++) app.Step(1, Vector2.Up);
            FailIf(s.Rooms.ActiveGroup != 4 || s.RoomId != 0x81 || s.Rooms.CurrentDungeonIndex != 4 ||
                !s.Dialogue.IsOpen || s.Dialogue.SourceTextId != 0x0204,
                $"D4 expected $4:81 TX_0204, got {s.Rooms.ActiveGroup}:{s.RoomId:x2}, Link {s.Link.Position} TX_{s.Dialogue.SourceTextId:x4}.");
        }
        finally { root.Free(); }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsDancingDragonSlingshot()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            s.DebugTravel(4, 0x73);
            s.Memory.SetField("wDisabledObjects", 4);
            s.Link.WarpTo(new(0xa8, 0x58));
            app.Step(6, Vector2.Zero);
            FailIf(s.Room.Layout[0x2c] != 0xf1, $"$4:73 button did not create chest, Link {s.Link.Position}, triggers {s.Entities.ActiveTriggers}.");
            s.Link.WarpTo(new(0xc8, 0x38));
            app.Step(16, Vector2.Up);
            app.Step(2, Vector2.Zero);
            FailIf(!s.Link.FacesTileWallForInteraction, $"No upward wall at {s.Link.Position}, facing {s.Link.FacingVector}.");
            app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
            app.Step(45, Vector2.Zero);
            FailIf(s.Inventory.SlingshotLevel != 1 || !s.Save.HasRoomFlag(4, 0x73, 0x20),
                $"$4:73 chest did not grant Slingshot, tile {s.Room.Layout[0x2c]:x2}, level {s.Inventory.SlingshotLevel}, Link {s.Link.Position}, TX_{s.Dialogue.SourceTextId:x4}.");
            s.Dialogue.Close();
            app.Step(30, Vector2.Zero);
            s.Inventory.GiveTreasure(TreasureId.SeedSatchel, 1);
            s.Inventory.GiveTreasure(TreasureId.EmberSeeds, 0x10);
            s.Inventory.EquipA(TreasureId.Slingshot);
            s.Inventory.SelectSlingshotSeeds(0);
            s.DebugTravel(4, 0x61);
            s.Memory.SetField("wDisabledObjects", 4);
            s.Link.WarpTo(new(0xc8, 0x58));
            s.Link.Face(Vector2I.Up);
            app.Step(70, Vector2.Zero);
            int before = s.Inventory.EmberSeeds;
            app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
            FailIf(!s.Link.IsUsingSlingshot || s.Inventory.EmberSeeds == before, $"ITEM $13 did not fire at {s.Link.Position}.");
            var trajectory = new List<string>();
            for (int tick = 0; tick < 25; tick++)
            {
                app.Step(1, Vector2.Zero);
                foreach (var seed in s.Entities.Entities<EmberSeedEffect>()) trajectory.Add($"{seed.Position}/{seed.NativeAngle}");
            }
            FailIf(s.Room.Layout[0x3c] != 9 || s.Room.Layout[0x7c] != 8 || s.Save.HasRoomFlag(4, 0x61, 0x80),
                $"One torch cannot open the bridge. Link {s.Link.Position}, screen {s.Entities.ToScreen(s.Link.Position)}, path {string.Join(" ",trajectory)}. Tiles {s.Room.Layout[0x3c]:x2}/{s.Room.Layout[0x7c]:x2}.");
            s.Link.Face(Vector2I.Down);
            app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
            app.Step(100, Vector2.Zero);
            FailIf(!s.Save.HasRoomFlag(4, 0x61, 0x80) || s.Room.Layout[0x59..0x5c].Any(tile => tile != 0x6d),
                $"$4:61 expected completed bridge, torch {s.Room.Layout[0x7c]:x2}, flags {s.Save.GetRoomFlags(4,0x61):x2}.");
            s.DebugTravel(4, 0x61);
            FailIf(s.Room.Layout[0x59..0x5c].Any(tile => tile != 0x6d), "$4:61 bridge missing on re-entry.");
        }
        finally { root.Free(); }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsDancingDragonRewardsRom() => CheckSeasonsDungeonRewardsRom(4, 0x6a, 0x5f);

    [Godot.IgnoreMember]
    private void ValidateSeasonsGohmaScrollAdmissionRom()
    {
        WithGameplayCheckpoint(OracleGame.Seasons, root =>
        {
            var s = root._seasonsGameplay!; var world = s.Entities;
            s.DebugTravel(4, 0x5e);
            new ApplicationValidationFixture(root).Step(1, Vector2.Zero);
            FailIf(world.EnemySlots.ReservedCount != 4, "Gohma entry fixture requires the four original outgoing Keese.");
            var destination = s.Rooms.GetRoom(4, 0x5f);
            world.BeginScreenTransition(4, destination, Vector2.Right * destination.Width, s.Link);
            var spawner = world.EntityAdapters<MultipartBossSpawner>().Single();
            FailIf(world.EnemySlots.IndexOf(spawner) != 4, "Incoming Gohma spawner must retain native slot D4 until its children fit.");
            var native = new BraceletRom(destination, s.Link.PrecisePosition, 1, s.Inventory.ActiveRing, game: OracleGame.Seasons);
            native.LoadSave(s.Save); native.LoadDungeon(4); native[0xcd00] = 8;
            s.Memory.SetField("wScrollMode", 8);
            native.SetNativeByte(s.Memory.FieldAddress("wNumEnemies"), 1);
            for (int slot = 0; slot < 4; slot++)
            {
                int at = 0xd080 + slot * 0x100;
                native[at] = 2; native[at + 1] = EnemyId.Keese; native[at + 4] = 9;
            }
            const int parent = 0xd480;
            native[parent] = 0x11; native[parent + 1] = SeasonsEnemyId.Gohma;
            native[parent + 0x0b] = 0x98; native[parent + 0x0d] = 0xc8;
            var seed = world.Random.CaptureState(); native[0xff94] = seed.Rng1; native[0xff95] = seed.Rng2;
            world.ObjectGraphics.ClearResidentHeaders();
            int headers = s.Memory.FieldAddress("wLoadedObjectGfx"), cursor = headers - 2;
            s.Memory.SetWramByte(cursor, 0); native.SetNativeByte(cursor, 0);
            for (int i = 0; i < 16; i++) native.SetNativeByte(headers + i, 0);
            native.AdvanceEnemies(world.FrameCounter);
            world.DispatchScrollingObjects(s.Link);
            FailIf(world.EnemySlots.IsReserved(4) || native[parent] != 0,
                "Gohma state zero must release its spawner during the first restricted native visit.");
            for (int subid = 1; subid <= 3; subid++)
            {
                int slot = 4 + subid, at = 0xd080 + slot * 0x100;
                var actor = world.EnemySlots.At(slot)?.PresentationNode as GohmaCharacter;
                FailIf(actor?.SubId != subid || native[at + 2] != subid || native[at + 4] != 8 ||
                    actor.InitializationPending || actor.Health != native[at + 0x29] ||
                    actor.Position != new Vector2(native[at + 0x0d], native[at + 0x0b]),
                    $"Gohma child {subid}, slot {slot}: pos {actor?.Position}/{native[at + 0x0d]},{native[at + 0x0b]}, health {actor?.Health}/{native[at + 0x29]}, pending {actor?.InitializationPending}, native state {native[at + 4]:x2}.");
            }
            var random = world.Random.CaptureState();
            FailIf(random.Rng1 != native[0xff94] || random.Rng2 != native[0xff95] ||
                random.Calls - seed.Calls != native.RandomCalls ||
                s.Memory.ReadWramByte(cursor) != native.ReadNativeByte(cursor) ||
                Enumerable.Range(0, 16).Any(i => s.Memory.ReadWramByte(headers + i) != native.ReadNativeByte(headers + i)),
                "The first Gohma scroll visit must admit its graphics and consume all four native state-zero random draws.");
        });
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsGohmaSeedMultiContactRom()
    {
        WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
        {
            var s = root._seasonsGameplay!; var world = s.Entities;
            var app = new ApplicationValidationFixture(root);
            s.DebugTravel(4, 0x5f); s.Link.WarpTo(new(120, 88));
            app.Step(5, Vector2.Zero, batched: batched);
            var eye = world.EntityAdapters<GohmaRoomEntity>().Single(entity => ((GohmaCharacter)entity.Node).SubId == GohmaCharacter.Eye);
            var body = world.EntityAdapters<GohmaRoomEntity>().Single(entity => ((GohmaCharacter)entity.Node).SubId == GohmaCharacter.Body);
            var main = (GohmaCharacter)eye.Node; var legs = (GohmaCharacter)body.Node;
            for (int visit = 0; visit < 900 && !main.CollisionEnabled; visit++)
            {
                if (main.Visible && main.ZHigh == 0) s.Link.WarpTo(new(120, 144));
                app.Step(1, Vector2.Zero, batched: batched);
            }
            FailIf(!main.CollisionEnabled || !legs.CollisionEnabled, "Gohma seed fixture requires the exposed native eye and body.");
            main.Position = new(120, 72); legs.Position = new(120, 71);
            main.InvincibilityCounter = legs.InvincibilityCounter = 0;
            var seed = SeedSatchelDatabase.For(s.Rooms.AssetRoot).Ember;
            var native = SharedNativeEnemyReference(s.Rooms, s.Link, SeasonsEnemyId.Gohma);
            native.LoadDungeon(4);
            const int eyeSlot = 0xd180, bodySlot = 0xd280, item = 0xd700;
            foreach (var (at, actor) in new[] { (eyeSlot, main), (bodySlot, legs) })
            {
                var definition = EnemyDefinitionDatabase.For(s.Rooms.AssetRoot).Get(SeasonsEnemyId.Gohma, actor.SubId);
                native[at] = 1; native[at + 1] = SeasonsEnemyId.Gohma; native[at + 2] = (byte)actor.SubId;
                native[at + 0x24] = 0x80 | SeasonsEnemyId.Gohma; native[at + 0x25] = (byte)actor.Mode;
                native[at + 0x26] = (byte)definition.RadiusY; native[at + 0x27] = (byte)definition.RadiusX;
                native[at + 0x29] = (byte)actor.Health; native[at + 0x3e] = 1;
                native.Word(at + 10, (int)actor.Position.Y * 256); native.Word(at + 12, (int)actor.Position.X * 256);
            }
            native[item] = 1; native[item + 1] = (byte)seed.SeedItem;
            native[item + 4] = 1; native[item + 0x24] = (byte)(seed.Collision | 0x80);
            native[item + 0x26] = (byte)seed.CollisionRadiusY; native[item + 0x27] = (byte)seed.CollisionRadiusX;
            native[item + 0x28] = (byte)seed.Damage;
            var center = new Vector2(120, 72);
            native.Word(item + 10, 72 * 256); native.Word(item + 12, 120 * 256);
            native.CheckEnemyAndPartCollisions();
            int column = seed.Collision & ObjectCollisionFlags.TypeMask;
            var radius = new Vector2(seed.CollisionRadiusX, seed.CollisionRadiusY);
            var spawns = new List<RoomEntitySpawn>();
            var first = eye.ApplySeedCollision(new(center - radius, radius * 2), center, seed, column, spawns);
            FailIf(!first.Contact || first.DisableCollision || !main.NativeHitPending || main.Health != native[eyeSlot + 0x29],
                "Gohma eye's source effect21 must damage the eye and leave the seed's collision bit enabled.");
            var second = body.ApplySeedCollision(new(center - radius, radius * 2), center, seed, column, spawns);
            FailIf(!second.Contact || !second.DisableCollision || !legs.NativeHitPending ||
                (native[eyeSlot + 0x2a] & 0x80) == 0 || (native[bodySlot + 0x2a] & 0x80) == 0 ||
                (native[item + 0x24] & 0x80) != 0 || legs.Health != native[bodySlot + 0x29],
                "The later body slot must receive the same seed and then consume its collision bit exactly as the ROM.");
        });
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsGohmaSwordRom()
    {
        foreach (bool lethal in new[] { false, true })
        WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
        {
            const int boss = 0x7b, eye = 0xd180, body = 0xd280, claw = 0xd380;
            const int freezeEnemies = 4, phaseOne = 0x0c, phaseTwo = 0x0d;
            bool full = !lethal;
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            s.Inventory.GiveTreasure(TreasureId.Sword, 1);
            s.Inventory.EquipA(TreasureId.Sword);
            s.Inventory.EquipB(0);
            s.DebugTravel(4, 0x5f);
            s.Link.WarpTo(new(120, 88));
            app.Step(5, Vector2.Zero);
            var parts = s.Entities.Entities<GohmaCharacter>().OrderBy(actor => actor.SubId).ToArray();
            var main = parts.Single(actor => actor.SubId == GohmaCharacter.Eye);
            var hand = parts.Single(actor => actor.SubId == GohmaCharacter.Claw);
            bool Exposed() => main.CollisionEnabled && hand.CollisionEnabled &&
                main.AnimationIndex is >= 5 and <= 8 && hand.AnimationIndex == 13;
            bool checkedLandingShake = false;
            for (int i = 0; i < 900 && !Exposed(); i++)
            {
                if (main.Visible && main.ZHigh == 0) s.Link.WarpTo(new(120, 144));
                bool falling = main.Visible && main.ZHigh < 0;
                app.Step(1, Vector2.Zero);
                if (falling && main.ZHigh == 0 && !checkedLandingShake)
                {
                    var landing = SharedNativeEnemyReference(s.Rooms, s.Link, boss);
                    landing.LoadDungeon(4);
                    const int nativeEye = 0xd080;
                    landing[nativeEye] = 1; landing[nativeEye + 1] = boss;
                    landing[nativeEye + 2] = GohmaCharacter.Eye;
                    landing[nativeEye + 4] = 0x0a; landing[nativeEye + 0x29] = 30;
                    landing.Word(nativeEye + 14, -1); landing.Word(nativeEye + 0x14, 0x100);
                    landing.AdvanceEnemies(s.FrameCounter);
                    FailIf(landing[nativeEye + 4] != 0x0b || landing[0xcd18] != 40 || landing[0xcd19] != 40,
                        "Native Gohma landing must request a two-axis screen shake.");
                    landing.AdvanceScreenShake();
                    FailIf(s.Entities.ScreenShakeCounter != landing[0xcd18] ||
                        s.Entities.HorizontalScreenShakeCounter != landing[0xcd19],
                        $"Gohma landing shake: clone {s.Entities.ScreenShakeCounter},{s.Entities.HorizontalScreenShakeCounter}, ROM {landing[0xcd18]},{landing[0xcd19]}.");
                    checkedLandingShake = true;
                }
            }
            FailIf(!checkedLandingShake, "Gohma did not produce its native landing shake.");
            FailIf(!Exposed(),
                $"Gohma did not expose the eye with the claw intact, anim {main.AnimationIndex}/{hand.AnimationIndex}.");
            FailIf(parts[1].Visible || !parts[1].CollisionEnabled || parts[1].Position != main.Position.Floor() + Vector2.Up,
                "Gohma's body collision slot must remain invisible and copy high coordinates only.");
            // hold an open-eye frame with one HP on the eye and a fresh or weakened claw.
            // the sword must overlap both before the enemy status pass resumes.
            s.Memory.SetField("wDisabledObjects", freezeEnemies);
            main.Health = 1;
            if (lethal) hand.Health = 1;
            main.Position = new(120, 72);
            parts[1].Position = new(120, 71);
            hand.Position = new(114, 80);
            s.Link.WarpTo(new(120, 92));
            s.Link.Face(Vector2I.Up);
            var rom = SharedNativeEnemyReference(s.Rooms, s.Link, boss);
            rom.LoadDungeon(4);
            rom[0xd008] = rom[0xd009] = 0;
            rom.InitializeWalkingAnimation();
            rom[0xcd00] = 1;
            rom[0xd080] = 0x11;
            rom[0xd081] = boss;
            rom[0xd08b] = 0x98;
            rom[0xd08d] = 0xc8;
            rom.SetNativeByte(s.Memory.FieldAddress("wNumEnemies"), 1);
            for (int i = 0; i < 5; i++) rom.AdvanceEnemies(i);
            rom[eye + 4] = phaseOne;
            rom[eye + 6] = 100;
            rom[eye + 11] = 72;
            rom[eye + 13] = 120;
            rom.Word(eye + 14, 0);
            rom[eye + 0x21] = 0x80;
            rom[eye + 0x29] = 1;
            if (lethal) rom[claw + 0x29] = 1;
            rom[claw + 11] = 80;
            rom[claw + 13] = 114;
            rom.AdvanceEnemies(5);
            rom.AdvanceEnemies(6);
            rom[0xcc8a] = freezeEnemies;
            if (full) FillClinkSlots(s.Entities, rom.ReadNativeByte, rom.SetNativeByte);
            rom.ClearSounds();
            var sounds = s.Sound.AttachPlayRequestAudit();
            int tick = 0, deflection = 0;
            bool crossedEye = false;
            void Compare()
            {
                rom.UpdateLinkItems(s.FrameCounter, ++tick == 1 ? 1 : 0, interactions: true);
                rom.CheckEnemyAndPartCollisions();
                if ((rom[0xd624] & rom[eye + 0x24] & 0x80) != 0 && main.CollisionEnabled &&
                    s.Link.GetSwordHitbox().Intersects(main.CollisionBounds)) crossedEye = true;
                if (deflection == 0 && rom[body + 0x2b] != 0) deflection = tick;
                CheckBlockedClink(s.Entities, rom, full, tick, deflection, $"Gohma Sword update {tick}");
                foreach (int at in new[] { eye, body, claw })
                {
                    var actor = parts[(at - eye) / 256];
                    FailIf(actor.Health != rom[at + 0x29] || actor.InvincibilityCounter != (sbyte)rom[at + 0x2b] ||
                        actor.NativeHitPending != ((rom[at + 0x2a] & 0x80) != 0),
                        $"Gohma Sword update {tick} subid {actor.SubId}, HP {actor.Health}/{rom[at+0x29]}, " +
                        $"inv {actor.InvincibilityCounter}/{(sbyte)rom[at+0x2b]}, hit {actor.NativeHitPending}/{rom[at+0x2a]:x2}, " +
                        $"ROM mode ${rom[at+0x25]:x2}, type ${rom[at+0x24]:x2}, XY {rom[at+13]},{rom[at+11]}.");
                }
                FailIf((byte)s.Link.PendingSwordContact != rom[0xd62a] && rom[0xd600] != 0,
                    $"Gohma Sword update {tick}: contact {s.Link.PendingSwordContact}/${rom[0xd62a]:x2}.");
                foreach (int cue in new[] { SoundId.SndClink, SoundId.SndDamageEnemy, SoundId.SndBossDamage })
                    FailIf(sounds.RequestsFor(cue) != rom.Sounds.Count(id => id == cue),
                        $"Gohma Sword update {tick}: sound ${cue:x2} count {sounds.RequestsFor(cue)}/{rom.Sounds.Count(id => id == cue)}.");
            }
            app.Step(1, Vector2.Zero, ["attack"], ["attack"], batched, Compare);
            app.Step(20, Vector2.Zero, batched: batched, afterUpdate: Compare);
            FailIf(!crossedEye || deflection == 0 || main.Health != 1 || (hand.Health == 0) != lethal ||
                hand.InvincibilityCounter == 0 || sounds.RequestsFor(SoundId.SndDamageEnemy) != 1,
                $"Gohma Sword lethal={lethal}, eye overlap={crossedEye}, deflection={deflection}, HP {main.Health}/{hand.Health}.");
            // let JUST_HIT clear, then follow the severed claw until it advances the boss.
            s.Memory.SetField("wDisabledObjects", 0);
            rom[0xcc8a] = 0;
            s.Link.WarpTo(new(120, 144));
            rom[0xd00b] = rom[0xffae] = 144;
            int release = 0;
            void AdvanceClaw()
            {
                rom.AdvanceEnemies(s.FrameCounter);
                release++;
                if (lethal && hand.IsDead)
                {
                    bool nativePuff = Enumerable.Range(0, 16).Any(index =>
                        rom[0xd0c0 + index * 0x100] != 0 && rom[0xd0c1 + index * 0x100] == 2 &&
                        rom[0xd0c2 + index * 0x100] == SeasonsEnemyId.Gohma);
                    FailIf(!nativePuff || !s.Entities.Entities<EnemyDeathPuffEffect>().Any(puff => puff.EnemyId == SeasonsEnemyId.Gohma),
                        "The claw's native death visit must allocate the ordinary uncounted death puff.");
                }
                FailIf(main.Health != rom[eye + 0x29] || hand.IsDead != (rom[claw] == 0) ||
                    !hand.IsDead && (hand.NativeHitPending != ((rom[claw + 0x2a] & 0x80) != 0) ||
                    hand.InvincibilityCounter != (sbyte)rom[claw + 0x2b] ||
                    lethal && hand.AnimationParameter != rom[claw + 0x21]),
                    $"Gohma claw release {release}: HP {main.Health}/{rom[eye+0x29]}, claw gone {hand.IsDead}/{rom[claw]==0}, " +
                    $"parameter ${hand.AnimationParameter:x2}/${rom[claw+0x21]:x2}.");
            }
            if (!lethal)
            {
                app.Step(2, Vector2.Zero, batched: batched, afterUpdate: AdvanceClaw);
                FailIf(rom[eye + 4] != phaseOne || hand.Health <= 0 || main.Health != 1,
                    "A surviving claw must keep Gohma in phase one.");
                return;
            }
            while (rom[claw] != 0 && release < 90) app.Step(1, Vector2.Zero, afterUpdate: AdvanceClaw);
            FailIf(rom[eye + 4] != phaseTwo || main.Health != 10 || s.Entities.RoomEnemyCount != 1,
                "Only the claw's final frame should start Gohma's second phase with 10 HP.");
            app.Step(1, Vector2.Zero, afterUpdate: AdvanceClaw);
        });
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsDancingDragonBoss()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            s.Inventory.GiveTreasure(TreasureId.SeedSatchel, 1);
            s.Inventory.GiveTreasure(TreasureId.Slingshot, 1);
            s.Inventory.EquipA(TreasureId.Slingshot);
            s.Inventory.SelectSlingshotSeeds(0);
            for (int i = 0; i < 3; i++) s.Inventory.GiveTreasure(TreasureId.Essence, i);
            s.Inventory.GrantDungeonBossKey(4);
            s.DebugTravel(4, 0x5e);
            s.Link.WarpTo(new(216, 40));
            for (int tick = 0; tick < 160 && s.RoomId == 0x5e; tick++) app.Step(1, Vector2.Right);
            FailIf(s.RoomId != 0x5f, $"Boss door blocked Link at {s.Link.Position}, door {s.Room.Layout[0x2e]:x2}.");
            for (int tick = 0; tick < 180 && s.Scrolling; tick++) app.Step(1, Vector2.Right);
            app.Step(24, Vector2.Right);
            s.Link.WarpTo(new(120, 88));
            var eye = s.Entities.Entities<GohmaCharacter>().Single(e => e.SubId == GohmaCharacter.Eye);
            int shots = 0;
            for (int tick = 0; tick < 8000 && eye.Health > 0; tick++)
            {
                s.Inventory.RefillHealth();
                if (eye.ZHigh == 0 && eye.Visible && !s.Link.IsUsingSlingshot &&
                    eye.Position.Y <= 116 && eye.InvincibilityCounter == 0 && eye.AnimationIndex is >= 5 and <= 8)
                {
                    s.Link.WarpTo(eye.Position.Floor() + new Vector2(5, 28));
                    s.Link.Face(Vector2I.Up);
                    s.Inventory.GiveTreasure(TreasureId.EmberSeeds, 0x10);
                    app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
                    shots++;
                    app.Step(12, Vector2.Zero);
                    if (!s.Link.CutsceneControlled) s.Link.WarpTo(new(120, 144));
                }
                else app.Step(1, Vector2.Zero);
            }
            FailIf(shots == 0 || eye.Health != 0,
                $"Gohma HP {eye.Health} after {shots} shots, at {eye.Position}, z {eye.ZHigh}, anim {eye.AnimationIndex}/{eye.AnimationParameter:x2}, Link {s.Link.Position}, grabbed {s.Link.CutsceneControlled}, parent {s.Link.IsUsingSlingshot}, TX_{s.Dialogue.SourceTextId:x4}, disabled {s.DisabledObjects:x2}.");
            s.Link.WarpTo(new(64, 88));
            app.Step(420, Vector2.Zero);
            FailIf(s.Entities.RoomEnemyCount != 0 || !s.Save.HasRoomFlag(4, 0x5f, OracleSaveData.RoomFlag80) ||
                s.Entities.Entities<GroundTreasurePickup>().Count != 1,
                $"Gohma did not leave one heart. Count {s.Entities.RoomEnemyCount}, flags {s.Save.GetRoomFlags(4,0x5f):x2}.");
            s.Link.WarpTo(new(120, 100));
            app.Step(16, Vector2.Up);
            FailIf(!s.Save.HasRoomFlag(4, 0x5f, OracleSaveData.RoomFlagItem), "D4 heart was not collected.");
            if (s.Dialogue.IsOpen) s.Dialogue.Close();
            app.Step(120, Vector2.Zero);
            s.Link.WarpTo(new(216, 136));
            for (int tick = 0; tick < 240 && s.RoomId == 0x5f; tick++) app.Step(1, Vector2.Right);
            FailIf(s.RoomId != 0x60, $"Gohma's east shutter stayed closed, tile {s.Room.Layout[0x8e]:x2}, Link {s.Link.Position}.");
            for (int tick = 0; tick < 180 && s.Scrolling; tick++) app.Step(1, Vector2.Right);
            for (int tick = 0; tick < 150 && s.Link.Position.X < 120; tick++) app.Step(1, Vector2.Right);
            for (int tick = 0; tick < 180 && !s.Dialogue.IsOpen; tick++) app.Step(1, Vector2.Up);
            FailIf(s.Dialogue.SourceTextId != 0x0011 || s.Inventory.Essences != 0x0f,
                $"Expected Soothing Rain after Gohma. Link {s.Link.Position}, TX_{s.Dialogue.SourceTextId:x4}.");
            s.Dialogue.Close();
            for (int tick = 0; tick < 1500 && !s.Dialogue.IsOpen; tick++) app.Step(1, Vector2.Zero);
            FailIf(s.Rooms.ActiveGroup != 0 || s.RoomId != 0x1d || s.Dialogue.SourceTextId != 0x170b,
                $"Gohma route failed to return to Maku, room {s.Rooms.ActiveGroup}:{s.RoomId:x2}.");
        }
        finally { root.Free(); }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsDancingDragonMiniboss()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            s.Inventory.GiveTreasure(TreasureId.Sword, 1);
            s.Inventory.GiveTreasure(TreasureId.SeedSatchel, 1);
            s.Inventory.GiveTreasure(TreasureId.EmberSeeds, 0x20);
            s.Inventory.EquipA(TreasureId.SeedSatchel);
            s.DebugTravel(4, 0x6b);
            s.Link.WarpTo(new(24, 88));
            for (int tick = 0; tick < 160 && s.RoomId == 0x6b; tick++) app.Step(1, Vector2.Left);
            FailIf(s.RoomId != 0x6a, $"East entry blocked at {s.Link.Position}, door {s.Room.Layout[0x50]:x2}.");
            for (int tick = 0; tick < 180 && s.Scrolling; tick++) app.Step(1, Vector2.Left);
            app.Step(24, Vector2.Left);
            for (int tick = 0; tick < 180 && !s.Dialogue.IsOpen; tick++) app.Step(1, Vector2.Zero);
            FailIf(s.Dialogue.SourceTextId != 0x2f02, $"Expected Agunima introduction, Link {s.Link.Position}, signal {s.Entities.BossEntrySignal:x2}, got TX_{s.Dialogue.SourceTextId:x4}.");
            s.Dialogue.Close();
            var boss = s.Entities.Entities<AgunimaCharacter>().Single(c => c.Controller);
            for (int tick = 0; tick < 600 && !s.Entities.Entities<AgunimaProjectileRoomEntity>().Any(); tick++)
                app.Step(1, Vector2.Zero);
            FailIf(!s.Entities.Entities<AgunimaProjectileRoomEntity>().Any() ||
                s.Entities.Entities<AgunimaCharacter>().Any(c => c.Vulnerable), "Expected three invulnerable casters in darkness.");
            var torches = s.Entities.Entities<LightableTorchRoomEntity>().ToArray();
            FailIf(torches.Length != 2, $"Expected two timed torches, got {torches.Length}.");
            int hits = 0;
            for (int tick = 0; tick < 6500 && boss.Health > 0; tick++)
            {
                s.Inventory.RefillHealth();
                var torch = torches.FirstOrDefault(t => s.Room.Layout[t.PackedPosition] == 8);
                var real = s.Entities.Entities<AgunimaCharacter>().FirstOrDefault(c => c.Vulnerable && c.CollisionEnabled);
                if (torch != null)
                {
                    s.Inventory.EquipA(TreasureId.SeedSatchel);
                    s.Inventory.GiveTreasure(TreasureId.EmberSeeds, 0x10);
                    s.Link.WarpTo(torch.Position + Vector2.Down * 16);
                    s.Link.Face(Vector2I.Up);
                }
                else if (real != null)
                {
                    s.Inventory.EquipA(TreasureId.Sword);
                    s.Link.WarpTo(real.Position.Floor() + Vector2.Down * 17);
                    s.Link.Face(Vector2I.Up);
                    hits++;
                }
                else { app.Step(1, Vector2.Zero); continue; }
                app.Step(2, Vector2.Zero);
                app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
                app.Step(34, Vector2.Zero);
                tick += 36;
            }
            FailIf(boss.Health != 0, $"Agunima HP {boss.Health}, {hits} swings, torches {string.Join(",",torches.Select(t => $"{t.PackedPosition:x2}={s.Room.Layout[t.PackedPosition]:x2}"))}.");
            s.Link.WarpTo(new(64, 88));
            app.Step(420, Vector2.Zero);
            FailIf(!s.Save.HasRoomFlag(4, 0x6a, OracleSaveData.RoomFlag80) ||
                s.Entities.Entities<MinibossPortal>().Count != 1, "Agunima defeat did not open the portal.");
        }
        finally { root.Free(); }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsDancingDragonSlingshotRom()
    {
        const int item = 0xd700;
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            s.Inventory.GiveTreasure(TreasureId.SeedSatchel, 1);
            s.Inventory.GiveTreasure(TreasureId.Slingshot, 1);
            s.Inventory.GiveTreasure(TreasureId.EmberSeeds, 0x10);
            s.Inventory.EquipA(TreasureId.Slingshot);
            s.Inventory.SelectSlingshotSeeds(0);
            s.DebugTravel(4, 0x61);
            s.Memory.SetField("wDisabledObjects", 4);
            s.Link.WarpTo(new(200, 88));
            s.Link.Face(Vector2I.Up);
            app.Step(70, Vector2.Zero);
            var native = new BraceletRom(s.Room, s.Link.PrecisePosition, 0, s.Inventory.ActiveRing, game: OracleGame.Seasons);
            native.LoadSave(s.Save);
            native.LoadDungeon(4);
            native.InitializeWalkingAnimation();
            native[0xd009] = 0xff;
            native[0xcc49] = 4;
            native[0xcc4c] = 0x61;
            native[0xcd00] = 1;
            var camera = -s.Entities.ToScreen(Vector2.Zero);
            native[0xffaa] = (byte)camera.X;
            native[0xffa8] = (byte)camera.Y;
            for (int tick = 1; tick <= 6; tick++)
            {
                native.UpdateLinkItems(tick, tick == 1 ? 1 : 0, interactions: true);
                if (tick == 1) app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
                else app.Step(1, Vector2.Zero);
                var shot = s.Entities.Entities<EmberSeedEffect>().Single();
                var physicalSeed = TasObjectSlots.Capture(root._gameplaySession!, s.Link, true)
                    .Slots["item"].Single(sample => sample.address == item);
                FailIf(s.Entities.DynamicItemPageOfPresentation(shot) != item >> 8 ||
                    !physicalSeed.fields.TryGetValue("enabled", out var enabled) || Convert.ToInt32(enabled) != native[item],
                    $"Slingshot tick {tick}: actual dynamic allocation differs.");
                Vector2 nativePosition = new(native.Word(item + 12) / 256f, native.Word(item + 10) / 256f);
                FailIf(native[item + 1] != shot.SeedItem || shot.PrecisePosition != nativePosition ||
                    native[item + 9] != shot.NativeAngle || native[item + 15] != (byte)shot.CollisionZ,
                    $"ITEM $13 tick {tick}, child {shot.SeedItem:x2}/{native[item + 1]:x2} pos {shot.PrecisePosition}/{nativePosition}, " +
                    $"angle {shot.NativeAngle}/{native[item + 9]}, z {shot.CollisionZ}/{(sbyte)native[item + 15]}.");
            }
        }
        finally { root.Free(); }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsDancingDragonPots()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            s.Inventory.GiveTreasure(TreasureId.Bracelet, 1);
            s.Inventory.EquipA(TreasureId.Bracelet);
            s.DebugTravel(4, 0x7b);
            static Vector2 Center(int packed) => new((packed & 15) * 16 + 8, (packed & 0xf0) + 8);
            // remove two pots, leaving seven weights and Link for the eighth button.
            foreach (int pot in new[] { 0x56, 0x57 })
            {
                s.Link.WarpTo(Center(pot) + Vector2.Left * 16);
                app.Step(12, Vector2.Right);
                app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
                app.Step(11, Vector2.Left, ["attack"]);
                app.Step(20, Vector2.Zero);
                FailIf(!s.Link.IsCarryingObject || s.Room.Layout[pot] == 0x10,
                    $"Expected Bracelet to lift pot ${pot:x2} at {s.Link.Position}.");
                app.Step(1, Vector2.Left, ["attack"], ["attack"]);
                app.Step(60, Vector2.Zero);
            }
            void Push(int from, int to)
            {
                int step = Math.Sign(to - from) * ((from & 15) == (to & 15) ? 16 : 1);
                for (int tile = from; tile != to; tile += step)
                {
                    Vector2 direction = (Center(tile + step) - Center(tile)) / 16;
                    s.Link.WarpTo(Center(tile) - direction * 16);
                    app.Step(4, Vector2.Zero);
                    app.Step(32, direction);
                    app.Step(42, Vector2.Zero);
                    FailIf(s.Room.Layout[tile + step] != 0x10,
                        $"Pot ${tile:x2} did not reach ${tile + step:x2}. Link {s.Link.Position}, tile {s.Room.Layout[tile + step]:x2}.");
                }
            }
            Push(0x58, 0x5c);
            Push(0x46, 0x26);
            Push(0x26, 0x22);
            Push(0x48, 0x28);
            Push(0x28, 0x2c);
            Push(0x47, 0x27);
            Push(0x66, 0x86);
            Push(0x86, 0x82);
            Push(0x68, 0x88);
            Push(0x88, 0x8c);
            Push(0x67, 0x87);
            FailIf(s.Entities.ActiveTriggers != 0xf7 || s.Entities.Entities<GroundTreasurePickup>().Any(),
                $"Seven pots must leave bit 3 clear, got ${s.Entities.ActiveTriggers:x2}.");
            s.Link.WarpTo(Center(0x53));
            app.Step(18, Vector2.Left);
            app.Step(90, Vector2.Zero);
            FailIf(s.Entities.Entities<GroundTreasurePickup>().Count != 1,
                $"All eight switches must drop one key. Triggers ${s.Entities.ActiveTriggers:x2}.");
            s.Link.WarpTo(Center(0x57));
            app.Step(4, Vector2.Zero);
            FailIf(s.Inventory.GetDungeonSmallKeys(4) != 1 || !s.Save.HasRoomFlag(4, 0x7b, OracleSaveData.RoomFlagItem),
                "The eight-button key must belong to D4.");
        }
        finally { root.Free(); }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsDancingDragonHallway()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            s.Inventory.GiveTreasure(TreasureId.SeedSatchel, 1);
            s.Inventory.GiveTreasure(TreasureId.Slingshot, 1);
            s.Inventory.GiveTreasure(TreasureId.EmberSeeds, 0x10);
            s.Inventory.EquipA(TreasureId.Slingshot);
            s.Inventory.SelectSlingshotSeeds(0);
            s.DebugTravel(4, 0x64);
            void Light(int tile, Vector2I facing, int pixels)
            {
                var center = new Vector2((tile & 15) * 16 + 8, (tile & 0xf0) + 8);
                s.Link.WarpTo(center - (Vector2)facing * pixels);
                s.Link.Face(facing);
                app.Step(70, Vector2.Zero);
                app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
                app.Step(26, Vector2.Zero);
                FailIf(s.Room.Layout[tile] != 9, $"Unlit torch ${tile:x2}, Link {s.Link.Position}.");
            }
            Light(0x34, Vector2I.Right, 32);
            Light(0x37, Vector2I.Left, 32);
            FailIf(s.Save.HasRoomFlag(4, 0x64, OracleSaveData.RoomFlag80) || s.Room.Layout[0x95] == ChestDatabase.ClosedTile,
                "Two of three hallway torches cannot unlock the key chest.");
            Light(0x88, Vector2I.Up, 16);
            app.Step(32, Vector2.Zero);
            FailIf(!s.Save.HasRoomFlag(4, 0x64, OracleSaveData.RoomFlag80) || s.Room.Layout[0x95] != ChestDatabase.ClosedTile,
                "The third torch must create the hallway chest.");
            s.DebugTravel(4, 0x64);
            app.Step(40, Vector2.Zero);
            FailIf(s.Room.Layout[0x95] != ChestDatabase.ClosedTile, "Uncollected hallway chest missing on re-entry.");
            s.Link.WarpTo(new(88, 168));
            app.Step(16, Vector2.Up);
            app.Step(2, Vector2.Zero);
            app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
            app.Step(45, Vector2.Zero);
            FailIf(s.Inventory.GetDungeonSmallKeys(4) != 1, $"Hallway key did not register, Link {s.Link.Position}.");
        }
        finally { root.Free(); }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsDancingDragonBossSlotsRom()
    {
        foreach (var (room, id, children) in new[] { (0x6a, SeasonsEnemyId.Agunima, 4), (0x5f, SeasonsEnemyId.Gohma, 3) })
        {
            var root = StartSeasonsAfterImpa(false);
            try
            {
                var s = root._seasonsGameplay!;
                var app = new ApplicationValidationFixture(root);
                s.DebugTravel(4, room);
                s.Link.WarpTo(new(120, 88));
                var native = SharedNativeEnemyReference(s.Rooms, s.Link, id);
                native.LoadDungeon(4);
                native[0xd080] = 0x11;
                native[0xd081] = (byte)id;
                if (id == SeasonsEnemyId.Gohma) { native[0xd08b] = 0x98; native[0xd08d] = 0xc8; }
                native.SetNativeByte(s.Memory.FieldAddress("wNumEnemies"), 1);
                var rng = s.Entities.Random.CaptureState();
                native[0xff94] = rng.Rng1;
                native[0xff95] = rng.Rng2;
                for (int tick = 1; tick <= 5; tick++)
                {
                    native.AdvanceEnemies(tick);
                    app.Step(1, Vector2.Zero);
                    var slots = TasObjectSlots.Capture(root._gameplaySession!, s.Link, true).Slots["enemy"];
                    for (int slot = 0; slot <= children; slot++)
                    {
                        int at = 0xd080 + slot * 256;
                        int sub = s.Entities.EnemySlots.Resolve(slot)?.Node switch
                        {
                            null => -1,
                            MultipartBossSpawner => 0,
                            AgunimaCharacter mage => mage.Controller ? 1 : 2,
                            GohmaCharacter crab => crab.SubId,
                            var actor => throw new InvalidOperationException($"Unexpected slot {slot} occupant {actor.Name}.")
                        };
                        int expected = native[at] == 0 ? -1 : native[at + 2];
                        var actual = slots[slot];
                        FailIf(actual.occupied != (expected != -1) || expected != -1 && sub != 0 &&
                            (!actual.fields.TryGetValue("subid", out object? reported) || Convert.ToInt32(reported) != expected),
                            $"ENEMY ${id:x2} tick {tick} slot {slot}: live child identity must match the native allocation.");
                        FailIf(expected != sub || s.Entities.RoomEnemyCount != 1,
                            $"ENEMY ${id:x2} tick {tick} slot {slot} subid {sub}/{expected}, count {s.Entities.RoomEnemyCount}.");
                    }
                }
            }
            finally { root.Free(); }
        }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsAgunimaFormationRom()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var world = s.Entities;
            s.DebugTravel(4, 0x6a);
            s.Link.WarpTo(new(120, 88));
            var native = SharedNativeEnemyReference(s.Rooms, s.Link, SeasonsEnemyId.Agunima);
            native.LoadDungeon(4);
            native[0xd080] = 0x11;
            native[0xd081] = SeasonsEnemyId.Agunima;
            native.SetNativeByte(s.Memory.FieldAddress("wNumEnemies"), 1);
            var rng = world.Random.CaptureState();
            native[0xff94] = rng.Rng1;
            native[0xff95] = rng.Rng2;
            int signal = s.Memory.FieldAddress("wcc93");
            void Step()
            {
                world.AdvanceEntityFrames(FixedUpdateClock.UpdateDelta, s.Link);
                native.AdvanceEnemies(world.FrameCounter);
                native.AdvanceParts();
            }

            // Isolate the actual enemy and part handlers from the room reveal.
            // Both start from their imported boss spawner and perform the same
            // allocation, shutter admission and first formation.
            s.Memory.SetField("wcc93", 0x80);
            native.SetNativeByte(signal, 0x80);
            for (int i = 0; i < 6; i++) Step();
            s.Memory.SetField("wcc93", 0);
            native.SetNativeByte(signal, 0);
            Step();
            FailIf(!s.Dialogue.IsOpen || native[0xcba0] == 0,
                "Agunima must summon the shadow and show text on the same enemy visit.");
            s.Dialogue.Close();
            native.SetNativeByte(0xcba0, 0);
            for (int tick = 0; tick < 490; tick++)
            {
                Step();
                for (int slot = 1; slot <= 4; slot++)
                {
                    int at = 0xd080 + slot * 0x100;
                    var actor = (AgunimaCharacter)world.EnemySlots.Resolve(slot)!.Node;
                    var position = new Vector2(native.Word(at + 12) / 256f, native.Word(at + 10) / 256f);
                    FailIf(actor.Position != position || actor.Visible != ((native[at + 0x1a] & 0x80) != 0) ||
                        actor.ZHigh != unchecked((sbyte)native[at + 15]),
                        $"Agunima first formation tick {tick}/slot {slot}: XY/visible/Z {actor.Position}/{actor.Visible}/{actor.ZHigh}, native {position}/${native[at + 0x1a]:x2}/{unchecked((sbyte)native[at + 15])}.");
                }
                var bytes = world.Random.CurrentBytes;
                FailIf(bytes.Rng1 != native[0xff94] || bytes.Rng2 != native[0xff95],
                    $"Agunima first formation tick {tick}: RNG {bytes.Rng1:x2}/{bytes.Rng2:x2}, native {native[0xff94]:x2}/{native[0xff95]:x2}.");
                // Stop at the source's first real-copy selection, before the
                // subsequent projectile/casting state machine.
                if (native[0xd185] == 5) break;
            }
            FailIf(native[0xd185] != 5, "Agunima did not complete its native first formation.");

            // Stage a bright room in both models so the damage-status check
            // measures the boss handler rather than an unrelated palette fade.
            var lighting = world.EntityAdapters<DarkRoomHandlerRoomEntity>().Single().State;
            lighting.BeginBrighten(0);
            while (lighting.FadeActive) lighting.AdvanceFade();
            lighting.IncrementLitCount();
            lighting.IncrementLitCount();
            native.SetNativeByte(s.Memory.FieldAddress("wNumTorchesLit"), 2);
            int realSlot = Enumerable.Range(2, 3).Single(slot => (native[0xd080 + slot * 0x100 + 0x30] & 0x80) != 0);
            int address = 0xd080 + realSlot * 0x100;
            var real = (AgunimaCharacter)world.EnemySlots.Resolve(realSlot)!.Node;
            for (int tick = 0; tick < 90 && native[address + 4] != 0x0c; tick++) Step();
            FailIf(native[address + 4] != 0x0c || !real.Vulnerable || !real.CollisionEnabled,
                "The selected Agunima copy must enter the source's collision-enabled windup.");
            const int child = 0xd600, radius = 6, damage = 4;
            var center = real.Position.Floor();
            var bounds = new Rect2(center - Vector2.One * radius, Vector2.One * radius * 2);
            native[child] = 3; native[child + 1] = ItemId.Sword; native[child + 4] = 4;
            native[child + 0x0b] = (byte)center.Y; native[child + 0x0d] = (byte)center.X;
            native[child + 0x0f] = 0xfe; native[child + 0x24] = 0x80 | ItemCollisionType.SwordSpin;
            native[child + 0x26] = native[child + 0x27] = radius;
            native[child + 0x28] = unchecked((byte)-damage);
            native.CheckEnemyAndPartCollisions();
            world.ApplySwordHit(bounds, s.Link.Position, damage, EnemyKnockbackStrength.Normal,
                swordState: SwordActionState.Spin, itemZ: -2);
            world.ResolvePostObjectCollisions(s.Link);
            FailIf(!real.NativeHitPending || (native[address + 0x2a] & 0x80) == 0 ||
                real.Health != native[address + 0x29] || real.InvincibilityCounter != native[address + 0x2b] ||
                real.KnockbackAngle != native[address + 0x2c],
                "The actual spin collision must publish the same damage and JUST_HIT.");
            native[child] = 0;
            for (int tick = 0; tick < 78; tick++)
            {
                Step();
                for (int slot = 1; slot <= 4; slot++)
                {
                    int at = 0xd080 + slot * 0x100;
                    var actor = (AgunimaCharacter)world.EnemySlots.Resolve(slot)!.Node;
                    FailIf(actor.Health != native[at + 0x29] || actor.Visible != ((native[at + 0x1a] & 0x80) != 0) ||
                        actor.NativeHitPending != ((native[at + 0x2a] & 0x80) != 0) ||
                        actor.InvincibilityCounter != native[at + 0x2b] || actor.KnockbackCounter != native[at + 0x2d],
                        $"Agunima hit retreat tick {tick}/slot {slot}: HP/visible/invinc/recoil {actor.Health}/{actor.Visible}/{actor.InvincibilityCounter}/{actor.KnockbackCounter}, native {native[at + 0x29]}/${native[at + 0x1a]:x2}/{native[at + 0x2b]}/{native[at + 0x2d]}.");
                }
            }
            // Change the target during recovery, exercising actual state A's
            // animation change and high XYZ copy instead of forcing a pose.
            s.Link.WarpTo(new(72, 136));
            native.Word(0xd00c, 72 * 256);
            native.Word(0xd00a, 136 * 256);
            native.PublishEnemyTarget();

            // After the hit countdown, the native controller owns the next
            // 60-update hidden interval and new formation; continue comparing
            // its actual shadow and copy positions through the reappearance.
            var shadowAdapter = world.EntityAdapters<BossShadowRoomEntity>().Single();
            var shadow = (BossShadowEffect)shadowAdapter.Node;
            int shadowSlot = world.PartSlots.RequireIndex(shadowAdapter);
            const int nativeShadow = 0xd0c0;
            FailIf(native[nativeShadow + 1] != PartId.Shadow, "Expected the original boss shadow.");
            for (int tick = 0; tick < 110; tick++)
            {
                Step();
                for (int slot = 1; slot <= 4; slot++)
                {
                    int at = 0xd080 + slot * 0x100;
                    var actor = (AgunimaCharacter)world.EnemySlots.Resolve(slot)!.Node;
                    var position = new Vector2(native.Word(at + 12) / 256f, native.Word(at + 10) / 256f);
                    FailIf(actor.Position != position || actor.Visible != ((native[at + 0x1a] & 0x80) != 0) ||
                        actor.ZHigh != unchecked((sbyte)native[at + 15]),
                        $"Agunima reappearance tick {tick}/slot {slot}: XY/visible/Z {actor.Position}/{actor.Visible}/{actor.ZHigh}, native {position}/${native[at + 0x1a]:x2}/{unchecked((sbyte)native[at + 15])}.");
                }
                var shadowPosition = new Vector2(native.Word(nativeShadow + 12) / 256f, native.Word(nativeShadow + 10) / 256f);
                FailIf(shadow.Position != shadowPosition || shadow.Visible != ((native[nativeShadow + 0x1a] & 0x80) != 0),
                    $"Agunima reappearance tick {tick}: native shadow XY/visibility differs.");
                var bytes = world.Random.CurrentBytes;
                FailIf(bytes.Rng1 != native[0xff94] || bytes.Rng2 != native[0xff95],
                    $"Agunima reappearance tick {tick}: native formation RNG differs.");
            }

            // Declare two HP before the next original spin collision. The
            // actual collision, not a pre-cleared health byte, must cause
            // lethal JUST_HIT and choose the dying owner's physical slot.
            realSlot = Enumerable.Range(2, 3).Single(slot => (native[0xd080 + slot * 0x100 + 0x30] & 0x80) != 0);
            address = 0xd080 + realSlot * 0x100;
            real = (AgunimaCharacter)world.EnemySlots.Resolve(realSlot)!.Node;
            for (int tick = 0; tick < 90 && native[address + 4] != 0x0c; tick++) Step();
            FailIf(native[address + 4] != 0x0c || !real.Vulnerable || !real.CollisionEnabled,
                "The reappearing real copy must be collision-enabled before the lethal hit.");
            for (int slot = 1; slot <= 4; slot++)
            {
                native[0xd080 + slot * 0x100 + 0x29] = 2;
                ((AgunimaCharacter)world.EnemySlots.Resolve(slot)!.Node).Health = 2;
            }
            center = real.Position.Floor();
            bounds = new Rect2(center - Vector2.One * radius, Vector2.One * radius * 2);
            native[child] = 3; native[child + 1] = ItemId.Sword; native[child + 4] = 4;
            native[child + 0x0b] = (byte)center.Y; native[child + 0x0d] = (byte)center.X;
            native[child + 0x0f] = 0xfe; native[child + 0x24] = 0x80 | ItemCollisionType.SwordSpin;
            native[child + 0x26] = native[child + 0x27] = radius;
            native[child + 0x28] = unchecked((byte)-damage); native[child + 0x2a] = 0;
            native.CheckEnemyAndPartCollisions();
            world.ApplySwordHit(bounds, s.Link.Position, damage, EnemyKnockbackStrength.Normal,
                swordState: SwordActionState.Spin, itemZ: -2);
            world.ResolvePostObjectCollisions(s.Link);
            FailIf(real.Health != 0 || !real.NativeHitPending || native[address + 0x29] != 0 ||
                (native[address + 0x2a] & 0x80) == 0,
                "Actual native lethal spin must publish HP zero and pending JUST_HIT in the selected slot.");
            native[child] = 0;
            bool explosionSeen = false;
            for (int tick = 0; tick < 360; tick++)
            {
                Step();
                for (int slot = 1; slot <= 4; slot++)
                {
                    int at = 0xd080 + slot * 0x100;
                    var actor = world.EnemySlots.Resolve(slot)?.Node as AgunimaCharacter;
                    FailIf((actor != null) != (native[at] != 0),
                        $"Agunima lethal tick {tick}/slot {slot}: original slot retirement differs.");
                    if (actor == null) continue;
                    FailIf(actor.Health != native[at + 0x29] ||
                        actor.Visible != ((native[at + 0x1a] & 0x80) != 0) ||
                        actor.ZHigh != unchecked((sbyte)native[at + 15]),
                        $"Agunima lethal tick {tick}/slot {slot}: original death actor differs.");
                }
                FailIf(world.RoomEnemyCount != native.ReadNativeByte(s.Memory.FieldAddress("wNumEnemies")),
                    $"Agunima lethal tick {tick}: native count transfer {world.RoomEnemyCount}/{native.ReadNativeByte(s.Memory.FieldAddress("wNumEnemies"))}; owners {string.Join(",", world.EntityAdapters<AgunimaRoomEntity>().Select(a => $"{a.CountsAsEnemy}/{((AgunimaCharacter)a.Node).DeathOwner}"))}.");
                var part = world.PartSlots.Resolve(shadowSlot)?.Node;
                if (native[nativeShadow] == 0)
                    FailIf(part != null, $"Agunima lethal tick {tick}: the original parent shadow must retire.");
                else if (native[nativeShadow + 1] == PartId.BossDeathExplosion)
                {
                    explosionSeen = true;
                    var effect = part as BossDeathExplosionEffect;
                    FailIf(effect == null || effect.NativeSubid != SeasonsEnemyId.Agunima ||
                        effect.ZHigh != unchecked((sbyte)native[nativeShadow + 15]) ||
                        effect.Position != new Vector2(native.Word(nativeShadow + 12) / 256f, native.Word(nativeShadow + 10) / 256f),
                        $"Agunima lethal tick {tick}: the dying copy's high XYZ and ID must survive into the reused shadow slot.");
                }
                else if (explosionSeen && native[nativeShadow + 1] == PartId.ItemDrop)
                {
                    FailIf(part is not ItemDropEffect drop || drop.SubId != native[nativeShadow + 2] ||
                        drop.ZFixed != unchecked((short)native.Word(nativeShadow + 14)) || world.RoomEnemyCount != 0,
                        "Native boss explosion's terminal drop must replace the same part slot at its retained Z.");
                    return;
                }
            }
            FailIf(true, "Original boss explosion did not reach its terminal fairy replacement.");
        }
        finally { root.Free(); }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsDancingDragonStairsRom()
    {
        const int room = 0x78, stairs = 0x39, interaction = 0xd240, wall = 0xb0;
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            s.DebugTravel(4, room);
            s.Link.WarpTo(new(120, 88));
            s.Memory.SetField("wDisabledObjects", 4);
            var native = new BraceletRom(s.Room, s.Link.Position, 0, 0xff, game: OracleGame.Seasons);
            native.LoadSave(s.Save);
            native.LoadDungeon(4);
            native[0xcc49] = 4;
            native[0xcc4c] = room;
            native[0xcd00] = 1;
            native[interaction] = 1;
            native[interaction + 1] = InteractionId.DungeonScript;
            native[interaction + 11] = 0x38;
            native[interaction + 13] = 0x98;
            FailIf(s.Room.Layout[stairs] != wall || s.Entities.RoomEnemyCount <= 0, "The occupied stair room must start sealed.");
            for (int tick = 0; tick < 30; tick++)
            {
                if (tick == 3) s.Entities.SetNativeRoomEnemyCount(0);
                native.SetNativeByte(s.Memory.FieldAddress("wNumEnemies"), (byte)(tick < 3 ? 1 : 0));
                native.AdvanceInteractions(tick);
                app.Step(1, Vector2.Zero);
                FailIf(s.Room.Layout[stairs] != native[0xcf00 + stairs] ||
                    s.Save.GetRoomFlags(4, room) != native[0xc900 + room],
                    $"D4 stairs update {tick}, tile {s.Room.Layout[stairs]:x2}/{native[0xcf00 + stairs]:x2}, flags {s.Save.GetRoomFlags(4,room):x2}/{native[0xc900 + room]:x2}.");
            }
            FailIf(s.Room.Layout[stairs] != 0x50, "Clearing $4:78 must reveal south stairs.");
            s.DebugTravel(4, room);
            FailIf(s.Room.Layout[stairs] != 0x52, "Re-entry must preserve the uncovered layout stairs.");
        }
        finally { root.Free(); }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsDancingDragonScrollRom()
    {
        const int linkY = 105, cameraY = 0xffa8, cameraX = 0xffaa;
        foreach (bool right in new[] { true, false })
        foreach (int height in new[] { 19, 48 })
        {
            var root = StartSeasonsAfterImpa(false);
            try
            {
                var s = root._seasonsGameplay!;
                var app = new ApplicationValidationFixture(root);
                var view = root._scene.RoomView;
                var direction = right ? Vector2.Right : Vector2.Left;
                int source = right ? 0x5c : 0x5d, target = right ? 0x5d : 0x5c;
                s.DebugTravel(6, source);
                int maxX = s.Room.Width - OracleRoomData.ViewportWidth;
                int edge = right ? s.Room.Width - 6 : 6;
                s.Link.WarpTo(new(right ? s.Room.Width - 10 : 10, linkY));
                app.Step(2, Vector2.Zero);
                var outgoing = Platforms();
                int LedgeTop(OracleRoomData room, bool east)
                {
                    using var image = room.Texture.GetImage();
                    int x = east ? room.Width - 8 : 8;
                    const int top = 7 * OracleRoomData.MetatileSize;
                    Color empty = image.GetPixel(x, top - 1);
                    for (int y = top; y < top + OracleRoomData.MetatileSize; y++)
                        if (image.GetPixel(x, y) != empty) return y;
                    throw new InvalidOperationException($"Missing ledge pixels in $6:{room.Id:x2}.");
                }
                int outgoingTop = LedgeTop(s.Room, right);
                // stage the lag left by a jump or fall, then walk over the actual edge.
                s.Transitions.SetCutsceneCameraOrigin(new(right ? maxX : 0, height));
                int originY = height;
                for (int tick = 0; tick < 24 && !s.Scrolling; tick++)
                {
                    originY += Math.Sign(linkY - OracleRoomData.ViewportHeight / 2 - originY);
                    app.Step(1, direction);
                }
                string route = $"$6:{source:x2} to $6:{target:x2}, camera Y {height}";
                FailIf(!s.Scrolling || s.RoomId != target || s.Link.Position.Y != linkY,
                    $"{route} did not cross the ledge. Link {s.Link.Position}, room {s.RoomId:x2}.");
                var incoming = Platforms();
                FailIf(outgoing.Length != (right ? 2 : 12) || incoming.Length != (right ? 12 : 2),
                    $"{route} platform counts {outgoing.Length}/{incoming.Length}.");
                var rom = new ScrollRom(true, right ? 1 : 3, edge << 8, linkY << 8, game: OracleGame.Seasons);
                rom.Word(cameraX, right ? maxX : 0);
                rom.Word(cameraY, originY);
                int update = 0;
                bool checkedPixels = false;
                void Compare()
                {
                    bool scrolling = rom[0xcd04] != 2;
                    var offsets = view.TransitionDrawOffsets;
                    float camera = -s.Entities.ToScreen(Vector2.Zero).Y;
                    int expected = rom.Word(cameraY);
                    if (!checkedPixels && Math.Abs(offsets.Outgoing.X) == OracleRoomData.ViewportWidth / 2)
                    {
                        int incomingTop = LedgeTop(s.Room, !right);
                        FailIf(outgoingTop + offsets.Outgoing.Y != incomingTop + offsets.Incoming.Y,
                            $"{route} visible ledges differ at mid-scroll, {outgoingTop}/{incomingTop}, offsets {offsets}.");
                        checkedPixels = true;
                    }
                    FailIf(s.Scrolling != scrolling || view.IsTransitioning != scrolling ||
                        camera - offsets.Incoming.Y != expected || scrolling && camera - offsets.Outgoing.Y != expected ||
                        s.Link.Position.Y - camera != rom[0xd00b] - expected ||
                        incoming.Any(p => p.TransitionDrawOffset != offsets.Incoming) ||
                        scrolling && outgoing.Any(p => p.TransitionDrawOffset != offsets.Outgoing),
                        $"{route} update {update}, scroll {s.Scrolling}/{scrolling}, camera {camera}/{expected}, " +
                        $"offsets {offsets}, Link {s.Link.Position}.");
                }
                Compare();
                app.StepLogicalUpdates(s.Transitions.ScrollTotalFrames, Vector2.Zero, afterUpdate: () =>
                {
                    rom.Update();
                    update++;
                    Compare();
                });
                app.Step(1, Vector2.Zero);
                FailIf(!checkedPixels || s.Scrolling || s.Link.SideScrollAirborne || s.Link.Position.Y != linkY ||
                    -s.Entities.ToScreen(Vector2.Zero).Y != rom.Word(cameraY),
                    $"{route} lost ground or camera alignment after the scroll. Link {s.Link.Position}.");

                TransitionOffsetNode2D[] Platforms() =>
                    [.. s.Entities.Entities<MovingSideScrollPlatformRoomEntity>(), .. s.Entities.Entities<DisappearingPlatformRoomEntity>()];
            }
            finally { root.Free(); }
        }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsDancingDragonRollingSpikesRom()
    {
        const int group = 4, target = 0x80, trap = 0x0f, segment = 9;
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            foreach (bool north in new[] { true, false })
            {
                int source = north ? 0x82 : 0x7c;
                var direction = north ? Vector2I.Up : Vector2I.Down;
                s.DebugTravel(group, source);
                if (!north)
                {
                    // Stage equivalent outgoing pool pressure with its last
                    // physical slot occupied. The native availability helper
                    // otherwise reads beyond $df80 when the last free slot is
                    // insufficient, a separate echo-RAM boundary case.
                    var pressure = s.Entities.EnemySlots.OccupiedSlots().Last(slot => slot.Entity.Node is KeeseCharacter);
                    s.Entities.EnemySlots.Release(pressure.Index);
                    s.Entities.EnemySlots.Bind(pressure.Entity, EnemySlotPool.Capacity - 1);
                }
                s.Link.WarpTo(north ? new(200, 24) : new(56, 152));
                s.Link.Face(direction);
                var rom = SharedNativeEnemyReference(s.Rooms, s.Link, trap);
                // Keep the original outgoing enemy allocations occupied as the
                // native parser enters the incoming room. State-zero visits
                // are restricted to incoming slots during this scroll.
                rom.SetNativeByte(s.Memory.FieldAddress("wActiveRoom"), (byte)source);
                rom.SetNativeByte(s.Memory.FieldAddress("wDungeonIndex"), group);
                rom.GeneratePlacementBuffer();
                rom.ParseObjectAddress(NativeObjectStreamDatabase.For(s.Rooms.AssetRoot).Root(group, source));
                if (!north)
                {
                    // Same declared pressure intervention, but find the
                    // outgoing Keese exclusively from the original parser.
                    int lastKeese = Enumerable.Range(0,EnemySlotPool.Capacity)
                        .Last(slot=>rom[0xd080+slot*256]!=0&&rom[0xd081+slot*256]==EnemyId.Keese);
                    int from=0xd080+lastKeese*256, to=0xd080+(EnemySlotPool.Capacity-1)*256;
                    FailIf(from!=to&&rom[to]!=0,"Native pressure fixture requires its final free enemy page.");
                    if(from!=to)
                        for(int offset=0;offset<64;offset++)
                        {
                            rom[to+offset]=rom[from+offset];
                            rom[from+offset]=0;
                        }
                }
                for (int slot = 0; slot < EnemySlotPool.Capacity; slot++)
                {
                    int at = 0xd080 + slot * 256;
                    if (rom[at] != 0) rom[at + 4] = rom[at + 1] == 0x59 ? (byte)1 : (byte)8;
                }
                for (int tick = 0; tick < 32 && !s.Scrolling; tick++) app.Step(1, direction);
                string route = $"D4 ${group}:{source:x2} to $4:80";
                FailIf(!s.Scrolling || s.RoomId != target || !s.Entities.OutgoingEntities<Node2D>().Any(),
                    $"{route} failed to scroll with outgoing actors at {s.Link.Position}.");

                // Compare actual outgoing occupancy on both routes before
                // parsing the incoming stream. Do not repair native slots
                // from the clone if a room parser misallocates.
                var outgoing = s.Entities.EnemySlots.ReservedSlots().Where(slot =>
                    s.Entities.EnemySlots.At(slot) is not { } entity || s.Entities.IsOutgoingEntity(entity)).ToHashSet();
                for(int slot=0;slot<EnemySlotPool.Capacity;slot++)
                {
                    int at=0xd080+slot*256;
                    FailIf(outgoing.Contains(slot)!=(rom[at]!=0),$"{route} outgoing slot ${at:x4} differs.");
                }
                rom.BeginScroll();
                rom.CopyRoom(s.Room);
                rom.SetNativeByte(s.Memory.FieldAddress("wActiveRoom"), target);
                rom.SetNativeByte(s.Memory.FieldAddress("wDungeonIndex"), group);
                rom[0xcd02] = rom[0xd008] = (byte)OracleObjectMath.StrictCardinalDirectionIndex(direction);
                rom.GeneratePlacementBuffer();
                // parseObjectData resets the room count before parsing its
                // stream; this isolated fixture calls the stream entrypoint.
                rom.SetNativeByte(s.Memory.FieldAddress("wNumEnemies"), 0);
                rom.ParseObjectAddress(NativeObjectStreamDatabase.For(s.Rooms.AssetRoot).Root(group, target));
                string Layout() => string.Join(" ", Enumerable.Range(0, EnemySlotPool.Capacity).Select(slot =>
                {
                    int at = 0xd080 + slot * 256;
                    var a = s.Entities.EnemySlots.At(slot);
                    return $"{slot:x}:{rom[at]:x2}/{rom[at+1]:x2}:{rom[at+2]:x2}/" +
                        $"{(s.Entities.EnemySlots.IsReserved(slot) ? 1 : 0)}:{a?.GetType().Name}:{(a?.Node as RollingSpikeCharacter)?.NativeSubId:x2}";
                }));
                for (int slot = 0; slot < EnemySlotPool.Capacity; slot++)
                {
                    int at = 0xd080 + slot * 256;
                    var actor = s.Entities.EnemySlots.At(slot)?.Node as RollingSpikeCharacter;
                    FailIf((rom[at] != 0 && rom[at + 1] == trap) != (actor != null), $"{route} initial slots differ: {Layout()}");
                }
                int last = s.Transitions.ScrollTotalFrames, update = 0;
                int initialCount = s.Entities.RoomEnemyCount;
                int initialNativeCount = rom.ReadNativeByte(s.Memory.FieldAddress("wNumEnemies"));
                // Both routes compare the absolute count.
                FailIf(initialCount != initialNativeCount, $"{route} initial count {initialCount}/{initialNativeCount}.");
                var leaders = s.Entities.Entities<RollingSpikeCharacter>();
                FailIf(leaders.Count != 2 || leaders.Any(a => a.Visible || !a.InitializationPending),
                    $"{route} must start with two hidden placements.");
                // the incoming Zol may yield to VBlank. Enemies in the
                // native fixture advance only when the logical visit completes.
                app.StepLogicalUpdates(last + 4, Vector2.Zero, afterUpdate: () =>
                {
                    if (++update == last + 1)
                    {
                        rom.FinishScroll();
                        rom[0xcd00] = 1;
                    }
                    rom.AdvanceEnemies(s.FrameCounter);
                    var actors = s.Entities.Entities<RollingSpikeCharacter>();
                    int nativeCount = rom.ReadNativeByte(s.Memory.FieldAddress("wNumEnemies"));
                    FailIf(s.Entities.RoomEnemyCount != nativeCount,
                        $"{route} update {update}: room enemy count {initialCount}->{s.Entities.RoomEnemyCount}/{initialNativeCount}->{nativeCount}. {Layout()}");
                    for (int slot = 0; slot < EnemySlotPool.Capacity; slot++)
                    {
                        int at = 0xd080 + slot * 256;
                        var actor = s.Entities.EnemySlots.Resolve(slot)?.Node as RollingSpikeCharacter;
                        bool nativeTrap = rom[at] != 0 && rom[at + 1] == trap;
                        FailIf(nativeTrap != (actor != null) || actor != null &&
                            (actor.NativeSubId != rom[at + 2] || actor.Health != rom[at + 0x29] ||
                                actor.NativeState != rom[at + 4] || actor.Position != new Vector2(rom.Word(at + 12), rom.Word(at + 10)) / 256),
                            $"{route} update {update}: ENEMY slot ${at:x4} native {rom[at]:x2}/{rom[at+1]:x2}:{rom[at+2]:x2} state {rom[at+4]:x2}, clone {actor?.NativeSubId:x2}. {Layout()}");
                    }
                    var children = actors.Where(a => !a.Leader).OrderBy(a => a.Position.Y).ToArray();
                    var slots = Enumerable.Range(0, EnemySlotPool.Capacity).Select(i => 0xd080 + i * 256)
                        .Where(at => rom[at] != 0 && rom[at + 1] == trap && rom[at + 2] == segment)
                        .OrderBy(at => rom[at + 11]).ToArray();
                    string where = $"{route} update {update}";
                    int nativeActors = Enumerable.Range(0, EnemySlotPool.Capacity).Count(i =>
                        rom[0xd080 + i * 256] != 0 && rom[0xd081 + i * 256] == trap);
                    FailIf(s.Scrolling != (update < last) || actors.Count != nativeActors ||
                        (update == last + 4 && (actors.Count != 7 || children.Length != 5)) ||
                        slots.Length != children.Length || actors.Any(a => a.Visible == a.Leader),
                        $"{where} expected {nativeActors} native actors (seven after the scroll), got {actors.Count} actors, " +
                        $"{children.Length}/{slots.Length} segments.");
                    for (int i = 0; i < slots.Length; i++)
                    {
                        var actor = children[i];
                        int at = slots[i];
                        var pos = new Vector2(rom.Word(at + 12), rom.Word(at + 10)) / 256;
                        FailIf(actor.Visible != ((rom[at + 0x1a] & 0x80) != 0) || actor.Position != pos ||
                            actor.AnimationIndex != rom[at + 0x31] ||
                            update == 1 && actor.CurrentDrawTexture.GetImage().IsInvisible() ||
                            actor.TransitionDrawOffset != root._scene.RoomView.TransitionDrawOffsets.Incoming,
                            $"{where} spike {i} position {actor.Position}/{pos}, visibility {actor.Visible}/${rom[at + 0x1a]:x2}, " +
                            $"offset {actor.TransitionDrawOffset}, state {rom[at + 4]}:{rom[at + 5]}.");
                    }
                });
            }
        }
        finally { root.Free(); }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsDancingDragonSlingshotPixelsRom()
    {
        const int weapon = 0xd600, pointers = 0x1e700, oamBank = 0x48000;
        var rom = ValidationRom.LoadCleanUs(OracleGame.Seasons);
        // uncmpGfxHeader1d loads the four 8x16 cells at $1a:$6fe0 into OBJ $52.
        var tiles = rom.Slice(0x6afe0, 0x80).ToArray();
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            s.Inventory.GiveTreasure(TreasureId.SeedSatchel, 1);
            s.Inventory.GiveTreasure(TreasureId.EmberSeeds, 0x20);
            foreach (int level in new[] { 1, 2 })
            foreach (int direction in new[] { 3, 0, 1, 2 })
            {
                s.Inventory.GiveTreasure(TreasureId.Slingshot, level);
                s.Inventory.EquipA(TreasureId.Slingshot);
                s.Inventory.SelectSlingshotSeeds(0);
                s.DebugTravel(0, 0x1d);
                s.Link.WarpTo(new(40, 88));
                app.Step(2, Vector2.Zero);
                s.Link.Face((Vector2I)OracleObjectMath.StrictCardinalVector(direction * 8));
                var native = new BraceletRom(s.Room, s.Link.PrecisePosition, direction, 0xff, game: OracleGame.Seasons);
                native.LoadSave(s.Save);
                native.InitializeWalkingAnimation();
                native[0xd009] = 0xff;
                native[0xcc4c] = 0x1d;
                native[0xcd00] = 1;
                for (int tick = 1; tick <= 11; tick++)
                {
                    native.UpdateLinkItems(tick, tick == 1 ? 1 : 0);
                    if (tick == 1) app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
                    else app.Step(1, Vector2.Zero);
                    string at = $"$0:1d ITEM $13 level {level} direction {direction} update {tick}";
                    var slot = TasObjectSlots.CaptureSlot(root._gameplaySession!, s.Link, true, "item", 0);
                    FailIf(slot.occupied != (native[weapon] != 0), $"{at}: reserved weapon occupancy differs.");
                    if (slot.occupied == true)
                        FailIf(Convert.ToInt32(slot.fields["id"]) != native[weapon + 1] ||
                            Convert.ToInt32(slot.fields["subid"]) != native[weapon + 2] ||
                            Convert.ToInt32(slot.fields["enabled"]) != native[weapon] ||
                            Convert.ToInt32(slot.fields["state"]) != native[weapon + 4] ||
                            Convert.ToInt32(slot.fields["x_fixed"]) != native.Word(weapon + 0x0c) ||
                            Convert.ToInt32(slot.fields["y_fixed"]) != native.Word(weapon + 0x0a) ||
                            Convert.ToInt32(slot.fields["z_fixed"]) != unchecked((short)native.Word(weapon + 0x0e)),
                            $"{at}: live Slingshot weapon diagnostics differ from the original slot.");
                    var pose = s.Link.SlingshotPose;
                    bool drawn = native[weapon] != 0 && native[weapon + 1] == 0x13 && (native[weapon + 0x1a] & 0x80) != 0;
                    FailIf(pose.HasValue != drawn || tick == 1 && !drawn || tick == 11 && drawn,
                        $"{at} weapon visible {pose.HasValue}/{drawn}, ID ${native[weapon + 1]:x2}.");
                    if (pose is not { } visual) continue;
                    int facing = native[weapon + 0x30], palette = native[weapon + 0x1c] & 7;
                    FailIf(facing != direction || palette != level || s.Link.PublishedParentBody is null,
                        $"{at} native facing {facing}, palette {palette}, body graphic ${native[0xd231]:x2}.");
                    int ptr = pointers + facing * 2;
                    int oam = oamBank + ((rom.Span[ptr] | rom.Span[ptr + 1] << 8) & 0x3fff);
                    CheckNativeOamTexture(rom, tiles, oam, visual.Texture, visual.Offset, palette, false, at);
                }
            }
        }
        finally { root.Free(); }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsDancingDragonRooms()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            List<string> errors = [];
            for (int id = 0x5c; id <= 0x83; id++)
            {
                int group = id <= 0x5d ? 6 : 4;
                try
                {
                    s.Entities.ClearRecentEnemyDefeats();
                    s.DebugTravel(group, id);
                    s.Link.WarpTo(new(120, 136));
                    app.Step(4, Vector2.Zero);
                    FailIf(s.Rooms.CurrentDungeonIndex != 4 || s.RoomId != id,
                        $"Expected D4, got dungeon {s.Rooms.CurrentDungeonIndex}, room ${s.RoomId:x2}.");
                }
                catch (Exception ex) { errors.Add($"D4 ${group}:{id:x2} {ex.Message} {ex.StackTrace?.Split('\n').FirstOrDefault(line => line.Contains("Oracles."))}"); }
            }
            FailIf(errors.Count != 0, string.Join("\n", errors));
        }
        finally { root.Free(); }
    }
}
