namespace Oracles;

public sealed partial class ValidationRoot
{
    private static void CompareSharedEssenceSlots(GameplaySession session, Player player, Func<int, int> read)
    {
        var physical = TasObjectSlots.Capture(session, player, true).Slots["interaction"];
        foreach (var binding in session.Entities.InteractionSlots.OccupiedSlots())
        {
            if (binding.Entity is not (DungeonEssence or DungeonEssencePedestal or DungeonEssenceGlow)) continue;
            int at = 0xd040 + binding.Index * 256;
            var slot = physical[binding.Index];
            int Word(int offset) => read(at + offset) | read(at + offset + 1) << 8;
            var expected = new Dictionary<string, int>
            {
                ["enabled"] = read(at), ["id"] = read(at + 1), ["subid"] = read(at + 2),
                ["state"] = read(at + 4), ["var03"] = read(at + 3), ["counter1"] = read(at + 6),
                ["angle"] = read(at + 9), ["x_fixed"] = Word(12), ["y_fixed"] = Word(10),
                ["z_fixed"] = unchecked((short)Word(14)), ["speed"] = read(at + 0x10), ["speed_z"] = unchecked((short)Word(0x14)),
                ["related_obj1"] = Word(0x16), ["visible_flags"] = read(at + 0x1a),
                ["anim_counter"] = read(at + 0x20), ["anim_parameter"] = read(at + 0x21),
                ["collision_radius_y"] = read(at + 0x26), ["collision_radius_x"] = read(at + 0x27)
            };
            foreach (var field in expected)
                if (slot.fields.TryGetValue(field.Key, out var value))
                    FailIf(value is not (int or ushort or short or byte or sbyte) || Convert.ToInt32(value) != field.Value,
                        $"Native essence slot ${at:x4} {field.Key}: {value}/{field.Value}.");
            FailIf(!slot.fields.TryGetValue("id", out var id) || id is not int identity ||
                identity != 0x7f || read(at + 1) != 0x7f || read(at) == 0,
                $"Expected live native essence slot ${at:x4}.");
        }
    }

