using Oracle.Core;

internal static class RoomEntryBadgeChecks
{
    internal static void Verify(string assets)
    {
        foreach (var game in Enum.GetValues<Game>())
        {
            using var source = File.OpenRead(Path.Combine(assets, $"{game.ToString().ToLowerInvariant()}.oreb"));
            var badge = RoomEntryBadge.Read(source, game);
            var variants = game == Game.Ages ? 2 : 4;
            if (badge.OpeningPhase != (game == Game.Ages ? (int?)null : 29) ||
                badge.ResumePhase != 34 || badge.LeftAt(34) != 24 || badge.LeftAt(35) != 20 ||
                badge.LeftAt(40) != 0 || badge.LeftAt(80) != 0 || badge.LeftAt(81) != -6 ||
                badge.LeftAt(85) != -30 || badge.LeftAt(86) is not null)
                throw new InvalidDataException($"{game}: original entry badge motion changed.");
            var distinct = new HashSet<string>();
            for (var variant = 0; variant < variants; variant++)
            {
                var art = badge.Artwork(variant);
                if (art.Length != 32 * 16 * 4 || !distinct.Add(Convert.ToHexString(art)) ||
                    !art.Contains((byte)255))
                    throw new InvalidDataException($"{game}: invalid native badge artwork.");
            }
        }
    }
}
