using Oracle.Core;

internal static class GrassWalkingChecks
{
    internal static void Verify(string directory)
    {
        Verify(Game.Ages, 0x73, Season.Spring, new(0x7800, 0x2800), east: 20, west: 20);
        Verify(Game.Seasons, 0xb6, Season.Winter, new(0x5800, 0x4800), east: 22, west: 22);

        void Verify(Game game, byte room, Season season, WalkingPosition position, int east, int west)
        {
            var name = game.ToString().ToLowerInvariant();
            Stream Open(string suffix) => File.OpenRead(Path.Combine(directory, name + suffix));
            using var index = Open(".orat");
            var tilesets = RoomTilesetCatalog.Read(index, game);
            var choice = game == Game.Ages ? tilesets.AgesRoom(0, room, false) : tilesets.SeasonsRoom(0, room, season);
            using var layouts = Open(".orly");
            var layout = LayoutPack.Read(layouts, game).Get(choice.Layout);
            using var metatilePack = Open($"-metatiles-{MetatileProperties.Key(choice)}.ormt");
            var (collisions, terrain) = MetatileProperties.Read(metatilePack, game, choice).Compose(layout, false);
            using var walkingPack = Open(".orwk");
            var walking = GroundWalking.Read(walkingPack, game);
            var expectedX = (int)position.X;
            var expectedY = position.Y;

            for (var age = 0; age < east + west; age++)
            {
                // Ages moves from bare ground into grass at x=$80, then back;
                // Seasons' original winter landing starts within the grass.
                var expectedSurface = game == Game.Seasons || expectedX >= 0x8000
                    ? LinkTerrain.Grass : LinkTerrain.Normal;
                if (terrain.At(RoomTerrain.TileUnder(position)) != expectedSurface)
                    throw new InvalidDataException($"{game} room {room:x2}: original grass classification at {age}.");
                var angle = walking.AngleFor(age < east ? DPad.Right : DPad.Left);
                position = walking.MoveInRoom(room, false, true, collisions.Tiles, position, angle, out var walls, terrain).Position;
                var step = expectedSurface == LinkTerrain.Grass ? 0x00c0 : 0x0100;
                expectedX += age < east ? step : -step;
                if (position.X != expectedX || position.Y != expectedY || walls != 0)
                    throw new InvalidDataException($"{game} room {room:x2}: native walking update {age + 1} expected {expectedX:x4}/{expectedY:x4}, got {position.X:x4}/{position.Y:x4}, walls {walls:x2}.");
            }
        }
    }
}
