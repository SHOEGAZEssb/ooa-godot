namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateMaskedMoblinCombatRom()
    {
        foreach (var (block, full) in new[] { (true, false), (false, false), (true, true) })
        foreach (bool batched in BothRomHostSchedules)
            ReplayMaskedMoblinSwing(block, batched, full);
    }

    private void ReplayMaskedMoblinSwing(bool block, bool batched, bool full)
    {
        const int room = 0x60, maskedMoblin = 0x4a, enemySword = 0x1d, spawnX = 0x48, spawnY = 0x28;
        const int blockDistance = 25, rearDistance = 16, moblinHealth = 2;
        const int control = 0xcbca, scrollMode = 0xcd00, enemyCount = 0xcdd1;
        const int moblin = 0xd080, blade = 0xd0c0, link = 0xd000, parent = 0xd200, weapon = 0xd600;
        const int id = 1, state = 4, direction = 8, facingAngle = 9, y = 10, x = 12;
        const int collision = 0x24, mode = 0x25, hp = 0x29, guard = 0x30, activeBit = 0x80;
        const int health = 0xc6aa, damage = 0x25, contact = 0x2a, invincibility = 0x2b, angle = 0x2c, recoil = 0x2d;
        const int initialHealth = 12, doubleEdged = (int)RingId.DoubleEdged, penalty = 4, pending = 0xf8;
        const int rng1 = 0xff94, rng2 = 0xff95, attack = 1, setupUpdates = 2, swingFrames = 17;
        const int linkRecoilFrames = 8, moblinRecoilFrames = 9;
        const int swingEnd = swingFrames + 1, damageUpdate = swingEnd + 1;
        const byte frontSeed = 0x34, rearSeed = 0x43, highSeed = 0x12;
        var expectedContact = block ? SwordContactFlags.EnemySword : SwordContactFlags.Enemy;

        ReinitializeGameplayForValidation();
        LoadValidationRoom(0, room);
        // group0Map60EnemyObjectData starts with a fixed $4a:$00 at X$48 Y$28.
        // Isolate it before state zero so only its blade and Link can make contact.
        var first = _entities.EnemySlots.Resolve(0)!;
        var enemy = (SwordEnemyCharacter)first.Node;
        FailIf(enemy.Record is not { Id: maskedMoblin, SubId: 0 } || enemy.Position != new Vector2(spawnX, spawnY),
            "Ages $0:$60 must start with the fixed sword Masked Moblin.");
        foreach (var other in _entities.EntityAdapters<IRoomEntity>().Where(e => e != first).ToArray())
            _entities.RetireEntity(other);
        _inventory.GiveTreasure(TreasureId.Sword, 1);
        _inventory.EquipA(TreasureId.Sword);
        _inventory.EquipB(0);
        _inventory.GiveTreasure(TreasureId.RingBox, 1);
        _inventory.GrantAppraisedRingForDebug(doubleEdged);
        FailIf(!_inventory.SetRingBoxSlotFromList(0, doubleEdged) || !_inventory.EquipRingAt(0),
            "Ages $0:$60 could not equip the Double-Edged Ring.");
        _inventory.SetScriptedHealth(initialHealth);
        _player.WarpTo(new(spawnX, spawnY + (block ? blockDistance : rearDistance)));
        _player.Face(Vector2I.Up);
        FailIf(_collision.Collides(_player.Position), "Ages $0:$60 sword approach is not walkable.");

        var rom = SharedNativeEnemyReference(_rooms, _player, maskedMoblin);
        rom[control] = 0; // enable Link contact
        rom[scrollMode] = 1;
        rom[link + direction] = rom[link + facingAngle] = 0;
        rom.InitializeWalkingAnimation();
        rom[enemyCount] = 1;
        rom[moblin] = 1;
        rom[moblin + id] = maskedMoblin;
        rom[moblin + y + 1] = spawnY;
        rom[moblin + x + 1] = spawnX;
        // The first wandering route faces down for the block, up for the rear hit.
        var seed = _random.CaptureState() with { Rng1 = block ? frontSeed : rearSeed, Rng2 = highSeed };
        _random.RestoreState(seed);
        rom[rng1] = seed.Rng1;
        rom[rng2] = seed.Rng2;
        int update = -setupUpdates, contacted = -1, ended = -1, debited = -1;
        Vector2 Position(int at) => new(rom.Word(at + x) / 256f, rom.Word(at + y) / 256f);

        void Compare()
        {
            update++;
            bool held = update > 0;
            rom.UpdateCombatFrame(_entities.FrameCounter, held ? attack : 0, interactions: full);
            string at = $"Ages $0:$60 $4a:$00 block={block} full={full} batch={batched} A+{update}";
            int flags = rom[weapon + contact];
            if (flags != 0 && contacted < 0) contacted = update;
            if (block && held) CheckBlockedClink(_entities, rom, full, update, contacted, at);
            if (held && rom[parent] == 0 && ended < 0) ended = update;
            if (rom[health] != initialHealth && debited < 0) debited = update;
            FailIf((byte)_player.PendingSwordContact != flags || _player.IsAttacking != (rom[parent] != 0) ||
                _player.IsAttacking != (rom[weapon] != 0) || _player.IsAttacking && _player.SwordState != SwordActionState.Swing,
                $"{at} sword {_player.SwordState}/{rom[parent + state]} flags ${(byte)_player.PendingSwordContact:x2}/${flags:x2}.");
            if (rom[parent] != 0)
                FailIf(_player.NativeSwordParentEnabled != rom[parent] ||
                    _runtimeState.ReadWramByte(parent + 0x20) != rom[parent + 0x20] ||
                    _runtimeState.ReadWramByte(parent + 0x21) != rom[parent + 0x21],
                    $"{at} Double-Edged native sword parent priority/animation " +
                    $"{_player.NativeSwordParentEnabled:x2}/{rom[parent]:x2}, " +
                    $"{_runtimeState.ReadWramByte(parent + 0x20):x2}/{rom[parent + 0x20]:x2}, " +
                    $"{_runtimeState.ReadWramByte(parent + 0x21):x2}/{rom[parent + 0x21]:x2}.");
            int queued = SomariaPrivate<int>(_player, "_pendingSwordKnockbackFrames");
            FailIf(queued != rom[weapon + recoil] ||
                queued != 0 && SomariaPrivate<int>(_player, "_pendingSwordKnockbackAngle") != rom[weapon + angle] ||
                _player.KnockbackFrames != rom[link + recoil] ||
                _player.KnockbackFrames != 0 && SomariaPrivate<int>(_player, "_enemyKnockbackAngle") != rom[link + angle] ||
                _player.InvincibilityFrames != (sbyte)rom[link + invincibility] || _player.PrecisePosition != Position(link),
                $"{at} weapon recoil {queued}/{rom[weapon + recoil]}, Link recoil {_player.KnockbackFrames}/{rom[link + recoil]}, " +
                $"XY {_player.PrecisePosition}/{Position(link)}.");
            FailIf((_player.PendingContactDamageRaw & 255) != rom[link + damage] || _player.HealthQuarters != rom[health],
                $"{at} Link pending ${_player.PendingContactDamageRaw & 255:x2}/${rom[link + damage]:x2}, HP {_player.HealthQuarters}/{rom[health]}.");
            var part = _entities.PartSlots.Resolve(0) as EnemySwordRoomEntity;
            FailIf((part != null) != (rom[blade] != 0) || (_entities.EnemySlots.Resolve(0) != null) != (rom[moblin] != 0),
                $"{at} body or blade lifetime differs.");
            if (rom[moblin] == 0)
                CompareSwordEnemyDeathSlots(rom, _entities, maskedMoblin, at);
            if (part != null)
            {
                CompareEnemySwordPayload(rom, _entities, part, blade, at);
                FailIf(rom[blade + id] != enemySword || part.Node.Position != Position(blade) ||
                    part.CollisionEnabled != ((rom[blade + collision] & activeBit) != 0) ||
                    part.InvincibilityCounter != (sbyte)rom[blade + invincibility] ||
                    part.KnockbackCounter != rom[blade + recoil] ||
                    part.KnockbackCounter != 0 && part.KnockbackAngle != rom[blade + angle],
                    $"{at} blade XY {part.Node.Position}/{Position(blade)} recoil {part.KnockbackCounter}/{rom[blade + recoil]}.");
            }
            if (rom[moblin] != 0)
            {
                CompareSwordEnemyPhysicalFields(_gameplaySession!, _player, 0, enemy, address => rom[address], moblin);
                FailIf(enemy.SwordBlocking != (rom[moblin + guard] == 0) || enemy.CollisionMode != rom[moblin + mode] ||
                    enemy.Position != Position(moblin) || enemy.Health != rom[moblin + hp] ||
                    enemy.NativeHitPending != ((rom[moblin + contact] & activeBit) != 0) ||
                    enemy.InvincibilityCounter != (sbyte)rom[moblin + invincibility] ||
                    enemy.KnockbackCounter != rom[moblin + recoil] ||
                    enemy.KnockbackCounter != 0 && enemy.KnockbackAngle != rom[moblin + angle],
                    $"{at} body mode {enemy.CollisionMode:x2}/{rom[moblin + mode]:x2} HP {enemy.Health}/{rom[moblin + hp]} " +
                    $"XY {enemy.Position}/{Position(moblin)} recoil {enemy.KnockbackCounter}/{rom[moblin + recoil]}.");
            }
            if (update == contacted && held)
                FailIf(flags != (byte)expectedContact || (rom[(block ? blade : moblin) + contact] & activeBit) == 0 ||
                    (block ? queued != linkRecoilFrames || enemy.KnockbackCounter != 0 || enemy.Health != moblinHealth :
                        queued != 0 || !enemy.NativeHitPending || enemy.Health != 0),
                    $"{at} unexpected first contact ${flags:x2}.");
            if (block && contacted > 0 && update == contacted + 1)
                FailIf(enemy.KnockbackCounter != moblinRecoilFrames || _player.KnockbackFrames != linkRecoilFrames, $"{at} missing blade recoil transfer.");
            if (update == ended && held)
                FailIf(rom[link + damage] != (block ? 0 : pending) || rom[health] != initialHealth,
                    $"{at} unexpected Double-Edged publication.");
        }

        StepGameplayUpdates(setupUpdates, Vector2.Zero, batched: batched, afterUpdate: Compare);
        FailIf(enemy.SwordBlocking != block || RandomDiffers(seed, rom[rng1], rom[rng2], rom.RandomCalls),
            "Ages $4a:$00 failed to select the intended guard angle with the native RNG.");
        if (full) FillClinkSlots(_entities, address => rom[address], (address, value) => rom[address] = value);
        var sounds = _sound.AttachPlayRequestAudit();
        StepGameplayUpdates(damageUpdate + 1, Vector2.Zero, ["attack"], ["attack"], batched, Compare);
        FailIf(full && (!_entities.InteractionSlotAvailable || sounds.Requests.Contains(SoundId.SndClink) ||
            rom.Sounds.Contains(SoundId.SndClink)), "Ages $4a:$00 expected released interaction slots and no delayed clink.");
        FailIf(contacted <= 0 || ended != swingEnd || debited != (block ? -1 : damageUpdate) ||
            _player.HealthQuarters != initialHealth - (block ? 0 : penalty),
            $"Ages $4a:$00 block={block} first contact {contacted}, swing end {ended}, health debit {debited}.");
    }
}
