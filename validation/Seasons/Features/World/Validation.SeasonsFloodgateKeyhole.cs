namespace Oracles;

public sealed partial class ValidationRoot
{
    private async System.Threading.Tasks.Task ValidateSeasonsFloodgateKeyholeRom()
    {
        foreach (bool batched in new[] { false, true })
        foreach (bool hasKey in new[] { false, true })
        {
            var root = StartSeasonsAfterImpa(batched);
            try
            {
                var s = root._seasonsGameplay!;
                var app = new ApplicationValidationFixture(root);
                var player = s.Link;
                var memory = s.Memory;
                const byte gate = 0x81;
                const int gateFlags = 0xc781, music = 0xcc51, roomMusic = 0xcc62;
                const int layout = 0xcf00, collisions = 0xce00, shakeY = 0xcd18, shakeX = 0xcd19;
                var disk = root.FileSlotSnapshot(0, OracleGame.Seasons);
                if (!batched && !hasKey) CompareSwampLayouts(s, false);
                if (hasKey) s.Inventory.GiveTreasure(SeasonsTreasureId.FloodgateKey, 1);
                FailIf(s.Inventory.HasTreasure(SeasonsTreasureId.FloodgateKey) != hasKey,
                    $"Floodgate approach requires key ownership={hasKey}.");
                s.LoadRoom(gate, 1);
                player.WarpTo(PackedPosition(0x32));
                player.Face(Vector2I.Up);
                app.Step(1, Vector2.Zero);
                var controller = s.Entities.EntityAdapters<SeasonsFloodgateKeyholeRoomEntity>().Single();
                var rom = new BraceletRom(s.Room, player.PrecisePosition, 0, s.Inventory.ActiveRing, game: OracleGame.Seasons);
                rom.LoadSave(s.Save);
                rom.LoadTileMappings(SomariaPrivate<byte[]>(s.Room, "_mappings"));
                rom.InitializeWalkingAnimation();
                rom[0xcc2d] = 0;
                rom[0xcc2e] = 0;
                rom.SetNativeByte(music, (byte)s.Sound.NativeActiveMusic);
                rom.SetNativeByte(roomMusic, (byte)s.Sound.NativeRoomMusic);
                foreach (string field in new[] { "wPushingAgainstTileCounter", "wLinkPushingDirection", "wScrollMode", "wRoomStateModifier", "wInformativeTextsShown" })
                    rom.SetNativeByte(memory.FieldAddress(field), memory.ReadField(field));
                rom.ParseObjectAddress(NativeObjectStreamDatabase.For(s.Rooms.AssetRoot).Root(0, gate));
                rom.AdvanceInteractions(s.FrameCounter);
                var seed = s.Random.CaptureState();
                rom[0xff94] = seed.Rng1;
                rom[0xff95] = seed.Rng2;
                var sounds = s.Sound.AttachPlayRequestAudit();
                int updates = 0, interleavedWrites = 0;
                const int vblankTail = 0xffa3;
                bool sawDam = false, sawWater = false;
                string[] fields = ["wDisabledObjects", "wMenuDisabled", "wTmpcfc0", "wPushingAgainstTileCounter", "wInformativeTextsShown"];
                int textActive = memory.FieldAddress("wTextIsActive");
                void Step(int count, Vector2 movement = default) => app.Step(count, movement, batched: batched, afterUpdate: () =>
                {
                    // direct interleaved writes precede the ordinary changed-tile queue.
                    rom.SetNativeByte(vblankTail, 0);
                    rom.UpdateLinkItems(s.FrameCounter, movement == Vector2.Up ? 0x40 : 0, interactions: true);
                    interleavedWrites += CompareFloodgateGraphics(rom, s.Room, rom.ReadNativeByte(vblankTail), updates + 1);
                    rom.AdvanceChangedTiles();
                    CompareFloodgateGraphics(rom, s.Room, rom.ReadNativeByte(vblankTail), updates + 1);
                    rom.AdvanceScreenShake();
                    string context = $"Floodgate update {++updates}, key={hasKey}, batched={batched}";
                    foreach (string field in fields)
                        FailIf(memory.ReadField(field) != rom.ReadNativeByte(memory.FieldAddress(field)),
                            $"{context}: {field}=${memory.ReadField(field):x2}/${rom.ReadNativeByte(memory.FieldAddress(field)):x2}.");
                    FailIf(s.Save.GetRoomFlags(0, gate) != rom[gateFlags] ||
                        player.PrecisePosition != new Vector2(rom.Word(0xd00c)/256f, rom.Word(0xd00a)/256f) ||
                        OracleObjectMath.StrictCardinalDirectionIndex(player.FacingVector) != rom[0xd008],
                        $"{context}: Link position, direction or room flag differs.");
                    FailIf(s.Sound.NativeActiveMusic != rom.ReadNativeByte(music) || s.Sound.NativeRoomMusic != rom.ReadNativeByte(roomMusic) ||
                        !sounds.Requests.SequenceEqual(rom.Sounds),
                        $"{context}: music {s.Sound.NativeActiveMusic}/{rom.ReadNativeByte(music)}, sounds [{string.Join(',',sounds.Requests)}]/[{string.Join(',',rom.Sounds)}].");
                    var rng = s.Random.CaptureState();
                    FailIf(s.Entities.ScreenShakeCounter != rom[shakeY] || s.Entities.HorizontalScreenShakeCounter != rom[shakeX] ||
                        rng.Rng1 != rom[0xff94] || rng.Rng2 != rom[0xff95] || rng.Calls - seed.Calls != rom.RandomCalls,
                        $"{context}: shake {s.Entities.ScreenShakeCounter},{s.Entities.HorizontalScreenShakeCounter}/{rom[shakeY]},{rom[shakeX]}, draws {rng.Calls-seed.Calls}/{rom.RandomCalls}.");
                    if (!hasKey)
                    {
                        FailIf((rom[gateFlags] & OracleSaveData.RoomFlag80) != 0 || !controller.CanTrigger ||
                            memory.ReadField("wTmpcfc0") != 0 || s.DisabledObjects != 0 ||
                            s.Dialogue.IsOpen != (rom.ReadNativeByte(textActive) != 0),
                            $"{context}: missing key must leave the gate closed and waiting, with only the native hint.");
                    }
                    // scan both pools so a ROM-only dam cannot escape the comparison.
                    const int interactionBase = 0xd040, stride = 0x100, id = 1, subId = 2, counter = 6;
                    for (int slot = 0; slot < ObjectSlotPool.Capacity; slot++)
                    {
                        int address = interactionBase + slot * stride;
                        bool nativeDam = rom[address] != 0 && rom[address + id] == SeasonsInteractionId.Miscellaneous1 &&
                            rom[address + subId] == SeasonsDamRoomEntity.Dam;
                        bool portDam = s.Entities.InteractionSlots.Resolve(slot) is SeasonsDamRoomEntity;
                        FailIf(portDam != nativeDam || (portDam && !hasKey),
                            $"{context}: dam slot ${slot:x2} port={portDam}, ROM={nativeDam}.");
                        if (!portDam) continue;
                        sawDam = true;
                        FailIf(memory.ReadWramByte(address + counter) != rom[address + counter],
                            $"{context}: dam simple-script counter differs.");
                    }
                    for (int y = 0; y < 8; y++)
                    for (int x = 4; x <= 6; x++)
                    {
                        byte p = (byte)(y * 16 + x);
                        var terrain = s.Room.GetTerrainInfo(PackedPosition(p));
                        FailIf(s.Room.GetPackedStorageMetatile(p) != rom[layout+p] || terrain.Collision != rom[collisions+p],
                            $"{context}: ${p:x2} tile ${s.Room.GetPackedStorageMetatile(p):x2}/${rom[layout+p]:x2}, collision {terrain.Collision}/{rom[collisions+p]}.");
                    }
                    sawWater |= rom[layout+0x44] == 0xff;
                });
                if (!hasKey)
                {
                    const int keyholeHint = 0x5109, dictionaryBias = 0x400, approachLimit = 64;
                    while (!s.Dialogue.IsOpen && updates < approachLimit) Step(1, Vector2.Up);
                    FailIf(!s.Dialogue.IsOpen || rom.Word(memory.FieldAddress("wTextIndex")) - dictionaryBias != keyholeHint ||
                        s.Dialogue.CurrentMessage != "Huh? This has a\nkeyhole.",
                        "A push without the Floodgate Key must reach the native TX_5109 refusal.");
                    // dismiss the hint in both fixtures, then keep pushing beyond
                    // the keyed script's two wait 60 commands and dam spawn.
                    s.Dialogue.Close();
                    rom.SetNativeByte(textActive, 0);
                    const int repeatedPushUpdates = 180;
                    Step(repeatedPushUpdates, Vector2.Up);
                    FailIf(s.Dialogue.IsOpen || sawWater || interleavedWrites != 0,
                        "Repeated keyless contact must suppress the hint and leave the dam untouched.");
                    continue;
                }
                Step(48, Vector2.Up);
                FailIf(!s.Save.HasRoomFlag(0, gate, OracleSaveData.RoomFlag80) || s.DisabledObjects == 0 ||
                    !s.Inventory.HasTreasure(SeasonsTreasureId.FloodgateKey), "Key contact must retain the key, unlock the gate and hold Link.");
                await CaptureSeasonsOpeningScreen("floodgate-key", root.GetViewport());
                while (!sawWater && updates < 500) Step(4);
                await CaptureSeasonsOpeningScreen("floodgate-flow", root.GetViewport());
                while (!controller.Finished && updates < 1100) Step(1);
                FailIf(!sawWater || !sawDam || interleavedWrites == 0 || !controller.Finished || s.DisabledObjects != 0 ||
                    !sounds.Requests.Contains(SoundId.SndSolvePuzzle), "The floodgate must finish draining and restore control.");
                await CaptureSeasonsOpeningScreen("floodgate-open", root.GetViewport());
                Step(8);
                var before = player.Position;
                app.Step(4, Vector2.Down, batched: batched);
                FailIf(player.Position.Y <= before.Y, "Link must be able to leave the opened keyhole.");
                if (!batched) CompareSwampLayouts(s, true);
                s.LoadRoom(gate, 1);
                player.WarpTo(PackedPosition(0x32));
                int cues = sounds.Requests.Count;
                app.Step(50, Vector2.Up, batched: batched);
                FailIf(s.Entities.EntityAdapters<SeasonsKeyholeRoomEntity>().Any() || s.DisabledObjects != 0 ||
                    sounds.Requests.Skip(cues).Contains(SoundId.SndCtrlStopMusic) || !s.Inventory.HasTreasure(SeasonsTreasureId.FloodgateKey) ||
                    !disk.SequenceEqual(root.FileSlotSnapshot(0, OracleGame.Seasons)), "Opened gate replayed, consumed the key or wrote a save.");
            }
            finally { root.Free(); }
        }
    }

