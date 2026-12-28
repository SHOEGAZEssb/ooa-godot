namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedThrownTileBoundaryRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, _) =>
            {
                bool ages = game == OracleGame.Ages;
                var session = root._gameplaySession!;
                foreach (bool large in new[] { false, true })
                {
                    if (ages) root.LoadDebugRoom(large ? 4 : 0, large ? 0x0a : 0x38);
                    else root._seasonsGameplay!.DebugTravel(large ? 4 : 0, large ? 0x4b : 0xb0);
                    var room = session.Rooms.CurrentRoom;
                    var memory = session.Rooms.RuntimeState;
                    var native = new LinkCollisionRom(bankedStack: true, game: game);
                    native[memory.FieldAddress("wRoomIsLarge")] = (byte)(large ? 1 : 0);
                    native.Call(ages ? 0x5f00 : 0x5d46, bank: 1);
                    int edge = memory.FieldAddress("wRoomEdgeY");
                    FailIf(native[edge+1] != room.Width ||
                        native[edge] != room.Height + (large ? 16 : 0),
                        $"{game}: test must use original small/large room limits.");
                    int activeType = ages ? 0xffae : 0xffac;
                    native[activeType] = 0;
                    for (int p = 0; p < 256; p++)
                        native[0xce00+p] = room.ReadNativeCollisionByte((byte)p, memory);
                    foreach (int y in new[] { -1, 0, room.Height-8, room.Height-1, room.Height, room.Height+7, room.Height+16 })
                    foreach (int x in new[] { -1, 0, 8, room.Width-1, room.Width, room.Width+3 })
                    {
                        byte yh = unchecked((byte)y), xh = unchecked((byte)x);
                        Vector2 point = new(x, y);
                        native[0xd00b] = yh; native[0xd00d] = xh;
                        native.Call(ages ? 0x219f : 0x215d, bank: 0);
                        bool inside = (native[0xc201] & 0x10) != 0;
                        FailIf(room.WithinNativeObjectBoundary(point) != inside,
                            $"{game}: original object boundary at {point}.");
                        native.Call(ages ? 0x14d1 : 0x14bf, bank: 0, speed: yh, angle: xh);
                        bool blocked = yh < 0xb0 && (native[0xc201] & 0x10) != 0;
                        FailIf(room.NativeThrowTileCollision(point, memory) != blocked,
                            $"{game}: native thrown-item wall probe at {point}, including padded collision $ff. byte {room.ReadNativeCollisionByte((byte)((yh & 0xf0) | (xh >> 4)), memory):x2}/{native[0xce00 + ((yh & 0xf0) | (xh >> 4))]:x2}, flag {native[0xc201]:x2}, clone {room.NativeThrowTileCollision(point, memory)}, ROM {blocked}.");
                    }
                }
            });
    }
}
