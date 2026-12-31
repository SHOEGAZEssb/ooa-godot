namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedCompanionContactRom()
    {
        foreach (var game in new[] { OracleGame.Seasons, OracleGame.Ages })
        foreach (int id in new[] { SpecialObjectId.Ricky, SpecialObjectId.Dimitri, SpecialObjectId.Moosh })
            WithGameplayCheckpoint(game, (root, batched) => CompareCompanionContact(root, batched, id));
        foreach (var game in new[] { OracleGame.Seasons, OracleGame.Ages })
            WithGameplayCheckpoint(game, (root, _) => CompareMountedMixedContact(root));
    }

    private static void CompareMountedMixedContact(FrontendValidationRoot root)
    {
        var session = root._gameplaySession!;
        var rooms = session.Rooms;
        var world = session.Entities;
        var player = root._scene.Player;
        var game = rooms.SaveData.Game;
        if (game == OracleGame.Ages) root.LoadDebugRoom(4, 0x70);
        else root._seasonsGameplay!.DebugTravel(4, 0x65);
        world.Clear(); player.ClearNativeItemParents();
        player.Inventory.SetScriptedEquippedItems(0, 0);
        player.Inventory.SetScriptedActiveRing(0xff);
        var point = new Vector2(80, 72);
        var room = rooms.CurrentRoom;
        player.WarpTo(point);
        player.ClearInteractionKnockback(clearInvincibility: true);
        world.EnableLinkCollisionsAndMenu();
        player.SetMinecartRidePosition(point, ObjectDirection.Right, 0, Vector2.Zero);
        var memory = rooms.RuntimeState;
        CompanionRuntimeState.Begin(memory, SpecialObjectId.Minecart, point, ObjectDirection.Right);
        memory.SetField("wLinkObjectIndex", 0xd1);
        memory.SetWramByte(0xd124, 0x80);
        memory.SetWramByte(0xd126, 0); memory.SetWramByte(0xd127, 0);

        // Stage two actual independently initialized native contact sources:
        // red Zol ENEMY var3e=$01, followed by Moblin boomerang PART var3e=$08.
        // The vulnerable D0 rider is unchanged during the native collision walk.
        const int enemy = 0xd080, part = 0xd0c0, parent = 0xd180;
        var rom = SharedNativeEnemyReference(rooms, player, EnemyId.Zol);
        rom[0xcbca] = 0; rom[0xcd00] = rom[0xcdd1] = 1;
        rom[0xcc2c] = 0xd1;
        rom[0xd100] = 3; rom[0xd101] = SpecialObjectId.Minecart;
        rom[0xd124] = 0x80; rom[0xd126] = rom[0xd127] = 0;
        rom.Word(0xd10a, (int)point.Y * 256); rom.Word(0xd10c, (int)point.X * 256);
        var rng = world.Random.CaptureState(); rom[0xff94] = rng.Rng1; rom[0xff95] = rng.Rng2;
        FailIf(!world.TrySpawnEnemy(EnemyId.Zol, 1, point, "mounted mixed contact source", out var error), error);
        var zol = (ZolRoomEntity)world.EnemySlots.At(0)!;
        ((ZolCharacter)zol.Node).InitializeState();
        rom[enemy] = 1; rom[enemy + 1] = EnemyId.Zol; rom[enemy + 2] = 1;
        rom.Word(enemy + 10, (int)point.Y * 256); rom.Word(enemy + 12, (int)point.X * 256);
        rom.AdvanceEnemies(0);

        var moblin = new BoomerangMoblinCharacter();
        var far = new Vector2(120, 72);
        moblin.Initialize(EnemyDefinitionDatabase.For(rooms.AssetRoot).Get(EnemyId.BoomerangMoblin, 0), room, far, world.Random);
        root.AddChild(moblin);
        var projectile = new MoblinBoomerangProjectile(moblin, room, point, ObjectAngle.Up,
            BoomerangMoblinDatabase.For(rooms.AssetRoot).Visual, memory);
        var shot = new MoblinBoomerangRoomEntity(projectile);
        world.PartSlots.Bind(shot, 0); world.AddEntity(shot);
        rom[parent] = 1; rom[parent + 1] = EnemyId.BoomerangMoblin; rom[parent + 4] = 10;
        rom.Word(parent + 10, (int)far.Y * 256); rom.Word(parent + 12, (int)far.X * 256);
        rom[parent + 0x29] = 3;
        rom[part] = 1; rom[part + 1] = PartId.MoblinBoomerang; rom[part + 9] = ObjectAngle.Up;
        rom.Word(part + 0x16, parent);
        rom.Word(part + 10, (int)point.Y * 256); rom.Word(part + 12, (int)point.X * 256);
        projectile.UpdateFrame(player, 1); rom.AdvanceParts();
        FailIf(rom[enemy + 0x3e] != 1 || rom[part + 0x3e] != 8,
            $"{game}: native mixed-contact source masks differ from their initialized records.");
        zol.HandleLinkContact(player);
        shot.HandleLinkContact(player);
        rom.CheckEnemyAndPartCollisions();
        FailIf(rom[CompanionRuntimeState.ContactSignal] != 9 ||
            memory.ReadWramByte(CompanionRuntimeState.ContactSignal) != rom[CompanionRuntimeState.ContactSignal],
            $"{game}: D1 must OR both actual source contact flags ($01|$08), not retain only the last PART mask.");
        foreach (int address in new[] { CompanionRuntimeState.DamageToApply, CompanionRuntimeState.InvincibilityCounter,
                     CompanionRuntimeState.KnockbackAngle, CompanionRuntimeState.KnockbackCounter })
            FailIf(memory.ReadWramByte(address) != rom[address], $"{game}: mounted contact ${address:x4} must retain native last-writer outcome.");
        world.Clear(); moblin.Free();
    }

    private static BraceletRom MountedEnemyReference(RoomSession rooms, RoomEntityManager entities, Player link,
        int enemyId, int id, Vector2 origin, int direction)
    {
        var rom = SharedNativeEnemyReference(rooms, link, enemyId);
        var seed = entities.Random.CaptureState();
        rom[0xff94] = seed.Rng1;
        rom[0xff95] = seed.Rng2;
        rom[0xcbca] = 0; // enable the enemy collision pass against the rider.
        rom[0xcc2c] = 0xd1;
        rom[0xd001] = 0x09; // SPECIALOBJECT_LINK_RIDING_ANIMAL, state 1
        rom[0xd029] = 1; // fresh normal Link retains its source fractional-damage register.
        rom[0xd100] = 3;
        rom[0xd101] = (byte)id;
        rom[0xd104] = AnimalCompanionState.Riding;
        rom[0xd108] = (byte)direction;
        rom[0xd10b] = (byte)origin.Y;
        rom[0xd10d] = (byte)origin.X;
        rom[0xd124] = 0x80;
        rom[0xd126] = rom[0xd127] = 6;
        return rom;
    }

    private static void CompareCompanionContact(FrontendValidationRoot root, bool batched, int id)
    {
        var session = root._gameplaySession!;
        var rooms = session.Rooms;
        var entities = session.Entities;
        var link = root._scene.Player;
        var game = rooms.SaveData.Game;
        const int winter = 3;
        if (game == OracleGame.Seasons) root._seasonsGameplay!.LoadRoom(0xa4, season: winter);
        else root.LoadDebugRoom(0, 0x43);

        // keep one imported Buzz Blob. Stage a grounded rider and hold the
        // enemy within contact range through the entire recovery interval.
        var placement = entities.EnemySlots.OccupiedSlots().First(slot => slot.Entity.Node is BuzzBlobCharacter);
        foreach (var other in entities.EntityAdapters<IRoomEntity>().Where(e => e != placement.Entity).ToArray())
            entities.RetireEntity(other);
        var blob = (BuzzBlobCharacter)placement.Entity.Node;
        Vector2 origin = SharedKeeseCombatOrigin(link);
        link.WarpTo(origin);
        int room = rooms.CurrentRoom.Id;
        const int direction = ObjectDirection.Down;
        (string StateField, RoomEntitySpawn Spawn) animal = id switch
        {
            SpecialObjectId.Ricky => ("wRickyState", new RickyCompanionSpawn(origin, direction, 0, room, Riding: true)),
            SpecialObjectId.Dimitri => ("wDimitriState", new DimitriCompanionSpawn(origin, direction, 0, room, Riding: true)),
            SpecialObjectId.Moosh => ("wMooshState", new MooshCompanionSpawn(origin, direction, 0, room, Riding: true)),
            _ => throw new ArgumentOutOfRangeException(nameof(id))
        };
        rooms.SaveData.WriteField(animal.StateField, 0x80);
        var mount = entities.Spawn(animal.Spawn);
        CompanionRuntimeState.BeginAnimalRide(rooms.RuntimeState, rooms.SaveData, id, origin, direction);

        var rom = MountedEnemyReference(rooms, entities, link, EnemyId.Buzzblob, id, origin, direction);
        const int firstEnemy = 0xd080, slotStride = 0x100;
        int enemy = firstEnemy + placement.Index * slotStride;
        rom[enemy] = 1;
        rom[enemy + 1] = EnemyId.Buzzblob;
        int health = game == OracleGame.Ages ? 0xc6aa : 0xc6a2;
        var app = new ApplicationValidationFixture(root);
        var sounds = root._sound.AttachPlayRequestAudit();
        int initialHealth = link.HealthQuarters;
        // contact on update 1, rider copy on 2, HP debit on 3. After $22
        // invincibility updates the next contact is on 36, with HP debit on 38.
        const int secondDamageUpdate = 38, damageSound = 0x5f, damageFlags = 0x0d, chargeFlags = 0x02;
        const int chargeCounter = 0xd13b;
        const byte lastVulnerableCount = 40;
        int[] animalContactFields = [CompanionRuntimeState.DamageToApply, CompanionRuntimeState.ContactSignal,
            CompanionRuntimeState.InvincibilityCounter, CompanionRuntimeState.KnockbackAngle, CompanionRuntimeState.KnockbackCounter];
        bool damageOverCharge = false, chargeAfterDamage = false;
        int tick = 0;
        void PlaceBlob()
        {
            blob.Position = origin + Vector2.Right * 6;
            rom.Word(enemy + 10, (int)blob.Position.Y * 256);
            rom.Word(enemy + 12, (int)blob.Position.X * 256);
        }
        void CheckUpdate(int keys)
        {
            int frame = entities.FrameCounter;
            rom.UpdateLinkItems(frame, keys, beforeInteractions: () => rom.AdvanceEnemies(frame));
            rom.CheckEnemyAndPartCollisions();
            tick++;
            string context = $"{game} $0:{room:x2} mount ${id:x2} vs Buzz Blob $18, update {tick}, batched={batched}";
            FailIf(!link.CompanionRideActive || link.Position != new Vector2(rom[0xd00d], rom[0xd00b]) ||
                link.HealthQuarters != rom[health] || (link.PendingContactDamageRaw & 0xff) != rom[0xd025] ||
                link.InvincibilityFrames != rom[0xd02b] || link.KnockbackFrames != rom[0xd02d] ||
                link.NativeDamageAccumulator != rom[0xd029] ||
                link.NativeContactSignal != (rom[0xd02a] != 0) ||
                link.NativeKnockbackAngle != rom[0xd02c],
                $"{context}: HP {link.HealthQuarters}/{rom[health]}, damage {link.PendingContactDamageRaw & 0xff}/{rom[0xd025]}, " +
                $"invincibility {link.InvincibilityFrames}/{rom[0xd02b]}, recoil {link.KnockbackFrames}/{rom[0xd02d]}, " +
                $"position {link.Position}/{rom[0xd00d]},{rom[0xd00b]}.");
            foreach (int address in animalContactFields)
                FailIf(rooms.RuntimeState.ReadWramByte(address) != rom[address],
                    $"{context}: animal contact ${address:x4} got ${rooms.RuntimeState.ReadWramByte(address):x2}, expected ${rom[address]:x2}.");
            FailIf(link.DamagePaletteActive != (rom[0xd01c] == damageFlags),
                $"{context}: Link's damage flash differs from ROM flags ${rom[0xd01c]:x2}.");
            bool flashing = rom[0xd11c] == damageFlags;
            bool charging = rom[0xd11c] == chargeFlags;
            CheckMountPalette(mount, flashing, charging, context);
            if (mount is MooshCompanionRoomEntity moosh)
            {
                const int collisionEnabled = 0x80;
                FailIf(link.World.PlayerContactDisabled != ((rom[0xd024] & collisionEnabled) == 0),
                    $"{context}: Moosh contact gate differs from Link's ROM collision type ${rom[0xd024]:x2}.");
                if (moosh.Phase == MooshCompanionPhase.Charging)
                {
                    bool pastReadyUpdate = rom[chargeCounter] > lastVulnerableCount;
                    FailIf(moosh.ChargeCounter != rom[chargeCounter] || link.World.PlayerContactDisabled != pastReadyUpdate,
                        $"{context}: charge {moosh.ChargeCounter}/{rom[chargeCounter]}, contact disabled={link.World.PlayerContactDisabled}.");
                    if (pastReadyUpdate)
                    {
                        damageOverCharge |= flashing;
                        chargeAfterDamage |= damageOverCharge && rom[0xd02b] == 0 && charging;
                    }
                }
            }
            FailIf(sounds.Requests.Count(cue => cue == SoundId.SndDamageLink) != rom.Sounds.Count(cue => cue == damageSound),
                $"{context}: damage sound timing differs.");
            PlaceBlob();
        }

        PlaceBlob();
        if (mount is MooshCompanionRoomEntity)
        {
            const int startJumpUpdate = 34, buttonA = 1, jumpSetupUpdates = 2;
            app.Step(startJumpUpdate - 1, Vector2.Zero, batched: batched, afterUpdate: () => CheckUpdate(0));
            app.Step(jumpSetupUpdates, Vector2.Zero, ["attack"], ["attack"], batched, () => CheckUpdate(buttonA));
            // stage mooshState8Substate2 at ground height just before the second
            // contact. Counter 40 still accepts damage. At 41 charge flashing
            // starts and collisions close. Hold A until the damage flash expires.
            const byte charging = 2;
            const int substate = 0xd105, chargeSampleUpdates = 44;
            rooms.RuntimeState.SetWramByte(substate, charging);
            rom[substate] = charging;
            rooms.RuntimeState.SetWramByte(chargeCounter, lastVulnerableCount - 1);
            rom[chargeCounter] = lastVulnerableCount - 1;
            app.Step(chargeSampleUpdates, Vector2.Zero, ["attack"], [], batched, () => CheckUpdate(buttonA));
            FailIf(!damageOverCharge || !chargeAfterDamage,
                $"{game}: Moosh must show damage over charge and resume the charge palette after recovery.");
        }
        else
            app.Step(secondDamageUpdate, Vector2.Zero, batched: batched, afterUpdate: () => CheckUpdate(0));
        FailIf(rom[health] != initialHealth - 4 || rom.Sounds.Count(cue => cue == damageSound) != 2,
            $"{game} mount ${id:x2}: expected two half-heart hits, got HP {initialHealth}->{rom[health]}.");
    }

    private static void CheckMountPalette(Node2D mount, bool flashing, bool charging, string context)
    {
        Texture2D texture = mount switch
        {
            RickyCompanionRoomEntity ricky => ricky.CurrentDrawTexture,
            DimitriCompanionRoomEntity dimitri => dimitri.CurrentDrawTexture,
            MooshCompanionRoomEntity moosh => moosh.CurrentDrawTexture,
            _ => throw new InvalidOperationException(context)
        };
        // check the actual body texture. Both charging and taking damage
        // change its pixels, but their standard OBJ shade 2 colors differ.
        const int damageRed = 0x001b, chargeRed = 0x143f;
        using Image image = texture.GetImage();
        bool damage = false, charge = false;
        for (int y = 0; y < image.GetHeight(); y++)
        for (int x = 0; x < image.GetWidth(); x++)
        {
            Color pixel = image.GetPixel(x, y);
            if (pixel.A == 0) continue;
            int rgb = Mathf.RoundToInt(pixel.R * 31) | (Mathf.RoundToInt(pixel.G * 31) << 5) | (Mathf.RoundToInt(pixel.B * 31) << 10);
            damage |= rgb == damageRed;
            charge |= rgb == chargeRed;
        }
        FailIf(damage != flashing || mount is MooshCompanionRoomEntity && charge != charging,
            $"{context}: body texture damage={damage}/{flashing}, charge={charge}/{charging}.");
    }
}
