namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedStaticMinecartScrollRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, _) =>
            {
                bool ages = game == OracleGame.Ages;
                const int group = 4, dungeon = 4;
                int source = ages ? 0x77 : 0x80, target = ages ? 0x78 : 0x7c;
                if (ages) root.LoadDebugRoom(group, source);
                else root._seasonsGameplay!.DebugTravel(group, source);
                var session = root._gameplaySession!;
                var world = session.Entities;
                var rooms = session.Rooms;
                var memory = rooms.RuntimeState;
                var player = root._scene.Player;
                var destination = rooms.GetRoom(group, target);
                StaticObjectState.LoadDungeon(memory, dungeon);
                var expected = StaticObjectState.Data(memory).Records(dungeon).Single(record => record.Room == target);
                // The native static parser is independent of ordinary ENEMY
                // slot pressure and runs after parseObjectData returns.
                var native = new LinkCollisionRom(game: game);
                native[ages ? 0xcc39 : 0xcc55] = dungeon;
                native.Call(ages ? 0x5085 : 0x4ea4, bank: ages ? 0x16 : 0x15);
                native[ages ? 0xcc30 : 0xcc4c] = (byte)target;
                native.Call(ages ? 0x5015 : 0x4e35, bank: ages ? 0x16 : 0x15);
                const int nativeAt = 0xd240;
                FailIf(native[nativeAt] == 0 || native[nativeAt + 1] != 0x16 || native[nativeAt + 2] != expected.SubId,
                    $"{game}: native static cart ${target:x2} missing.");
                // Use the ordinary shared screen-scroll admission path, with
                // the source room still occupying its live physical slots.
                Vector2 incoming = ages ? Vector2.Right * destination.Width : Vector2.Up * destination.Height;
                world.BeginScreenTransition(group, destination, incoming, player);
                var cart = world.Entities<MinecartInteractionRoomEntity>().SingleOrDefault(actor =>
                    actor.PrecisePosition == new Vector2(expected.X, expected.Y));
                FailIf(cart is null, $"{game}: missing incoming static cart ${target:x2} at {expected.X}/{expected.Y}.");
                int slot = world.InteractionSlots.OccupiedSlots().Single(entry => ReferenceEquals(entry.Entity.Node, cart)).Index;
                int at = 0xd040 + slot * 256;
                foreach (int offset in new[] { 0, 1, 2, 4, 0x0b, 0x0d, 0x16, 0x17 })
                    FailIf(memory.ReadWramByte(at + offset) != native[nativeAt + offset],
                        $"{game}: static cart entering ${target:x2}, byte ${offset:x2} differs from native parse.");
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedMinecartBoardingProtectionRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, _) =>
            {
                var session = root._gameplaySession!;
                var world = session.Entities;
                var rooms = session.Rooms;
                var memory = rooms.RuntimeState;
                var player = root._scene.Player;
                var room = rooms.CurrentRoom;
                world.Clear(); root._scene.Dialogue.Close();
                Vector2 center = new(88, 72), approach = center + new Vector2(-11.75f, -3);
                player.WarpTo(approach); player.Face(Vector2I.Right);
                room.SetPositionTileAndCollision(center, 0x5d, 0, 0);
                room.SetPositionTileAndCollision(center - Vector2.Right * 16, 0x5f, 0, 0);
                var cart = new MinecartInteractionRoomEntity(new MinecartInteractionSpawn(center), room, memory,
                    MinecartData.For(rooms.AssetRoot).Visual, world);
                world.AddEntity(cart);
                int at = 0xd040 + world.InteractionSlots.RequireIndex(cart) * 0x100;
                var native = new BraceletRom(room, approach, 1, session.Inventory.ActiveRing, game: game);
                native.LoadSave(rooms.SaveData);
                native.InitializeWalkingAnimation(); native[0xd004] = 1;
                native.SetNativeByte(at, 1); native.SetNativeByte(at + 1, 0x16);
                native.SetNativeByte(at + 0x0b, (byte)center.Y); native.SetNativeByte(at + 0x0d, (byte)center.X);
                memory.SetField("wScrollMode", 1); native[0xcd00] = 1;
                memory.SetField("wDisabledObjects", 0); native.SetNativeByte(memory.FieldAddress("wDisabledObjects"), 0);
                memory.SetField("wLinkAngle", 8); native.SetNativeByte(memory.FieldAddress("wLinkAngle"), 8);
                memory.SetField("wGameKeysPressed", 0x10); native.SetNativeByte(memory.FieldAddress("wGameKeysPressed"), 0x10);
                native.SetNativeByte(memory.FieldAddress("wLinkInAir"), 0);
                int protectedVisits = 0, readyVisits = 0;
                CheckPhysicalCart(-1);
                for (int visit = 0; visit < 12 && !cart.Mounting; visit++)
                {
                    bool protectedLink = visit < 8;
                    // Stage the same high-byte overlap that Link reaches on each
                    // normal walking update. Only the protection byte varies.
                    player.WarpTo(approach);
                    player.Face(Vector2I.Right);
                    player.SetNativeContactRecoilCounters(protectedLink ? 8 - visit : 0);
                    player.ClearInteractionKnockback();
                    native.Word(0xd00c, (int)(approach.X * 256));
                    native.Word(0xd00a, (int)(approach.Y * 256));
                    native[0xd02b] = (byte)(protectedLink ? 8 - visit : 0);
                    native[0xd02d] = 0;
                    native.AdvanceInteractions(world.FrameCounter);
                    world.UpdateNativeInteractionPass(player, world.FrameCounter);
                    CheckPhysicalCart(visit);
                    FailIf(cart.State != native.ReadNativeByte(at + 4) || cart.PushCounter != native.ReadNativeByte(at + 6) ||
                        player.PrecisePosition != new Vector2(native.Word(0xd00c) / 256f, native.Word(0xd00a) / 256f),
                        $"{game}: native minecart control gate differs at visit {visit}, protected={protectedLink}, counter={cart.PushCounter}/{native.ReadNativeByte(at + 6)}.");
                    if (protectedLink) protectedVisits++; else readyVisits++;
                }
                FailIf(!cart.Mounting || (game == OracleGame.Ages ? protectedVisits != 4 : protectedVisits != 8 || readyVisits != 4),
                    $"{game}: protected boarding must match native eligibility and four-update push delay.");

                FailIf(!player.MinecartJumpActive || !player.NativePlanarMotionPublished ||
                    player.NativePlanarAngle != native[0xd009] || player.NativePlanarSpeed != native[0xd010],
                    $"{game}: source minecart boarding must publish the actual locked Link angle and speed.");

                // Isolate the source rider-post visibility write from the
                // already verified boarding owner. Compare its action on
                // the same known input register in both engines.
                memory.SetField("wLinkObjectIndex", 0xd1);
                memory.SetWramByte(0xd101, SpecialObjectId.Minecart);
                native.SetNativeByte(memory.FieldAddress("wLinkObjectIndex"), 0xd1);
                native[0xd101] = SpecialObjectId.Minecart;
                native[0xd108] = native[0xd121] = 0;
                foreach (int vehicle in game == OracleGame.Ages
                    ? new[] { SpecialObjectId.Minecart, SpecialObjectId.Raft }
                    : new[] { SpecialObjectId.Minecart })
                {
                    memory.SetWramByte(0xd101, (byte)vehicle);
                    native[0xd101] = (byte)vehicle;
                    foreach (byte visibility in new byte[] { 0xc1, 0xc3, 0x82, 0x41 })
                    {
                        player.PublishNativeLinkVisibility(visibility);
                        native[0xd01a] = visibility;
                        native[0xd11a] = 0x81;
                        native.ApplyMountedLinkPost();
                        world.PublishNativeRiderVisibility(player);
                        FailIf(native[0xd01a] != (visibility & 0xbf) ||
                            !player.NativeLinkMountedVisibilityPublished || memory.ReadWramByte(0xd01a) != native[0xd01a],
                            $"{game}: native vehicle {vehicle:x2} post must clear only bit6 of Link's preceding visibility.");
                        if (vehicle == SpecialObjectId.Raft)
                            FailIf(native[0xd11a] != 0xc3, "Raft post writes c3 to D1, not Link.");
                    }
                }

                void CheckPhysicalCart(int visit)
                {
                    var slot = TasObjectSlots.Capture(session, player, true).Slots["interaction"][(at - 0xd040) / 0x100];
                    FailIf(slot.occupied != true || slot.address != at || slot.owner != nameof(MinecartInteractionRoomEntity),
                        $"{game}: physical minecart slot must retain its live interaction owner at visit {visit}.");
                    foreach (var (name, value) in new (string Name, int Value)[]
                    {
                        ("enabled", native[at]), ("id", native[at+1]), ("subid", native[at+2]),
                        ("state", native[at+4]), ("counter1", native[at+6]),
                        ("direction", native[at+8]), ("angle", native[at+9]),
                        ("y_fixed", native.Word(at+0x0a)), ("x_fixed", native.Word(at+0x0c)),
                        ("z_fixed", unchecked((short)native.Word(at+0x0e))),
                        ("visible_flags", native[at+0x1a]), ("anim_counter", native[at+0x20]),
                        ("anim_parameter", native[at+0x21])
                    })
                    {
                        FailIf(!slot.fields.TryGetValue(name, out object? actual) ||
                            Convert.ToInt32(actual) != value,
                            $"{game}: physical cart {name} differs at visit {visit}, {actual}/{value}.");
                    }
                    FailIf(!slot.fields.TryGetValue("visible", out object? visible) ||
                        visible is not bool actualVisible || actualVisible != ((native[at+0x1a] & 0x80) != 0),
                        $"{game}: physical cart visibility differs at visit {visit}.");
                }
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedCheckpointDungeonStaticRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, _) =>
            {
                bool ages = game == OracleGame.Ages;
                const int group = 4, dungeon = 4;
                int entrance = ages ? 0x91 : 0x81;
                if (ages) root.LoadDebugRoom(group, entrance);
                else root._seasonsGameplay!.DebugTravel(group, entrance);
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var world = session.Entities;
                var memory = rooms.RuntimeState;
                var player = root._scene.Player;
                var point = new Vector2(120, 149);
                player.WarpTo(point); player.Face(Vector2I.Up);
                world.Clear(); StaticObjectState.Clear(memory);
                var native = new BraceletRom(rooms.CurrentRoom, point, 0, 0xff, game: game);
                native.LoadSave(rooms.SaveData);
                native.InitializeWalkingAnimation(); native[0xd004] = 1;
                native.SetNativeByte(memory.FieldAddress("wActiveGroup"), group);
                native.SetNativeByte(memory.FieldAddress("wActiveRoom"), (byte)entrance);
                native.SetNativeByte(memory.FieldAddress("wDungeonIndex"), dungeon);
                memory.SetField("wScrollMode", 2); native[0xcd00] = 2;
                foreach (string field in new[] { "wToggleBlocksState", "wSwitchState", "wSpinnerState" })
                {
                    memory.SetField(field, 0x55);
                    native.SetNativeByte(memory.FieldAddress(field), 0x55);
                }
                native.GeneratePlacementBuffer();
                native.ParseObjectAddress(NativeObjectStreamDatabase.For(rooms.AssetRoot).Root(group, entrance));
                // initializeGame/func_5a60 uses whiteout mode $02 but an
                // ordinary packed warp placement, not a directional screen warp.
                world.LoadRoom(group, rooms.CurrentRoom, EnemyPlacementContext.Warp(rooms.CurrentRoom.GetPackedPosition(point)));
                world.AdvanceEntityFrames(FixedUpdateClock.UpdateDelta, player);
                native.AdvanceInteractions(world.FrameCounter);
                var data = StaticObjectState.Data(memory);
                FailIf(native.ReadNativeByte(data.Start) != 3 || memory.ReadWramByte(data.Start) != 3,
                    $"{game}: reloading the D4 checkpoint must restore the static records in entrance state zero.");
                for (int offset = 0; offset < data.Slots * 8; offset++)
                {
                    int at = data.Start + offset;
                    FailIf(memory.ReadWramByte(at) != native.ReadNativeByte(at),
                        $"{game}: D4 checkpoint static byte ${at:x4} differs.");
                }
                foreach (string field in new[] { "wToggleBlocksState", "wSwitchState", "wSpinnerState" })
                    FailIf(memory.ReadField(field) != native.ReadNativeByte(memory.FieldAddress(field)),
                        $"{game}: D4 checkpoint {field} differs.");
                // The title request still records the checkpoint, but
                // textThreadStart refuses display while mode $02 is live.
                var dialogue = root._scene.Dialogue;
                FailIf(dialogue.IsOpen, $"{game}: checkpoint whiteout must not display the entrance title.");
                dialogue.ShowGameplayMessage("Test", point.Y);
                FailIf(dialogue.IsOpen, $"{game}: text thread admitted a mode $02 message.");
                memory.SetField("wScrollMode", 1);
                dialogue.ShowGameplayMessage("Test", point.Y);
                FailIf(!dialogue.IsOpen, $"{game}: ordinary mode $01 must admit text.");
                dialogue.Close();
            });
    }

}
