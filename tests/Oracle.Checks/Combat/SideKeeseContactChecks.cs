using Oracle.Core;
using System.Security.Cryptography;

internal static class SideKeeseContactChecks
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

        VerifyCase("ladder-right", new(0x2880, 0x2880), 0x23, 0x28, "c2b87d3dc2257ef36542f540aa356a851fac7fcbf784abf1fccd928e28117976");
        VerifyCase("ladder-vertical", new(0x2880, 0x2880), 0x28, 0x26, "0def03e02ecc0dbe9761da5222d009b03c05e33aeec3799c4e1d2afe854215b6");
        VerifyCase("fall-left", new(0x7880, 0x4880), 0x7d, 0x48, "a164904e27e918593c18a26f50670266c3af744f024cfe7dcd6a6809653545b4");
        VerifyCase("aperture-miss", new(0x2880, 0x2880), 0x1c, 0x28, "7b1e5670993f842a86eecbaea96875f0a75e5f0488e8d62ba0924640f40eea73");
        return;

        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));

        void VerifyCase(string name, WalkingPosition position, byte foeX, byte foeY, string digest)
        {
            var movement = new SideViewWalking(walking, collision, terrain, position, facing: 1);
            var vitality = new LinkVitality();
            var flock = new KeeseFlock(motion, collision, new OracleRandom(0x715a),
                [new(0x10, 0, 0x32, 0, foeY, foeX)]);
            flock.Tick();
            using var trace = new MemoryStream();
            using var writer = new BinaryWriter(trace);
            for (var tick = 0; tick < 24; tick++)
            {
                vitality.BeginTick();
                movement.Tick(DPad.None, vitality);
                flock.Tick(tick);
                flock.TryContact(body, vitality, movement.Position);
                writer.Write(movement.Position.Y);
                writer.Write(movement.Position.X);
                writer.Write([(byte)vitality.Health, vitality.PendingDamage, (byte)vitality.Invulnerability,
                    vitality.KnockbackAngle, (byte)vitality.Knockback, (byte)movement.Facing,
                    movement.Airborne ? (byte)1 : (byte)0]);
            }
            var hash = Convert.ToHexString(SHA256.HashData(trace.ToArray())).ToLowerInvariant();
            if (hash != digest)
                throw new InvalidDataException($"Native side contact {name} differs: {hash}.");
        }
    }
}
