using System.Security.Cryptography;
using Oracle.Core;

internal static class SpikedBeetleChecks
{
    internal static void Verify(string directory)
    {
        Verify(Game.Ages, new(4, 0x44), 0x55, 0, DPad.Up, 5, 25, 3,
            "2dfb4f61861b24f82b2d69493d7a46c0f23b2968323f505b33bd44a126c61542",
            "e8e25c3afd4762f0a9b05848d1b01f982028b845dd8aec6c48aae59bf633c837");
        Verify(Game.Seasons, new(4, 0x43), 0x85, 3, DPad.Left, 2, 5, 2,
            "a73f5e3c0fcac2e8a3d77005b09d6826ce4b62a4597ccea91229d532be4a72f6",
            "498bb2bb314b392fd73bcd2e924ba13d344b43a020c3e2ce4a386a7543a9fc19");

        void Verify(Game game, LayoutAddress room, byte start, int facing, DPad input, int steps, int flip, int expectedCount, string expected, string expectedRighting)
        {
            var name = game.ToString().ToLowerInvariant();
            using var objects = Open("orob");
            var actors = RoomObjectCatalog.Read(objects, game);
            using var tileSelector = Open("orat");
            var tilesets = RoomTilesetCatalog.Read(tileSelector, game);
            var choice = game == Game.Ages ? tilesets.AgesRoom(room.Group, room.Index)
                : tilesets.SeasonsRoom(room.Group, room.Index, Season.Spring);
            using var layouts = Open("orly");
            var layout = LayoutPack.Read(layouts, game).Get(choice.Layout);
            using var tileProps = Open("ormt", $"-metatiles-{MetatileProperties.Key(choice)}");
            var (collisions, terrain) = MetatileProperties.Read(tileProps, game, choice).Compose(layout, true);
            using var motionBytes = Open("orfl");
            var motion = ActorMotion.Read(motionBytes, game);
            using var artBytes = Open("orbe", "-spiked-beetle");
            var art = SpikedBeetleArtwork.Read(artBytes, game);
            Check(art.Length == 4 && art.All(pose => pose.Any(value => value != 0)), "missing native poses");
            using var moving = Open("orwk");
            using var edge = Open("orst");
            using var warp = Open("orwp");
            var walking = GroundWalking.Read(moving, game);
            var edges = OverworldEdges.Read(edge, game);
            var warps = WarpCatalog.Read(warp, game);
            var (walk, random) = CreateWalk();

            (LogicalRoomWalk Walk, OracleRandom Random) CreateWalk()
            {
                var rng = new OracleRandom(0x5070);
                var roomWalk = new LogicalRoomWalk(walking, edges, warps, _ => null,
                    new(room, choice.Tileset, collisions, terrain) { DungeonIndex = choice.DungeonIndex },
                    RoomTileState.CellCenter(start));
                roomWalk.EnableGroundEffects(initialFacing: facing);
                roomWalk.Inventory.Grant(InventoryItem.Shield, 1);
                roomWalk.EnableEnemiesWithArrival((_, _, _) => RoomEnemyActors.Admit(room, actors.Select(room.Group, room.Index),
                    motion, collisions, rng, enableBeetles: true), default);
                return (roomWalk, rng);
            }

            void TickWalk(LogicalRoomWalk roomWalk, int tick)
                => roomWalk.Tick(tick < steps ? input : DPad.None, tick < steps ? ItemButtons.None : ItemButtons.B);
            var group = walk.Enemies ?? throw new InvalidDataException("Spiked beetle room wasn't admitted.");
            Check(group.Beetles.Count == expectedCount && group.EnemyCount == expectedCount, "wrong actor count");
            using var buffer = new MemoryStream();
            using var trace = new BinaryWriter(buffer);
            for (var tick = 0; tick < flip + 54; tick++)
            {
                TickWalk(walk, tick);
                if (tick == flip - 1)
                    Check(walk.Vitality.PendingDamage == 0 && walk.Vitality.Invulnerability == 15 &&
                        walk.Vitality.KnockbackAngle == (game == Game.Ages ? 12 : 8) &&
                        walk.Vitality.Knockback == 19, "guard recoil differs");
                trace.Write(walk.Position.Y);
                trace.Write(walk.Position.X);
                trace.Write(random.State);
                foreach (var actor in group.Beetles)
                {
                    WriteActor(trace, actor);
                    trace.Write((byte)(actor.Bouncing ? 1 : 0));
                }
            }
            Check(group.Beetles[0].Flipped && !group.Beetles[0].Bouncing && walk.Vitality.Health == 12,
                "shield flip didn't settle safely");
            var actual = Convert.ToHexString(SHA256.HashData(buffer.ToArray())).ToLowerInvariant();
            Check(actual == expected, $"native beetle trace differs: {actual}");

            var (rightingWalk, rightingRandom) = CreateWalk();
            for (var tick = 0; tick < flip + 54; tick++)
                TickWalk(rightingWalk, tick);
            var righting = rightingWalk.Enemies!.Beetles[0];
            using var rightingBuffer = new MemoryStream();
            using var rightingTrace = new BinaryWriter(rightingBuffer);
            for (var tick = 0; tick < 220; tick++)
            {
                righting.Tick(rightingRandom, rightingWalk.Position, collisions.Tiles);
                WriteActor(rightingTrace, righting);
            }
            var rightingHash = Convert.ToHexString(SHA256.HashData(rightingBuffer.ToArray())).ToLowerInvariant();
            Check(rightingHash == expectedRighting, $"native beetle righting differs: {rightingHash}");

            // Match the native weapon and body contact probes, separate from the walking trace.
            var flipped = group.Beetles[0];
            var normal = new SpikedBeetle(flipped.Position, motion, roomSlot: 0);
            normal.Tick(new OracleRandom(0x5070), walk.Position, collisions.Tiles);
            ProbeContact(normal, vulnerable: false);
            ProbeContact(flipped, vulnerable: true);

            void ProbeContact(SpikedBeetle beetle, bool vulnerable)
            {
                var point = beetle.Position;
                var bodyTarget = point with { X = (ushort)(point.X + 9 * 256) };
                var link = new LinkVitality();
                beetle.ResolveCombat(default, bodyTarget, link, shield: null);
                Check(link.PendingDamage == 0xfc && link.Invulnerability == 0x22 &&
                    link.KnockbackAngle == 8 && link.Knockback == 15, "body contact differs");
                var swordTarget = bodyTarget with { X = (ushort)(point.X + 17 * 256) };
                beetle.ResolveCombat(new SwordBlade(point, 6, 6, 0xfe), swordTarget, new LinkVitality(), shield: null);
                Check(beetle.Health == (vulnerable ? 0 : 2) && beetle.Protection == (vulnerable ? 16 : 0xe4),
                    "sword contact differs");
            }

            Stream Open(string suffix, string infix = "")
                => File.OpenRead(Path.Combine(directory, name + infix + "." + suffix));

            void Check(bool success, string reason)
            {
                if (!success)
                    throw new InvalidDataException($"{game} room {room}: {reason}.");
            }
        }
    }

    private static void WriteActor(BinaryWriter trace, SpikedBeetle actor)
    {
        trace.Write(actor.State);
        trace.Write(actor.Timer);
        trace.Write(actor.ChargeTimer);
        trace.Write(actor.Angle);
        trace.Write(actor.Speed);
        trace.Write(actor.Position.Y);
        trace.Write(actor.Position.X);
        trace.Write(actor.Z);
        trace.Write(actor.VerticalSpeed);
        trace.Write(actor.AnimationTimer);
        trace.Write((byte)actor.Health);
    }

}
