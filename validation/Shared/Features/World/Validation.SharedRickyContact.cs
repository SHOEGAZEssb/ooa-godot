namespace Oracles;

public sealed partial class ValidationRoot
{
    private void ValidateSharedRickyContactRom()
    {
        foreach (var game in new[] { OracleGame.Seasons, OracleGame.Ages })
            WithGameplayCheckpoint(game, CompareRickyContact);
    }

    private static void CompareRickyContact(FrontendValidationRoot root, bool batched)
    {
        var session = root._gameplaySession!;
        var rooms = session.Rooms;
        var entities = session.Entities;
        var link = root._scene.Player;
        var game = rooms.SaveData.Game;
        const int winter = 3;
        if (game == OracleGame.Seasons) root._seasonsGameplay!.LoadRoom(0xa4, season: winter);
        else root.LoadDebugRoom(0, 0x43);

        // Keep one imported Buzz Blob. Stage a grounded rider and hold the
        // enemy within contact range through the entire recovery interval.
        var placement = entities.EnemySlots.OccupiedSlots().First(slot => slot.Entity.Node is BuzzBlobCharacter);
        foreach (var other in entities.EntityAdapters<IRoomEntity>().Where(e => e != placement.Entity).ToArray())
            entities.RetireEntity(other);
        var blob = (BuzzBlobCharacter)placement.Entity.Node;
        Vector2 origin = SharedKeeseCombatOrigin(link);
        link.WarpTo(origin);
        rooms.SaveData.WriteField("wRickyState", 0x80);
        var ricky = entities.Spawn<RickyCompanionRoomEntity>(
            new RickyCompanionSpawn(origin, ObjectDirection.Down, 0, rooms.CurrentRoom.Id, Riding: true));
        CompanionRuntimeState.BeginAnimalRide(rooms.RuntimeState, rooms.SaveData, SpecialObjectId.Ricky, origin, ObjectDirection.Down);

        var rom = SharedNativeEnemyReference(rooms, link, EnemyId.Buzzblob);
        var seed = entities.Random.CaptureState();
        rom[0xff94] = seed.Rng1;
        rom[0xff95] = seed.Rng2;
        rom[0xcbca] = 0; // Enable the enemy collision pass against the rider.
        rom[0xcc2c] = 0xd1;
        rom[0xd001] = 0x09; // SPECIALOBJECT_LINK_RIDING_ANIMAL, state 1
        rom[0xd100] = 3;
        rom[0xd101] = 0x0b;
        rom[0xd104] = 5;
        rom[0xd108] = 2;
        rom[0xd10b] = (byte)origin.Y;
        rom[0xd10d] = (byte)origin.X;
        rom[0xd124] = 0x80;
        rom[0xd126] = rom[0xd127] = 6;
        const int firstEnemy = 0xd080, slotStride = 0x100;
        int enemy = firstEnemy + placement.Index * slotStride;
        rom[enemy] = 1;
        rom[enemy + 1] = EnemyId.Buzzblob;
        int health = game == OracleGame.Ages ? 0xc6aa : 0xc6a2;
        var app = new ApplicationValidationFixture(root);
        var sounds = root._sound.AttachPlayRequestAudit();
        int initialHealth = link.HealthQuarters;
        // Contact on update 1, rider copy on 2, HP debit on 3. After $22
        // invincibility updates the next contact is on 36, with HP debit on 38.
        const int secondDamageUpdate = 38, damageSound = 0x5f, damageFlags = 0x0d;
        int[] animalContactFields = [0xd125, 0xd12a, 0xd12b, 0xd12c, 0xd12d];
        int tick = 0;
        void PlaceBlob()
        {
            blob.Position = origin + Vector2.Right * 6;
            rom.Word(enemy + 10, (int)blob.Position.Y * 256);
            rom.Word(enemy + 12, (int)blob.Position.X * 256);
        }
        PlaceBlob();
        app.Step(secondDamageUpdate, Vector2.Zero, batched: batched, afterUpdate: () =>
        {
            int frame = entities.FrameCounter;
            rom.UpdateLinkItems(frame, 0, beforeInteractions: () => rom.AdvanceEnemies(frame));
            rom.CheckEnemyAndPartCollisions();
            tick++;
            string context = $"{game} $0:{rooms.CurrentRoom.Id:x2} mounted Ricky vs Buzz Blob $18, update {tick}, batched={batched}";
            FailIf(!link.CompanionRideActive || link.Position != new Vector2(rom[0xd00d], rom[0xd00b]) ||
                link.HealthQuarters != rom[health] || (link.PendingContactDamageRaw & 0xff) != rom[0xd025] ||
                link.InvincibilityFrames != rom[0xd02b] || link.KnockbackFrames != rom[0xd02d],
                $"{context}: HP {link.HealthQuarters}/{rom[health]}, damage {link.PendingContactDamageRaw & 0xff}/{rom[0xd025]}, " +
                $"invincibility {link.InvincibilityFrames}/{rom[0xd02b]}, recoil {link.KnockbackFrames}/{rom[0xd02d]}, " +
                $"position {link.Position}/{rom[0xd00d]},{rom[0xd00b]}.");
            foreach (int address in animalContactFields)
                FailIf(rooms.RuntimeState.ReadWramByte(address) != rom[address],
                    $"{context}: animal contact ${address:x4} got ${rooms.RuntimeState.ReadWramByte(address):x2}, expected ${rom[address]:x2}.");
            bool flash = rom[0xd11c] == damageFlags;
            FailIf(link.DamagePaletteActive != (rom[0xd01c] == damageFlags) ||
                (ricky.RickyTexturePixelHash != ricky.NormalRickyTexturePixelHash) != flash,
                $"{context}: Link/Ricky damage flash differs from ROM flags ${rom[0xd01c]:x2}/${rom[0xd11c]:x2}.");
            FailIf(sounds.Requests.Count(cue => cue == SoundId.SndDamageLink) != rom.Sounds.Count(cue => cue == damageSound),
                $"{context}: damage sound timing differs.");
            PlaceBlob();
        });
        FailIf(rom[health] != initialHealth - 4 || rom.Sounds.Count(cue => cue == damageSound) != 2,
            $"{game}: sustained contact must deal two half-heart hits by update {secondDamageUpdate}.");
    }
}
