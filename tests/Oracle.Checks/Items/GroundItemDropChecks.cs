using System.Security.Cryptography;
using Oracle.Core;

internal static class GroundItemDropChecks
{
    internal static void Verify()
    {
        Verify(0, false, 515, "3455A6E8BE1C7B858DAC239285E59507C1246C82753FA719BFB51E704EFBB823");
        Verify(1, false, 516, "DC1FB5B7222117E74BEF45F4746ECA19769A8EEEB48C03A181394B397E0A82B6");
        Verify(0, true, 20, "953984BE389116A3DA02F81A5C6FADD9C7EC6140F5259AF7FD16510B2CD62CC8");
        Verify(1, true, 20, "953984BE389116A3DA02F81A5C6FADD9C7EC6140F5259AF7FD16510B2CD62CC8");

        static void Verify(byte slot, bool pickup, int expectedTick, string expectedHash)
        {
            var position = new WalkingPosition(0x7800, 0x4800);
            var drop = new GroundItemDrop(1, position, slot);
            var link = pickup ? position : position with { X = 0x5800 };
            var tick = 0;
            byte health = 4;
            using var trace = new MemoryStream();
            using var writer = new BinaryWriter(trace);
            while (!drop.Removed && tick < 560)
            {
                if (drop.Tick(++tick, link))
                    health += 4;
                // Same field order as trace_dropped_items.py.
                writer.Write((byte)(drop.Removed ? 0 : 1));
                writer.Write(drop.State);
                writer.Write(drop.Countdown);
                writer.Write(drop.Z);
                writer.Write(drop.SpeedZ);
                writer.Write(drop.OamMode);
                writer.Write((byte)(drop.Removed ? 0 : drop.CanCollect ? 0x81 : 1));
                writer.Write((byte)(drop.Removed ? 0 : 4));
                writer.Write((byte)(drop.Removed ? 0 : 4));
                writer.Write(health);
            }
            var hash = Convert.ToHexString(SHA256.HashData(trace.ToArray()));
            if (tick != expectedTick || hash != expectedHash)
                throw new InvalidDataException($"Native drop differed: slot={slot}, pickup={pickup}, {tick}, {hash}.");
        }
    }
}
