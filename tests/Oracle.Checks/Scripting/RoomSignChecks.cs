using Oracle.Core;

internal static class RoomSignChecks
{
    internal static void Verify(string directory)
    {
        Verify(Game.Ages, new(0, 0x2a), 0x35);
        Verify(Game.Seasons, new(0, 0x4d), 0x52);

        void Verify(Game game, LayoutAddress room, byte signTile)
        {
            var name = game.ToString().ToLowerInvariant();
            using var signBytes = Open("orsg");
            var signs = SignTextCatalog.Read(signBytes, game);
            using var roomTilesets = Open("orat");
            var tilesets = RoomTilesetCatalog.Read(roomTilesets, game);
            var choice = game == Game.Ages ? tilesets.AgesRoom(room.Group, room.Index)
                : tilesets.SeasonsRoom(room.Group, room.Index, Season.Spring);
            using var layoutBytes = Open("orly");
            var layout = LayoutPack.Read(layoutBytes, game).Get(choice.Layout);
            using var props = Open("ormt", $"-metatiles-{MetatileProperties.Key(choice)}");
            var (collisions, terrain) = MetatileProperties.Read(props, game, choice).Compose(layout, false);
            var ground = new LogicalRoomGround(room, choice.Tileset, collisions, terrain);
            using var movementBytes = Open("orwk");
            using var edgeBytes = Open("orst");
            using var warpBytes = Open("orwp");
            var movement = GroundWalking.Read(movementBytes, game);
            var edges = OverworldEdges.Read(edgeBytes, game);
            var warps = WarpCatalog.Read(warpBytes, game);

            Check(signs.At(room, signTile) == 0x2e01, "wrong native sign catalog entry");
            var texts = signs.TextIds.ToArray();
            Check(texts.Length == (game == Game.Ages ? 33 : 30), "wrong number of unique native sign lines");
            foreach (var line in texts.Append(SignTextCatalog.WrongSide).Append(SignTextCatalog.Unmapped))
                for (var speed = 0; speed < 5; speed++)
                {
                    using var captured = Open("ordg", $"-text-{line:x4}{SpeedSuffix(speed)}");
                    Check(NativeTextbox.Read(captured, (byte)line).ImageCount > 0,
                        $"missing pixels for {line:x4}, message speed {speed}");
                }
            var bottom = RoomTileState.CellCenter(signTile + 0x10);
            var side = RoomTileState.CellCenter(signTile - 1);
            int[] firstGate = game == Game.Ages ? [197, 141, 113, 85, 57] : [211, 151, 121, 91, 61];
            for (var speed = 0; speed < firstGate.Length; speed++)
                Exercise(ground, bottom, 0, DPad.Up, 0x2e01, bottom with { Y = (ushort)(bottom.Y - 0x600) },
                    speed, firstGate[speed]);
            Exercise(ground, side, 1, DPad.Right, SignTextCatalog.WrongSide, side with { X = (ushort)(side.X + 0x400) });
            Exercise(ground with { Address = new(0, 0xfe) }, bottom, 0, DPad.Up, SignTextCatalog.Unmapped,
                bottom with { Y = (ushort)(bottom.Y - 0x600) });

            void Exercise(LogicalRoomGround current, WalkingPosition spawn, int facing, DPad direction, ushort line, WalkingPosition expected, int speed = 2, int? gate = null)
            {
                var version = new LogicalRoomWalk(movement, edges, warps, _ => null, current, spawn);
                version.EnableGroundEffects(initialFacing: facing);
                version.EnableSigns(signs, _ => layout, requested =>
                {
                    using var text = Open("ordg", $"-text-{requested:x4}{SpeedSuffix(speed)}");
                    return NativeTextbox.Read(text, (byte)requested);
                });
                Check(version.SignText is null, "textbox opened before approach");
                version.Tick(DPad.None, ItemButtons.A);
                Check(version.SignText is null, "sign read from beyond the wall probes");
                for (var tick = 0; tick < 12; tick++)
                    version.Tick(direction);
                Check(version.Position == expected && version.SignText is null, $"unexpected signed approach at {version.Position}");
                version.Tick(DPad.None, ItemButtons.B);
                Check(version.SignText is null, "B read a sign");
                version.Tick(DPad.None, ItemButtons.A);
                Check(version.SignTextLine == line && version.SignText?.IsOpen == true && version.ControlsLocked, $"didn't display script text {line:x4}");
                version.Tick(DPad.Down, ItemButtons.A);
                Check(version.Position == expected && version.SignText is not null, "movement escaped the open textbox");
                if (gate is int native)
                {
                    for (var tick = 0; tick <= native && version.SignText is { AwaitsInput: false }; tick++)
                        version.Tick(DPad.None);
                    Check(version.SignText is { AwaitsInput: true } displayed && displayed.PublicationIndex == native,
                        $"first input gate does not match native update {native} at message speed {speed}");
                }
                for (var tick = 0; tick < 400 && version.SignText is not null; tick++)
                {
                    version.Tick(DPad.None);
                    if (version.SignText?.AwaitsInput == true)
                        version.Tick(DPad.None, ItemButtons.B);
                }
                Check(version.SignText is null && version.SignTextLine is null, "could not close the sign text");
                version.Tick(DPad.None);
                version.Tick(DPad.None, ItemButtons.A);
                Check(version.SignTextLine == line, "could not reread the same sign");
            }

            void Check(bool success, string failure)
            {
                if (!success)
                    throw new InvalidDataException($"{game} {room}: {failure}");
            }

            static string SpeedSuffix(int speed) => speed == 2 ? "" : $"-speed-{speed}";

            Stream Open(string suffix, string infix = "")
                => File.OpenRead(Path.Combine(directory, name + infix + "." + suffix));
        }
    }
}
