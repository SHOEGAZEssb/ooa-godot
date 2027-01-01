namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedPincerMysterySeedRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                for (byte roll = 0; roll < 4; roll++)
                    ComparePincerMysterySeed(root, game, batched, roll);
                const byte emberRoll = 0;
                ComparePincerMysterySeed(root, game, batched, emberRoll, fullParts: true);
            });
    }

    private static void ComparePincerMysterySeed(FrontendValidationRoot root, OracleGame game, bool batched,
        byte roll, bool fullParts = false)
    {
        if (game == OracleGame.Ages) root.LoadDebugRoom(5, 0x57);
        else root._seasonsGameplay!.LoadRoom(0xc0, season: 0);
        var session = root._gameplaySession!;
        var entities = session.Entities;
        var link = root._scene.Player;
        var app = new ApplicationValidationFixture(root);
        var placement = entities.EnemySlots.OccupiedSlots().First(slot => slot.Entity.Node is PincerCharacter);
        foreach (var actor in entities.EntityAdapters<IRoomEntity>().Where(actor => actor != placement.Entity).ToArray())
            entities.RetireEntity(actor);

        var origin = placement.Entity.Node.Position;
        var facing = game == OracleGame.Ages ? Vector2I.Left : Vector2I.Right;
        // just inside the $28 approach radius. The seed reaches the head one
        // update before the head reaches Link, so a body hit cannot mask the seed.
        const int throwDistance = 39, extensionAtThrow = 24;
        link.WarpTo(origin - (Vector2)facing * throwDistance);
        link.Face(facing);
        EnsureSeedSatchel(link.Inventory);
        link.Inventory.GiveTreasure(TreasureId.MysterySeeds, 8);
        link.Inventory.SelectSatchelSeeds(TreasureId.MysterySeeds - TreasureId.EmberSeeds);
        link.Inventory.EquipA(TreasureId.SeedSatchel);
        link.Inventory.EquipB(0);
        var rom = SharedNativeEnemyReference(session.Rooms, link, EnemyId.Pincer);
        rom[0xcbca] = 0; // enable the ordinary collision scan.
        rom[0xd008] = (byte)OracleObjectMath.StrictCardinalDirectionIndex(facing);
        rom[0xd009] = (byte)(rom[0xd008] * 8);
        rom.InitializeWalkingAnimation();
        rom[0xcd00] = 1;
        int spawner = 0xd080 + placement.Index * 256;
        rom[spawner] = 1;
        rom[spawner + 1] = 0x45;
        rom.Word(spawner + 10, (int)origin.Y * 256);
        rom.Word(spawner + 12, (int)origin.X * 256);
        string context = $"{game} Pincer Mystery Seed roll {roll}, full parts={fullParts}, batched={batched}";
        for (int tick = 0; tick < 80; tick++)
        {
            app.Step(1, Vector2.Zero);
            rom.AdvanceEnemies(entities.FrameCounter);
            if (entities.Entities<PincerCharacter>().Any(p => p.Record.SubId == 1 && p.Extended == extensionAtThrow)) break;
        }
        var head = entities.Entities<PincerCharacter>().Single(p => p.Record.SubId == 1);
        int at = 0xd080 + head.NativeSlot * 256;
        FailIf(rom[at + 4] != 0x0b || rom[at + 0x33] != extensionAtThrow || !head.CollisionEnabled || link.World.Collides(link.Position),
            $"{context}: expected a reachable throw during extension, state {head.State}/{rom[at + 4]}, extent {head.Extended}/{rom[at + 0x33]}.");

        // the satchel draws once in ITEM $24 state zero. The ROM chooses the live
        // collision column now, then changes the item ID on the update after contact.
        var rng = entities.Random.CaptureState() with { Rng1 = roll, Rng2 = 0 };
        entities.Random.RestoreState(rng);
        rom[0xff94] = rng.Rng1;
        rom[0xff95] = rng.Rng2;
        int calls = rom.RandomCalls;
        const int item = 0xd700;
        const int partBase = 0xd0c0, slotStride = 0x100, partCount = 16;
        if (fullParts)
        {
            // inert, non-colliding reservations in both pools. Leave the ROM's
            // part dispatcher idle so it doesn't run code for these placeholders.
            for (int slot = 0; slot < partCount; slot++)
            {
                entities.AddEntity(new NativeCategoryProbe(NativeObjectPool.Part));
                rom[partBase + slot * slotStride] = 1;
            }
        }
        int update = 0, contact = 0, resolved = 0, retired = 0, stunExpired = 0;
        int initialHealth = head.Health, healthAfterHit = initialHealth;
        var sounds = root._sound.AttachPlayRequestAudit();
        rom.ClearSounds();
        void Compare()
        {
            update++;
            rom.UpdateLinkItems(entities.FrameCounter, update == 1 ? 1 : 0,
                beforeInteractions: () =>
                {
                    rom.AdvanceEnemies(entities.FrameCounter);
                    if (!fullParts) rom.AdvanceParts();
                });
            rom.CheckEnemyAndPartCollisions();
            string where = $"{context} update {update}";
            FailIf((link.PendingContactDamageRaw & 0xff) != rom[0xd025] || !sounds.Requests.SequenceEqual(rom.Sounds),
                $"{where}: pending Link damage ${link.PendingContactDamageRaw & 0xff:x2}/${rom[0xd025]:x2}, " +
                $"sounds [{string.Join(',', sounds.Requests)}]/[{string.Join(',', rom.Sounds)}].");
            var seed = entities.Entities<EmberSeedEffect>().SingleOrDefault();
            FailIf((seed is null) != (rom[item] == 0), $"{where}: seed lifetime differs.");
            var liveItem = entities.InspectDynamicItemSlot(item >> 8);
            FailIf(liveItem.HasValue != (rom[item] != 0) ||
                liveItem is { } live && (live.Id != rom[item+1] ||
                    live.Owner is not EmberSeedRoomEntity { Node: EmberSeedEffect owner } || !ReferenceEquals(owner, seed)),
                $"{where}: physical item slot ${item:x4} must retain its live owner and current native ID.");
            if (seed is not null)
            {
                bool enabled = (rom[item + 0x24] & 0x80) != 0;
                bool pending = rom[item + 4] == 1 && rom[item + 0x2a] != 0;
                FailIf(seed.SeedItem != rom[item + 1] || seed.MysteryEffect != rom[item + 3] ||
                    seed.CollisionEnabled != enabled || seed.HasPendingNativeCollision != pending ||
                    (seed.State == EmberState.Flying) != (rom[item + 4] == 1) ||
                    enabled && seed.CollisionType != (rom[item + 0x24] & 0x7f),
                    $"{where}: item ${seed.SeedItem:x2}/${rom[item + 1]:x2}, roll {seed.MysteryEffect}/{rom[item + 3]}, " +
                    $"collision {seed.CollisionEnabled}/{enabled}, pending {seed.HasPendingNativeCollision}/{pending}.");
                if (pending && contact == 0)
                {
                    contact = update;
                    FailIf(rom[item + 1] != 0x24 || rom[item + 3] != roll || rom[at + 0x33] == 0,
                        $"{where}: the extended head must meet ITEM $24 with the selected effect.");
                }
                if (rom[item + 1] == 0x20 + roll && resolved == 0) resolved = update;
            }
            else if (resolved != 0 && retired == 0) retired = update;
            bool hit = (rom[at + 0x2a] & 0x80) != 0;
            FailIf(head.Health != rom[at + 0x29] || head.NativeHitPending != hit ||
                (head.InvincibilityCounter & 0xff) != rom[at + 0x2b] || head.StunCounter != rom[at + 0x2e] ||
                head.State != rom[at + 4] || head.Counter1 != rom[at + 6] || head.Extended != rom[at + 0x33],
                $"{where}: HP {head.Health}/{rom[at + 0x29]}, hit {head.NativeHitPending}/{hit}, " +
                $"invincibility {head.InvincibilityCounter}/{(sbyte)rom[at + 0x2b]}, stun {head.StunCounter}/{rom[at + 0x2e]}, " +
                $"state {head.State}/{rom[at + 4]}, counter {head.Counter1}/{rom[at + 6]}, extent {head.Extended}/{rom[at + 0x33]}.");
            if (fullParts && contact != 0)
            {
                FailIf(entities.PartSlotAvailable || entities.Entities<BurningEnemyPart>().Any() ||
                    Enumerable.Range(0, partCount).Any(slot => rom[partBase + slot * slotStride] != 1 ||
                        rom[partBase + slot * slotStride + 1] != 0),
                    $"{where}: a flame displaced an occupied PART slot.");
                if (contact == update)
                {
                    healthAfterHit = head.Health;
                    FailIf(head.Health >= initialHealth || head.StunCounter == 0,
                        $"{where}: expected damage and stun even without a free PART slot.");
                }
                FailIf(head.Health != healthAfterHit, $"{where}: HP changed without a flame or another hit.");
                if (head.StunCounter == 0 && stunExpired == 0) stunExpired = update;
            }
            FailIf(entities.Random.Calls - rng.Calls != rom.RandomCalls - calls ||
                ValidationRng1(entities.Random) != rom[0xff94] || ValidationRng2(entities.Random) != rom[0xff95],
                $"{where}: shared RNG diverged.");
        }
        app.Step(1, Vector2.Zero, ["attack"], ["attack"], batched, Compare);
        // PART $12 normally ends the burn after 59 updates. Without it,
        // enemyStandardUpdate decrements the full stun only on odd frames.
        const int flameWindow = 70, stunTicks = 90, updatesPerTick = 2, throwAndRecovery = 10;
        int window = fullParts ? stunTicks * updatesPerTick + throwAndRecovery : flameWindow;
        app.Step(window, Vector2.Zero, batched: batched, afterUpdate: Compare);
        FailIf(fullParts && (stunExpired <= retired || stunExpired >= update),
            $"{context}: missing natural stun expiry and recovery after seed retirement ({retired}/{stunExpired}).");
        FailIf(contact == 0 || resolved != contact + 1 || retired <= resolved,
            $"{context}: expected contact, next-update conversion and deletion, observed {contact}/{resolved}/{retired}.");
    }
}
