namespace Oracles;

public sealed partial class ValidationRoot
{
    private void ValidateSharedDiveJumpCollisionRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                if (game == OracleGame.Ages) root.LoadDebugRoom(0, 0x33);
                else root._seasonsGameplay!.DebugTravel(4, 0x80);
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var world = session.Entities;
                var player = root._scene.Player;
                var inventory = session.Inventory;
                var room = rooms.CurrentRoom;
                world.Clear();
                inventory.GiveTreasure(TreasureId.Flippers, 0);
                inventory.GiveTreasure(TreasureId.Feather, 1);
                inventory.EquipA(TreasureId.Feather); inventory.EquipB(TreasureId.None);
                var point = new Vector2(80, 64);
                var types = TilePropertyDatabase.For(rooms.AssetRoot);
                byte water = (byte)Enumerable.Range(0, 256).First(tile =>
                    types.Type(room.ActiveCollisions, (byte)tile) == TerrainType.Water &&
                    types.Hazard(room.ActiveCollisions, (byte)tile) == HazardType.Water);
                byte floor = (byte)Enumerable.Range(0, 256).First(tile => room.GetCollision((byte)tile) == 0 &&
                    types.Type(room.ActiveCollisions, (byte)tile) == TerrainType.Normal &&
                    types.Hazard(room.ActiveCollisions, (byte)tile) == HazardType.None);
                void SetSurface(byte tile, byte collision)
                {
                    for (int dy = -16; dy <= 16; dy += 16)
                    for (int dx = -16; dx <= 16; dx += 16)
                        room.SetPositionTileAndCollision(point + new Vector2(dx, dy), tile, collision, 0);
                }
                SetSurface(water, 0x10);
                player.WarpTo(point); player.Face(Vector2I.Up);
                var native = new BraceletRom(room, point, 0, 0xff, game: game);
                native.LoadSave(rooms.SaveData);
                native.InitializeWalkingAnimation(); native[0xd004] = 1; native[0xd009] = 0xff;
                native[0xd024] = 0x80; native[0xcd00] = 1;
                var app = new ApplicationValidationFixture(root);
                int update = 0;
                int previous = 0;
                void Step(int keys = 0)
                {
                    int edge = keys & ~previous; previous = keys;
                    app.Step(1, Vector2.Zero, MenuRomActions(keys), MenuRomActions(edge), batched: batched,
                        afterUpdate: () =>
                        {
                            native.UpdateLinkItems(++update, keys);
                            bool enabled = (native[0xd024] & 0x80) != 0;
                            int z = unchecked((short)native.Word(0xd00e));
                            FailIf(player.PatchCollisionsEnabled != enabled || player.ObjectZFixed != z ||
                                player.PrecisePosition != new Vector2(native.Word(0xd00c), native.Word(0xd00a)) / 256,
                                $"{game}, dive-to-jump update {update}: contact {player.PatchCollisionsEnabled}/{enabled}, Z {player.ObjectZFixed}/{z}, position {player.PrecisePosition}/{native.Word(0xd00c)/256f},{native.Word(0xd00a)/256f}.");
                        });
                }
                for (int i = 0; i < 12; i++) Step();
                Step(2);
                FailIf(!player.TopDownDiving || player.PatchCollisionsEnabled,
                    $"{game}: native diving must disable Link body contact.");
                // Stage the same water-to-ground tile boundary for both
                // implementations; launch Feather on the very first land visit.
                SetSurface(floor, 0); native.CopyRoom(room);
                Step(1);
                FailIf(!player.TopDownAirborne || player.PatchCollisionsEnabled,
                    $"{game}: the direct jump must retain the disabled collision bit.");
                for (int i = 0; i < 40 && player.TopDownAirborne; i++) Step();
                FailIf(player.TopDownAirborne || !player.PatchCollisionsEnabled,
                    $"{game}: the native landing restores collision admission.");
            });
    }
}
