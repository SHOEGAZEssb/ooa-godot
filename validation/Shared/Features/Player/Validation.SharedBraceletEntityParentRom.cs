namespace Oracles;

public sealed partial class ValidationRoot
{
    private void ValidateSharedBraceletEntityParentRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        WithGameplayCheckpoint(game, (root, batched) =>
        {
            var session = root._gameplaySession!;
            var rooms = session.Rooms;
            var world = session.Entities;
            var memory = rooms.RuntimeState;
            var room = rooms.CurrentRoom;
            var player = root._scene.Player;
            var bracelet = ((PlayerWorld)player.World).Bracelet;
            var fixture = new ApplicationValidationFixture(root);
            world.Clear();
            CompanionRuntimeState.Clear(memory, SpecialObjectId.Dimitri);
            CompanionRuntimeState.ForgetRemembered(memory);
            rooms.SaveData.WriteField("wDimitriState", 0x80);
            player.Inventory.AssignAnimalCompanion(SpecialObjectId.Dimitri);
            player.Inventory.GiveTreasure(TreasureId.Bracelet, 1);
            player.Inventory.EquipA(TreasureId.Bracelet);
            player.Inventory.EquipB(0);
            // stage a quiet floor and the real normally initialized companion.
            for (int y = 8; y < 128; y += 16)
            for (int x = 8; x < 160; x += 16)
                room.SetPositionTileAndCollision(new Vector2(x, y), 0, 0, 0);
            player.WarpTo(new(72, 79));
            player.Face(Vector2I.Up);
            memory.SetWramByte(0xd104, 1);
            memory.SetWramByte(0xd108, 2);
            memory.SetWramByte(0xd109, 2);
            var actor = world.Spawn<DimitriCompanionRoomEntity>(new DimitriCompanionSpawn(new(72, 64), ObjectDirection.Down, rooms.ActiveGroup, room.Id));
            var frame = new RoomEntityFrame(player, world.FrameCounter, false);
            ((IFixedRoomEntity)actor).UpdateFrame(frame, new List<RoomEntitySpawn>());
            ((IFixedRoomEntity)actor).UpdateFrame(frame, new List<RoomEntitySpawn>());
            FailIf(!bracelet.TryUse(player, primaryButton: true) || !player.IsCarryingObject,
                $"{game}: native Dimitri must enter the shared non-tile lift.");
            var parents = new ParentItemSlotState[4];
            void AssertParent(bool expected)
            {
                player.CollectLiveParentSlots(parents);
                FailIf((parents[0].Enabled != 0) != expected || expected && parents[0].Id != ItemId.Bracelet,
                    $"{game}: Bracelet state {bracelet.State} must retain the native $d2 parent until throw completion.");
            }
            for (int i = 0; i < 80 && bracelet.State == BraceletState.LiftingEntity; i++)
            {
                AssertParent(true);
                fixture.Step(1, Vector2.Zero, batched: batched);
            }
            FailIf(bracelet.State != BraceletState.HoldingEntity || !player.IsCarryingObject,
                $"{game}: lift completion must enter the non-tile holding state.");
            // native state2's terminal animation parameter advances to state3;
            // isolate that exact parent dispatch while using the original code.
            var native = new BraceletRom(room, player.Position, 0, 0xff, game: game);
            native.LoadSave(rooms.SaveData);
            native[0xd100] = 3;
            native[0xd101] = SpecialObjectId.Dimitri;
            native.Word(0xd018, 0xd100);
            native[0xcc5a] = 0xc2;
            native[0xcc5b] = 0x40;
            native[0xd200] = 0x11;
            native[0xd201] = ItemId.Bracelet;
            native[0xd203] = 1;
            native[0xd204] = 2;
            native[0xd220] = 2;
            native[0xd221] = 0x80;
            native[0xd23f] = 0x0f;
            native.Update();
            FailIf(native[0xd204] != 3 || native[0xd200] == 0, $"{game}: native entity lift must retain its parent when entering state3.");
            AssertParent(true);
            for (int i = 0; i < 3; i++)
            {
                fixture.Step(1, Vector2.Zero, batched: batched);
                native.Update();
                AssertParent(native[0xd200] != 0);
                FailIf(native[0xd204] != 3 || bracelet.State != BraceletState.HoldingEntity, $"{game}: state3 must persist without throw input.");
            }
            fixture.Step(1, Vector2.Right, held: ["attack", "move_right"], pressed: ["attack"], batched: batched);
            native.Update(8, held: true, pressed: true);
            FailIf(native[0xd204] != 4 || bracelet.State != BraceletState.Throwing,
                $"{game}: release must transition the same parent from holding to throw.");
            AssertParent(true);
        });
    }
}
