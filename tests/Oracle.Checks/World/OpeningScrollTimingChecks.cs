using Oracle.Core;

internal static class OpeningScrollTimingChecks
{
    internal static void Verify(string directory)
    {
        VerifyLegacyRows();
        Verify(Game.Ages, 0x8a, 0x7a, ScreenEdge.Up, new(14, 1, 0, ActorLead: 1), 47);
        Verify(Game.Ages, 0x7a, 0x6a, ScreenEdge.Up, new(11, 1, 0, ArrivalMusicDelay: 1, ActorLead: 1), 44);
        Verify(Game.Ages, 0x6a, 0x5a, ScreenEdge.Up, new(10, 1, 0, FollowerResume: 4, ActorLead: 1), 43);
        Verify(Game.Ages, 0x5a, 0x59, ScreenEdge.Left, new(12, 5, 0, FollowerResume: 8, ActorLead: 1), 57);
        Verify(Game.Ages, 0x59, 0x49, ScreenEdge.Up, new(8, 1, 0, new(4, 2, 8), FollowerResume: 4, ActorLead: 1), 41);
        Verify(Game.Ages, 0x49, 0x39, ScreenEdge.Up, new(15, 1, 0, new(6, 3), FollowerResume: 4, ActorLead: 1), 48);
        Verify(Game.Seasons, 0x97, 0x98, ScreenEdge.Right, new(11, 1, 5, new(5, 3), ActorLead: 1), 52);

        Verify(Game.Ages, 0x39, 0x49, ScreenEdge.Down, new(8, 1, 0, new(4, 2), FollowerResume: 4, ActorLead: 1), 41);
        Verify(Game.Ages, 0x49, 0x39, ScreenEdge.Up, new(11, 1, 0, new(5, 3), FollowerResume: 4, ActorLead: 1), 44, repeated: true);
        Verify(Game.Seasons, 0x98, 0x97, ScreenEdge.Left, new(8, 1, 0, ArrivalMusicDelay: 2, ActorLead: 1), 49);
        Verify(Game.Seasons, 0x97, 0x98, ScreenEdge.Right, new(8, 1, 5, new(5, 3), ActorLead: 1), 49, repeated: true);

        void Verify(Game game, byte from, byte to, ScreenEdge direction, RoomScrollTiming native, int arrival, bool repeated = false)
        {
            using var bytes = File.OpenRead(Path.Combine(directory, $"{game.ToString().ToLowerInvariant()}.orht"));
            var timings = RoomScrollTimings.Read(bytes, game);
            if (timings.Find(new(0, from), new(0, to), direction, repeated) != native ||
                timings.Find(new(0, to), new(0, from), direction) is not null)
                throw new InvalidDataException($"{game}: original handoff for ${from:x2} to ${to:x2} was not imported.");
            var initial = new WalkingPosition(0x4800, 0x4800);
            var baseline = SmallRoomScroll.AtTick(initial, 0, direction, native);
            for (var tick = 0; tick <= arrival; tick++)
            {
                var current = SmallRoomScroll.AtTick(initial, tick, direction, native);
                var vertical = direction is ScreenEdge.Up or ScreenEdge.Down;
                var sign = direction is ScreenEdge.Up or ScreenEdge.Left ? -1 : 1;
                var start = vertical ? baseline.CameraY : baseline.CameraX;
                var expected = start + sign * Math.Clamp(tick - native.Setup, 0, vertical ? 32 : 40) * 4;
                if ((vertical ? current.CameraY : current.CameraX) != expected || current.IsComplete != (tick == arrival))
                    throw new InvalidDataException($"{game}: native visible camera on update {tick} differs.");
                var worldAxis = vertical ? initial.Y : initial.X;
                var extent = vertical ? 128 : 160;
                var movement = vertical ? 0x80 : 0x60;
                ushort Coordinate(int lead)
                {
                    var updates = Math.Clamp(tick + lead - native.Setup, 0, extent / 4);
                    var wrap = tick == arrival ? extent << 8 : 0;
                    return unchecked((ushort)(worldAxis + sign * (updates * movement - wrap)));
                }
                if ((vertical ? current.Position.Y : current.Position.X) != Coordinate(1) ||
                    (vertical ? current.DisplayPosition.Y : current.DisplayPosition.X) != Coordinate(0))
                    throw new InvalidDataException($"{game}: logical and published Link positions differ from native on update {tick}.");
            }
        }
    }

    private static void VerifyLegacyRows()
    {
        for (byte version = 1; version <= 5; version++)
        {
            var bytes = "ORHT"u8.ToArray().ToList();
            bytes.AddRange([version, (byte)Game.Ages, 1, 0x49, 0x39, (byte)ScreenEdge.Up]);
            if (version >= 3)
                bytes.Add(0); // first visit
            bytes.AddRange([15, 1, 0]);
            if (version >= 2)
                bytes.Add(6); // legacy full-volume restoration
            if (version >= 4)
                bytes.AddRange([3, 0, 0]);
            if (version >= 5)
                bytes.Add(0xff);
            using var source = new MemoryStream(bytes.ToArray());
            var timing = RoomScrollTimings.Read(source, Game.Ages).Find(new(0, 0x49), new(0, 0x39), ScreenEdge.Up);
            RoomScrollMusicCue? cue = version >= 2 ? new(6, 3) : null;
            if (timing != new RoomScrollTiming(15, 1, 0, cue))
                throw new InvalidDataException($"Legacy opening scroll version {version} changed its meaning.");
        }
    }
}
