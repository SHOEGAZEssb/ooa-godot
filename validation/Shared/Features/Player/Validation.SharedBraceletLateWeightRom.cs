namespace Oracles;

public sealed partial class ValidationRoot
{
    private void ValidateSharedBraceletLateWeightRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, _) =>
            {
                var session = root._gameplaySession!;
                var player = root._scene.Player;
                player.WarpTo(new(88, 66));
                // Stage the real Link parent and related ENEMY copy boundary.
                // The parent selected its lift frame before an actor publishes
                // its weight in the following enemy pass (e.g. boss or companion).
                var rom = new BraceletRom(session.Rooms.CurrentRoom, player.Position, 0, 0xff, game: game);
                rom.Word(0xd018, 0xd080);
                rom[0xcc5a] = 0xc2;
                foreach (int frame in new[] { 0, 1, 2 })
                foreach (int weight in new[] { 0, 1, 2, 3, 4 })
                foreach (int direction in new[] { 0, 1, 2, 3 })
                {
                    player.BraceletObjectWeight = 0;
                    player.SetBraceletEntityLiftFrame(frame);
                    // The actor and then the facing publication occur later.
                    player.BraceletObjectWeight = weight;
                    player.Face((Vector2I)OracleObjectMath.StrictCardinalVector(direction * 8));
                    rom[0xcc5b] = (byte)(weight * 16 + frame * 4);
                    rom[0xd008] = (byte)direction;
                    rom.Call(6, 0x54df);
                    Vector2I offset = CarriedObjectMotion.HeldOffset(player);
                    FailIf(rom[0xd08b] != (int)player.Position.Y || rom[0xd08d] != (int)player.Position.X + offset.X ||
                        unchecked((sbyte)rom[0xd08f]) != offset.Y,
                        $"{game}: native late weight{weight}/frame{frame}/direction{direction} must use the live publication, got {offset}.");
                }
                player.SetBraceletEntityLiftFrame(null);
                player.BraceletObjectWeight = 0;
            });
    }
}
