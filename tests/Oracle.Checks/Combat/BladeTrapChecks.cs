using System.Security.Cryptography;
using Oracle.Core;

internal static class BladeTrapChecks
{
    internal static void Verify(string directory)
    {
        Verify(Game.Ages, new(4, 0x70), 0x33, 4,
            "afe67e29be4bfa832637e8312b4c29f6eb566a751c11de2dadaa2f6126324760");
        Verify(Game.Seasons, new(4, 0x0e), 0x44, 2,
            "1af992fb7142d19b284c7810b4f4c959fe1aa458fbd5ae603c6c279e50725f24");

        void Verify(Game game, LayoutAddress room, byte start, int count, string expected)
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
            var (collisions, terrain) = MetatileProperties.Read(propBytes, game, choice).Compose(layout, true);
            using var motionBytes = Open("orfl");
            var motion = ActorMotion.Read(motionBytes, game);
            using var artBytes = Open("orbt", "-blue-blade-trap");
            var art = BlueBladeTrapArtwork.Read(artBytes, game);
            using var walkingBytes = Open("orwk");
            using var edgesBytes = Open("orst");
            using var warpBytes = Open("orwp");
            var ground = new LogicalRoomGround(room, choice.Tileset, collisions, terrain) { DungeonIndex = choice.DungeonIndex };
            var walk = new LogicalRoomWalk(GroundWalking.Read(walkingBytes, game), OverworldEdges.Read(edgesBytes, game),
                WarpCatalog.Read(warpBytes, game), _ => null, ground, RoomTileState.CellCenter(start));
            walk.EnableGroundEffects(initialFacing: 3);
            walk.EnableEnemiesWithArrival((_, _, _) => RoomEnemyActors.Admit(room, actors.Select(room.Group, room.Index),
                motion, collisions, new OracleRandom(0x5070), enableBladeTraps: true), default);
            var group = walk.Enemies ?? throw new InvalidDataException($"{game} {room}: blade trap room not admitted.");
            Check(group.BladeTraps.Count == count, "wrong actor count");
            Check(group.EnemyCount is null, "unsupported room enemies must not report a clear");
            Check(Enumerable.Range(0, art.Length / 4).Any(index => art[index * 4 + 3] != 0), "empty sprite");

            using var buffer = new MemoryStream();
            using var trace = new BinaryWriter(buffer);
            for (var tick = 0; tick < 144; tick++)
            {
                walk.Tick(tick is >= 5 and < 10 ? DPad.Left : tick is >= 12 and < 17 ? DPad.Right : DPad.None);
                trace.Write(walk.Position.Y);
                trace.Write(walk.Position.X);
                foreach (var trap in group.BladeTraps)
                {
                    trace.Write(trap.State);
                    trace.Write(trap.Angle);
                    trace.Write(trap.Cooldown);
                    trace.Write(trap.Position.Y);
                    trace.Write(trap.Position.X);
                }
                Check(walk.Vitality.Health == 12, $"the retreat took damage on update {tick}");
                if (tick == 7)
                    Check(group.BladeTraps.Count(trap => trap.State == 10) == 2, "wrong charge count");
            }
            var hash = Convert.ToHexString(SHA256.HashData(buffer.ToArray())).ToLowerInvariant();
            Check(hash == expected, $"native movement trace differs: {hash}.");

            var upper = group.BladeTraps.MinBy(trap => trap.Position.Y)!;
            var target = RoomTileState.CellCenter(start) with { X = upper.Position.X };
            var raw = collisions.Tiles.ToArray();
            var lane = ((target.Y >> 8) & 0xf0) | (target.X >> 12);
            Check(raw[lane] == 0 && upper.State == 9, "lane or trap not ready for obstruction probe");
            var rng = new OracleRandom(0x5070);
            raw[lane] = 1;
            upper.Tick(rng, target, raw);
            Check(upper.State == 9, "trap charged through a nonzero corner mask");
            raw[lane] = 0;
            upper.Tick(rng, target, raw);
            Check(upper.State == 10, "clear lane did not trigger a charge");

            var contact = group.BladeTraps[0].Position;
            var hit = new LinkVitality();
            ResolveContact(offset: 10);
            Check(hit.PendingDamage == 0, "positive hitbox edge should miss");
            ResolveContact(offset: 9);
            Check(hit.PendingDamage == 0xfc && hit.Invulnerability == 0x22 &&
                hit.KnockbackAngle == 8 && hit.Knockback == 0xf, "contact response differs");
            hit.BeginTick();
            Check(hit.Health == 10, "ordinary trap loses half a heart");
            hit = new LinkVitality();
            ResolveContact(offset: 9, active: RingContactEffects.GreenLuck);
            Check(hit.PendingDamage == 0xfe && hit.Invulnerability == 0x22 &&
                hit.KnockbackAngle == 8 && hit.Knockback == 0xf, "ring protection changed recoil or damage");
            hit.BeginTick();
            Check(hit.Health == 11, "equipped ring halves the actual trap contact");

            void ResolveContact(int offset, byte? active = null) => group.ResolveCombat(default,
                contact with { X = (ushort)((contact.X & 0xff00) + (offset << 8)) }, null, hit, new RoomWeaponContact(),
                darknutContactAllowed: true, activeRing: active);

            Stream Open(string suffix, string infix = "")
                => File.OpenRead(Path.Combine(directory, name + infix + "." + suffix));

            void Check(bool success, string reason)
            {
                if (!success)
                    throw new InvalidDataException($"{game} room {room}: {reason}");
            }
        }
    }
}
