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
