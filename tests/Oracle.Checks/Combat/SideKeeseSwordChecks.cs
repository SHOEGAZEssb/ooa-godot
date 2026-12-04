using Oracle.Core;
using System.Security.Cryptography;

internal static class SideKeeseSwordChecks
{
    internal static void Verify(string directory)
    {
        const Game game = Game.Ages;
        using var tileBytes = Open("ages.orat");
        var selected = RoomTilesetCatalog.Read(tileBytes, game).AgesRoom(7, 0x10);
        using var layoutBytes = Open("ages.orly");
        var layout = LayoutPack.Read(layoutBytes, game).Get(selected.Layout);
        using var properties = Open($"ages-metatiles-{MetatileProperties.Key(selected)}.ormt");
        var (collision, terrain) = MetatileProperties.Read(properties, game, selected).Compose(layout, true);
        using var walkingBytes = Open("ages.orwk");
        var walking = GroundWalking.Read(walkingBytes, game);
        using var motionBytes = Open("ages.orfl");
        var motion = ActorMotion.Read(motionBytes, game);
        using var art = Open("ages-keese.orke");
        var body = KeeseArtwork.Read(art).Contact;


        using var swordBytes = Open("ages-link-swing.orsw");
        var artwork = LinkSwordArtwork.Read(swordBytes, game);
        VerifyCase("floor-hit", new(0x7880, 0x4980), 0x88, 0x49, 1, "e94e1b1c0850593f45ad987726de8ad0a5b48b6d74e054b5938500d54c9e15bd");
        VerifyCase("floor-miss", new(0x7880, 0x4980), 0xa8, 0x49, 1, "19d2ea2500da39466a1258e0fc8b8f0d73580f005d545c349a4350d1c6e72b72");
        VerifyCase("ladder-tap", new(0x2880, 0x2880), 0x28, 0x18, 0, "447d4905c66a1af5796abcef44265ca3230d7c6d94adcded95b598e6516b916e");
        return;

        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));

        void VerifyCase(string name, WalkingPosition position, byte foeX, byte foeY, byte facing, string digest)
        {
            var movement = new SideViewWalking(walking, collision, terrain, position, facing);
            var vitality = new LinkVitality();
            var sword = new LinkSwordSwing();
            var flock = new KeeseFlock(motion, collision, new OracleRandom(0x715a),
                [new(0x10, 0, 0x32, 0, foeY, foeX)]);
            flock.Tick();
            var foe = flock.Actors.Single();
            using var trace = new MemoryStream();
            using var writer = new BinaryWriter(trace);
            for (var tick = 0; tick < 60; tick++)
            {
                vitality.BeginTick();
                if (sword.Tick(tick == 0, available: true, vitality.Knockback == 0))
                    flock.StartSwordSound();
                movement.Tick(DPad.None, vitality);
                flock.Tick(tick);
                if (sword.Active)
                    flock.TrySword(artwork.BladeAt(movement.Position, movement.Facing, sword.Phase), movement.Position, body);
                flock.TryContact(body, vitality, movement.Position);
                writer.Write(movement.Position.Y);
                writer.Write(movement.Position.X);
                writer.Write([(byte)vitality.Health, (byte)movement.Facing, movement.Airborne ? (byte)1 : (byte)0,
                    sword.Active ? (byte)1 : (byte)0, sword.Active ? (byte)0x84 : (byte)0,
                    foe.Defeat.Age < 0 ? (byte)1 : (byte)0, (byte)foe.Health, (byte)foe.KnockbackTicks,
                    (byte)flock.EnemyCount, foe.Defeat.Frame is not null ? (byte)1 : (byte)0]);
            }
            var hash = Convert.ToHexString(SHA256.HashData(trace.ToArray())).ToLowerInvariant();
            if (hash != digest)
                throw new InvalidDataException($"Native side sword {name} differs: {hash}.");
        }
    }
}
