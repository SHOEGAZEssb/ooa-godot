using System.Security.Cryptography;
using Oracle.Core;

internal static class DungeonSpinnerChecks
{
    internal static void Verify(string directory)
    {
        Verify(Game.Ages, new(5, 0x9c), 8, initialRed: true);
        Verify(Game.Seasons, new(4, 0x26), 2, initialRed: false);

        void Verify(Game game, LayoutAddress room, byte dungeon, bool initialRed)
        {
            var name = game.ToString().ToLowerInvariant();
            using var objects = File.OpenRead(Path.Combine(directory, name + ".orob"));
            var catalog = RoomObjectCatalog.Read(objects, game);
            var spinner = catalog.SpinnersIn(room).Single();
            if (spinner != new DungeonSpinnerPlacement(0x57, 1))
                throw new InvalidDataException($"Native {game} {room} spinner placement differs.");
            using var behavior = File.OpenRead(Path.Combine(directory, name + ".orsu"));
            var rules = DungeonSpinnerRules.Read(behavior, game);
            if (((rules.InitialMask(dungeon) & spinner.Mask) != 0) != initialRed)
                throw new InvalidDataException($"Native {game} {room} initial spinner color differs.");
            using var artwork = File.OpenRead(Path.Combine(directory, name + "-dungeon-spinner.orsv"));
            var art = DungeonSpinnerArtwork.Read(artwork, game);
            if (!art.Pose(false, 0).Any(pixel => pixel != 0) || art.Pose(false, 0).SequenceEqual(art.Pose(true, 0)))
                throw new InvalidDataException($"Native {game} spinner poses do not distinguish both colors.");

            // Independent original traces agree in both games across all eight approaches/colors.
            string[] native =
            [
                "049276785bbff89b8a307b01f65703eccf6e2779077e6ea961c02c592e73f95c",
                "c5abad5adbfacce993bb5b8032c40b102259c11973774fcb86521976fabb7ce7",
                "36f5db53113479fb6181f40ce4aa50498774f1edab1a0edd289e7421409d890c",
                "9e4ec7d1d0f2227ec2bbfee0e06a44d43033240aac51f8056887f6235c856db2",
                "94449d42c65293956ee0459aa47c87cc25e4aabe55f30bcbb78d68f61abb649b",
                "fcb00dfe62ec41330120fad728f2c06461fe2375066ef0561b73b93f8b226d36",
                "d1e0750a929e3a00bbed10b21cc088fbef2d4fb826a9e3fbb17dea05f4a5f9b2",
                "faeff2e33095253b3f81bdda19c0256706ff2d82571be29b14d899b8b75cb86e",
            ];
            for (var color = 0; color < 2; color++)
            for (var approach = 0; approach < 4; approach++)
            {
                var actor = new DungeonSpinner(spinner, rules, color != 0);
                var (dx, dy) = approach switch { 0 => (0, -12), 1 => (12, 0), 2 => (0, 12), _ => (-12, 0) };
                var position = new WalkingPosition((ushort)(spinner.Center.X + (dx << 8)), (ushort)(spinner.Center.Y + (dy << 8)));
                var facing = (approach + 2) & 3;
                for (var frame = 0; frame < 34; frame++)
                    actor.Observe(position, eligible: false);
                if (actor.Active)
                    throw new InvalidDataException("A spinner caught an ineligible Link.");
                using var trace = new MemoryStream();
                for (var tick = 1; tick <= 51; tick++)
                {
                    if (tick == 2)
                        actor.Observe(position, eligible: true);
                    else if (tick > 2)
                        position = actor.Advance(position, ref facing, out _);
                    trace.Write([actor.State, actor.Red ? (byte)1 : (byte)0, (byte)(position.X >> 8), (byte)(position.Y >> 8), (byte)facing]);
                }
                var digest = Convert.ToHexString(SHA256.HashData(trace.ToArray())).ToLowerInvariant();
                if (digest != native[color * 4 + approach] || actor.Active)
                    throw new InvalidDataException($"Native {game} {room} {color}/{approach} turn differs: {digest}.");

                var redAfter = actor.Red;
                for (var frame = 0; frame < 30; frame++)
                    actor.Observe(new(spinner.Center.X, (ushort)(spinner.Center.Y - 0xc00)), eligible: true);
                if (actor.Active || actor.Red != redAfter)
                    throw new InvalidDataException("A spinner rearmed before the native cooldown.");
                actor.Observe(new(spinner.Center.X, (ushort)(spinner.Center.Y - 0xc00)), eligible: true);
                if (!actor.Active)
                    throw new InvalidDataException("A spinner did not accept a second approach after cooling down.");
            }
        }
    }
}
