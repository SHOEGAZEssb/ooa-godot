
using System.IO;
using System.Text.Json;

namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateImpaGraphicsContinuation()
    {
        foreach (bool batched in new[] { false, true })
        {
            ReinitializeGameplayForValidation();
            _saveData.SetGlobalFlag(AgesGlobalFlag.PregameIntroDone);
            _saveData.SetGlobalFlag(GlobalFlag.IntroDone, false);
            _saveData.SetRoomFlag(0, 0x7a, 0x40);
            var impa = _roomEvents.Get<ImpaIntroEvent>();
            // executed ROM frames 1350-1353: placement, Impa's $0f
            // transfer, fake Octorok's $8f transfer, then the same object
            // pass completes. Playtime increments only at its first entry.
            EnterRoom();
            byte entryTime = _saveData.ReadWramByte(0xc622);
            Vector2 entryPosition = _player.Position;
            var entryLink = TasObjectSlots.CaptureSlot(_gameplaySession!, _player, true, "special", 0).fields;
            StepHostGameplayUpdates(1, Vector2.Zero, batched: batched);
            // While the scroll owns wScrollMode=$08, linkState01 returns
            // before movement, wall probes or draw/collision writes. The
            // incoming Impa graphics continuation must not erase the old D0.
            var suspendedLink = TasObjectSlots.CaptureSlot(_gameplaySession!, _player, true, "special", 0).fields;
            foreach (string field in new[] { "state", "angle", "speed", "var33", "visible_flags", "collision_type" })
                FailIf(!entryLink.TryGetValue(field,out var prior) || !suspendedLink.TryGetValue(field,out var current) || !Equals(prior,current),
                    $"Impa scroll suspension lost actual {field}: before={entryLink.GetValueOrDefault(field)}, after={suspendedLink.GetValueOrDefault(field)}, owner={JsonSerializer.Serialize(_player.CaptureTasMotionOwnerContext())}.");
            byte objectTime = unchecked((byte)(entryTime + 1));
            FailIf(!_gameplaySession!.ObjectPassSuspended || _player.NativeCutsceneControlled ||
                _saveData.ReadWramByte(0xc622) != objectTime || _player.Position != entryPosition ||
                _runtimeState.ReadWramByte(0xcc08) != 0x0f || impa.Actor!.Visible,
                $"Impa graphics: pending={_gameplaySession!.ObjectPassSuspended}, control={_player.NativeCutsceneControlled}, " +
                $"time={_saveData.ReadWramByte(0xc622)}/{objectTime}, position={_player.Position}/{entryPosition}, " +
                $"gfx={_runtimeState.ReadWramByte(0xcc08):x2}, visible={impa.Actor!.Visible}.");
            VerifyTasUpdateRejection();
            byte retainedKeys = _runtimeState.ReadField("wGameKeysPressed");
            byte retainedPressed = _runtimeState.ReadField("wGameKeysJustPressed");
            if (batched) StepHostGameplayUpdates(1, Vector2.Left, batched: true);
            else FailIf(!AdvanceTasDisplayContinuation(), "The first recorded graphics-only frame must resume Impa's pending pass.");
            var pendingLink = TasObjectSlots.CaptureSlot(_gameplaySession!, _player, true, "special", 0).fields;
            FailIf(!pendingLink.TryGetValue("visible_flags",out var pendingVisible) ||
                !entryLink.TryGetValue("visible_flags",out var entryVisible) || !Equals(pendingVisible,entryVisible),
                "Impa's setLinkIDOverride must retain the old normal D0 draw byte until its next special-object visit.");
            FailIf(!_gameplaySession!.ObjectPassSuspended || !_player.NativeCutsceneControlled ||
                _runtimeState.ReadField("wGameKeysPressed") != retainedKeys || _runtimeState.ReadField("wGameKeysJustPressed") != retainedPressed ||
                _saveData.ReadWramByte(0xc622) != objectTime || _player.Position != entryPosition ||
                _runtimeState.ReadWramByte(0xcc0a) != 0x8f || impa.FakeOctoroks.Count != 3 ||
                impa.FakeOctoroks[0].Visible || !impa.Actor.Visible,
                "Resuming Impa must install Link's override before yielding for the first fake Octorok.");
            for (int child = 0; child < 3; child++)
                FailIf(!ReferenceEquals(_entities.InteractionSlots.Resolve(8 + child)?.Node, impa.FakeOctoroks[child]),
                    $"Fake Octorok {child} must preserve its native appended slot before the preset retires.");
            AssertOctorokProjection(new Vector2(0, -128), initialized: false);
            if (batched) StepHostGameplayUpdates(1, Vector2.Zero, batched: true);
            else FailIf(!AdvanceTasDisplayContinuation(), "The second recorded graphics-only frame must finish the same pass.");
            FailIf(_gameplaySession!.ObjectPassSuspended || _saveData.ReadWramByte(0xc622) != objectTime ||
                _runtimeState.ReadField("wGameKeysPressed") != retainedKeys || _runtimeState.ReadField("wGameKeysJustPressed") != retainedPressed ||
                _runtimeState.ReadWramByte(0xcc0c) != 0 ||
                !impa.FakeOctoroks[0].Visible || !impa.FakeOctoroks[1].Visible || !impa.FakeOctoroks[2].Visible,
                "Shared fake Octorok graphics were loaded repeatedly or advanced the main thread.");
            AssertOctorokProjection(new Vector2(0, -128));
            FailIf(AdvanceTasDisplayContinuation() || _saveData.ReadWramByte(0xc622) != objectTime,
                "A recorded graphics-only frame with no pending pass must not tick the main clock.");
            StepHostGameplayUpdates(2, Vector2.Zero, batched: batched);
            FailIf(_saveData.ReadWramByte(0xc622) != unchecked((byte)(objectTime + 2)) ||
                impa.Counter != 0x76 || !_transitions.ScrollActive,
                "Link's $78 counter must decrement in its first update and continue during scrolling.");
            for (int limit = 0; _transitions.ScrollActive && limit < 80; limit += 4)
                StepHostGameplayUpdates(4, Vector2.Zero, batched: batched,
                    afterUpdate: () => AssertOctorokProjection(impa.Actor!.TransitionDrawOffset));
            FailIf(_transitions.IsTransitioning, "Impa $31:$00 entry scroll did not finish.");
            AssertOctorokProjection(Vector2.Zero);

            // cancel a suspended load, then return. Native graphics residency
            // survives room placement; a cached header must not yield again.
            ReinitializeGameplayForValidation();
            _saveData.SetGlobalFlag(AgesGlobalFlag.PregameIntroDone);
            _saveData.SetRoomFlag(0, 0x7a, 0x40);
            impa = _roomEvents.Get<ImpaIntroEvent>();
            LoadValidationRoom(0, 0x6a);
            StepHostGameplayUpdates(1, Vector2.Zero, batched: batched);
            LoadValidationRoom(0, 0x47);
            FailIf(_gameplaySession!.ObjectPassSuspended || _player.NativeCutsceneControlled,
                "Cancelling an Impa graphics load retained the suspended interaction.");
            EnterRoom();
            StepHostGameplayUpdates(1, Vector2.Zero, batched: batched);
            FailIf(!_gameplaySession!.ObjectPassSuspended || !_player.NativeCutsceneControlled ||
                _runtimeState.ReadWramByte(0xcc0a) != 0x8f,
                "Returning to a cached Impa header did not proceed directly to the missing Octorok header.");
            StepHostGameplayUpdates(1, Vector2.Zero, batched: batched);
            FailIf(_gameplaySession!.ObjectPassSuspended, "The cached return retained a redundant graphics continuation.");
            AssertOctorokProjection(new Vector2(0, -128));

            void AssertOctorokProjection(Vector2 expectedOffset, bool initialized = true)
            {
                // bank0.s:_getObjectPositionOnScreen_duringScreenTransition
                // applies the incoming projection on the first draw, including
                // slots born after placement and during a graphics continuation.
                Vector2[] positions = [new(0x48, 0x18), new(0x38, 0x38), new(0x58, 0x38)];
                for (int index = 0; index < 3; index++)
                {
                    NpcCharacter actor = impa.FakeOctoroks[index];
                    var adapter = _entities.InteractionSlots.Resolve(_entities.InteractionSlot(actor));
                    var observation = (adapter as INativeNpcObservationSource)?.CaptureNativeNpcSlot();
                    FailIf(observation is not { } sampled || sampled.State != (initialized ? 1 : 0) ||
                        sampled.HasAnimation != initialized || sampled.Position != OracleObjectPosition.FromPixels(positions[index]),
                        $"Fake Octorok {index} must expose its source initialization and logical position, not its scroll offset: {observation}.");
                    FailIf(actor.Position != positions[index] || actor.TransitionDrawOffset != expectedOffset,
                        $"Room $00:$6a fake Octorok $32:$00/{index}: position={actor.Position}, " +
                        $"draw offset={actor.TransitionDrawOffset}, expected {positions[index]} + {expectedOffset}.");
                }
            }

            void EnterRoom()
            {
                LoadValidationRoom(0, 0x7a);
                // Approach the edge from inside the room so a real normal
                // handler has already published the live physical bytes.
                _player.WarpTo(new Vector2(0x48, 0x18));
                for (int step = 0; step < 48 && !_transitions.ScrollActive; step++)
                {
                    var before = TasObjectSlots.CaptureSlot(_gameplaySession!, _player, true, "special", 0).fields;
                    StepHostGameplayUpdates(1, Vector2.Up, ["move_up"], batched: batched);
                    if (!_transitions.ScrollActive) continue;
                    var after = TasObjectSlots.CaptureSlot(_gameplaySession!, _player, true, "special", 0).fields;
                    foreach (string field in new[] { "state", "angle", "speed", "var33", "visible_flags", "collision_type" })
                    {
                        FailIf(!before.TryGetValue(field,out var prior) || prior is null,
                            $"Impa approach did not establish actual {field} before source placement.");
                        FailIf(!after.TryGetValue(field,out var current) || current is null,
                            $"Impa first placement lost physical {field}={prior}; owner={JsonSerializer.Serialize(_player.CaptureTasMotionOwnerContext())}.");
                    }
                }
                FailIf(!_transitions.ScrollActive || _currentRoom.Id != 0x6a ||
                    _player.NativeCutsceneControlled || impa.FakeOctoroks.Count != 0,
                    $"Impa placement: room={_currentRoom.Id:x2}, scroll={_transitions.ScrollActive}, " +
                    $"Link={_player.Position}, controlled={_player.NativeCutsceneControlled}, fakes={impa.FakeOctoroks.Count}.");
            }
        }
        GD.Print("Validated Impa graphics continuations, Octorok scroll projection, shared header reuse, playtime, cancellation and batched updates.");
    }

    [Godot.IgnoreMember]
    private void ValidateTasCaptureWindow()
    {
        var directory = Directory.CreateTempSubdirectory("oracle-tas-capture-window-");
        try
        {
            var input = Path.Combine(directory.FullName, "plan.tsv");
            File.WriteAllText(input, "1\t1\t1\t1\n0\t0\t0\t1\n2\t2\t1\t0\n0\t0\t0\t1\n0\t0\t0\t1\n");
            using (var replay = new TasReplayCapture(input, directory.FullName, capturePixels: true,
                captureObjectSlots: true, firstCaptureFrame: 2, firstSlotUpdate: 1))
            using (var image = Image.CreateEmpty(160, 144, false, Image.Format.Rgb8))
            {
                bool[] expected = [false, false, false, true, true];
                for (int row = 0; row < expected.Length; row++)
                {
                    FailIf(!replay.TryReadRow(out bool advance, out bool capture), "Every original row must be consumed.");
                    if (advance)
                    {
                        FailIf(replay.CaptureSlotsForNextUpdate != (row == 2), "Only the unseen update may omit slot diagnostics.");
                        replay.RecordUpdate(new { logical = row, slots = replay.CaptureSlotsForNextUpdate });
                    }
                    bool selected = replay.ShouldCaptureImage(capture);
                    FailIf(selected != expected[row], $"Capture window incorrectly selected plan row {row}.");
                    if (selected) replay.WriteImage(image, new { logical = row });
                }
                FailIf(replay.TryReadRow(out _, out _), "Capture window must not invent a row.");
            }
            using var compressed = new System.IO.Compression.GZipStream(File.OpenRead(Path.Combine(directory.FullName,
                "clone-updates.jsonl.gz")), System.IO.Compression.CompressionMode.Decompress);
            using var trace = new StreamReader(compressed);
            for (int update = 0; update < 2; update++)
            {
                using var record = JsonDocument.Parse(trace.ReadLine()!);
                FailIf(record.RootElement.GetProperty("update").GetInt32() != update ||
                    record.RootElement.GetProperty("state").GetProperty("slots").GetBoolean() != (update == 1),
                    "Windowed slot diagnostics must leave global update numbering intact.");
            }
            var frames = File.ReadAllLines(Path.Combine(directory.FullName, "clone.jsonl"));
            FailIf(trace.ReadLine() is not null || frames.Length != 2, "All logical updates and only selected images must be recorded.");
            for (int index = 0; index < 2; index++)
            {
                using var frame = JsonDocument.Parse(frames[index]);
                var row = frame.RootElement;
                FailIf(row.GetProperty("frame").GetInt32() != index || row.GetProperty("update_count").GetInt32() != 2 ||
                    row.GetProperty("advanced").GetBoolean() != (index == 0),
                    "Capture window must retain the global update index and exact display continuation.");
            }

            // Only explicit headless projected captures omit clone raw mirror data.
            string projected = Path.Combine(directory.FullName, "projected");
            using (var replay = new TasReplayCapture(input, projected, capturePixels: false,
                captureObjectSlots: true, projectionOnlySlots: true))
            {
                FailIf(replay.IncludeRawSlots || replay.RawSlotCache is not null,
                    "Opt-in projection-only capture allocated a raw mirror cache.");
            }
            bool rejectedProjection = false;
            try
            {
                using var invalid = new TasReplayCapture(input, projected, capturePixels: false,
                    captureObjectSlots: true, livePlayback: true, projectionOnlySlots: true);
            }
            catch (ArgumentException) { rejectedProjection = true; }
            FailIf(!rejectedProjection, "Live playback must retain complete raw diagnostic capture.");

            // Interactive playback uses exactly the same plan without writing clone RGB.
            string live = Path.Combine(directory.FullName, "live");
            using (var replay = new TasReplayCapture(input, live, capturePixels: false,
                firstCaptureFrame: 2, livePlayback: true))
            {
                bool[] expected = [false, false, false, true, true];
                for (int row = 0; row < expected.Length; row++)
                {
                    FailIf(!replay.TryReadRow(out bool advance, out bool capture), "Live replay lost a plan row.");
                    if (advance) replay.RecordUpdate(new { logical = row });
                    FailIf(replay.ShouldCaptureImage(capture) != expected[row], $"Live replay paint {row} differs from capture.");
                }
                FailIf(replay.UpdateCount != 2 || replay.PlannedFrames != 4 ||
                    replay.TryReadRow(out _, out _), "Live replay must preserve the update/display clock.");
            }
            FailIf(File.Exists(Path.Combine(live, "clone.rgb.gz")), "Live viewing must not record a clone video.");

            // Streaming supplies the same input parser without a plan file or
            // native/clone recording. A zero-update paint retains its raw poll;
            // a terminal entry must not invent an LCD picture.
            string streaming = Path.Combine(directory.FullName, "streaming");
            var streamedRows = new Queue<string>(["1\t1\t1\t1", "16\t8\t0\t1", "2\t2\t1\t0"]);
            using (var replay = new TasReplayCapture("", streaming, capturePixels: false,
                captureObjectSlots: true, livePlayback: true,
                liveInput: () => streamedRows.TryDequeue(out var row) ? row : null))
            {
                FailIf(!replay.IncludeRawSlots || replay.RawSlotCache is null,
                    "Default live playback must retain complete raw diagnostic capture.");
                FailIf(!replay.TryReadRow(out bool advance, out bool capture) || !advance || !capture,
                    "Streaming lost the initial native update.");
                replay.RecordUpdate(new { logical = 0 });
                FailIf(!replay.ShouldCaptureImage(capture), "Streaming lost the first paint.");
                FailIf(!replay.TryReadRow(out advance, out capture) || advance || !capture ||
                    replay.Held != 16 || replay.Pressed != 8 || !replay.ShouldCaptureImage(capture),
                    "Streaming changed a display-only physical poll.");
                FailIf(!replay.TryReadRow(out advance, out capture) || !advance || capture,
                    "Streaming changed the terminal update.");
                replay.RecordUpdate(new { logical = 1 });
                FailIf(replay.ShouldCaptureImage(capture) || replay.UpdateCount != 2 || replay.PlannedFrames != 2 ||
                    replay.TryReadRow(out _, out _), "Streaming must retain both clocks through the terminal entry.");
            }
            FailIf(Directory.EnumerateFiles(streaming).Any(), "Streaming playback must not write capture data.");

            // A reference stream can have repeated pictures at one consumed update.
            using (var pixels = new System.IO.Compression.GZipStream(File.Create(Path.Combine(live, "native.rgb.gz")),
                System.IO.Compression.CompressionLevel.Fastest))
            {
                var rgb = new byte[160 * 144 * 3];
                for (int frame = 0; frame < 4; frame++)
                {
                    rgb[0] = (byte)frame;
                    pixels.Write(rgb);
                }
            }
            File.WriteAllText(Path.Combine(live, "native.jsonl"),
                "{\"frame\":0,\"update_count\":1}\n{\"frame\":1,\"update_count\":1}\n" +
                "{\"frame\":2,\"update_count\":2}\n{\"frame\":3,\"update_count\":2}\n");
            File.WriteAllText(Path.Combine(live, "updates.jsonl"),
                "{\"update\":0}\n{\"update\":1}\n");
            using (var reference = new TasLiveReference(live))
            {
                reference.SkipTo(2);
                using var first = reference.ReadFrame(2, 2);
                using var repeat = reference.ReadFrame(3, 2);
                FailIf(first.GetData()[0] != 2 || repeat.GetData()[0] != 3 ||
                    reference.Snapshot.GetProperty("update").GetInt32() != 1,
                    "Live playback must pair the exact reference image and the last consumed update.");
            }
            using (var reference = new TasLiveReference(live))
            {
                bool rejected = false;
                try { using var image = reference.ReadFrame(0, 2); }
                catch (InvalidDataException) { rejected = true; }
                FailIf(!rejected, "Live playback must reject a different update count instead of shifting the reference.");
            }
        }
        finally { directory.Delete(recursive: true); }
    }

    private void VerifyTasUpdateRejection()
    {
        // Deliberately contradict the native schedule with a new update row
        // while the actual Impa object pass is waiting for its graphics.
        var directory = Directory.CreateTempSubdirectory("oracle-tas-admission-");
        try
        {
            var input = Path.Combine(directory.FullName, "plan.tsv");
            File.WriteAllText(input, "1\t1\t1\t0\n");
            using (var replay = new TasReplayCapture(input, directory.FullName, capturePixels: false))
            {
                FailIf(!replay.TryReadRow(out bool advance, out bool capture) || !advance || capture ||
                    TryAdmitTasUpdate(replay), "TAS must refuse a new logical update during Impa's graphics wait.");
            }
            using var report = JsonDocument.Parse(File.ReadAllText(
                Path.Combine(directory.FullName, "input-admission-mismatch.json")));
            var row = report.RootElement;
            FailIf(row.GetProperty("reason").GetString() != "object_pass_suspended" ||
                row.GetProperty("update").GetInt32() != 0 || row.GetProperty("plan_line").GetInt32() != 1 ||
                row.GetProperty("pressed").GetInt32() != 1 ||
                new FileInfo(Path.Combine(directory.FullName, "clone-updates.jsonl")).Length != 0,
                "The refused A press belongs only in the timing mismatch report, not the consumed update trace.");
        }
        finally { directory.Delete(recursive: true); }
    }
}
