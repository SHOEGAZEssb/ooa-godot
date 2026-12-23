namespace Oracles;

public sealed partial class ValidationRoot
{
    private void ValidateSharedLinkSlotRetirementRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, _) =>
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

                var destination = new WarpDestinationRom(game);
                destination.Apply(rooms.ActiveGroup, rooms.CurrentDungeonIndex,
                    0x80 | rooms.ActiveGroup, rooms.CurrentRoom.Id, 0x44);
                player.WarpTo(destination.Position);
                FailIf(player.NativeObjectSlotAllocated != destination.LinkAllocated ||
                    !player.NativeObjectSlotAllocated || player.PrecisePosition != destination.Position,
                    $"{game}: full destination placement must allocate Link's slot again.");
            });
    }
}
