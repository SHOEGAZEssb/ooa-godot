namespace Oracles;

public sealed partial class ValidationRoot
{
    private static void CheckPunchContact(FrontendValidationRoot root, Vector2 floor, Vector2I direction, bool batched)
    {
        var session = root._gameplaySession!;
        var rooms = session.Rooms;
        var entities = session.Entities;
        var game = rooms.SaveData.Game;
        var player = root._scene.Player;
        var inventory = player.Inventory;
        var app = new ApplicationValidationFixture(root);
        var original = (inventory.EquippedA, inventory.EquippedB, inventory.ActiveRing);
        try
        {
            foreach (int ring in new[] { (int)RingId.Fist, (int)RingId.Experts })
            foreach (int enemy in new[] { 0x17, 0x43 })
            {
                entities.Clear();
                player.ClearNativeItemParents();
                player.WarpTo(floor);
                player.Face(direction);
                inventory.SetScriptedEquippedItems(0, 0);
                inventory.SetScriptedActiveRing(ring);
                int subid = enemy == 0x17 ? 2 : 0;
                FailIf(!entities.TrySpawnDebugEnemy(enemy, subid, floor + (Vector2)direction * 20, out string error), error);
                app.Step(1, Vector2.Zero, batched: batched);
                EnemyCharacter target = enemy == 0x17 ? entities.Entities<TargetGhiniCharacter>().Single() : entities.Entities<GelCharacter>().Single();
                if (target is TargetGhiniCharacter ghini) ghini.ZFixed = 0;
                target.Health = 9;
                var hitbox = Player.GetSwordHitboxForValidation(floor, 24 + OracleObjectMath.StrictCardinalDirectionIndex(direction), rooms.AssetRoot);
                target.Position = hitbox.GetCenter();
                bool expert = ring == (int)RingId.Experts;
                int mode = enemy == 0x17 ? (game == OracleGame.Ages ? 0x1a : 0x19) : (game == OracleGame.Ages ? 0x33 : 0x31);
                var cpu = new ObjectCollisionRom(game);
                cpu[0xd080] = 1;
                cpu[0xd081] = (byte)enemy;
                cpu[0xd082] = (byte)subid;
                cpu[0xd0a4] = (byte)(0x80 | enemy);
                cpu[0xd0a5] = (byte)mode;
                cpu[0xd0a9] = 9;
                cpu[0xd08b] = (byte)target.Position.Y;
                cpu[0xd08d] = (byte)target.Position.X;
                cpu[0xd0a6] = (byte)(target.CollisionBounds.Size.Y / 2);
                cpu[0xd0a7] = (byte)(target.CollisionBounds.Size.X / 2);
                cpu[0xd600] = 1;
                cpu[0xd601] = 2;
                cpu[0xd624] = (byte)(0x80 | (expert ? 0x0b : 0x0a));
                cpu[0xd628] = (byte)(expert ? 0xfc : 0xff);
                cpu[0xd626] = cpu[0xd627] = (byte)(expert ? 6 : 5);
                cpu[0xd60b] = cpu[0xd08b];
                cpu[0xd60d] = cpu[0xd08d];
                cpu[0xd60f] = 0xfe;
                cpu.Call(cpu.ScanAddress);
                app.Step(1, Vector2.Zero, held: ["attack"], pressed: ["attack"], batched: batched);
                int expectedEffect = enemy == 0x43 ? 0x0b : expert ? 0x0a : 0x08;
                FailIf(!player.IsUsingPunch || cpu.Dispatches.Count != 1 || cpu.Dispatches[0].Effect != expectedEffect ||
                    target.Health != cpu[0xd0a9] || target.Health != (expert ? 5 : 8),
                    $"{game} ring ${ring:x2}, enemy ${enemy:x2}: expected effect ${expectedEffect:x2}, ROM HP {cpu[0xd0a9]}, clone HP {target.Health}.");
                app.Step(28, Vector2.Zero, batched: batched);
            }
            foreach (int ring in new[] { (int)RingId.Fist, (int)RingId.Experts })
            {
                entities.Clear();
                player.ClearNativeItemParents();
                player.WarpTo(floor - (Vector2)direction * 20);
                inventory.SetScriptedActiveRing(ring);
                var bounds = Player.GetSwordHitboxForValidation(floor, 24 + OracleObjectMath.StrictCardinalDirectionIndex(direction), rooms.AssetRoot);
                var at = bounds.GetCenter() + (Vector2)direction * 3;
                FailIf(!entities.TrySpawnDebugItemDrop(ItemDropDatabase.OneRupee, at, out string error), error);
                app.Step(60, Vector2.Zero, batched: batched);
                player.WarpTo(floor);
                player.Face(direction);
                int balance = inventory.Rupees;
                var drop = entities.Entities<ItemDropEffect>().Single();
                var cpu = new ObjectCollisionRom(game);
                cpu[0xd0c0] = 1;
                cpu[0xd0c1] = 1;
                cpu[0xd0e4] = 0x81;
                cpu[0xd0e5] = 1;
                cpu[0xd0e9] = 1;
                cpu[0xd0e6] = cpu[0xd0e7] = 3;
                cpu[0xd0cb] = cpu[0xd60b] = (byte)at.Y;
                cpu[0xd0cd] = cpu[0xd60d] = (byte)at.X;
                cpu[0xd600] = 1;
                cpu[0xd601] = 2;
                cpu[0xd624] = (byte)(ring == (int)RingId.Fist ? 0x8a : 0x8b);
                cpu[0xd626] = cpu[0xd627] = 5;
                cpu[0xd60f] = 0xfe;
                cpu.Call(cpu.ScanAddress);
                FailIf(!bounds.Intersects(drop.CollisionBounds) || cpu.Dispatches.Single().Effect != 0x23 || cpu[0xd0e9] != 0,
                    $"{game} ring ${ring:x2}: expected an eligible PART $01 collision and native effect $23.");
                app.Step(1, Vector2.Zero, ["attack"], ["attack"], batched: batched);
                app.Step(1, Vector2.Zero, batched: batched);
                FailIf(inventory.Rupees != balance + 1 || entities.Entities<ItemDropEffect>().Count != 0,
                    $"{game} ring ${ring:x2}: punched rupee must grant once.");
                app.Step(28, Vector2.Zero, batched: batched);
            }
            if (game == OracleGame.Seasons)
            {
                entities.Clear();
                player.WarpTo(floor);
                inventory.SetScriptedActiveRing(0xff);
                inventory.SetScriptedEquippedItems(TreasureId.Sword, 0);
                foreach (byte boxing in new byte[] { 0, 1 })
                {
                    rooms.RuntimeState.SetField("wInBoxingMatch", boxing);
                    var native = new BraceletRom(rooms.CurrentRoom, floor, 0, 0xff, game: game);
                    native.SetNativeByte(rooms.RuntimeState.FieldAddress("wInBoxingMatch"), boxing);
                    native.Update(held: true, pressed: true, item: 0, otherEquipped: TreasureId.Sword);
                    app.Step(1, Vector2.Zero, ["attack"], ["attack"], batched: batched);
                    FailIf(player.IsUsingPunch != (boxing != 0) || player.IsUsingPunch != (native[0xd601] == 2),
                        "Seasons checkItemUsed must admit the empty button only during the boxing match with a non-punching ring.");
                    app.Step(28, Vector2.Zero, batched: batched);
                }
                rooms.RuntimeState.SetField("wInBoxingMatch", 0);
            }
        }
        finally
        {
            entities.Clear();
            player.ClearNativeItemParents();
            inventory.SetScriptedEquippedItems(original.EquippedB, original.EquippedA);
            inventory.SetScriptedActiveRing(original.ActiveRing);
        }
    }
}
