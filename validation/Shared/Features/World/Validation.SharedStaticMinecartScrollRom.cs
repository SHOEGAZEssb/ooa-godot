namespace Oracles;

public sealed partial class ValidationRoot
{
    private void ValidateSharedStaticMinecartScrollRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, _) =>
            {
                bool ages = game == OracleGame.Ages;
                const int group = 4, dungeon = 4;
                int source = ages ? 0x77 : 0x80, target = ages ? 0x78 : 0x7c;
                if (ages) root.LoadDebugRoom(group, source);
                else root._seasonsGameplay!.DebugTravel(group, source);
                var session = root._gameplaySession!;
                var world = session.Entities;
                var rooms = session.Rooms;
                var memory = rooms.RuntimeState;
                var player = root._scene.Player;
                var destination = rooms.GetRoom(group, target);
                StaticObjectState.LoadDungeon(memory, dungeon);
                var expected = StaticObjectState.Data(memory).Records(dungeon).Single(record => record.Room == target);
                // The native static parser is independent of ordinary ENEMY
                // slot pressure and runs after parseObjectData returns.
                var native = new LinkCollisionRom(game: game);
                native[ages ? 0xcc39 : 0xcc55] = dungeon;
                native.Call(ages ? 0x5085 : 0x4ea4, bank: ages ? 0x16 : 0x15);
                native[ages ? 0xcc30 : 0xcc4c] = (byte)target;
                native.Call(ages ? 0x5015 : 0x4e35, bank: ages ? 0x16 : 0x15);
                const int nativeAt = 0xd240;
                FailIf(native[nativeAt] == 0 || native[nativeAt + 1] != 0x16 || native[nativeAt + 2] != expected.SubId,
                    $"{game}: native static cart ${target:x2} missing.");
                // Use the ordinary shared screen-scroll admission path, with
                // the source room still occupying its live physical slots.
                Vector2 incoming = ages ? Vector2.Right * destination.Width : Vector2.Up * destination.Height;
                world.BeginScreenTransition(group, destination, incoming, player);
                var cart = world.Entities<MinecartInteractionRoomEntity>().SingleOrDefault(actor =>
                    actor.PrecisePosition == new Vector2(expected.X, expected.Y));
                FailIf(cart is null, $"{game}: missing incoming static cart ${target:x2} at {expected.X}/{expected.Y}.");
                int slot = world.InteractionSlots.OccupiedSlots().Single(entry => ReferenceEquals(entry.Entity.Node, cart)).Index;
                int at = 0xd040 + slot * 256;
                foreach (int offset in new[] { 0, 1, 2, 4, 0x0b, 0x0d, 0x16, 0x17 })
                    FailIf(memory.ReadWramByte(at + offset) != native[nativeAt + offset],
                        $"{game}: static cart entering ${target:x2}, byte ${offset:x2} differs from native parse.");
            });
    }

    private void ValidateSharedCheckpointDungeonStaticRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, _) =>
            {
                bool ages = game == OracleGame.Ages;
                const int group = 4, dungeon = 4;
                int entrance = ages ? 0x91 : 0x81;
                if (ages) root.LoadDebugRoom(group, entrance);
                else root._seasonsGameplay!.DebugTravel(group, entrance);
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var world = session.Entities;
                var memory = rooms.RuntimeState;
                var player = root._scene.Player;
                var point = new Vector2(120, 149);
                player.WarpTo(point); player.Face(Vector2I.Up);
                world.Clear(); StaticObjectState.Clear(memory);
                var native = new BraceletRom(rooms.CurrentRoom, point, 0, 0xff, game: game);
                native.LoadSave(rooms.SaveData);
                native.InitializeWalkingAnimation(); native[0xd004] = 1;
                native.SetNativeByte(memory.FieldAddress("wActiveGroup"), group);
                native.SetNativeByte(memory.FieldAddress("wActiveRoom"), (byte)entrance);
                native.SetNativeByte(memory.FieldAddress("wDungeonIndex"), dungeon);
                memory.SetField("wScrollMode", 2); native[0xcd00] = 2;
                foreach (string field in new[] { "wToggleBlocksState", "wSwitchState", "wSpinnerState" })
                {
                    memory.SetField(field, 0x55);
                    native.SetNativeByte(memory.FieldAddress(field), 0x55);
                }
                native.GeneratePlacementBuffer();
                native.ParseObjectAddress(NativeObjectStreamDatabase.For(rooms.AssetRoot).Root(group, entrance));
                // initializeGame/func_5a60 uses whiteout mode $02 but an
                // ordinary packed warp placement, not a directional screen warp.
                world.LoadRoom(group, rooms.CurrentRoom, EnemyPlacementContext.Warp(rooms.CurrentRoom.GetPackedPosition(point)));
                world.AdvanceEntityFrames(FixedUpdateClock.UpdateDelta, player);
                native.AdvanceInteractions(world.FrameCounter);
                var data = StaticObjectState.Data(memory);
                FailIf(native.ReadNativeByte(data.Start) != 3 || memory.ReadWramByte(data.Start) != 3,
                    $"{game}: reloading the D4 checkpoint must restore the static records in entrance state zero.");
                for (int offset = 0; offset < data.Slots * 8; offset++)
                {
                    int at = data.Start + offset;
                    FailIf(memory.ReadWramByte(at) != native.ReadNativeByte(at),
                        $"{game}: D4 checkpoint static byte ${at:x4} differs.");
                }
                foreach (string field in new[] { "wToggleBlocksState", "wSwitchState", "wSpinnerState" })
                    FailIf(memory.ReadField(field) != native.ReadNativeByte(memory.FieldAddress(field)),
                        $"{game}: D4 checkpoint {field} differs.");
                // The title request still records the checkpoint, but
                // textThreadStart refuses display while mode $02 is live.
                var dialogue = root._scene.Dialogue;
                FailIf(dialogue.IsOpen, $"{game}: checkpoint whiteout must not display the entrance title.");
                dialogue.ShowGameplayMessage("Test", point.Y);
                FailIf(dialogue.IsOpen, $"{game}: text thread admitted a mode $02 message.");
                memory.SetField("wScrollMode", 1);
                dialogue.ShowGameplayMessage("Test", point.Y);
                FailIf(!dialogue.IsOpen, $"{game}: ordinary mode $01 must admit text.");
                dialogue.Close();
            });
    }

}
