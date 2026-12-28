namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedBuzzBlobEmberRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) => CompareBuzzBlobEmber(root, game, batched));
    }

    private static void CompareBuzzBlobEmber(FrontendValidationRoot root, OracleGame game, bool batched)
    {
        if (game == OracleGame.Ages) root.LoadDebugRoom(0, 0x43);
        else root._seasonsGameplay!.LoadRoom(0x58, season: 1);
        var session = root._gameplaySession!;
        var entities = session.Entities;
        var link = root._scene.Player;
        var adapter = entities.EntityAdapters<BuzzBlobRoomEntity>().Single();
        var blob = (BuzzBlobCharacter)adapter.Node;
        foreach (var actor in entities.EntityAdapters<IRoomEntity>().Where(actor => !ReferenceEquals(actor, adapter)).ToArray())
            entities.RetireEntity(actor);
        entities.DisableLinkCollisionsAndMenu();
        link.WarpTo(SharedKeeseCombatOrigin(link));
        link.BeginCutsceneControl();
        var native = SharedNativeEnemyReference(session.Rooms, link, EnemyId.Buzzblob);
        var random = entities.Random.CaptureState();
        native[0xff94] = random.Rng1;
        native[0xff95] = random.Rng2;
        native[0xcd00] = 1;
        int slot = entities.EnemySlots.IndexOf(adapter);
        int at = 0xd080 + slot * 256;
        const int part = 0xd0c0;
        native[at] = 1;
        native[at + 1] = EnemyId.Buzzblob;
        native.Word(at + 10, (int)(blob.Position.Y * 256));
        native.Word(at + 12, (int)(blob.Position.X * 256));
        var app = new ApplicationValidationFixture(root);
        app.Step(3, Vector2.Zero, batched: batched,
            afterUpdate: () => native.AdvanceEnemies(entities.FrameCounter));
        FailIf(blob.State != 9 || native[at + 4] != 9 || blob.Health != native[at + 0x29],
            $"{game}: Buzz Blob must begin its real roam before the seed hits: state {blob.State}/{native[at + 4]}, HP {blob.Health}/{native[at + 0x29]}, slot {native[at]:x2}.");
        FailIf(!new SeedSatchelDatabase(session.Rooms.AssetRoot).TryGet(ItemId.EmberSeed, out var ember),
            $"{game}: missing source Ember Seed.");
        int collision = ember.Collision & ObjectCollisionFlags.TypeMask;
        int damage = -unchecked((sbyte)ember.Damage);
        var radius = new Vector2(ember.CollisionRadiusX, ember.CollisionRadiusY);
        native[0xcbca] = 0;
        native.CheckDeclaredItemCollision(collision, damage, blob.Position, 0,
            (byte)ember.CollisionRadiusX, itemId: ItemId.EmberSeed);
        var spawns = new List<RoomEntitySpawn>();
        var response = adapter.ApplySeedCollision(new Rect2(blob.Position - radius, radius * 2),
            blob.Position, ember, collision, spawns);
        FailIf(!response.Contact || response.Effect != SeedHitResult.Activate || !response.DisableCollision ||
            spawns.SingleOrDefault() is not BurningEnemySpawn || native[part + 1] != 0x12,
            $"{game}: Ember hit must allocate PART$12 and consume projectile collision.");
        foreach (var spawn in spawns) FailIf(!entities.TryCreatePart(spawn), $"{game}: expected a free flame slot.");
        void Compare(int visit)
        {
            bool live = native[at] != 0;
            FailIf(live != (entities.EnemySlots.Resolve(slot) is BuzzBlobRoomEntity) ||
                (native[part] != 0 && native[part + 1] == 0x12) != entities.Entities<BurningEnemyPart>().Any(),
                $"{game} Buzz Blob burn visit {visit}: enemy/flame slot lifetime differs.");
            if (!live) return;
            FailIf(blob.Health != native[at + 0x29] ||
                blob.NativeHitPending != ((native[at + 0x2a] & 0x80) != 0) ||
                unchecked((byte)blob.InvincibilityCounter) != native[at + 0x2b] ||
                blob.StunCounter != native[at + 0x2e] ||
                blob.CollisionEnabled != ((native[at + 0x24] & 0x80) != 0) ||
                blob.BurnZFixed != unchecked((short)native.Word(at + 14)) ||
                blob.Position != new Vector2(native.Word(at + 12), native.Word(at + 10)) / 256,
                $"{game} Buzz Blob burn visit {visit}: HP {blob.Health}/{native[at + 0x29]}, pending {blob.NativeHitPending}/{native[at + 0x2a]:x2}, inv {unchecked((byte)blob.InvincibilityCounter):x2}/{native[at + 0x2b]:x2}, stun {blob.StunCounter}/{native[at + 0x2e]}, position {blob.Position}/{native.Word(at + 12) / 256f},{native.Word(at + 10) / 256f}.");
        }
        Compare(0);
        int tick = 0;
        native[0xcbca] = 1;
        app.Step(61, Vector2.Zero, batched: batched, afterUpdate: () =>
        {
            native.AdvanceEnemies(entities.FrameCounter);
            native.AdvanceParts();
            Compare(++tick);
        });
        FailIf(native[at] != 0 || !blob.IsDead, $"{game}: a lethal burn must retire after its flame's final visit.");
        entities.EnableLinkCollisionsAndMenu();
        link.EndCutsceneControl();
    }

    [Godot.IgnoreMember]
    private void ValidateSharedBuzzBlobBombRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) => CompareBuzzBlobBomb(root, game, batched));
    }

    private static void CompareBuzzBlobBomb(FrontendValidationRoot root, OracleGame game, bool batched)
    {
        if (game == OracleGame.Ages) root.LoadDebugRoom(0, 0x43);
        else root._seasonsGameplay!.LoadRoom(0x58, season: 1);
        var session = root._gameplaySession!;
        var entities = session.Entities;
        var link = root._scene.Player;
        var app = new ApplicationValidationFixture(root);
        entities.Clear();
        Vector2 floor = SharedKeeseCombatOrigin(link);
        link.WarpTo(floor);
        link.Face(Vector2I.Right);
        link.Inventory.GiveTreasure(TreasureId.Bombs, 0x10);
        link.Inventory.EquipA(TreasureId.Bombs);
        link.Inventory.EquipB(0);
        var rom = SharedNativeEnemyReference(session.Rooms, link, EnemyId.Buzzblob);
        rom[0xd008] = 1; // facing right.
        rom[0xd009] = 8;
        void Step(int count, bool press = false)
        {
            app.Step(count, Vector2.Zero, held: press ? ["attack"] : [], pressed: press ? ["attack"] : [],
                batched: batched, afterUpdate: () =>
                {
                    rom[0xcc00] = (byte)entities.FrameCounter;
                    rom.Update(held: press, pressed: press, item: ItemId.Bomb, updateEnemies: true);
                    rom.CheckEnemyAndPartCollisions();
                });
        }

        Step(1, press: true);
        Step(19);
        Step(1, press: true);
        Step(9);
        link.WarpTo(floor + Vector2.Right * 32);
        rom.Word(0xd00c, (int)link.Position.X * 256);
        var bomb = entities.Entities<BombEffect>().Single();
        // the last fuse frame ($09) precedes the explosion marker. Stage one
        // target just off-center so a wrong recoil angle is observable too.
        for (int wait = 0; wait < 128 && !(bomb.AnimationFrame == 9 && bomb.AnimationCounter == 2); wait++) Step(1);
        FailIf(bomb.State != BombState.Grounded || bomb.AnimationFrame != 9 || bomb.AnimationCounter != 2,
            $"{game}: grounded bomb did not reach its last two fuse updates.");
        Vector2 target = bomb.Position + Vector2.Right * 3;
        FailIf(!entities.TrySpawnDebugEnemy(EnemyId.Buzzblob, 0, target, out string error), error);
        var blob = entities.Entities<BuzzBlobCharacter>().Single();
        const int slot = 0xd080;
        rom[slot] = 1;
        rom[slot + 1] = EnemyId.Buzzblob;
        rom.Word(slot + 10, (int)target.Y * 256);
        rom.Word(slot + 12, (int)target.X * 256);
        var random = entities.Random.CaptureState();
        rom[0xff94] = random.Rng1;
        rom[0xff95] = random.Rng2;

        for (int tick = 1; tick <= 4; tick++)
        {
            Step(1);
            bool deleted = rom[slot] == 0;
            FailIf(blob.IsDead != deleted || deleted != (tick == 4),
                $"{game}: Buzz Blob death on blast boundary update {tick}: port {blob.IsDead}, ROM {deleted}.");
            if (deleted) break;
            bool pending = (rom[slot + 0x2a] & 0x80) != 0;
            var position = new Vector2(rom.Word(slot + 12), rom.Word(slot + 10)) / 256;
            FailIf(pending != (tick == 2) || blob.NativeHitPending != pending ||
                blob.Health != rom[slot + 0x29] || (blob.Health == 0) != (tick >= 2) ||
                blob.CollisionEnabled != ((rom[slot + 0x24] & 0x80) != 0) ||
                blob.InvincibilityCounter != unchecked((sbyte)rom[slot + 0x2b]) ||
                blob.KnockbackAngle != rom[slot + 0x2c] || blob.KnockbackCounter != rom[slot + 0x2d] ||
                blob.Position != position || link.ElectricShockActive,
                $"{game}: bomb against Buzz Blob, update {tick}: health {blob.Health}/{rom[slot + 0x29]}, " +
                $"pending {blob.NativeHitPending}/{pending}, invincibility {blob.InvincibilityCounter}/{rom[slot + 0x2b]}, " +
                $"recoil {blob.KnockbackCounter}/{rom[slot + 0x2d]} angle {blob.KnockbackAngle}/{rom[slot + 0x2c]}, " +
                $"position {blob.Position}/{position}.");
        }
    }

    private static void CompareBuzzBlobRoamingUpdate(BuzzBlobCharacter blob, OracleRandom random,
        int initialCalls, Func<int, byte> read, int nativeCalls, int slot, int update, string scenario)
    {
        var position = new Vector2(read(slot + 13) + read(slot + 12) / 256f,
            read(slot + 11) + read(slot + 10) / 256f);
        FailIf(blob.IsDead || read(slot) == 0 || blob.Position != position || blob.State != read(slot + 4) ||
            blob.Counter != read(slot + 6) || blob.Angle != read(slot + 9) ||
            blob.Health != read(slot + 0x29) || blob.Visible != ((read(slot + 0x1a) & 0x80) != 0),
            $"{scenario}, update {update}: position {blob.Position}/{position}, state {blob.State}/{read(slot + 4)}, counter {blob.Counter}/{read(slot + 6)}, angle {blob.Angle}/{read(slot + 9)} (port/ROM).");
        FailIf(ValidationRng1(random) != read(0xff94) || ValidationRng2(random) != read(0xff95) ||
            random.Calls - initialCalls != nativeCalls,
            $"{scenario}, update {update}: RNG {ValidationRng1(random):x2}/{ValidationRng2(random):x2} after {random.Calls - initialCalls} draws, ROM {read(0xff94):x2}/{read(0xff95):x2} after {nativeCalls}.");
    }
}
