namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedStatueGraphicsRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, _) =>
            {
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var world = session.Entities;
                world.Clear();
                // Isolate the same shared factory adapter. Both original
                // object streams use the exact f1 e2 01 placement opcode.
                var spawner = new StatueEyeballSpawnerRoomEntity(rooms.CurrentRoom,
                    new DungeonEntranceInteractionDatabase(rooms.AssetRoot),world.TryCreateStatueEyeball);
                world.AddEntity(spawner);
                int slot = world.InteractionSlots.RequireIndex(spawner);
                int at = 0xd040 + slot * 256;
                var player = root._scene.Player;
                var native = new BraceletRom(rooms.CurrentRoom,player.PrecisePosition,0,0xff,game:game);
                native.LoadSave(rooms.SaveData);
                native.ParseObjectStream([0xf1,0xe2,0x01,0xff]);
                var fields = TasObjectSlots.Capture(session,player,true).Slots["interaction"][slot].fields;
                foreach (var (name,offset) in new (string,int)[] { ("enabled",0),("id",1),("subid",2),("state",4) })
                    FailIf(!fields.TryGetValue(name,out var value) || Convert.ToInt32(value) != native[at+offset],
                        $"{game}: placed eye scanner {name} differs from original parser.");
            });
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var world = session.Entities;
                var rooms = session.Rooms;
                var memory = rooms.RuntimeState;
                var player = root._scene.Player;
                world.Clear();
                player.WarpTo(new(72, 72));
                var native = new BraceletRom(rooms.CurrentRoom, player.PrecisePosition, 0, 0xff, game: game);
                native.LoadSave(rooms.SaveData);
                int headers = memory.FieldAddress("wLoadedObjectGfx"), cursor = headers - 2;
                memory.SetWramByte(cursor, 0);
                native.SetNativeByte(cursor, 0);
                for (int i = 0; i < 16; i++)
                {
                    memory.SetWramByte(headers+i, 0);
                    native.SetNativeByte(headers+i, 0);
                }
                // The native eye's state zero and the later beetle use one
                // physical header, so residency must survive between visits.
                FailIf(!world.TryCreateStatueEyeball(new(104, 56)), $"{game}: pupil allocation failed.");
                var eye = world.EntityAdapters<StatueEyeballRoomEntity>().Single();
                int slot = 0xd040 + world.InteractionSlots.RequireIndex(eye) * 256;
                native[slot] = 1; native[slot+1] = InteractionId.StatueEyeball; native[slot+2] = 2;
                native[slot+0x0b] = 56; native[slot+0x0d] = 104;
                void CompareCapture()
                {
                    var captured = TasObjectSlots.Capture(session, player, true).Slots["interaction"][(slot >> 8) & 15];
                    foreach (var (field, offset) in new (string, int)[] { ("enabled", 0), ("id", 1), ("subid", 2), ("state", 4),
                        ("visible_flags", 0x1a), ("anim_counter", 0x20), ("anim_parameter", 0x21) })
                        FailIf(captured.fields[field] is not int value || value != native[slot + offset],
                            $"{game}: pupil {field} differs from ROM.");
                    if (native[slot + 4] != 0)
                        FailIf(captured.fields["oam_flags"] is not int palette || palette != native[slot + 0x1c] ||
                            captured.fields["sprite_tile_offset"] is not int tileBase || tileBase != (native[slot + 0x1d] & 31),
                            $"{game}: pupil's native source-loaded palette/tile selection differs from ROM.");
                    FailIf(Convert.ToInt32(captured.fields["x_fixed"]) != native.Word(slot + 12) ||
                        Convert.ToInt32(captured.fields["y_fixed"]) != native.Word(slot + 10) ||
                        captured.fields["visible"] is not bool visible || visible != ((native[slot + 0x1a] & 0x80) != 0),
                        $"{game}: pupil position/visibility differs from ROM.");
                }
                CompareCapture();
                native.AdvanceInteractions(world.FrameCounter);
                byte header = native.ReadNativeByte(headers);
                FailIf(header == 0 || header != InteractionGraphicsHeaders.For(rooms.AssetRoot).Get(InteractionId.StatueEyeball, 2) ||
                    header != EnemyDefinitionDatabase.For(rooms.AssetRoot).GraphicsHeader(EnemyId.SpikedBeetle),
                    $"{game}: original eye and beetle must share the same actual graphics header.");
                var fixture = new ApplicationValidationFixture(root);
                fixture.StepHostUpdates(1, Vector2.Zero, batched: batched);
                FailIf(!session.ObjectPassSuspended || eye.Node.Visible || memory.ReadWramByte(headers) != header,
                    $"{game}: cold pupil must wait before presenting graphics.");
                byte time = rooms.SaveData.ReadField("wPlaytimeCounter");
                fixture.StepHostUpdates(1, Vector2.Zero, batched: batched);
                FailIf(session.ObjectPassSuspended || !eye.Node.Visible || rooms.SaveData.ReadField("wPlaytimeCounter") != time,
                    $"{game}: cold pupil must resume without consuming a second input.");
                CompareCapture();
                byte scrollMode = memory.ReadField("wScrollMode");
                foreach (byte mode in new byte[] { 0, 2, 1 })
                {
                    memory.SetField("wScrollMode", mode);
                    native.SetNativeByte(memory.FieldAddress("wScrollMode"), mode);
                    native.AdvanceInteractions(world.FrameCounter);
                    world.UpdateNativeInteractionPass(player, world.FrameCounter, lcdDisabled: true);
                    CompareCapture();
                }
                memory.SetField("wScrollMode", scrollMode);
                native.SetNativeByte(memory.FieldAddress("wScrollMode"), scrollMode);
                world.RetireEntity(eye);
                world.RefreshRoomObjectGraphicsOwners();
                native[slot] = 0; native.RefreshObjectGraphics();
                FailIf(memory.ReadWramByte(headers) != native.ReadNativeByte(headers),
                    $"{game}: retiring the eye must retain the loaded header.");
                FailIf(!world.TrySpawnEnemy(EnemyId.SpikedBeetle, 0, new(104, 56), "Shared eye graphics residency", out var error), error);
                var beetle = (SpikedBeetleCharacter)world.EnemySlots.Resolve(0)!.Node;
                fixture.StepHostUpdates(1, Vector2.Zero, batched: batched);
                FailIf(session.ObjectPassSuspended || beetle.InitializationPending || memory.ReadWramByte(headers) != header,
                    $"{game}: resident shared beetle graphics must not suspend the next object pass.");
                // A new eye must publish the same static source frame and
                // then retain its identity/clock when culled during a scroll.
                FailIf(!world.TryCreateStatueEyeball(new(104, 56)), $"{game}: second pupil allocation failed.");
                eye = world.EntityAdapters<StatueEyeballRoomEntity>().Single();
                slot = 0xd040 + world.InteractionSlots.RequireIndex(eye) * 256;
                for (int offset = 0; offset < 0x40; offset++) native[slot + offset] = 0;
                native[slot] = 1; native[slot + 1] = InteractionId.StatueEyeball; native[slot + 2] = 2;
                native[slot + 0x0b] = 56; native[slot + 0x0d] = 104;
                native.AdvanceInteractions(world.FrameCounter);
                world.UpdateNativeInteractionPass(player, world.FrameCounter, lcdDisabled: true);
                CompareCapture();
                var destination = rooms.Load(4, game == OracleGame.Ages ? 0x61 : 0x27);
                native.BeginScroll();
                world.BeginScreenTransition(4, destination, Vector2.Right * destination.Width, player);
                try
                {
                    world.SetScreenTransitionOffsets(new(-512, 0), Vector2.Zero);
                    var node = (StatueEyeball)eye.Node;
                    native[slot + 0x1a] = NativeScrollDrawFlags(game, native[slot], native[slot + 0x1a],
                        new Vector2(native[slot + 0x0d], native[slot + 0x0b]),
                        -world.ToScreen(node.TransitionDrawOffset), slot);
                    world.ApplyNativeScrollDrawBoundary();
                    FailIf(native[slot + 0x1a] != 0, $"{game}: fixture must exercise the native draw rejection.");
                    CompareCapture();
                    FailIf(!ReferenceEquals(world.InteractionSlots.Resolve((slot >> 8) & 15), eye),
                        $"{game}: outgoing pupil must keep its allocated slot after culling.");
                }
                finally { world.FinishScreenTransition(); native.FinishScroll(); }
                FailIf(native[slot] != 0 || memory.ReadWramByte(slot) != native[slot],
                    $"{game}: scroll completion must retire the pupil's physical slot.");
            });
    }
}
