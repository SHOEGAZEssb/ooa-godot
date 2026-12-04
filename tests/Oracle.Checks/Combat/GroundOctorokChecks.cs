using System.Security.Cryptography;
using Oracle.Core;

internal static class GroundOctorokChecks
{
    internal static void Verify(string directory)
    {
        Verify(Game.Ages, new(0, 0x64), 1, 162, "87baba4675835162168a559362c9b801166c2cbec4a6e63a19316a84dda1c485");
        Verify(Game.Seasons, new(0, 0xd4), 2, 67, "4f9721d44408bdd6b377103e19ca057ba0d881c24711b9abf352e5f8697984e8");

        void Verify(Game game, LayoutAddress room, int expectedCount, int firstShot, string expectedHash)
        {
            var name = game.ToString().ToLowerInvariant();
            using var objects = Open("orob");
            var actors = RoomObjectCatalog.Read(objects, game);
            using var roomTilesets = Open("orat");
            var tilesets = RoomTilesetCatalog.Read(roomTilesets, game);
            var choice = game == Game.Ages ? tilesets.AgesRoom(room.Group, room.Index)
                : tilesets.SeasonsRoom(room.Group, room.Index, Season.Spring);
            using var layoutBytes = Open("orly");
            var layout = LayoutPack.Read(layoutBytes, game).Get(choice.Layout);
            using var propBytes = Open("ormt", $"-metatiles-{MetatileProperties.Key(choice)}");
            var (collisions, terrain) = MetatileProperties.Read(propBytes, game, choice).Compose(layout, false);
            using var motionBytes = Open("orfl");
            var motion = ActorMotion.Read(motionBytes, game);
            using var artBytes = Open("orok", "-ground-octorok");
            var art = GroundOctorokArtwork.Read(artBytes, game);
            using var walkingBytes = Open("orwk");
            using var edgesBytes = Open("orst");
            using var warpBytes = Open("orwp");
            var walking = GroundWalking.Read(walkingBytes, game);
            var edges = OverworldEdges.Read(edgesBytes, game);
            var warps = WarpCatalog.Read(warpBytes, game);
            var ground = new LogicalRoomGround(room, choice.Tileset, collisions, terrain);
            var start = new WalkingPosition(0x8800, 0x6800);

            var random = new OracleRandom(0x5070);
            var walk = new LogicalRoomWalk(walking, edges, warps, _ => null, ground, start);
            walk.EnableEnemiesWithArrival((_, _, _) => Admit(random), default);
            var group = walk.Enemies ?? throw new InvalidDataException($"{game} {room}: Octorok room was not admitted.");
            Check(group.Octoroks.Count == expectedCount && group.EnemyCount == expectedCount, "wrong actor count");
            using var buffer = new MemoryStream();
            using var trace = new BinaryWriter(buffer);
            Span<byte> noPart = stackalloc byte[9];
            noPart.Clear();
            for (var tick = 1; tick <= 205; tick++)
            {
                walk.Tick(DPad.None);
                Check(walk.Position == start && walk.Vitality.Health == 12, $"the motion fixture changed Link on update {tick}");
                Check(group.Octoroks.Any(actor => actor.StoneRequested) == (tick == firstShot), $"unexpected shot on update {tick}");
                trace.Write(random.State);
                foreach (var actor in group.Octoroks)
                {
                    trace.Write(actor.State);
                    trace.Write(actor.Timer);
                    trace.Write((byte)actor.Facing);
                    trace.Write(actor.Angle);
                    trace.Write(actor.WalkTimer);
                    trace.Write(art.Key(actor.Facing, actor.Pose));
                    trace.Write((byte)actor.PoseRemaining);
                    trace.Write(actor.Position.Y);
                    trace.Write(actor.Position.X);
                }
                var shot = group.OctorokStones.SingleOrDefault();
                for (var slot = 0; slot < RoomPartSlots.Capacity; slot++)
                {
                    if (shot is not null && shot.Slot == slot)
                    {
                        trace.Write(shot.State);
                        trace.Write((byte)shot.BounceRemaining);
                        trace.Write(shot.Angle);
                        trace.Write(shot.Position.Y);
                        trace.Write(shot.Position.X);
                        trace.Write(shot.Z);
                    }
                    else
                        trace.Write(noPart);
                }
            }
            var hash = Convert.ToHexString(SHA256.HashData(buffer.ToArray())).ToLowerInvariant();
            Check(hash == expectedHash, $"native cohort and stone trace differs: {hash}.");

            // Make the same body and stone contacts as the original probes, independently of motion replay.
            VerifyHit(projectile: false);
            VerifyHit(projectile: true);

            RoomEnemyActors Admit(OracleRandom rng) => RoomEnemyActors.Admit(room, actors.Select(room.Group, room.Index),
                motion, collisions, rng, enableGroundOctoroks: true);

            void VerifyHit(bool projectile)
            {
                var enemies = Admit(new OracleRandom(0x5070));
                var updates = projectile ? firstShot + 8 : 1;
                for (var tick = 1; tick <= updates; tick++)
                    enemies.Tick(tick, start, collisions.Tiles);
                var contact = projectile ? enemies.OctorokStones.Single().Position : enemies.Octoroks[0].Position;
                var target = new WalkingPosition((ushort)((contact.X & 0xff00) + 0x600), (ushort)(contact.Y & 0xff00));
                var link = new LinkVitality();
                enemies.ResolveCombat(default, target, null, link, new RoomWeaponContact(), darknutContactAllowed: true);
                Check(link.PendingDamage == (projectile ? 0xfc : 0xfe) && link.Invulnerability == 0x22 &&
                    link.KnockbackAngle == 8 && link.Knockback == 0x0f, "contact response differs");
                enemies.Tick(updates + 1, target, collisions.Tiles);
                Check(!projectile || !enemies.OctorokStones.Any(), "stone survived a hit on Link");
            }

            void Check(bool success, string failure)
            {
                if (!success)
                    throw new InvalidDataException($"{game} {room}: {failure}");
            }

            Stream Open(string suffix, string infix = "")
                => File.OpenRead(Path.Combine(directory, name + infix + "." + suffix));
        }
    }
}