    [Godot.IgnoreMember]
    private void ValidateSharedEssencePedestalBlockingRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var world = session.Entities;
                var player = root._scene.Player;
                var memory = rooms.RuntimeState;
                int roomId = game == OracleGame.Ages ? 0x11 : 0x40;
                // The collected pedestal persists but does not start the essence cutscene.
                rooms.SaveData.SetRoomFlag(4, roomId, OracleSaveData.RoomFlagItem);
                if (game == OracleGame.Ages) root.LoadDebugRoom(4, roomId);
                else root._seasonsGameplay!.DebugTravel(4, roomId);
                var app = new ApplicationValidationFixture(root);
                app.Step(1, Vector2.Zero, batched: batched);
                var pedestal = world.Entities<DungeonEssencePedestal>().Single();
                FailIf(!pedestal.Initialized || pedestal.BlocksBeforeInteractions,
                    $"{game}: essence pedestal must initialize then resolve contact in its object visit.");
                var native = new BraceletRom(rooms.CurrentRoom, pedestal.Position, 0, player.Inventory.ActiveRing, game: game);
                native.LoadSave(rooms.SaveData);
                foreach (string field in new[] { "wActiveGroup", "wActiveRoom", "wScrollMode", "wDungeonIndex" })
                    native.SetNativeByte(memory.FieldAddress(field), memory.ReadField(field));
                native.SetNativeByte(memory.FieldAddress("wLinkObjectIndex"), 0xd0);
                native.SetNativeByte(memory.FieldAddress("wLinkCanPassNpcs"), 0);
                native[0xd026] = native[0xd027] = 6;
                const int address = 0xd140;
                native.SetNativeByte(address, 1);
                native.SetNativeByte(address + 1, 0x7f);
                native.SetNativeByte(address + 2, 1);
                native.SetNativeByte(address + 4, 1);
                native.SetNativeByte(address + 0x26, 6);
                native.SetNativeByte(address + 0x27, 10);
                native.Word(address + 0x0a, (int)pedestal.Position.Y << 8);
                native.Word(address + 0x0c, (int)pedestal.Position.X << 8);
                foreach (Vector2 delta in new[] { new Vector2(-4-164/256f,11+164/256f), new(-4-164/256f,12+164/256f),
                    new(0.25f,-12.5f), new(15.75f,0.5f), new(-15.75f,0.5f), new(4.5f,8.75f) })
                {
                    player.WarpTo(pedestal.Position + delta);
                    native.Word(0xd00a, (int)(player.PrecisePosition.Y * 256));
                    native.Word(0xd00c, (int)(player.PrecisePosition.X * 256));
                    native.AdvanceInteractions(world.FrameCounter);
                    pedestal.UpdateFrame(new RoomEntityFrame(player, world.FrameCounter, false, null), new List<RoomEntitySpawn>());
                    var expected = new Vector2(native.Word(0xd00c), native.Word(0xd00a)) / 256;
                    FailIf(player.PrecisePosition != expected,
                        $"{game}: pedestal collision at {delta} must clamp Link's high coordinate without changing its fractional byte; clone {player.PrecisePosition}, ROM {expected}.");
                }
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedEssenceDialogueRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                session.Entities.Clear();
                var dialogue = root._scene.Dialogue;
                var player = root._scene.Player;
                var app = new ApplicationValidationFixture(root);
                const int essenceText = 0x000e, speed = 4;
                string message = game == OracleGame.Ages
                    ? new SpiritsGraveDatabase().EssenceMessage
                    : new SeasonsDungeonEssenceDatabase().Essence(0, session.Rooms.CurrentRoom).Message;
                dialogue.MessageSpeed = speed;
                dialogue.ShowGameplayMessage(message, player.Position.Y, sourceTextId: essenceText);
                var reference = new DialogueRom(session.Rooms.SaveData);
                reference.Open(essenceText, speed, (int)player.Position.Y);
                // The published Seasons run alternates A and B on each poll
                // after the initial neutral Essence text creation update.
                // Apply the same control pattern to both games' own imported text.
                for (int visit = 0; visit < 512; visit++)
                {
                    int mask = visit == 0 ? 0 : (visit & 1) != 0 ? 2 : 1;
                    string[] keys = mask == 0 ? [] : mask == 1 ? ["attack"] : ["item"];
                    app.StepLogicalUpdates(1, Vector2.Zero, held: keys, pressed: keys, batched: batched);
                    reference.AdvanceText(mask, mask);
                    string context = $"{game} TX_000e alternating face keys visit {visit}, native state ${reference.State:x2}";
                    FailIf(dialogue.IsOpen != reference.Active,
                        $"{context}: text open runtime={dialogue.IsOpen}, ROM={reference.Active}.");
                    if (!reference.Active) return;
                    if (reference.State == 0x10) continue;
                    int glyphs = dialogue.VisibleGlyphCount;
                    if (dialogue.IsScrollingText)
                    {
                        var segment = DialoguePrivate<List<TextSegment>>(dialogue, "_segments")[DialoguePrivate<int>(dialogue, "_segmentIndex")];
                        glyphs -= segment.Lines[DialoguePrivate<int>(dialogue, "_firstLineIndex")].Glyphs.Count;
                    }
                    FailIf(glyphs != reference.GlyphCount,
                        $"{context}: displayed glyphs runtime={glyphs}, ROM={reference.GlyphCount}.");
                    if (reference.State >= 2)
                        FailIf(dialogue.TextSlowdownTimerForValidation != reference.Text(0xd0d7),
                            $"{context}: slowdown runtime={dialogue.TextSlowdownTimerForValidation}, ROM={reference.Text(0xd0d7)}.");
                    CompareDialogueLineRom(dialogue, reference, context);
                }
                throw new InvalidOperationException($"{game}: native Essence text never closed.");
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedRoomDialoguePlacementRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var player = root._scene.Player;
                var dialogue = root._scene.Dialogue;
                const int textId = 0x2f00, speed = 4;
                string message = game == OracleGame.Ages
                    ? new WingDungeonDatabase().SwoopMessage
                    : new BrotherGoriyaDatabase(SeasonsGameContent.AssetRoot).IntroText;
                dialogue.MessageSpeed = speed;
                foreach (int cameraY in new[] { 0, 0x30 })
                    foreach (int linkY in new[] { 0x47, 0x48 })
                    {
                        player.WarpTo(new(80, cameraY + linkY));
                        session.Transitions.SetCutsceneCameraOrigin(new(0, cameraY));
                        Vector2 speaker = new(80, cameraY + (linkY == 0x47 ? 0x48 : 0x47));
                        var reference = new DialogueRom(session.Rooms.SaveData);
                        reference.Open(textId, speed, cameraY + linkY);
                        reference[game == OracleGame.Ages ? 0xffaa : 0xffa8] = (byte)cameraY;
                        reference.AdvanceText(0, 0);
                        FailIf(reference[0xcbac] != (linkY == 0x47 ? 2 : 0),
                            $"{game}: native automatic-position fixture did not cross the $48 threshold.");
                        foreach (var show in new Action<int, string, Vector2>[]
                            { session.Entities.OnRoomEntityDialogueRequested, session.Entities.OnSeedTreeMessageRequested,
                              session.Entities.OnOwlStatueMessageRequested })
                        {
                            show(textId, message, speaker);
                            FailIf(dialogue.NativeTextboxPosition != reference[0xcbac],
                                $"{game}: room text must use Link relative to hCameraY, not the speaker. " +
                                $"Link={linkY:x2}, camera={cameraY:x2}, ROM={reference[0xcbac]:x2}, clone={dialogue.NativeTextboxPosition}.");
                            dialogue.Close();
                        }
                    }
                if (game == OracleGame.Ages)
                {
                    // Moonlit Grotto's Subterror and Essence text begin with
                    // the original $0c:$22 command, overriding the automatic side.
                    // Shadow Hag has no such command and remains automatic.
                    var grotto = new MoonlitGrottoDatabase();
                    foreach (var (id, text) in new[]
                    {
                        (0x2f03, grotto.SubterrorMessage), (0x0010, grotto.EssenceMessage),
                        (0x2f2b, grotto.ShadowHagMessage),
                    })
                    foreach (int linkY in new[] { 0x47, 0x48 })
                    {
                        player.WarpTo(new(80, linkY));
                        session.Transitions.SetCutsceneCameraOrigin(Vector2.Zero);
                        var reference = new DialogueRom(session.Rooms.SaveData);
                        reference.Open(id, speed, linkY);
                        reference[0xffaa] = 0;
                        reference.AdvanceText(0, 0);
                        session.Entities.OnRoomEntityDialogueRequested(id, text, player.Position);
                        FailIf(dialogue.NativeTextboxPosition != reference[0xcbac] ||
                            reference[0xcbac] != (id != 0x2f2b || linkY == 0x47 ? 2 : 0),
                            $"Moonlit Grotto TX_${id:x4}: imported initial textbox command must retain the native side; Link=${linkY:x2}.");
                        dialogue.Close();
                    }
                }
            });
    }
}
