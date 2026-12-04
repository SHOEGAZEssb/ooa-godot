using Oracle.Core;

internal static class FlipperAcquisitionChecks
{
    internal static void Verify(string directory)
    {
        Verify(Game.Ages, 0, false, false, false, 36, (4, 0x0431));
        Verify(Game.Seasons, 0, true, false, false, null);
        Verify(Game.Seasons, 4, false, false, false, 4, (2, 0x3400));
        Verify(Game.Seasons, 4, true, false, false, 79, (2, 0x3400), (34, 0x3401), (56, 0x0431), (78, 0x3404));
        Verify(Game.Seasons, 4, true, true, false, 47, (2, 0x3401), (24, 0x0431), (46, 0x3404));
        Verify(Game.Seasons, 4, true, false, true, 2, (1, 0x3404));

        void Verify(Game game, byte essences, bool trade, bool seen, bool owned, int? release, params (int, ushort)[] lines)
        {
            var ages = game == Game.Ages;
            var room = new LayoutAddress(5, ages ? (byte)0xbf : (byte)0xbd);
            using var objects = Open("orob");
            var catalog = RoomObjectCatalog.Read(objects, game);
            using var tilesetFile = Open("orat");
            var tilesets = RoomTilesetCatalog.Read(tilesetFile, game);
            var choice = ages ? tilesets.AgesRoom(5, 0xbf) : tilesets.SeasonsRoom(5, 0xbd, Season.Spring);
            using var layoutFile = Open("orly");
            var layout = LayoutPack.Read(layoutFile, game).Get(choice.Layout);
            using var physical = Open("ormt", $"-metatiles-{MetatileProperties.Key(choice)}");
            var (collisions, terrain) = MetatileProperties.Read(physical, game, choice).Compose(layout, ages);
            var ground = new LogicalRoomGround(room, choice.Tileset, collisions, terrain);
            using var walking = Open("orwk");
            using var edges = Open("orst");
            using var warps = Open("orwp");
            var position = new WalkingPosition(ages ? (ushort)0xb800 : (ushort)0xc800, ages ? (ushort)0x2800 : (ushort)0x3700);
            var walk = new LogicalRoomWalk(GroundWalking.Read(walking, game), OverworldEdges.Read(edges, game),
                WarpCatalog.Read(warps, game), _ => null, ground, position);
            walk.EnableGroundEffects(initialFacing: 0);
            if (seen)
                walk.SeedRoomFlags(0x40);
            if (owned)
                walk.GrantFlippers();
            if (essences != 0)
                walk.GrantEssence(3);
            if (trade)
                walk.SeedQuestTreasure(QuestTreasure.MastersPlaque);
            Admit();
            var source = walk.TreasureSource;
            if (release is null)
            {
                Expect(source is null, "third essence gates admission");
                return;
            }

            Expect(source is not null && source.Actor.X == (ages ? 0xb8 : 0xc8) && source.Actor.Y == (ages ? 0x1c : 0x28), "ROM actor placement");
            if (ages)
            {
                Expect(!source!.TryStart(new(0xb900, 0x2900), 0, true), "reject outside Manhattan radius even on confirm");
            }
            var trace = new List<(int, ushort)>();
            var closed = false;
            var released = -1;
            var received = false;
            for (var tick = 0; tick <= release + 2; tick++)
            {
                walk.Tick(DPad.None, !ages && tick == 0 ? ItemButtons.A : ItemButtons.None, itemTextClosed: closed);
                closed = source!.Text is not null;
                if (source.Text is ushort text)
                {
                    trace.Add((tick, text));
                    if (text == 0x0431)
                    {
                        received = true;
                        Expect(source.HeldTreasure == MovementTreasure.Flippers, "shared item held overhead");
                    }
                }
                Expect(walk.HasFlippers == (owned || received) && walk.Inventory.A == 0 && walk.Inventory.B == 0, $"passive grant at {tick}");
                if (!source.Active && released == -1)
                    released = tick;
            }
            Expect(trace.SequenceEqual(lines) && released == release, $"timing: {string.Join(", ", trace)}, release {released}");
            Expect((walk.RoomFlags & 0x60) == (ages ? 0x20 : !owned ? 0x40 : 0), "native room journal");
            if (ages)
            {
                Admit();
                Expect(walk.TreasureSource is null, "collected object stays gone on re-admission");
            }

            void Admit() => walk.EnableTreasureSources(catalog);
            Stream Open(string suffix, string infix = "")
                => File.OpenRead(Path.Combine(directory, game.ToString().ToLowerInvariant() + infix + "." + suffix));
            void Expect(bool condition, string field)
            {
                if (!condition)
                    throw new InvalidDataException($"Native {game} Flippers source mismatch: {field}.");
            }
        }
    }
}
