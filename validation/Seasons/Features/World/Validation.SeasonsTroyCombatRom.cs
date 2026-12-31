namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsTroyCombatRom()
    {
        // troy.s:table_7a3d. Use both Darknuts and the first of each projectile producer.
        foreach (var (cursor, doubleEdged) in new[] { (6, true), (7, false), (7, true) })
        foreach (bool batched in BothRomHostSchedules)
            ReplayTroyCombat(cursor, 0x48, 0x1d, 0, doubleEdged, batched);

        foreach (var (cursor, enemy, part, shieldLevels) in new (int, int, int, int[])[]
        {
            (8, 0x40, 0x1f, [0, 1, 2]), // Wizzrobe, iron shield or better
            (10, 0x0d, 0x1b, [0, 2, 3]) // Lynel, mirror shield only
        })
        foreach (int level in shieldLevels)
            ReplayTroyCombat(cursor, enemy, part, level, doubleEdged: false, batched: false);
    }

    private void ReplayTroyCombat(int cursor, int enemyId, int partId, int shieldLevel, bool doubleEdged, bool batched)
    {
        const int group = 5, room = 0x0f, troy = 0xd200, enemy = 0xd080, part = 0xd0c0;
        const int rng1 = 0xff94, rng2 = 0xff95, count = 0xcc30, health = 0xc6a2;
        const int link = 0xd000, weapon = 0xd600, sword = 0x1d, beam = 0x1b;
        const int contact = 0x2a, hitMask = 0x80, cameraY = 0xffa8, cameraX = 0xffaa;
        const int disableLinkCollisions = 0xcbca, scrollMode = 0xcd00;
        const int firstDarknut = 6, initialUpdates = 3, maxWait = 600, maxContactWait = 20;
        const int damageToApply = 0x25, pendingPenalty = 0xf8, penaltyQuarters = 4;
        const int swingFrames = 17, swingEnd = swingFrames + 1, followUpUpdates = 2;
        bool melee = partId == sword, block = cursor == firstDarknut;
        bool chargePenalty = doubleEdged && !block;
        bool guarded = shieldLevel >= (partId == beam ? 3 : 2);
        var root = StartSeasonsAfterImpa(batched);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            var entities = s.Entities;
            var player = s.Link;
            s.Save.SetGlobalFlag(SeasonsGlobalFlag.FinishedGame);
            s.Inventory.GiveTreasure(TreasureId.Sword, 1);
            if (doubleEdged) s.Save.WriteField("wActiveRing", (byte)RingId.DoubleEdged);
            if (shieldLevel != 0) s.Inventory.GiveTreasure(TreasureId.Shield, (byte)shieldLevel);
            s.Inventory.EquipA(shieldLevel == 0 ? TreasureId.Sword : TreasureId.Shield);
            s.Inventory.EquipB(0);
            s.LoadRoom(room, 0, group: group);
            player.WarpTo(new(120, 88));
            player.Face(Vector2I.Down);
            app.Step(initialUpdates, Vector2.Zero, batched: batched);
            var actor = entities.EntityAdapters<SeasonsTroyRoomEntity>().Single();
            var rom = SharedNativeEnemyReference(s.Rooms, player, enemyId);
            rom[disableLinkCollisions] = 0;
            rom[scrollMode] = 1;
            rom.InitializeWalkingAnimation();
            rom.ParseObjectAddress(NativeObjectStreamDatabase.For(s.Rooms.AssetRoot).Root(group, room));
            for (int i = 0; i < initialUpdates; i++) rom.AdvanceInteractions(i);

            // Stage a single vacancy at Troy's refill boundary. Both interaction handlers
            // choose the corner and allocate the enemy before its first AI update.
            void Stage(int offset, byte value) { actor.WriteByte(offset, value); rom[troy + offset] = value; }
            Stage(0x44, 2);
            Stage(0x46, 1);
            Stage(0x78, (byte)cursor);
            Stage(0x7b, 1);
            actor.Npc.SetScriptVisible(false);
            rom[troy + 0x5a] &= 0x7f;
            entities.SetNativeRoomEnemyCount(3);
            rom.SetNativeByte(count, 3);
            // Choose a seed that sends the Lynel into its attack on the first turn.
            var seed = partId == beam
                ? entities.Random.CaptureState() with { Rng1 = 0xfa, Rng2 = 1 }
                : entities.Random.CaptureState() with { Rng1 = 0x34, Rng2 = 0x12 };
            entities.Random.RestoreState(seed);
            rom[rng1] = seed.Rng1;
            rom[rng2] = seed.Rng2;
            // The camera is a fixed input to the Wizzrobe's random placement and shot bounds.
            var camera = -entities.ToScreen(Vector2.Zero);
            rom[cameraY] = (byte)camera.Y;
            rom[cameraX] = (byte)camera.X;
            int calls = rom.RandomCalls;
            int tick = 0, spawned = 0, hit = 0, swingUpdate = 0;
            int initialHealth = player.HealthQuarters;
            Vector2 Position(int at) => new(rom.Word(at + 12) / 256f, rom.Word(at + 10) / 256f);
            Rect2 Bounds(int at)
            {
                Vector2 radius = new(rom[at + 0x27], rom[at + 0x26]);
                return new(Position(at) - radius, radius * 2);
            }

            void PlaceLink(Vector2 point, int direction)
            {
                player.WarpTo(point);
                player.Face((Vector2I)OracleObjectMath.CardinalVector(direction * 8));
                rom.Word(link + 12, (int)point.X * 256);
                rom.Word(link + 10, (int)point.Y * 256);
                rom[link + 8] = (byte)direction;
                rom[link + 9] = (byte)(direction * 8);
                rom.InitializeWalkingAnimation();
            }

            void Step(int updates = 1, bool press = false, bool hold = false)
            {
                bool held = press || hold;
                app.Step(updates, Vector2.Zero, held ? ["attack"] : [], press ? ["attack"] : [], batched,
                    () => CompareUpdate(held));
            }

            void CompareUpdate(bool held)
            {
                tick++;
                rom.UpdateCombatFrame(entities.FrameCounter, held ? 1 : 0, interactions: true);

                string at = $"$ca cursor {cursor} ENEMY ${enemyId:x2} PART ${partId:x2} shield {shieldLevel} Double-Edged {doubleEdged} batch {batched} update {tick}";
                if (melee)
                    FailIf((byte)player.PendingSwordContact != rom[weapon + contact],
                        $"{at} weapon contact ${(byte)player.PendingSwordContact:x2}/${rom[weapon + contact]:x2}.");
                if (melee && held)
                {
                    // swordParent.s @enemyContact adds var3a to Link's damage byte after
                    // updateLinkDamageTaken. Only the next Link update consumes it.
                    swingUpdate++;
                    if (rom[0xd200] != 0)
                        FailIf(player.NativeSwordParentEnabled != rom[0xd200] ||
                            s.Memory.ReadWramByte(0xd220) != rom[0xd220] ||
                            s.Memory.ReadWramByte(0xd221) != rom[0xd221],
                            $"{at} native sword parent priority/animation " +
                            $"{player.NativeSwordParentEnabled:x2}/{rom[0xd200]:x2}, " +
                            $"{s.Memory.ReadWramByte(0xd220):x2}/{rom[0xd220]:x2}, " +
                            $"{s.Memory.ReadWramByte(0xd221):x2}/{rom[0xd221]:x2}.");
                    int pending = chargePenalty && swingUpdate == swingEnd ? pendingPenalty : 0;
                    int expectedHealth = initialHealth - (chargePenalty && swingUpdate > swingEnd ? penaltyQuarters : 0);
                    FailIf(player.IsAttacking != (rom[weapon] != 0) || player.IsAttacking != (swingUpdate < swingEnd) ||
                        rom[link + damageToApply] != pending || rom.ReadNativeByte(health) != expectedHealth,
                        $"{at} A+{swingUpdate} sword {player.IsAttacking}/{rom[weapon]} " +
                        $"ROM pending ${rom[link + damageToApply]:x2} expected ${pending:x2}, HP {rom.ReadNativeByte(health)} expected {expectedHealth}.");
                }
                var random = entities.Random.CaptureState();
                FailIf(random.Rng1 != rom[rng1] || random.Rng2 != rom[rng2] || random.Calls - seed.Calls != rom.RandomCalls - calls,
                    $"{at} RNG {random.Rng1:x2}{random.Rng2:x2}/{rom[rng1]:x2}{rom[rng2]:x2} draws {random.Calls-seed.Calls}/{rom.RandomCalls-calls}.");
                FailIf(player.HealthQuarters != rom.ReadNativeByte(health) || (player.PendingContactDamageRaw & 255) != rom[link + damageToApply] ||
                    player.InvincibilityFrames != rom[link + 0x2b] || player.KnockbackFrames != rom[link + 0x2d],
                    $"{at} Link HP {player.HealthQuarters}/{rom.ReadNativeByte(health)} pending {player.PendingContactDamageRaw}/{(sbyte)rom[link + damageToApply]} " +
                    $"inv {player.InvincibilityFrames}/{rom[link+0x2b]} recoil {player.KnockbackFrames}/{rom[link+0x2d]}.");
                var slot = entities.EnemySlots.Resolve(0);
                FailIf(entities.RoomEnemyCount != rom.ReadNativeByte(count) || (slot != null) != (rom[enemy] != 0),
                    $"{at} enemy count {entities.RoomEnemyCount}/{rom.ReadNativeByte(count)}, slot occupied {slot != null}/{rom[enemy]}.");
                // The boosted rear hit kills the second Darknut before the swing ends.
                // Keep comparing Link and the latched weapon contact after the blade disappears.
                if (slot == null)
                {
                    FailIf(!chargePenalty || hit == 0, $"{at} unexpected enemy removal.");
                    CompareSwordEnemyDeathSlots(rom, entities, enemyId, at);
                    return;
                }
                FailIf(rom[enemy + 1] != enemyId, $"{at} unexpected enemy ${rom[enemy + 1]:x2}.");
                var body = (EnemyCharacter)slot.Node;
                var (state, counter, angle) = body switch
                {
                    SwordEnemyCharacter d => ((int)d.State, d.Counter1, d.Angle),
                    LynelCharacter l => (l.State, l.Counter, l.Angle),
                    WizzrobeCharacter w => (w.State, w.Counter1, w.Angle),
                    _ => throw new InvalidOperationException($"{at} unexpected {body}.")
                };
                FailIf(state != rom[enemy + 4] || counter != rom[enemy + 6] || angle != rom[enemy + 9] ||
                    body.Position != Position(enemy), $"{at} state {state}/{rom[enemy+4]} counter {counter}/{rom[enemy+6]} " +
                    $"angle {angle}/{rom[enemy+9]} XY {body.Position}/{Position(enemy)}.");
                var child = entities.PartSlots.Resolve(0);
                bool present = rom[part] != 0;
                FailIf(present != (child != null) || present && rom[part + 1] != partId,
                    $"{at} child {child?.GetType().Name}/${rom[part + 1]:x2} active {present}.");
                if (present)
                {
                    if (spawned == 0) spawned = tick;
                    FailIf(child!.Node.Position != Position(part) || rom[part + 4] != 1,
                        $"{at} child XY {child.Node.Position}/{Position(part)} state {rom[part + 4]}.");
                }

                if (tick == 1)
                {
                    FailIf(present || state != 0, $"{at} AI ran on Troy's allocation pass.");
                    return;
                }
                if (melee)
                {
                    var darknut = (SwordEnemyCharacter)body;
                    var blade = (EnemySwordRoomEntity)child!;
                    FailIf(darknut.CollisionMode != rom[enemy + 0x25] || darknut.SwordBlocking != (rom[enemy + 0x30] == 0) ||
                        blade.CollisionEnabled != ((rom[part + 0x24] & 0x80) != 0) || blade.CollisionBounds != Bounds(part),
                        $"{at} mode {darknut.CollisionMode:x2}/{rom[enemy+0x25]:x2} block {darknut.SwordBlocking}/{rom[enemy+0x30]} " +
                        $"blade {blade.CollisionEnabled}/{rom[part+0x24]:x2} {blade.CollisionBounds}/{Bounds(part)}.");
                    FailIf(darknut.Health != rom[enemy + 0x29] || darknut.NativeHitPending != ((rom[enemy + contact] & hitMask) != 0) ||
                        darknut.InvincibilityCounter != (sbyte)rom[enemy + 0x2b] || darknut.KnockbackCounter != rom[enemy + 0x2d] ||
                        blade.InvincibilityCounter != (sbyte)rom[part + 0x2b] || blade.KnockbackCounter != rom[part + 0x2d],
                        $"{at} HP {darknut.Health}/{rom[enemy+0x29]} pending {darknut.NativeHitPending}/{rom[enemy+contact]:x2} " +
                        $"body {darknut.InvincibilityCounter},{darknut.KnockbackCounter}/{(sbyte)rom[enemy+0x2b]},{rom[enemy+0x2d]} " +
                        $"blade {blade.InvincibilityCounter},{blade.KnockbackCounter}/{(sbyte)rom[part+0x2b]},{rom[part+0x2d]}.");
                    if (hit == 0 && (rom[(block ? part : enemy) + contact] & hitMask) != 0)
                    {
                        hit = tick;
                        FailIf(rom[weapon + contact] != (block ? 4 : 1), $"{at} expected a sword contact.");
                    }
                    FailIf(blade.KnockbackCounter != 0 && blade.KnockbackAngle != rom[part + 0x2c] ||
                        darknut.KnockbackCounter != 0 && darknut.KnockbackAngle != rom[enemy + 0x2c],
                        $"{at} recoil angles blade {blade.KnockbackAngle}/{rom[part+0x2c]} body {darknut.KnockbackAngle}/{rom[enemy+0x2c]}.");
                }
                else if (present)
                {
                    var (shotState, direction, z, bounds) = child!.Node switch
                    {
                        LynelBeamRoomEntity bolt => (bolt.State, bolt.Angle, bolt.CollisionZ, bolt.CollisionBounds),
                        WizzrobeProjectile shot => (shot.State, shot.Angle, shot.ZHigh, shot.CollisionBounds),
                        _ => throw new InvalidOperationException($"{at} unexpected {child}.")
                    };
                    FailIf(shotState != rom[part + 4] || z != (sbyte)rom[part + 15] ||
                        child.Node.Visible != ((rom[part + 0x1a] & 0x80) != 0) ||
                        direction != rom[part + 9] || bounds != Bounds(part), $"{at} angle {direction}/{rom[part+9]} bounds {bounds}/{Bounds(part)}.");
                    if (hit == 0 && (rom[part + contact] & hitMask) != 0)
                    {
                        hit = tick;
                        FailIf(hit <= spawned || (rom[part + contact] & 0x7f) != (guarded ? shieldLevel : 0),
                            $"{at} expected the first shot to reach Link in flight, collision ${rom[part+contact]:x2}.");
                        if (child.Node is WizzrobeProjectile && !guarded)
                            FailIf(rom[link + contact] == 0 || player.NativeContactMask != rom[link + contact],
                                $"{at} actual Wizzrobe body-contact reaction flags differ.");
                    }
                    if (child.Node is WizzrobeProjectile projectile)
                        FailIf(entities.PartSlots.ReadPublishedEnabled(child!) != rom[part] ||
                            projectile.PendingCollision != ((rom[part + contact] & hitMask) != 0) ||
                            projectile.InvincibilityCounter != (sbyte)rom[part + 0x2b] ||
                            projectile.State != 0 && (rom[part + 0x24] & 0x80) != 0 && projectile.NativeReactionMask != rom[part + 0x3e],
                            $"{at} Wizzrobe shot contact {projectile.PendingCollision}/{rom[part+contact]:x2} inv {projectile.InvincibilityCounter}/{(sbyte)rom[part+0x2b]}.");
                    if (child.Node is LynelBeamRoomEntity boltEntity)
                        FailIf(boltEntity.Palette != (rom[part + 0x1c] & 7), $"{at} Lynel beam palette.");
                }
            }

            Step(3);
            if (melee)
            {
                int side = rom[enemy + 8] ^ (block ? 0 : 2);
                PlaceLink(Position(enemy).Floor() + OracleObjectMath.CardinalVector(side * 8) * (block ? 22 : 16), side ^ 2);
                Step(press: true);
                Step(2, hold: true);
            }
            else
            {
                while (spawned == 0 && tick < maxWait) Step();
                FailIf(spawned == 0, $"No PART ${partId:x2} in {maxWait} updates.");
                int angle = rom[part + 9];
                PlaceLink(Position(part).Floor() + OracleObjectMath.CardinalVector(angle) * 24, (angle >> 3) ^ 2);
            }
            for (int i = 0; i < maxContactWait && hit == 0; i++)
                Step(press: shieldLevel != 0 && i == 0, hold: melee || shieldLevel != 0);
            FailIf(hit == 0, $"No collision in case {cursor}, enemy {Position(enemy)} part {Position(part)} Link {Position(link)}.");
            Step(2, hold: melee || shieldLevel != 0);
            if (melee)
            {
                FailIf(block ? rom[enemy + 0x29] != 6 || rom[part + 0x2d] != 9 || player.KnockbackFrames == 0
                    : rom[enemy + 0x29] != (doubleEdged ? 0 : 7) || rom[enemy + 0x2d] == 0,
                    $"Missing Darknut block or rear sword damage at cursor {cursor}, Double-Edged {doubleEdged}, HP {rom[enemy + 0x29]}.");
                Step(swingEnd + followUpUpdates - swingUpdate, hold: true);
            }
            else FailIf(rom[part] != 0 || (player.HealthQuarters == initialHealth) != guarded,
                $"Expected PART ${partId:x2} deletion and shield level {shieldLevel} guarded={guarded}.");
        }
        finally { root.Free(); }
    }
}
