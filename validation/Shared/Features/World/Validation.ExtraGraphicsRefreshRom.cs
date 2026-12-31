namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateExtraGraphicsRefreshRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, _) =>
            {
                var session = root._gameplaySession!;
                var world = session.Entities;
                var memory = session.Rooms.RuntimeState;
                world.Clear();
                world.ObjectGraphics.ClearResidentHeaders();
                int cursor = memory.FieldAddress("wLoadedObjectGfxIndex");
                int request = memory.FieldAddress("wEnemyIDToLoadExtraGfx");
                int tree = memory.FieldAddress("wLoadedTreeGfxIndex");
                byte id = game == OracleGame.Ages ? (byte)0x71 : (byte)SeasonsEnemyId.Dodongo;
                // graphics upload and sprite drawing switch the WRAM bank. Like
                // BraceletRom, keep the nested native return stack in common WRAM.
                var native = new LinkCollisionRom(bankedStack: true, game: game);
                // Beamos owns the following slot, so the first extra header
                // must displace and reload it before the second VBlank.
                FailIf(!world.TrySpawnDebugEnemy(EnemyId.Beamos, 0, new(80, 72), out string error), error);
                var owner = world.EntityAdapters<BeamosRoomEntity>().Single();
                int headers = cursor + 2;
                byte liveHeader = EnemyDefinitionDatabase.For(session.Rooms.AssetRoot).GraphicsHeader(EnemyId.Beamos);
                memory.SetWramByte(headers + 14, liveHeader);
                memory.SetWramByte(headers + 15, 1);
                world.ObjectGraphics.RequireForRoomObject(owner, liveHeader);
                native[headers + 14] = liveHeader;
                native[headers + 15] = 1;
                const int enemy = 0xd080, tileBase = enemy + 0x1d, tileOffset = 5;
                native[enemy] = 1;
                native[enemy + 1] = EnemyId.Beamos;
                native[tileBase] = 0xe0 + tileOffset;
                // starts at slot six to exercise wraparound on longer chains.
                memory.SetWramByte(cursor, 6);
                native[cursor] = 6;
                memory.SetWramByte(request, id);
                native[request] = id;
                memory.SetWramByte(tree, id);
                native[tree] = id;
                // wcc07, between the cursor and the header array, selects
                // the alternating CGB DMA decompression buffer (bank0.loadObjectGfx2).
                // Godot has no such buffer, so compare the actual residency
                // cursor, all sixteen header/usage bytes and request lifetime.
                var residencyAddresses = new[] { cursor }.Concat(Enumerable.Range(headers, 16))
                    .Concat(new[] { request, tree }).ToArray();
                byte[] Snapshot() => residencyAddresses.Append(tileBase)
                    .Select(nativeAddress => native[nativeAddress]).ToArray();
                var expected = new List<byte[]>();
                native.ObserveObjectGraphicsVBlank = () => expected.Add(Snapshot());
                native.Call(0x4154, bank: 0x3f);
                native[tree] = 0; // bank0.refreshObjectGfx clears the tree latch after bank3f returns.
                FailIf(expected.Count < 2, $"{game}: native request must use an extra header.");
                using var pass = world.RunRoomObjectGraphicsRefresh().GetEnumerator();
                byte[] Actual() => residencyAddresses.Select(memory.ReadWramByte)
                    .Append(checked((byte)world.ObjectGraphics.ObjectTileIndexBase(owner, liveHeader, tileOffset)!.Value)).ToArray();
                for (int i = 0; i < expected.Count; i++)
                    FailIf(!pass.MoveNext() || !Actual().SequenceEqual(expected[i]),
                        $"{game}: header residency/cursor/request differs before native VBlank {i+1}: " +
                        $"clone {Convert.ToHexString(Actual())}, ROM {Convert.ToHexString(expected[i])}.");
                FailIf(pass.MoveNext() || !Actual().SequenceEqual(Snapshot()),
                    $"{game}: residency and request lifetime must match on native return: " +
                    $"clone {Convert.ToHexString(Actual())}, ROM {Convert.ToHexString(Snapshot())}.");
            });
    }
}
