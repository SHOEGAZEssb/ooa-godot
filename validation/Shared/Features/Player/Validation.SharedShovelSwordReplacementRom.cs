namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedShovelSwordReplacementRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var entities = session.Entities;
                var player = root._scene.Player;
                var inventory = player.Inventory;
                var memory = rooms.RuntimeState;
                var shovel = ((PlayerWorld)player.World).Shovel;
                var app = new ApplicationValidationFixture(root);
                entities.Clear();
                player.ClearNativeItemParents();
                byte floor = (byte)(game == OracleGame.Ages ? 0x3a : 0x04);
                var room = rooms.CurrentRoom;
                for (int y = 16; y < 112; y += 16)
                    for (int x = 16; x < 144; x += 16)
                        room.SetPositionTileAndCollision(new(x + 8, y + 8), floor, 0, 0);
                var start = new Vector2(72, 80);
                player.WarpTo(start);
                player.Face(Vector2I.Up);
                inventory.GiveTreasure(TreasureId.Shovel, 0);
                inventory.GiveTreasure(TreasureId.Sword, 1);
                inventory.EquipA(TreasureId.None);
                inventory.EquipB(TreasureId.Shovel);
                var native = new BraceletRom(room, start, ObjectDirection.Up, 0xff, game: game);
                native.LoadSave(rooms.SaveData);
                native.InitializeWalkingAnimation();
                native.SetNativeByte(memory.FieldAddress("wActiveGroup"), (byte)room.Group);
                native.SetNativeByte(memory.FieldAddress("wActiveRoom"), (byte)room.Id);
                native[0xcd00] = 1;
                native.SetNativeByte(game == OracleGame.Ages ? 0xcc1b : 0xcc1a, 0x1a);
                var seed = entities.Random.CaptureState();
                native[0xff94] = seed.Rng1;
                native[0xff95] = seed.Rng2;
                int nativeStart = native.RandomCalls;
                void Step(bool press = false, bool walk = false)
                {
                    app.StepLogicalUpdates(1, walk ? Vector2.Up : Vector2.Zero, press ? ["item"] : [], press ? ["item"] : [],
                        batched: batched);
                    native.UpdateLinkItems(entities.FrameCounter, (press ? 2 : 0) | (walk ? 0x40 : 0), interactions: true, parts: true);
                    var random = entities.Random.CaptureState();
                    FailIf(random.Rng1 != native[0xff94] || random.Rng2 != native[0xff95] ||
                        random.Calls - seed.Calls != native.RandomCalls - nativeStart,
                        $"{game}: native shovel/sword allocation RNG differs.");
                    FailIf(player.IsUsingShovel != (native[0xd200] != 0 && native[0xd201] == TreasureId.Shovel) ||
                        player.IsAttacking != (native[0xd200] != 0 && native[0xd201] == TreasureId.Sword),
                        $"{game}: ParentItem2 ownership differs after item allocation.");
                    if (native[0xd200] != 0 && native[0xd201] == TreasureId.Shovel)
                    {
                        var captured = TasObjectSlots.Capture(session, player, true).Slots["special"][2];
                        foreach (var (field, offset) in new (string,int)[] {
                            ("enabled", 0), ("id", 1), ("subid", 2), ("state", 4) })
                            FailIf(!captured.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != native[0xd200+offset],
                                $"{game}: shovel parent {field}={value}/{native[0xd200+offset]}.");
                    }
                    int child = Enumerable.Range(0xd6, 10).Select(page => page << 8)
                        .FirstOrDefault(slot => native[slot] != 0 && native[slot + 1] == TreasureId.Shovel);
                    FailIf(shovel.ChildActive != (child != 0) || child != 0 && shovel.ChildCounter != native[child + 6],
                        $"{game}: outgoing shovel's independent child lifetime differs.");
                    FailIf(player.PrecisePosition != new Vector2(native.Word(0xd00c) / 256f, native.Word(0xd00a) / 256f),
                        $"{game}: item replacement changed Link's movement admission.");
                }
                Step();
                Step(press: true);
                for (int i = 0; i < 8 && !shovel.ChildActive; i++) Step();
                FailIf(!player.IsUsingShovel || !shovel.ChildActive || native[0xd200] != 0x11,
                    $"{game}: fixture must reach the original shovel parent and live child.");
                inventory.EquipB(TreasureId.Sword);
                player.ReassignNativeParentButtons();
                native.LoadSave(rooms.SaveData);
                native[0xd203] = 0; // menu-close assignment, old shovel has no button.
                FailIf(memory.ReadWramByte(0xd203) != 0, $"{game}: outgoing shovel still owns a button after menu close.");
                var before = entities.Random.CaptureState();
                Step(press: true, walk: true);
                FailIf(!player.IsAttacking || player.IsUsingShovel || !shovel.ChildActive || native[0xd600] == 0 || native[0xd601] != TreasureId.Sword ||
                    entities.Random.Calls != before.Calls + 1, $"{game}: sword must replace the shovel parent, retain its child, and draw sound RNG once.");
                for (int i = 0; i < 32; i++) Step(walk: true);
            });
    }
}
