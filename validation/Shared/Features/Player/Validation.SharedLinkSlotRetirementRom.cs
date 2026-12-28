namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedLinkSlotRetirementRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var player = root._scene.Player;
                var rooms = session.Rooms;
                var native = new LinkCollisionRom(bankedStack: true, game: game);
                native[0xd000] = 3;
                FailIf(!player.NativeObjectSlotAllocated, $"{game}: a playable Link must own its reserved slot.");
                native.Call(game == OracleGame.Ages ? 0x35ba : 0x353c, bank: 0);
                player.ClearLinkObjectForCutscene();
                FailIf(player.NativeObjectSlotAllocated != (native[0xd000] != 0) || player.Visible,
                    $"{game}: clearLinkObject must retire the reserved slot, not just its node visibility.");

                var memory = rooms.RuntimeState;
                native[memory.FieldAddress("wLinkObjectIndex")] = 0xd0;
                native[memory.FieldAddress("wScrollMode")] = 1;
                native[memory.FieldAddress("wScreenTransitionBoundaryX")] = (byte)(rooms.CurrentRoom.Width - 6);
                native[memory.FieldAddress("wScreenTransitionBoundaryY")] = (byte)(rooms.CurrentRoom.Height - 6);
                native.Call(0x4105, bank: 1); // screenTransitionState2, both games
                ScreenBoundaryController.ClampRetiredLink(player, rooms.CurrentRoom);
                FailIf(player.NativeObjectSlotAllocated || player.PrecisePosition !=
                    new Vector2(native[0xd00d], native[0xd00b]),
                    $"{game}: a full object pass must clamp retired Link without allocating him.");

                var destination = new WarpDestinationRom(game);
                destination.Apply(rooms.ActiveGroup, rooms.CurrentDungeonIndex,
                    0x80 | rooms.ActiveGroup, rooms.CurrentRoom.Id, 0x44);
                player.WarpTo(destination.Position);
                FailIf(player.NativeObjectSlotAllocated != destination.LinkAllocated ||
                    !player.NativeObjectSlotAllocated || player.PrecisePosition != destination.Position ||
                    player.Visible != destination.LinkVisible,
                    $"{game}: destination allocation must retain the native hidden state until Link's first object visit.");

                native[0xd000] = 3;
                native[0xd00b] = (byte)destination.Position.Y;
                native[0xd00d] = (byte)destination.Position.X;
                native.Call(game == OracleGame.Ages ? 0x49e4 : 0x499d, bank: 5);
                var app = new ApplicationValidationFixture(root);
                app.Step(1, Vector2.Zero, batched: batched);
                FailIf(player.Visible != ((native[0xd01a] & 0x80) != 0) || !player.Visible,
                    $"{game}: Link's initial object visit must publish visibility.");
            });
    }
}
