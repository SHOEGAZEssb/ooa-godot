namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedDimitriBraceletPickupRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        foreach (bool throwAfterPickup in new[] { false, true })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var entities = session.Entities;
                var memory = rooms.RuntimeState;
                var player = root._scene.Player;
                entities.Clear();
                CompanionRuntimeState.Clear(memory, SpecialObjectId.Dimitri);
                CompanionRuntimeState.ForgetRemembered(memory);
                rooms.SaveData.WriteField("wDimitriState", 0x80);
                player.Inventory.AssignAnimalCompanion(SpecialObjectId.Dimitri);
                player.Inventory.GiveTreasure(TreasureId.Bracelet, 1);
                player.Inventory.EquipA(TreasureId.Bracelet);
                player.Inventory.EquipB(0);
                for (int y = 8; y < 128; y += 16)
                for (int x = 8; x < 160; x += 16)
                    rooms.CurrentRoom.SetPositionTileAndCollision(new(x, y), 0, 0, 0);
                Vector2 origin = new(104, 72);
                player.WarpTo(origin);
                player.Face(Vector2I.Down);
                memory.SetWramByte(0xd104, 6);
                memory.SetWramByte(0xd105, 2);
                memory.SetWramByte(0xd108, 2);
                memory.SetWramByte(0xd109, 16);
                memory.SetWramByte(0xd11a, 0xc1);
                memory.SetWramByte(0xd126, 4);
                memory.SetWramByte(0xd127, 8);
                var actor = entities.Spawn<DimitriCompanionRoomEntity>(new DimitriCompanionSpawn(origin, 2, rooms.ActiveGroup, rooms.CurrentRoom.Id));
                var native = new BraceletRom(rooms.CurrentRoom, origin, 2, 0xff, game: game);
                native.LoadSave(rooms.SaveData);
                native[0xcd00] = 1;
                native[0xd100] = 1;
                native[0xd101] = SpecialObjectId.Dimitri;
                native[0xd103] = 1;
                native[0xd104] = 6;
                native[0xd105] = 2;
                native[0xd108] = 2;
                native[0xd109] = 16;
                native[0xd11a] = 0xc1;
                native[0xd126] = 4;
                native[0xd127] = 8;
                native.Word(0xd10a, (int)origin.Y * 256);
                native.Word(0xd10c, (int)origin.X * 256);
                native.SetSpecialObjectAnimation(0x1e, 0xd1);
                native.InitializeWalkingAnimation();
                var fixture = new ApplicationValidationFixture(root);
                int update = 0;
                void Compare(int keys)
                {
                    native.UpdateLinkItems(entities.FrameCounter, keys);
                    update++;
                    FailIf(player.PrecisePosition != new Vector2(native.Word(0xd00c), native.Word(0xd00a)) / 256 ||
                        OracleObjectMath.StrictCardinalDirectionIndex(player.FacingVector) != native[0xd008],
                        $"{game}: Dimitri lift visit {update}: Link position/turning differs.");
                    foreach (int address in new[] { 0xd100, 0xd104, 0xd105, 0xd108, 0xd10b, 0xd10d, 0xd10f, 0xd114, 0xd115, 0xd11a })
                        FailIf(memory.ReadWramByte(address) != native[address],
                            $"{game}: Dimitri lift visit {update}: ${address:x4} is {memory.ReadWramByte(address):x2}/{native[address]:x2}.");
                    FailIf(player.BraceletObjectWeight != native[0xcc5b] >> 4 || player.IsCarryingObject != ((native[0xcc5a] & 0x80) != 0),
                        $"{game}: Dimitri lift ownership/weight differs on visit {update}.");
                    var capture = TasObjectSlots.Capture(session, player, true);
                    var slots = capture.Slots["special"];
                    if (native[0xdc00] != 0)
                    {
                        var allocated = capture.Slots["item"].Single(slot => slot.address == 0xdc00);
                        FailIf(!allocated.fields.TryGetValue("enabled", out var enabled) || Convert.ToInt32(enabled) != native[0xdc00],
                            $"{game}: Dimitri's actual ITEM C enabled lifecycle differs on visit {update}.");
                    }
                    if (native[0xdc00] != 0 && native[0xdc04] == 3)
                    {
                        var child = capture.Slots["item"].Single(slot => slot.address == 0xdc00);
                        foreach (var (field, expected) in new (string, int)[]
                        {
                            ("id", native[0xdc01]), ("subid", native[0xdc02]), ("state", native[0xdc04]),
                            ("x_fixed", native.Word(0xdc0c)), ("y_fixed", native.Word(0xdc0a)),
                            ("z_fixed", (short)native.Word(0xdc0e)), ("angle", native[0xdc09]),
                            ("speed", native[0xdc10]), ("speed_z", (short)native.Word(0xdc14)), ("var39", native[0xdc39])
                        })
                            FailIf(!child.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != expected,
                                $"{game}: Dimitri's actual ITEM C {field} differs on visit {update}.");
                    }
                    if (native[0xd201] == ItemId.Bracelet && native[0xd204] is 2 or 4)
                        CheckNativeLiftAnimation(slots[2], native, game, update);
                    var linkSlot = slots[0];
                    if (native[0xd104] == 2 && native[0xd105] < 2 && player.IsCarryingObject)
                        FailIf(!linkSlot.fields.TryGetValue("related_obj2", out var held) || held is not int pointer ||
                            pointer != native.Word(0xd018), $"{game}: Dimitri's native held relation differs on visit {update}.");
                    else
                        FailIf(linkSlot.fields.ContainsKey("related_obj2"),
                            $"{game}: a released Dimitri does not own Link's live relation.");
                    FailIf(actor.ZFixed != unchecked((short)native.Word(0xd10e)),
                        $"{game}: Dimitri lift visit {update}: held Z differs.");
                }
                fixture.Step(1, Vector2.Right, held: ["attack"], pressed: ["attack"], batched: batched,
                    afterUpdate: () => Compare(0x11));
                FailIf(native[0xd104] != 2 || native[0xd105] != 0 || native[0xd204] != 2 || player.BraceletObjectWeight != 0,
                    $"{game}: overlapping, dismounted Dimitri must be grabbed before the simultaneous movement.");
                fixture.Step(12, Vector2.Zero, batched: batched, afterUpdate: () => Compare(0));
                FailIf(native[0xd105] != 1 || player.BraceletObjectWeight != 4,
                    $"{game}: Dimitri must publish weight $40 on his next eligible visit.");
                if (throwAfterPickup)
                {
                    for (int attempt = 0; attempt < 2; attempt++)
                    {
                        if (attempt != 0)
                        {
                            // Reposition Link only; keep Dimitri's landed
                            // state, especially the previous impact velocity.
                            int retained = unchecked((short)native.Word(0xd114));
                            FailIf(retained == 0, $"{game}: first landing must leave native speedZ nonzero.");
                            Vector2 approach = actor.PrecisePosition.Floor() + Vector2.Up * 15;
                            player.WarpTo(approach);
                            player.Face(Vector2I.Down);
                            native.Word(0xd00a, (int)approach.Y * 256);
                            native.Word(0xd00c, (int)approach.X * 256);
                            native[0xd008] = 2;
                            native[0xd009] = 0xff;
                            fixture.Step(1, Vector2.Zero, held: ["attack"], pressed: ["attack"], batched: batched,
                                afterUpdate: () => Compare(1));
                            FailIf(native[0xd104] != 2 || native[0xd105] != 0 || native.Word(0xd114) != (ushort)retained,
                                $"{game}: the second pickup must not alter Dimitri's retained velocity.");
                        }
                        for (int wait = 0; wait < 80 && native[0xd204] != 3; wait++)
                            fixture.Step(1, Vector2.Zero, batched: batched, afterUpdate: () => Compare(0));
                        FailIf(native[0xd204] != 3, $"{game}: native lift must finish before the throw.");
                        Vector2 movement = attempt == 0 ? Vector2.Down : Vector2.Zero;
                        fixture.Step(1, movement, held: ["attack"], pressed: ["attack"], batched: batched,
                            afterUpdate: () => Compare(attempt == 0 ? 0x81 : 1));
                        FailIf(native[0xd105] != 2 || native[0xdc00] == 0,
                            $"{game}: throw must allocate the physical Bracelet child and change Dimitri's substate.");
                        for (int wait = 0; wait < 300 && native[0xd104] == 2; wait++)
                            fixture.Step(1, Vector2.Zero, batched: batched, afterUpdate: () => Compare(0));
                        FailIf(native[0xd104] != 1 || actor.Phase != DimitriPhase.Waiting || native[0xdc00] != 0,
                            $"{game}: throw and landing must retire the native child and restore the waiting companion.");
                    }
                    return;
                }
                // The native held-copy routine also runs during scroll. The
                // player's screen-relative position must not leak into D1.
                Vector2 logicalPosition = new(147.75f, 66.5f);
                native.Word(0xd00c, (int)(logicalPosition.X * 256));
                native.Word(0xd00a, (int)(logicalPosition.Y * 256));
                native[0xcd00] = 8;
                native.Call(6, 0x54df);
                actor.BeginScreenTransition(rooms.CurrentRoom);
                actor.SetScreenTransitionPosition(logicalPosition, new(-64, 0), player);
                entities.UpdateHeldObjectPosition(player);
                FailIf(player.PrecisePosition != logicalPosition || player.Position == logicalPosition.Floor() ||
                    actor.PrecisePosition != new Vector2(native.Word(0xd10c), native.Word(0xd10a)) / 256 ||
                    actor.ZFixed != unchecked((short)native.Word(0xd10e)),
                    $"{game}: held companion must retain native logical high bytes through scrolling, not the camera-relative pose.");
            });
    }

    private static void CheckNativeLiftAnimation(TasObjectSlot parent, BraceletRom native, OracleGame game, int update)
    {
        foreach (var (field, expected) in new (string, int)[]
        {
            ("anim_counter", native[0xd220]), ("anim_parameter", native[0xd221]),
            ("animation_pointer", native.Word(0xd222)), ("var31", native[0xd231])
        })
        {
            if (native[0xd204] == 4 && (native[0xd221] & 0x80) != 0 && field is ("anim_counter" or "animation_pointer"))
            {
                FailIf(parent.fields.ContainsKey(field), $"{game}: terminal throw does not consume {field}.");
                continue;
            }
            FailIf(!parent.fields.TryGetValue(field, out var value) ||
                value is not (int or ushort or short or byte or sbyte) || Convert.ToInt32(value) != expected,
                $"{game}: shared carry animation visit {update}: parent {field} differs, {value}/{expected}.");
        }
    }

    [Godot.IgnoreMember]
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
