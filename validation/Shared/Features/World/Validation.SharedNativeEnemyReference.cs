namespace Oracles;

public sealed partial class ValidationRoot
{
    private static BraceletRom SharedNativeEnemyReference(RoomSession rooms, Player player, int id)
    {
        var game = rooms.SaveData.Game;
        var clean = ValidationRom.LoadCleanUs(game);
        int properties = game == OracleGame.Ages ? 0xfdd4b : 0xfdd71;
        var native = new BraceletRom(rooms.CurrentRoom,player.PrecisePosition,2,0xff,game:game);
        native.LoadSave(rooms.SaveData);
        native[0xcbca] = 1; // both fixtures disable contact while comparing AI and producer order.
        // keep the resident item-drop sheet and add this native enemy sheet.
        native[0xcc0a] = clean.Span[properties + id * 4];
        native[0xcc2d] = (byte)rooms.ActiveGroup;
        int target = game == OracleGame.Ages ? 0xffb0 : 0xffae;
        native[target] = (byte)player.Position.Y; native[target + 1] = (byte)player.Position.X;
        native[target + 2] = (byte)player.Position.Y; native[target + 3] = (byte)player.Position.X;
        return native;
    }

    // partCode1d's source-linked state and its own recoil bytes survive
    // independently of the enemy body. Check the actual owner in both ROMs.
    private static void CompareEnemySwordPayload(BraceletRom native, RoomEntityManager entities, EnemySwordRoomEntity blade, int address, string context)
    {
        FailIf(entities.PartSlots.ReadPublishedEnabled(blade) != native[address] ||
            native[address + 1] != PartId.EnemySword || native[address + 2] != 0 ||
            blade.NativeState != native[address + 4] || blade.NativeParentId != native[address + 0x30] ||
            blade.Node.Visible != ((native[address + 0x1a] & 0x80) != 0) ||
            blade.InvincibilityCounter != unchecked((sbyte)native[address + 0x2b]) ||
            blade.KnockbackAngle != native[address + 0x2c] || blade.KnockbackCounter != native[address + 0x2d],
            $"{context}: native sword payload state, owner ID, visibility or recoil differs.");
        FailIf(blade.NativeParentAddress != native.Word(address + 0x16) ||
            blade.NativeCollisionRadii is not { } radii ||
            radii.Y != native[address + 0x26] || radii.X != native[address + 0x27] ||
            blade.NativeCollisionType != native[address + 0x24] ||
            blade.NativeCollisionMode != native[address + 0x25] || blade.NativeDamage != native[address + 0x28],
            $"{context}: native enemy blade parent address or actual collision geometry differs.");
    }

    // fill vacant dynamic pages independently with silent exclamation marks.
    // the default lifetime keeps the pool full at contact and frees it before the swing ends.
    private static void FillClinkSlots(RoomEntityManager entities, Func<int, byte> read,
        Action<int, byte> write, byte lifetime = 10)
    {
        const int first = 0xd240, last = 0xdf40, stride = 0x100;
        const int mark = 0x9f, counter = 6, y = 11, x = 13, position = 24;
        while (entities.InteractionSlotAvailable)
            entities.TryCreateInteractionEntity(new ExclamationMarkSpawn(new(position, position),
                Duration: lifetime, PlaySound: false));
        for (int slot = first; slot <= last; slot += stride)
        {
            if (read(slot) != 0) continue;
            write(slot, 1);
            write(slot + 1, mark);
            write(slot + counter, lifetime);
            write(slot + y, position);
            write(slot + x, position);
        }
    }

    private static void CheckBlockedClink(RoomEntityManager entities, BraceletRom rom,
        bool full, int update, int hit, string at)
    {
        const int first = 0xd240, last = 0xdf40, stride = 0x100, clink = 0x07;
        bool vacancy = false, spawned = false;
        for (int slot = first; slot <= last; slot += stride)
        {
            if (rom[slot] == 0) vacancy = true;
            else if (rom[slot + 1] == clink) spawned = true;
        }
        bool visibleOrPending = entities.Entities<ClinkEffect>().Count != 0;
        if (full)
        {
            FailIf(spawned || visibleOrPending || vacancy != entities.InteractionSlotAvailable ||
                update == hit && vacancy, $"{at} full INTERACTION pool must skip INTERAC $07 without retrying.");
        }
        else if (update == hit)
            FailIf(!spawned || !visibleOrPending, $"{at} expected INTERAC $07 on contact.");
    }

    // Both sword replays start with a single blade in slot 0. enemyDie must
    // allocate the puff in slot 1 before partCode1d releases slot 0.
    private static void CompareSwordEnemyDeathSlots(BraceletRom rom, RoomEntityManager entities, int enemyId, string at)
    {
        const int blade = 0xd0c0, puff = 0xd1c0, destroyed = 0x02;
        var first = entities.PartSlots.Resolve(0);
        var second = entities.PartSlots.Resolve(1);
        FailIf(rom[blade] != 0 || first != null || rom[puff] == 0 || rom[puff + 1] != destroyed ||
            rom[puff + 2] != enemyId || second?.Node is not EnemyDeathPuffEffect effect || effect.EnemyId != enemyId,
            $"{at} expected empty slot 0 and PART ${destroyed:x2}:${enemyId:x2} in slot 1, " +
            $"got {first?.GetType().Name}/{second?.GetType().Name}, ROM ${rom[blade + 1]:x2}/${rom[puff + 1]:x2}:${rom[puff + 2]:x2}.");
    }
}