    // loadTilesToRam.s: queueTileWriteAtVBlank stores the two tile rows and
    // attributes separately, including the bottom row address between them.
    private static int CompareFloodgateGraphics(BraceletRom rom, OracleRoomData room, int tail, int update)
    {
        const int queue = 0xc400, commandBytes = 13, background = 0x9800, stride = 32;
        const int tileStart = 3, attributeStart = 8, rowBytes = 3;
        FailIf(tail % commandBytes != 0, $"Floodgate update {update}: unexpected VRAM queue length {tail}.");
        for (int offset = 0; offset < tail; offset += commandBytes)
        {
            int command = queue + offset;
            int position = rom.Word(command + 1) - background;
            for (int y = 0; y < 2; y++)
            for (int x = 0; x < 2; x++)
            {
                int col = position % stride + x, row = (position / stride + y - rom[0xcd08] / 8) & (stride - 1);
                int index = command + y * rowBytes + x;
                FailIf(room.GetBackgroundSubtileForValidation(col, row) != rom[index + tileStart] ||
                    room.GetBackgroundAttributeForValidation(col, row) != rom[index + attributeStart],
                    $"Floodgate update {update}: background tile or attributes differ at ({col},{row}).");
            }
        }
        return tail / commandBytes;
    }

    private static void CompareSwampLayouts(SeasonsGameplaySession session, bool opened)
    {
        var native = new LinkCollisionRom(game: OracleGame.Seasons);
        native[0xc781] = opened ? OracleSaveData.RoomFlag80 : (byte)0;
        foreach (byte room in new byte[] { 0x60, 0x61, 0x70, 0x71, 0x81 })
        for (byte season = 0; season < 4; season++)
        {
            session.LoadRoom(room, season);
            native[0xcc49] = 0;
            native[0xcc4c] = room;
            native[0xcc4e] = season;
            var positions = (from y in Enumerable.Range(0, session.Room.HeightInTiles)
                             from x in Enumerable.Range(0, session.Room.WidthInTiles)
                             select (byte)(y * 16 + x)).ToArray();
            foreach (byte p in positions)
                native[0xcf00 + p] = session.Room.GetOriginalMetatile(PackedPosition(p));
            native.Call(0x60ab, bank: 4); // applyRoomSpecificTileChanges
            foreach (byte p in positions)
            {
                FailIf(session.Room.GetPackedStorageMetatile(p) != native[0xcf00+p],
                    $"Swamp $0:{room:x2}, season {season}, open={opened}, ${p:x2}: ${session.Room.GetPackedStorageMetatile(p):x2}/${native[0xcf00+p]:x2}.");
            }
        }
    }
}
