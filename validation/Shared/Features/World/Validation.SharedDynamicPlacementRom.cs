namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedDynamicPlacementRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var memory = rooms.RuntimeState;
                var room = rooms.CurrentRoom;
                var entities = session.Entities;
                var inventory = session.Inventory;
                int aItem = game == OracleGame.Ages ? TreasureId.CaneOfSomaria : TreasureId.RodOfSeasons;
                string stream = game == OracleGame.Ages ? "group0Map94ObjectData" : "objectData7e4a";
                byte subid = game == OracleGame.Ages ? (byte)0 : (byte)3;
                byte[] source = [0xf6, 0x20, 0x09, subid, 0xf6, 0x20, 0x0c, 0, 0xff];
                // compare the same actual imported two-enemy declaration in
                // both engines, after the common graphics routine's real
                // equipped-item scratch write. No artificial cursor offset.
                foreach (byte scroll in new byte[] { 1, 8 })
                {
                    entities.Clear();
                    byte floor = game == OracleGame.Ages ? (byte)0xa0 : (byte)0x04;
                    for (int y = 0; y < room.HeightInTiles; y++)
                    for (int x = 0; x < room.WidthInTiles; x++)
                        room.SetPositionTileAndCollision(new(x * 16 + 8, y * 16 + 8), floor, 0, 0);
                    inventory.SetScriptedEquippedItems(TreasureId.None, aItem);
                    memory.SetField("wDontUpdateStatusBar", 0);
                    memory.SetField("wScrollMode", scroll);
                    memory.SetField("wScreenTransitionDirection", 1);
                    memory.SetField("wWarpDestPos", 0x20);
                    EnemyPlacementReservations.BeginRoomParse(memory);
                    var random = entities.Random;
                    random.RestoreState(random.CaptureState() with { Rng1 = 0x37, Rng2 = 0x0d, Calls = 0 });
                    random.BeginRoomParse();
                    var native = SharedNativeEnemyReference(rooms, root._scene.Player, EnemyId.Octorok);
                    native.InitializeHud(inventory.HealthQuarters, inventory.Rupees);
                    native[0xcd00] = scroll; native[0xcd02] = 1; native[0xcc4a] = 0x20;
                    native[0xff94] = 0x37; native[0xff95] = 0x0d;
                    native.GeneratePlacementBuffer(); native[0xcdd1] = 0;
                    for (int address = 0xcec0; address < 0xcee0; address++) native[address] = 0;
                    native.LoadCommonGraphics();
                    session.StatusBar.LoadCommonGraphics(room.TilesetFlags);
                    for (int i = 0; i < 7; i++)
                        FailIf(memory.ReadWramByte(0xcec0 + i) != native[0xcec0 + i],
                            $"{game}: native HUD item scratch ${i:x2} differs.");
                    int overflow = EnemyPlacementMemory.Positions + native[0xcec1];
                    byte oldCollision = (byte)room.GetTerrainInfo(new((overflow & 15) * 16 + 8,
                        ((overflow & 0xff) >> 4) * 16 + 8)).Collision;
                    native.ParseObjectStream(source);
                    entities.ParseNativeObjectStream(stream);
                    for (int i = 0; i < 2; i++)
                    {
                        int slot = 0xd080 + i * 0x100;
                        var entity = entities.EnemySlots.At(i);
                        FailIf(native[slot] == 0 || entity?.PresentationNode is not EnemyCharacter actor ||
                            actor.Position != new Vector2(native.Word(slot + 12) / 256f, native.Word(slot + 10) / 256f),
                            $"{game}: late enemy slot {i} coordinates differ after HUD scratch (scroll ${scroll:x2}).");
                    }
                    for (int i = 0; i < 32; i++)
                        FailIf(memory.ReadWramByte(0xcec0 + i) != native[0xcec0 + i],
                            $"{game}: dynamic placement scratch ${i:x2} differs.");
                    byte packed = (byte)overflow;
                    if (room.HasPackedLayoutStorage(packed))
                    {
                        FailIf(room.GetPackedStorageMetatile(packed) != native[overflow] ||
                            room.GetTerrainInfo(new((packed & 15) * 16 + 8, (packed >> 4) * 16 + 8)).Collision != oldCollision,
                            $"{game}: stale reservation count must write native layout without rewriting collision.");
                    }
                    var state = random.CaptureState();
                    FailIf(state.Calls != native.RandomCalls || state.Rng1 != native[0xff94] || state.Rng2 != native[0xff95],
                        $"{game}: late placement must consume buffer bytes, not new RNG draws.");
                }
            });
    }
}
