namespace Oracles;

public sealed partial class ValidationRoot
{
    private void ValidateSharedTorchPaletteLinkGateRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                bool ages = game == OracleGame.Ages;
                int group = ages ? 5 : 4, roomId = ages ? 0xa8 : 0x39;
                if (ages) root.LoadDebugRoom(group, roomId);
                else root._seasonsGameplay!.DebugTravel(group, roomId);
                var session = root._gameplaySession!;
                var world = session.Entities;
                var rooms = session.Rooms;
                var player = root._scene.Player;
                var room = rooms.CurrentRoom;
                world.Clear(); player.ClearNativeItemParents();
                // Declared palette-thread fixture, on real dungeon layout.
                // Flatten the short path to isolate Link's palette admission.
                for (int x = 3; x <= 6; x++)
                    room.SetPositionTileAndCollision(new(x * 16 + 8, 72), 0xa0, 0, 0);
                player.WarpTo(new(72, 72)); player.Face(Vector2I.Right);
                var data = LightableTorchDatabase.For(rooms.AssetRoot);
                var fade = new DarkRoomState(room, data);
                var record = new DarkRoomDatabaseRecord(group, roomId, 0, DarkRoomDatabaseObjectKind.Handler,
                    PartId.DarkRoomHandler, 0, 0, 0, 0, 0, "", "partCode08");
                world.AddEntity(new DarkRoomHandlerRoomEntity(record, room, data, fade));
                fade.BeginBrighten(data.PartialDarkParameter);
                var native = SharedNativeEnemyReference(rooms, player, EnemyId.Rope);
                native[0xcbca] = 0;
                native[0xcd00] = native[0xcdd1] = 1;
                native[0xd008] = ObjectDirection.Right;
                native.InitializeWalkingAnimation();
                native.SetNativeByte(0xc4ae, (byte)data.FullDarkParameter);
                // Execute original brightenRoomLightly; no prescribed wait.
                SomariaPrivate<LinkCollisionRom>(native, "_rom").Call(ages ? 0x3338 : 0x31f7, bank: 0);
                var app = new ApplicationValidationFixture(root);
                int visits = 0;
                while (native.ReadNativeByte(0xc4ab) != 0 && visits++ < 32)
                {
                    native.UpdateCombatFrame(world.FrameCounter + 1, 0x10);
                    native.AdvancePaletteThread();
                    app.StepLogicalUpdates(1, Vector2.Right, batched: batched);
                    FailIf(player.PrecisePosition != new Vector2(native.Word(0xd00c) / 256f, native.Word(0xd00a) / 256f) ||
                        player.PrecisePosition != new Vector2(72, 72) || fade.FadeActive != (native.ReadNativeByte(0xc4ab) != 0),
                        $"{game}: native torch fade visit {visits}: Link {player.PrecisePosition}, active {fade.FadeActive}/{native.ReadNativeByte(0xc4ab)}.");
                }
                FailIf(visits == 0 || native.ReadNativeByte(0xc4ab) != 0 || fade.FadeActive,
                    $"{game}: native partial brightening did not complete.");
                native.UpdateCombatFrame(world.FrameCounter + 1, 0x10);
                app.StepLogicalUpdates(1, Vector2.Right, batched: batched);
                FailIf(player.PrecisePosition != new Vector2(native.Word(0xd00c) / 256f, native.Word(0xd00a) / 256f) ||
                    player.PrecisePosition == new Vector2(72, 72),
                    $"{game}: Link did not resume movement on the first update after palette completion.");
            });
    }
}
