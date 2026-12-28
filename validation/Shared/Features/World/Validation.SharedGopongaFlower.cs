namespace Oracles;

public sealed partial class ValidationRoot
{
    private static void LoadFlowerRoom(FrontendValidationRoot root, OracleGame game, int room)
    {
        if (game == OracleGame.Ages)
        {
            root._scene.Player.Inventory.AssignAnimalCompanion(0x0c); // Dimitri's Nuun Highlands.
            root.LoadDebugRoom(0, room);
        }
        else root._seasonsGameplay!.LoadRoom(room, season: 2);
    }

    [Godot.IgnoreMember]
    private void ValidateSharedFlowerScrollRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) => CompareFlowerScroll(root, game, batched));
    }

    private static void CompareFlowerScroll(FrontendValidationRoot root, OracleGame game, bool batched)
    {
        LoadFlowerRoom(root, game, game == OracleGame.Ages ? 0x17 : 0x4a);
        var session = root._gameplaySession!;
        var rooms = session.Rooms;
        var entities = session.Entities;
        var link = root._scene.Player;
        var app = new ApplicationValidationFixture(root);
        entities.Clear();
        int destination = rooms.CurrentRoom.Id - 1;
        var graphics = new ScreenTransitionGraphicsDatabase(rooms.AssetRoot);
        int UniqueGraphics(OracleRoomData room) => graphics.ForTileset(room.TilesetId, room.TilesetStateModifier).Unique;
        int sourceGraphics = UniqueGraphics(rooms.CurrentRoom);
        var edge = Enumerable.Range(1, 6).Select(row => new Vector2(6, row * 16 + 8))
            .First(point => !link.World.Collides(point) && link.World.GetActiveTerrain(point).Terrain.Hazard == HazardType.None);
        link.WarpTo(edge);
        var rom = SharedNativeEnemyReference(rooms, link, EnemyId.GopongaFlower);
        // Seasons 0:49 has a Water Tektite after the three flowers. Its initial
        // swim angle exposes a draw taken in the wrong slot even if totals agree.
        if (game == OracleGame.Seasons)
            rom.SetResidentObjectGraphics(2, ValidationRom.LoadCleanUs(game).Span[0xfdd71 + EnemyId.WaterTektite * 4]);
        var seed = entities.Random.CaptureState() with { Rng1 = 0x15, Rng2 = 0x13 };
        entities.Random.RestoreState(seed);
        rom[0xff94] = seed.Rng1;
        rom[0xff95] = seed.Rng2;
        app.Step(1, Vector2.Left);
        FailIf(!session.Transitions.ScrollActive || rooms.CurrentRoom.Id != destination,
            $"{game}: walking west from {edge} did not preload flower room 0:{destination:x2}.");
        var scroll = new ScrollRom(false, 3, (int)(link.PrecisePosition.X * 256), (int)(link.PrecisePosition.Y * 256),
            UniqueGraphics(rooms.CurrentRoom), sourceGraphics, game);
        rom.BeginScroll();
        rom.CopyRoom(rooms.CurrentRoom);
        rom[0xcc30] = (byte)destination;
        if (game == OracleGame.Ages) rom[0xcc05] = 2; // enable ordinary object pointers.
        rom[0xcd02] = 3; // enter from the east.
        rom[0xcc32] = (byte)(game == OracleGame.Ages ? 1 : 2);
        rom.GeneratePlacementBuffer();
        rom.ParseObjectAddress(NativeObjectStreamDatabase.For(rooms.AssetRoot).Root(0, destination));
        int beforePreload = rom.RandomCalls;
        var flowers = entities.EnemySlots.OccupiedSlots().Where(slot => slot.Entity.Node is GopongaFlowerCharacter).Select(slot =>
            (Actor: (GopongaFlowerCharacter)slot.Entity.Node, Address: 0xd080 + slot.Index * 256)).ToArray();
        var swimmers = entities.EnemySlots.OccupiedSlots().Where(slot => slot.Entity.Node is WaterTektiteCharacter).Select(slot =>
            (Actor: (WaterTektiteCharacter)slot.Entity.Node, Address: 0xd080 + slot.Index * 256)).ToArray();
        FailIf(flowers.Length != (game == OracleGame.Ages ? 2 : 3), $"{game}: unexpected number of flower placements.");
        FailIf(swimmers.Length != (game == OracleGame.Ages ? 0 : 1), $"{game}: unexpected number of Water Tektites.");

        int frame = 0;
        bool fired = false;
        Compare();
        // the object pass precedes the scroll handler, including on its finishing frame.
        app.Step(session.Transitions.ScrollTotalFrames, Vector2.Zero, batched: batched, afterUpdate: () =>
        {
            frame++;
            rom.AdvanceEnemies(entities.FrameCounter);
            if (frame == 1)
                FailIf(rom.RandomCalls - beforePreload != flowers.Length + 2 * swimmers.Length,
                    $"{game}: expected one draw per flower and two per Water Tektite on the first scroll update.");
            scroll.Update();
            FailIf(session.Transitions.ScrollActive != (scroll[0xcd04] != 2), $"{game}: scroll handoff differs on update {frame}.");
            Compare();
        });
        FailIf(scroll[0xcd04] != 2 || fired, $"{game}: expected a completed scroll before the first shot.");
        rom.FinishScroll();
        rom[0xcd00] = scroll[0xcd00];
        for (int active = 0; active < 150 && !fired; active++)
            app.Step(1, Vector2.Zero, afterUpdate: () =>
            {
                frame++;
                rom.AdvanceEnemies(entities.FrameCounter);
                rom.AdvanceParts();
                Compare();
            });
        FailIf(!fired, $"{game}: the seeded flower volley never appeared after arrival.");

        void Compare()
        {
            var rng = entities.Random.CaptureState();
            FailIf(rng.Calls - seed.Calls != rom.RandomCalls || rng.Rng1 != rom[0xff94] || rng.Rng2 != rom[0xff95],
                $"{game}: flower scroll update {frame}, RNG draws {rng.Calls - seed.Calls}/{rom.RandomCalls} (port/ROM).");
            foreach (var (flower, at) in flowers)
                FailIf(rom[at] == 0 || rom[at + 1] != EnemyId.GopongaFlower || flower.State != rom[at + 4] ||
                    flower.Counter != rom[at + 6] || flower.Visible != ((rom[at + 0x1a] & 0x80) != 0) ||
                    flower.Position != new Vector2(rom[at + 13], rom[at + 11]),
                    $"{game}: flower slot ${at:x4} on scroll update {frame}, state {flower.State}/{rom[at+4]}, timer {flower.Counter}/{rom[at+6]}.");
            foreach (var (swimmer, at) in swimmers)
                FailIf(rom[at + 1] != EnemyId.WaterTektite || swimmer.State != rom[at + 4] || swimmer.Angle != rom[at + 9],
                    $"{game}: Water Tektite slot ${at:x4} on scroll update {frame}, swim angle {swimmer.Angle}/{rom[at+9]}.");
            var shots = entities.Entities<ZoraFireProjectile>().Where(p => p.PartId == PartId.GopongaProjectile).Select(p => p.Position);
            var nativeShots = Enumerable.Range(0, 16).Select(slot => 0xd0c0 + 256 * slot)
                .Where(at => rom[at] != 0 && rom[at + 1] == PartId.GopongaProjectile)
                .Select(at => new Vector2(rom[at + 13], rom[at + 11])).ToArray();
            FailIf(!shots.SequenceEqual(nativeShots), $"{game}: flower projectile origins differ on scroll update {frame}.");
            fired |= nativeShots.Length > 0;
        }
    }

    [Godot.IgnoreMember]
    private void ValidateSharedFlowerSwordRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                CompareFlowerSword(root, game, batched, spin: false);
                CompareFlowerSword(root, game, batched, spin: true);
            });
    }

    private static void CompareFlowerSword(FrontendValidationRoot root, OracleGame game, bool batched, bool spin)
    {
        LoadFlowerRoom(root, game, game == OracleGame.Ages ? 0x16 : 0x47);
        var session = root._gameplaySession!;
        var entities = session.Entities;
        var link = root._scene.Player;
        var app = new ApplicationValidationFixture(root);
        var placement = entities.EnemySlots.OccupiedSlots().First(slot => slot.Entity.Node is GopongaFlowerCharacter);
        foreach (var actor in entities.EntityAdapters<IRoomEntity>().Where(actor => actor != placement.Entity).ToArray())
            entities.RetireEntity(actor);
        var flower = (GopongaFlowerCharacter)placement.Entity.Node;
        Vector2 origin = SharedKeeseCombatOrigin(link);
        link.WarpTo(origin);
        link.Face(Vector2I.Right);
        link.Inventory.GiveTreasure(TreasureId.Sword, spin ? 1 : 2);
        link.Inventory.SetScriptedHealth(link.Inventory.MaxHealthQuarters - 4); // keep the L-2 beam out of the melee check.
        link.Inventory.EquipA(TreasureId.Sword);
        link.Inventory.EquipB(0);
        var rom = SharedNativeEnemyReference(session.Rooms, link, EnemyId.GopongaFlower);
        rom[0xd008] = 1;
        rom[0xd009] = 8;
        rom.InitializeWalkingAnimation();
        rom[0xcd00] = 1;
        int at = 0xd080 + 256 * placement.Index;
        rom[at] = 1;
        rom[at + 1] = EnemyId.GopongaFlower;
        void Place(int distance)
        {
            flower.Position = origin + Vector2.Right * distance;
            rom.Word(at + 12, (int)flower.Position.X * 256);
            rom.Word(at + 10, (int)flower.Position.Y * 256);
        }
        Place(spin ? 40 : 16);
        void Step(int count, bool held = false, bool press = false)
        {
            app.Step(count, Vector2.Zero, held ? ["attack"] : [], press ? ["attack"] : [], batched, () =>
            {
                rom.UpdateLinkItems(entities.FrameCounter, held ? 1 : 0,
                    beforeInteractions: () => rom.AdvanceEnemies(entities.FrameCounter));
                rom.CheckEnemyAndPartCollisions();
            });
        }
        Step(1);
        int health = rom[at + 0x29];
        if (spin)
        {
            Step(1, held: true, press: true);
            Step(80, held: true);
            FailIf(link.SwordState != SwordActionState.Charged || flower.Health != health,
                $"{game}: charge the sword clear of the flower before releasing it.");
            Place(16);
        }
        var sounds = new List<int>();
        entities.SoundRequested += sounds.Add;
        try { CompareContact(); }
        finally { entities.SoundRequested -= sounds.Add; }

        void CompareContact()
        {
            for (int tick = 1; tick <= 24; tick++)
            {
                sounds.Clear();
                rom.ClearSounds();
                Step(1, held: !spin, press: !spin && tick == 1);
                bool hit = (rom[at + 0x2a] & 0x80) != 0;
                bool nativeClink = Enumerable.Range(2, 14).Select(slot => 0xd040 + 256 * slot)
                    .Any(slot => rom[slot] != 0 && rom[slot + 1] == 7); // INTERAC_CLINK
                static bool ContactSound(int id) => id is SoundId.SndClink or SoundId.SndClink2 or SoundId.SndDamageEnemy;
                FailIf(entities.Entities<ClinkEffect>().Any() != nativeClink || !sounds.Where(ContactSound).SequenceEqual(rom.Sounds.Where(ContactSound)) ||
                    flower.Health != rom[at + 0x29] || flower.NativeHitPending != hit ||
                    flower.InvincibilityCounter != unchecked((sbyte)rom[at + 0x2b]) || flower.KnockbackCounter != rom[at + 0x2d],
                    $"{game}: flower sword contact (spin={spin}), update {tick}: health {flower.Health}/{rom[at+0x29]}, hit {flower.NativeHitPending}/{hit}, sound {string.Join(",",sounds)}/{string.Join(",",rom.Sounds)}.");
                if (!hit) continue;
                FailIf(nativeClink || (spin ? flower.Health != 0 || link.SwordState != SwordActionState.Spin : flower.Health != health),
                    $"{game}: unexpected response to flower sword contact (spin={spin}).");
                if (spin)
                {
                    for (int afterHit = 1; afterHit <= 2; afterHit++)
                    {
                        Step(1);
                        FailIf(flower.IsDead != (rom[at] == 0) || flower.IsDead != (afterHit == 2),
                            $"{game}: flower deletion differs {afterHit} updates after the lethal spin.");
                    }
                }
                else
                {
                    // keep A down. swordParent consumes the contact at the end of
                    // its swing, so this press cannot become a charged sword.
                    for (int wait = 0; wait < 24 && rom[0xd200] != 0; wait++)
                    {
                        Step(1, held: true);
                        FailIf(link.IsAttacking != (rom[0xd200] != 0),
                            $"{game}: sword release after flower contact differs on update {wait + 1}.");
                    }
                    FailIf(link.IsAttacking, $"{game}: the resisted sword stayed active.");
                }
                return;
            }
            throw new InvalidOperationException($"{game}: flower sword contact (spin={spin}) never occurred.");
        }
    }
}
