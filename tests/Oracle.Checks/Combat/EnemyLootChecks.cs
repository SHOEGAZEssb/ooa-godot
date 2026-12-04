using System.Security.Cryptography;
using Oracle.Core;

internal static class EnemyLootChecks
{
    internal static void Verify(string directory)
    {
        using var pack = File.OpenRead(Path.Combine(directory, "seasons.orir"));
        var rules = ItemDropRules.Read(pack, Game.Seasons);
        var random = new OracleRandom(0x0117);
        var parts = new RoomGroundDrops();
        var darknessSword = new object();
        var puff = new EnemyDefeatPuff();
        var loot = new EnemyLootSource(0x48, new(0x5000, 0x6800), puff);
        var link = new WalkingPosition(0x2f00, 0x6800);
        parts.ReserveLinkedPart(darknessSword);
        puff.Advance();
        parts.AddSmoke(loot);
        parts.ReleaseLinkedPart(darknessSword);

        using var trace = new MemoryStream();
        using var writer = new BinaryWriter(trace);
        var vitality = new LinkVitality();
        var wallet = new RupeeWallet();
        for (var tick = 14; tick <= 56; tick++)
        {
            if (tick != 14)
                puff.Advance();
            parts.Tick(tick, link, vitality, wallet, source => rules.RollEnemy(source.Enemy, random, _ => true));

            writer.Write((byte)(puff.CountsAsEnemy ? 2 : 1));
            writer.Write(random.State);
            if (parts.Active.SingleOrDefault() is not { } drop)
            {
                writer.Write(new byte[13]);
                continue;
            }

            writer.Write(drop.Slot);
            writer.Write(drop.Kind);
            writer.Write(drop.State);
            writer.Write(drop.Countdown);
            writer.Write((byte)0); // item part counter2
            writer.Write((byte)(drop.Position.Y >> 8));
            writer.Write((byte)(drop.Position.X >> 8));
            writer.Write(drop.Z);
            writer.Write(drop.SpeedZ);
            writer.Write(drop.OamMode);
            writer.Write((byte)(drop.State == 0 ? 0 : drop.CanCollect ? 0x81 : 1));
        }

        // Native Darknut's sword occupied slot zero when the smoke was allocated;
        // the original loot takes slot one even after slot zero becomes free.
        var hash = Convert.ToHexString(SHA256.HashData(trace.ToArray()));
        if (hash != "318A6323349FE677DA697871A5AC8F80EAE3D63DB0E11137EBB03AE6DB9D4E70")
            throw new InvalidDataException($"Native smoke-to-loot trace differs: {hash}.");
    }
}
