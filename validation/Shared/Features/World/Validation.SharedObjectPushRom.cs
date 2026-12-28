namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedObjectPushRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, _) =>
            {
                if (game == OracleGame.Ages) root.LoadDebugRoom(4, 0x13);
                else root._seasonsGameplay!.DebugTravel(4, 0x29);
                var session = root._gameplaySession!;
                var room = session.Rooms.CurrentRoom;
                var player = root._scene.Player;
                var center = Enumerable.Range(0, room.WidthInTiles * room.HeightInTiles)
                    .Select(i => new Vector2(i % room.WidthInTiles * 16 + 8, i / room.WidthInTiles * 16 + 8))
                    .First(p => p.X >= 48 && p.Y >= 48 && p.X < room.Width - 32 && p.Y < room.Height - 32 &&
                        new[] { Vector2.Zero, Vector2.Up * 16, Vector2.Down * 16, Vector2.Left * 16, Vector2.Right * 16 }
                            .All(offset => room.GetTerrainInfo(p + offset).Collision == 0));
                foreach (var (offset, expected) in new[] { (new Vector2(-8.5f, -9.25f), true), (new Vector2(14, 0), false),
                    (new Vector2(-14, 0), true), (new Vector2(0, -13), false) })
                {
                    var position = center + offset;
                    player.WarpTo(position, recordSafe: false);
                    // Keep the stored target distinct from current Link XY to
                    // prove the source uses hEnemyTarget rather than resampling.
                    var target = center + new Vector2(-8, -4);
                    var native = new BraceletRom(room, player.PrecisePosition, ObjectDirection.Up, session.Inventory.ActiveRing, game: game);
                    // Declare the pre-handler Link state explicitly: the
                    // fixture constructor also probes room collisions.
                    native[0xd000] = 3; native[0xd026] = native[0xd027] = 6;
                    native.Word(0xd00c, (int)(player.PrecisePosition.X * 256));
                    native.Word(0xd00a, (int)(player.PrecisePosition.Y * 256));
                    const int at = 0xd080;
                    native[at] = 1; native[at + 11] = (byte)center.Y; native[at + 13] = (byte)center.X;
                    native[at + 0x26] = 6; native[at + 0x27] = 8;
                    native[0xd033] = session.Rooms.RuntimeState.ReadWramByte(0xd033); // preceding Link wall sample
                    native.PushLinkAwayFromNativeObject(at, target);
                    bool pushed = player.ApplyObjectPushOnOverlap(center, new Rect2(center - new Vector2(8, 6), new Vector2(16, 12)), target);
                    FailIf(pushed != expected || (int)(player.PrecisePosition.X * 256) != native.Word(0xd00c) ||
                        (int)(player.PrecisePosition.Y * 256) != native.Word(0xd00a),
                        $"{game}: native object push offset {offset}, overlap {pushed}/{expected}, XY {player.PrecisePosition}/{new Vector2(native.Word(0xd00c)/256f, native.Word(0xd00a)/256f)}.");
                }
            });
    }
}
