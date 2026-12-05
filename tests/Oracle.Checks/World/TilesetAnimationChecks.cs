using System.Security.Cryptography;
using Oracle.Core;

internal static class TilesetAnimationChecks
{
    internal static void Verify(string directory)
    {
        Verify(Game.Ages, 0x8a, (32, 32, 16, 16), 195,
            "4f93dcdbb113a7231f6bac9c62884b80289eaa16e48ca82ecc9c34c652327ecf");
        Verify(Game.Seasons, 0x97, (0, 32, 40, 28), 30,
            "747a58c6e80812e313a82227ff1b887f8747bb921cdbdf64d4fc4ecdc1040e98");

        void Verify(Game game, byte room, (int X, int Y, int Width, int Height) sample, int phase, string native)
        {
            var name = game.ToString().ToLowerInvariant();
            using var seed = File.OpenRead(Path.Combine(directory, name + ".orat"));
            var choices = RoomTilesetCatalog.Read(seed, game);
            var choice = game == Game.Seasons ? choices.SeasonsRoom(0, room, Season.Spring) : choices.AgesRoom(0, room);
            using var atlasBytes = File.OpenRead(Path.Combine(directory, $"{name}-atlas-{TilesetAtlas.Key(choice.Tileset)}.orta"));
            var atlas = TilesetAtlas.Read(atlasBytes, game, choice.Tileset);
            using var layoutBytes = File.OpenRead(Path.Combine(directory, name + ".orly"));
            var layout = LayoutPack.Read(layoutBytes, game).Get(choice.Layout);
            using var data = File.OpenRead(Path.Combine(directory, $"{name}-tile-animation-00.ortn"));
            var animation = RoomTileAnimation.Read(data, game, choice.Tileset.Animation);
            if (animation.OpeningPhase != phase)
                throw new InvalidDataException($"{game}: original handoff animation starts at {phase}.");

            var clock = new RoomTileAnimationClock();
            clock.Start(animation, fromOpening: true);
            using var trace = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            for (var age = 0; age < 60; age++)
            {
                var pixels = atlas.RenderRgb(layout, animation: clock.Current);
                for (var y = sample.Y; y < sample.Y + sample.Height; y++)
                    trace.AppendData(pixels.AsSpan((y * 160 + sample.X) * 3, sample.Width * 3));
                clock.Tick(animation, scrolling: false);
            }
            var hash = Convert.ToHexStringLower(trace.GetHashAndReset());
            if (hash != native)
                throw new InvalidDataException($"{game}: first 60 original flower/water frames differ ({hash}).");

            var frozen = clock.Current;
            for (var update = 0; update < 52; update++)
                clock.Tick(animation, scrolling: true);
            if (clock.Current != frozen)
                throw new InvalidDataException($"{game}: a native screen scroll must preserve its animation phase.");
            clock.Tick(animation, scrolling: false);
            if (clock.Current != animation.At(phase + 61))
                throw new InvalidDataException($"{game}: the existing group did not resume after scrolling.");

            using var nextData = File.OpenRead(Path.Combine(directory, $"{name}-tile-animation-01.ortn"));
            var next = RoomTileAnimation.Read(nextData, game, 1);
            clock.Tick(next, scrolling: false);
            if (clock.Current != next.At(0))
                throw new InvalidDataException($"{game}: changing animation groups must initialize the new track.");
        }
    }
}
