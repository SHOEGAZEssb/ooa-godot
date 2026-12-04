using Oracle.Core;

internal static class SwordSpinChecks
{
    internal static void Verify(string directory)
    {
        foreach (var game in new[] { Game.Ages, Game.Seasons })
        {
            using var source = Open("orqv", "-sword-spin");
            var art = SwordSpinArtwork.Read(source, game);
            Check(art.ChargeTicks == 41 && art.SpinTicks == 23 && art.Frames > 8, "native table dimensions");
            var controller = new LinkSwordSwing();
            for (var tick = 0; tick < 100; tick++)
            {
                controller.Tick(tick < 75, available: true, spin: art);
                if (tick is >= 75 and < 98)
                {
                    var age = tick - 75;
                    var turn = age switch { < 3 => 0, < 5 => 1, < 8 => 2, < 10 => 3, < 13 => 4, < 15 => 5, < 18 => 6, < 20 => 7, _ => 8 };
                    var origin = new WalkingPosition(0x6800, 0x3800);
                    (int X, int Y)[] directions = [(-4, -17), (16, -14), (19, 2), (16, 18), (3, 21), (-13, 17), (-19, 2), (-13, -11)];
                    for (var facing = 0; facing < 4; facing++)
                    {
                        var strike = art.BladeAt(origin, facing, age);
                        var expected = (facing * 2 + turn) & 7;
                        var offset = directions[expected];
                        Check(strike.Rotation == expected && strike.Blade.Center ==
                            new WalkingPosition((ushort)(origin.X + (offset.X << 8)), (ushort)(origin.Y + (offset.Y << 8))) &&
                            strike.Blade is { RadiusY: 9, RadiusX: 9, Damage: 0xfc }, $"rotation {facing}/{age}");
                        Check(strike.Blade.HitsActor(strike.Blade.Center, 0, 0) && strike.Blade.HealthDamage == 4,
                            "rotating blade routes real combat damage");
                    }
                }
                Check(controller.Active == (tick < 17) && controller.HoldingSword == (tick is >= 17 and < 75) &&
                    (controller.ChargedTick >= 0) == (tick is >= 58 and < 75) &&
                    controller.SpinningTick == (tick is >= 75 and < 98 ? tick - 75 : -1), $"state at {tick}");
            }

            var early = new LinkSwordSwing();
            for (var tick = 0; tick < 65; tick++)
            {
                early.Tick(tick < 50, available: true, spin: art);
                Check(early.SpinningTick == -1, "early release does not spin");
            }

            var ages = game == Game.Ages;
            var room = new LayoutAddress(5, ages ? (byte)0xbf : (byte)0xbd);
            using var tileSource = Open("orat");
            var tilesets = RoomTilesetCatalog.Read(tileSource, game);
            var choice = ages ? tilesets.AgesRoom(5, room.Index) : tilesets.SeasonsRoom(5, room.Index, Season.Spring);
            using var layoutSource = Open("orly");
            var layout = LayoutPack.Read(layoutSource, game).Get(choice.Layout);
            using var physical = Open("ormt", $"-metatiles-{MetatileProperties.Key(choice)}");
            var (collisions, terrain) = MetatileProperties.Read(physical, game, choice).Compose(layout, ages);
            var start = RoomTileState.CellCenter(ages ? 0x2d : 0x3c);
            var ground = new LogicalRoomGround(room, choice.Tileset, collisions, terrain);
            using var walking = Open("orwk");
            using var edges = Open("orst");
            using var warps = Open("orwp");
            using var tapArt = Open("orsw", "-link-swing");
            var walk = new LogicalRoomWalk(GroundWalking.Read(walking, game), OverworldEdges.Read(edges, game),
                WarpCatalog.Read(warps, game), _ => null, ground, start);
            walk.EnableGroundEffects(initialFacing: 0);
            walk.EnableSword(LinkSwordArtwork.Read(tapArt, game), 0);
            walk.EnableSwordSpin(art);
            walk.Inventory.Grant(InventoryItem.Sword, 1);
            for (var frame = 1; frame <= 114; frame++)
            {
                var direction = frame is <= 8 or >= 30 and <= 39 ? DPad.Left : frame >= 84 ? DPad.Right : DPad.None;
                walk.Tick(direction, frame is >= 9 and <= 83 ? ItemButtons.B : ItemButtons.None);
                var travelled = frame <= 8 ? frame : frame <= 29 ? 8 : frame <= 39 ? 8 + frame - 29 : 18 - Math.Max(frame - 106, 0);
                Check(walk.Position.X == start.X - travelled * 256 && walk.Position.Y == start.Y, $"dry movement at frame {frame}");
                Check(walk.Facing == (frame <= 106 ? 3 : 1), $"retained facing while holding/spinning at frame {frame}");
                Check(walk.Sword.SpinningTick == (frame is >= 84 and < 107 ? frame - 84 : -1), $"release at frame {frame}");
            }

            Stream Open(string suffix, string infix = "")
                => File.OpenRead(Path.Combine(directory, game.ToString().ToLowerInvariant() + infix + "." + suffix));
            void Check(bool success, string detail)
            {
                if (!success)
                    throw new InvalidDataException($"Native {game} grounded sword spin mismatch: {detail}.");
            }
        }
    }
}
