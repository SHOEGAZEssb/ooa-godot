using Oracle.Core;

internal static class OpeningScrollTimingChecks
{
    internal static void Verify(string directory)
    {
        Verify(Game.Ages, 0x8a, 0x7a, ScreenEdge.Up, new(14, 1, 0), 47);
        Verify(Game.Ages, 0x7a, 0x6a, ScreenEdge.Up, new(11, 1, 0), 44);
        Verify(Game.Ages, 0x6a, 0x5a, ScreenEdge.Up, new(10, 1, 0), 43);
        Verify(Game.Ages, 0x5a, 0x59, ScreenEdge.Left, new(12, 5, 0), 57);
        Verify(Game.Ages, 0x59, 0x49, ScreenEdge.Up, new(8, 1, 0), 41);
        Verify(Game.Ages, 0x49, 0x39, ScreenEdge.Up, new(15, 1, 0, 6), 48);
        Verify(Game.Seasons, 0x97, 0x98, ScreenEdge.Right, new(11, 1, 5, 5), 52);

        Verify(Game.Ages, 0x39, 0x49, ScreenEdge.Down, new(8, 1, 0), 41);
        Verify(Game.Ages, 0x49, 0x39, ScreenEdge.Up, new(11, 1, 0, 5), 44, repeated: true);
        Verify(Game.Seasons, 0x98, 0x97, ScreenEdge.Left, new(8, 1, 0), 49);
        Verify(Game.Seasons, 0x97, 0x98, ScreenEdge.Right, new(8, 1, 5, 5), 49, repeated: true);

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
            }
        }
    }
}
