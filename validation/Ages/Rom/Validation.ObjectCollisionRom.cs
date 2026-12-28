
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedInteractionContactRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var memory = session.Rooms.RuntimeState;
                var player = root._scene.Player;
                player.WarpTo(new(80.25f,64.5f));
                var native = new ObjectCollisionRom(game);
                native[0xd00b] = 64; native[0xd00d] = 80;
                native[0xd026] = native[0xd027] = 6;
                const int actor = 0xd240;
                native[actor+0x26] = 4; native[actor+0x27] = 6;
                int grab = game == OracleGame.Ages ? 0xcc5a : 0xcc75;
                int death = game == OracleGame.Ages ? 0xcdd5 : 0xcc34;
                int gated = game == OracleGame.Ages ? 0x1c28 : 0x1bee;
                int ignoreZ = game == OracleGame.Ages ? 0x1c6f : 0x1c35;
                foreach (int z in new[] {-9,-8,-7,-6,0,6,7,8,127,-128})
                foreach (int dx in new[] {-13,-12,-11,0,11,12,13})
                foreach (int g in new[] {0,0x41,0x83})
                foreach (int dead in new[] {0,1})
                foreach (bool ignore in new[] {false,true})
                {
                    native[grab] = (byte)g; native[death] = (byte)dead;
                    memory.SetField("wLinkGrabState",(byte)g); memory.SetField("wLinkDeathTrigger",(byte)dead);
                    native[actor+0x0b] = 64; native[actor+0x0d] = (byte)(80+dx);
                    native[actor+0x0f] = unchecked((byte)z);
                    var bounds = new Rect2(new Vector2(80+dx-6,64-4),new Vector2(12,8));
                    bool expected = native.Call(ignore ? ignoreZ : gated,actor);
                    FailIf(player.NativeInteractionOverlaps(bounds,z,ignore) != expected,
                        $"{game}: native interaction contact z={z}, dx={dx}, grab=${g:x2}, death={dead}, ignore={ignore} differs.");
                }
                memory.SetField("wLinkGrabState",0); memory.SetField("wLinkDeathTrigger",0);
            });
    }

    [Godot.IgnoreMember]
    private void ValidateObjectCollisionGeometryRom()
    {
        var rom = new ObjectCollisionRom();
        int cases = 0;
        foreach (int axis in new[] { 0, 1 })
        foreach (int radiusA in new[] { 0, 1, 6, 127, 128, 255 })
        for (int radiusB = 0; radiusB < 256; radiusB++)
        for (int delta = 0; delta < 256; delta++)
        {
            int origin = delta % 3 == 0 ? 0 : delta % 3 == 1 ? 127 : 255;
            Vector2 target = new(origin, origin), other = target;
            other[axis] = (origin + delta) & 255;
            Vector2 a = Vector2.One, b = Vector2.One;
            a[axis] = radiusA; b[axis] = radiusB;
            rom[0xd08b] = (byte)target.Y; rom[0xd08d] = (byte)target.X;
            rom[0xd0a6] = (byte)a.Y; rom[0xd0a7] = (byte)a.X;
            rom[0xd60b] = (byte)other.Y; rom[0xd60d] = (byte)other.X;
            rom[0xd626] = (byte)b.Y; rom[0xd627] = (byte)b.X;
            bool expected = rom.Call(ObjectCollisionRom.Overlap);
            // different low bytes must not change the integer hitbox comparison.
            Rect2 boundsA = new(target + Vector2.One * 0.25f - a, a * 2);
            Rect2 boundsB = new(other + Vector2.One * 0.75f - b, b * 2);
            FailIf(RoomEntityManager.ObjectCollisionXYOverlaps(boundsA, boundsB) != expected,
                $"ROM XY axis={axis}, radii=${radiusA:x2}/${radiusB:x2}, origin=${origin:x2}, delta=${delta:x2}.");
            cases++;
        }
        // Link's shared body helper is another consumer of the same byte arithmetic.
        for (int radius = 0; radius < 256; radius++)
        for (int delta = 0; delta < 256; delta++)
        {
            rom[0xd08b] = rom[0xd60b] = 64;
            rom[0xd08d] = 0; rom[0xd60d] = (byte)delta;
            rom[0xd0a6] = rom[0xd627] = rom[0xd626] = 6;
            rom[0xd0a7] = (byte)radius;
            bool expected = rom.Call(ObjectCollisionRom.Overlap);
            FailIf(Player.EnemyCollisionOverlaps(new(delta, 64), new(new(-radius, 58), new(radius * 2, 12))) != expected,
                $"ROM Link body radius=${radius:x2}, delta=${delta:x2}.");
            cases++;
        }
        rom[0xd00b] = rom[0xd08b] = 64;
        rom[0xd00d] = rom[0xd08d] = 80;
        rom[0xd026] = rom[0xd027] = rom[0xd0a6] = rom[0xd0a7] = 6;
        for (int firstZ = 0; firstZ < 256; firstZ++)
        for (int secondZ = 0; secondZ < 256; secondZ++)
        {
            rom[0xd00f] = (byte)firstZ; rom[0xd08f] = (byte)secondZ;
            bool expected = rom.Call(ObjectCollisionRom.LinkOverlap);
            FailIf(RoomEntityManager.ObjectCollisionZOverlaps(firstZ, secondZ, 7) != expected,
                $"ROM height check Z=${firstZ:x2}/${secondZ:x2}.");
            cases++;
        }
        // Zero radii on both axes still admit the other object's bounds.
        // This is the geometry used by the small Maku bubble frame in Seasons.
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        {
            var pointRom = new ObjectCollisionRom(game);
            int overlap = game == OracleGame.Ages ? ObjectCollisionRom.Overlap : 0x1d18;
            Vector2 point = new(70, 44), radius = new(6, 9);
            pointRom[0xd08b] = (byte)point.Y;
            pointRom[0xd08d] = (byte)point.X;
            pointRom[0xd626] = (byte)radius.Y;
            pointRom[0xd627] = (byte)radius.X;
            for (int y = -10; y <= 10; y++)
            for (int x = -7; x <= 7; x++)
            {
                var center = point + new Vector2(x, y);
                pointRom[0xd60b] = (byte)center.Y;
                pointRom[0xd60d] = (byte)center.X;
                FailIf(RoomEntityManager.ObjectCollisionXYOverlaps(new(point, Vector2.Zero),
                    new(center - radius, radius * 2)) != pointRom.Call(overlap),
                    $"{game}: a zero-radius target disagrees with ROM at delta ({x}, {y}).");
                cases++;
            }
            // Normal enemy melee scans use the same integer, asymmetric hitbox
            // comparison as the object collision routine, including spin attacks.
            Vector2 enemyCenter = new(104.5f, 104.5f);
            Vector2 enemyRadius = new(6, 6), swordRadius = new(9, 9);
            Rect2 enemyBounds = new(enemyCenter - enemyRadius, enemyRadius * 2);
            var combat = new EnemyCombatComponent(() => false, () => enemyBounds,
                (_, _) => true, _ => false, _ => { }, () => null);
            pointRom[0xd08b] = pointRom[0xd08d] = 104;
            pointRom[0xd0a6] = pointRom[0xd0a7] = 6;
            pointRom[0xd626] = pointRom[0xd627] = 9;
            foreach (int axis in new[] { 0, 1 })
            foreach (int delta in new[] { -16, -15, -14, 14, 15, 16 })
            foreach (float fractional in new[] { 0f, .25f, .75f })
            {
                Vector2 swordCenter = new(104 + fractional, 104 + fractional);
                swordCenter[axis] += delta;
                pointRom[0xd60b] = (byte)swordCenter.Y;
                pointRom[0xd60d] = (byte)swordCenter.X;
                Rect2 swordBounds = new(swordCenter - swordRadius, swordRadius * 2);
                bool expected = pointRom.Call(overlap);
                FailIf(combat.ApplySwordHit(swordBounds, swordCenter, 2, EnemyKnockbackStrength.Low,
                    new List<RoomEntitySpawn>(), true) != expected,
                    $"{game}: shared enemy melee collision differs at axis {axis}, delta {delta}, fraction {fractional}.");
                cases++;
            }
        }
        GD.Print($"Validated {cases} ROM object XY/Link-body/Z collision cases including fractional positions, byte wrapping and asymmetric edges.");
    }
}
