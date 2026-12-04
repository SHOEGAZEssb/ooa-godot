using System.Security.Cryptography;
using Oracle.Core;

internal static class OrdinaryArcherChecks
{
    internal static void Verify(string directory)
    {
        const Game game = Game.Ages;
        var address = new LayoutAddress(0, 0x62);
        using var tilePack = Open("ages.orat");
        var selected = RoomTilesetCatalog.Read(tilePack, game).AgesRoom(address.Group, address.Index);
        using var layoutPack = Open("ages.orly");
        var layout = LayoutPack.Read(layoutPack, game).Get(selected.Layout);
        using var props = Open($"ages-metatiles-{MetatileProperties.Key(selected)}.ormt");
        var (collision, _) = MetatileProperties.Read(props, game, selected).Compose(layout, false);
        using var motionPack = Open("ages.orfl");
        var motion = ActorMotion.Read(motionPack, game);
        using var objectPack = Open("ages.orob");
        var objects = RoomObjectCatalog.Read(objectPack, game).Select(address.Group, address.Index).ToArray();
        using var art = Open("ages-masked-moblin.ormb");
        var body = CardinalArcherCapture.Read(art).Body;

        Verify(0x49b4, new(0x2800, 0x5800), 263, "811EEA93BA5AAEBB95F5E79D0ABB67A272B3A2C0E9762D9EA0AEF31191EB1E77");
        Verify(0x4f3a, new(0x7800, 0x3800), 14, "D5B74388A4FE4823D02A4D78B125CAA1CA807D7BDFC448C53E6492674D303437");
        Verify(1, new(0x4800, 0x1800), 58, "E63973FE68682A1FB416C5563CBDAB137503D3BD65F21EE122B37D7252F6A578");

        void Verify(ushort seed, WalkingPosition target, int firstArrow, string expected)
        {
            var random = new OracleRandom(seed);
            var visit = RoomEnemyActors.Admit(address, objects, motion, collision, random, archerBody: body);
            var moblin = visit.Archers.Single();
            if (visit.EnemyCount != 1 || moblin.Position != new WalkingPosition(0x4800, 0x4800))
                throw new InvalidDataException("The original fixed Masked Moblin did not load from room objects.");
            using var trace = new MemoryStream();
            using var output = new BinaryWriter(trace);
            var initialArrow = 0;
            for (var tick = 1; tick <= 384; tick++)
            {
                visit.Tick(tick - 1, target);
                var arrows = visit.Arrows.ToArray();
                if (arrows.Length != 0 && initialArrow == 0)
                    initialArrow = tick;
                output.Write(random.State);
                output.Write(moblin.Position.Y);
                output.Write(moblin.Position.X);
                output.Write(moblin.State);
                output.Write(moblin.Timer);
                output.Write(moblin.Angle);
                output.Write((byte)moblin.Pose);
                output.Write((byte)moblin.PoseRemaining);
                output.Write((byte)moblin.Decisions);
                output.Write((byte)arrows.Length);
                foreach (var arrow in arrows)
                {
                    output.Write(arrow.Position.Y);
                    output.Write(arrow.Position.X);
                    output.Write(arrow.Z);
                    output.Write(arrow.Angle);
                    output.Write((byte)arrow.BounceRemaining);
                }
            }

            var actual = Convert.ToHexString(SHA256.HashData(trace.ToArray()));
            if (actual != expected || initialArrow != firstArrow)
                throw new InvalidDataException($"Native ordinary Moblin seed {seed:x4} differs: arrow {initialArrow}, trace {actual}.");
        }

        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
    }
}
