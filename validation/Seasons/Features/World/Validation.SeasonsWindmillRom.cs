namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsWindmillRom()
    {
        foreach (bool batched in BothRomHostSchedules) ReplayWindmill(batched);
    }

    private void ReplayWindmill(bool batched)
    {
        const byte group = 0, room = 0xda, south = 0xea, traded = 0x40, grease = 0x0a, phonograph = 0x0b;
        const int roomFlags = 0xc7da, tradeFlags = 0xc69a, tradeMask = 2, tradeItem = 0xc6bc;
        const int activeGroup = 0xcc49, activeRoom = 0xcc4c, scrollMode = 0xcd00, linkedGame = 0xcc01;
        const int disabled = 0xcca4, menu = 0xcc02, textActive = 0xcba0, textIndex = 0xcba2, textOffset = 0x400, option = 0xcba5;
        const int millSlot = 2, guruSlot = 3, pupilSlot = 4, mill = 0xd200, guru = 0xd300, pupil = 0xd400;
        const int enabled = 0x40, id = 0x41, state = 0x44, counter = 0x46, angle = 0x49, visible = 0x5a, animation = 0x60;
        const int turn = 0x77, talking = 0x78, animate = 0x79, facing = 0x7a, idle = 0x7b;
        const int pupilFlag = 0x66, flags = 0xc6d6, pupilMask = 0x40, secretIndex = 0xc6e6, secretBuffer = 0xd478;
        const int secretNumber = 0x7e, begun = 0x7f, secretLength = 5;
        const int attack = 1, left = 0x20, yes = 0, no = 1, settle = 8, timeout = 180, turnUpdates = 120, handoff = 50;
        const int linkX = 0xd00c, approach = 22, startX = 116;
        const int request = 0x0b48, offer = 0x0b49, thanks = 0x0b4a, repeat = 0x0b4b, refusal = 0x0b4c, itemGet = 0x0065;
        const int ask = 0x530c, explain = 0x530d, secret = 0x530e, final = 0x530f, decline = 0x5310, remind = 0x5311;
        var root = StartSeasonsAfterImpa(batched);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            var slots = s.Entities.InteractionSlots;
            var symbols = new LinkedGameNpcDatabase(SeasonsGameContent.AssetRoot).SecretSymbols;
            var blades = LoadSeasonsNpcGraphics(SeasonsInteractionId.MiscStaticObjects);
            var musician = LoadSeasonsNpcGraphics(SeasonsInteractionId.GuruGuru);
            var apprentice = LoadSeasonsNpcGraphics(SeasonsInteractionId.ZeldaVillagerBc);
            BraceletRom rom = null!;
            int tick = 0;
            s.Inventory.EquipA(0);
            s.Save.SetRoomFlag(group, room, traded, false);
            ScrollIn();
            Enter();
            Step(turnUpdates);
            Talk(request);
            Step(settle);
            FailIf(s.DisabledObjects != 0 || s.Inventory.ObtainedTradeItem != null, "$58 missing-grease branch did not release Link.");
            ScrollOut(destinationFast: true);
            s.Inventory.GiveTreasure(TreasureId.TradeItem, grease);
            Enter();
            Talk(request);
            Text(offer, no);
            Text(refusal);
            Step(settle);
            FailIf(s.DisabledObjects != 0 || s.Inventory.ObtainedTradeItem != grease || s.Save.HasRoomFlag(group, room, traded),
                "$58 refusal must retain the Engine Grease.");
            Talk(offer, yes);
            Text(thanks);
            Text(itemGet);
            Step(handoff + settle);
            FailIf(!s.Save.HasRoomFlag(group, room, traded) || s.Inventory.ObtainedTradeItem != phonograph || s.DisabledObjects != 0,
                "$58 expected Phonograph, room flag $40 and restored input.");
            Talk(repeat);
            Step(settle);
            ScrollOut(destinationFast: false);
            ScrollIn();
            Enter(fromBelow: true);
            Talk(repeat);
            Step(settle);

            // func_78ce compares the obtained byte against $07. A stale byte must not qualify.
            const byte qualifying = 7, below = 6, higherBit = 8;
            // A linked file already has a game ID. Keep the two encoders independent of clock initialization.
            const byte gameIdLow = 0x34, gameIdHigh = 0x12;
            s.Save.WriteField("wGameID", gameIdLow);
            s.Save.WriteField("wGameID", gameIdHigh, 1);
            Enter(false, qualifying);
            Enter(true, qualifying, obtained: false);
            Enter(true, below);
            Enter(true, higherBit);
            Enter(true, qualifying);
            Talk(ask, no);
            Text(decline);
            Step(settle);
            Talk(ask, yes);
            Text(explain, yes);
            Text(secret, yes);
            Text(final);
            Step(settle);
            FailIf(!s.Save.HasGlobalFlag(pupilFlag) || s.DisabledObjects != 0, "$bc:$04 secret must persist and release Link.");
            Enter(true, qualifying);
            Talk(remind, yes);
            Text(secret, yes);
            Text(final);
            Step(settle);

            void ScrollIn()
            {
                // Leave the outgoing slots empty so the incoming stream starts at $d240.
                const int scrolling = 8;
                s.LoadRoom(south, 0, spawn: false);
                s.Link.WarpTo(new(40, 6));
                s.Link.Face(Vector2I.Up);
                app.Step(1, Vector2.Up);
                FailIf(!s.Transitions.ScrollActive || s.Room.Id != room, "Expected northbound $ea -> $da entry.");
                LoadStream(0, scrolling);
                Step(s.Transitions.ScrollTotalFrames, scrolling: true);
                FailIf(s.Scrolling, "$da windmill scroll did not finish.");
                int headers = s.Memory.FieldAddress("wLoadedObjectGfx");
                var table = InteractionGraphicsHeaders.For(s.Rooms.AssetRoot);
                foreach (int id in new[] { (int)SeasonsInteractionId.MiscStaticObjects, SeasonsInteractionId.GuruGuru })
                {
                    byte header = table.Get(id, 0);
                    bool cloneActive = Enumerable.Range(0, 8).Any(slot =>
                        s.Memory.ReadWramByte(headers + slot * 2) == header &&
                        s.Memory.ReadWramByte(headers + slot * 2 + 1) != 0);
                    bool nativeActive = Enumerable.Range(0, 8).Any(slot =>
                        rom.ReadNativeByte(headers + slot * 2) == header &&
                        rom.ReadNativeByte(headers + slot * 2 + 1) != 0);
                    FailIf(!cloneActive || !nativeActive,
                        $"Seasons $da incoming interaction ${id:x2} must load and lease header ${header:x2} on its native state-zero visit.");
                }
            }

            void ScrollOut(bool destinationFast)
            {
                const int southFlags = 0xc7ea, linkY = 0xd00a, boundaryX = 0xcd0c, boundaryY = 0xcd0d;
                const int edgeX = 40, edgeY = 121, maxX = 154, down = 0x80, direction = 0xcd02;
                const int phase = 0xcd04, done = 2, normal = 1, freshFrame = 16, tunnelTile = 0x74, collisions = 0xce00;
                var windmill = (SeasonsStaticDecoration)slots.Resolve(millSlot)!;
                var graphics = new ScreenTransitionGraphicsDatabase(s.Rooms.AssetRoot);
                int Unique(OracleRoomData data) => graphics.ForTileset(data.TilesetId, data.TilesetStateModifier).Unique |
                    (data.LoadsUniqueGraphicsAfterScroll ? 0x80 : 0);
                int outgoing = Unique(s.Room);
                string at = $"Seasons $da -> $ea windmill, destination $40={destinationFast}";
                // retain the actual pre/post-trade actors. Stage only the opposite destination flag and edge position.
                s.Save.SetRoomFlag(group, south, traded, destinationFast);
                rom.SetNativeByte(southFlags, (byte)((rom.ReadNativeByte(southFlags) & ~traded) | (destinationFast ? traded : 0)));
                s.Link.WarpTo(new(edgeX, edgeY));
                rom.Word(linkX, edgeX << 8);
                rom.Word(linkY, edgeY << 8);
                rom[boundaryX] = maxX;
                rom[boundaryY] = edgeY;
                // make the edge update load a fresh frame, so the first scroll pass samples the new flag.
                for (int wait = 0; wait < freshFrame && rom[mill + animation] != 1; wait++) Step();
                app.Step(1, Vector2.Down);
                rom.UpdateLinkItems(s.FrameCounter, down, interactions: true);
                rom.AdvanceScreenBoundary();
                rom.SelectNextActiveRoom();
                FailIf(!s.Transitions.ScrollActive || s.Room.Id != south || rom.ReadNativeByte(activeRoom) != south ||
                    (rom.ReadNativeByte(roomFlags) & traded) == (rom.ReadNativeByte(southFlags) & traded) ||
                    rom[mill + animation] != freshFrame || windmill.Npc.CurrentAnimationCounter != freshFrame,
                    $"{at} expected opposite room flags and a fresh frame at the crossing.");
                var scroll = new ScrollRom(false, rom[direction], rom.Word(linkX), rom.Word(linkY),
                    Unique(s.Room), outgoing, OracleGame.Seasons);
                rom.BeginScroll();
                rom.ParseObjectAddress(NativeObjectStreamDatabase.For(s.Rooms.AssetRoot).Root(group, south));
                int update = 0;
                app.StepLogicalUpdates(s.Transitions.ScrollTotalFrames, Vector2.Zero, batched: batched, afterUpdate: () =>
                {
                    update++;
                    rom.AdvanceInteractions(s.FrameCounter);
                    scroll.Update();
                    FailIf(s.Transitions.ScrollActive != (scroll[phase] != done), $"{at} scroll phase on update {update}.");
                    if (scroll[phase] == done)
                    {
                        rom.FinishScroll();
                        return;
                    }
                    var npc = windmill.Npc;
                    rom[mill + visible] = NativeScrollDrawFlags(OracleGame.Seasons, rom[mill + enabled], rom[mill + visible],
                        new Vector2(rom[mill + 0x4d], rom[mill + 0x4b]), -s.Entities.ToScreen(npc.TransitionDrawOffset));
                    FailIf(!s.Entities.IsOutgoingEntity(windmill) || slots.Resolve(millSlot) != windmill ||
                        npc.Visible != ((rom[mill + visible] & 0x80) != 0) || update == 1 && (npc.Position + npc.TransitionDrawOffset).Y < 0 ||
                        npc.CurrentAnimationCounter != rom[mill + animation],
                        $"{at} update {update} blade counter {npc.CurrentAnimationCounter}/ROM {rom[mill + animation]}.");
                    Pixels(windmill, mill, blades);
                });
                FailIf(s.Scrolling || !windmill.Finished || rom[mill + enabled] != 0, $"{at} outgoing blades survived arrival.");
                rom.SetNativeByte(scrollMode, normal);
                app.Step(1, Vector2.Zero);
                rom.AdvanceInteractions(s.FrameCounter);
                var tile = OracleRoomData.MetatileCenter(tunnelTile);
                FailIf(slots.Resolve(millSlot) == windmill || s.Room.GetTerrainInfo(tile).Collision != rom[collisions + tunnelTile],
                    $"{at} first normal $ea update retained the blades or missed the tunnel collision.");
            }

            void LoadStream(byte linkFlag, byte mode)
            {
                rom = new BraceletRom(s.Room, s.Link.Position, CarriedObjectMotion.DirectionIndex(s.Link.FacingVector),
                    s.Inventory.ActiveRing, game: OracleGame.Seasons);
                rom.LoadSave(s.Save);
                rom.InitializeWalkingAnimation();
                rom.SetNativeByte(linkedGame, linkFlag);
                rom.SetNativeByte(activeGroup, group);
                rom.SetNativeByte(activeRoom, room);
                rom.SetNativeByte(scrollMode, mode);
                rom.ParseObjectAddress(NativeObjectStreamDatabase.For(s.Rooms.AssetRoot).Root(group, room));
                tick = 0;
            }

            void Enter(bool linked = false, byte essences = 0, bool obtained = true, bool fromBelow = false)
            {
                byte linkFlag = (byte)(linked ? 1 : 0);
                s.Memory.SetField("wIsLinkedGame", linkFlag);
                SetFamilyEssences(s.Save, obtained ? essences : (byte)0);
                s.Save.WriteField("wEssencesObtained", essences);
                s.LoadRoom(room, 0, group: group);
                s.Link.WarpTo(linked ? new(106, 104) : fromBelow ? new(86, 100) : new(startX, 86));
                s.Link.Face(linked ? Vector2I.Right : fromBelow ? Vector2I.Up : Vector2I.Left);
                LoadStream(linkFlag, 1);
                if (fromBelow)
                {
                    // group0WarpDestTable[$42] returns Link on the stairs directly below Guru-Guru.
                    const byte stairs = 0x65;
                    const int enteredWarp = 0xcca8;
                    s.Memory.SetField("wEnteredWarpPosition", stairs);
                    rom.SetNativeByte(enteredWarp, stairs);
                }
                Step(settle);
                if (!linked && !fromBelow)
                {
                    Step(approach, left);
                    FailIf(s.Link.Position.X >= startX, "$58 failed to approach Guru-Guru from the east.");
                }
                FailIf((slots.Resolve(pupilSlot) is SeasonsTalkNpcRoomEntity) != (linked && obtained && essences >= qualifying),
                    $"$bc:$04 appearance linked={linked}, obtained={obtained}, Essence byte ${essences:x2}.");
            }

            void Step(int count = 1, int keys = 0, bool scrolling = false)
            {
                string[] buttons = keys == attack ? ["attack"] : [];
                app.Step(count, keys == left ? Vector2.Left : Vector2.Zero, buttons, buttons, batched, () =>
                {
                    if (scrolling) rom.AdvanceInteractions(s.FrameCounter);
                    else rom.UpdateLinkItems(s.FrameCounter, keys, interactions: true);
                    tick++;
                    void Compare(string field, int actual, int expected) =>
                        FailIf(actual != expected, $"Seasons $0:$da update {tick} {field} ${actual:x}/ROM ${expected:x}.");
                    var windmill = (SeasonsStaticDecoration)slots.Resolve(millSlot)!;
                    var actor = (SeasonsGuruGuruRoomEntity)slots.Resolve(guruSlot)!;
                    if (keys == left) Compare("approach X", (int)(s.Link.PrecisePosition.X * 256), rom.Word(linkX));
                    Compare("blades enabled", windmill.ReadByte(enabled), rom[mill + enabled]);
                    Compare("blades priority", windmill.ReadByte(visible), rom[mill + visible]);
                    Compare("blades animation", windmill.Npc.CurrentAnimationCounter, rom[mill + animation]);
                    Compare("Guru-Guru animation", actor.Npc.CurrentAnimationCounter, rom[guru + animation]);
                    foreach (int field in new[] { id, state, counter, angle, turn, 0x70, 0x73, talking, animate, facing, idle })
                        Compare($"$58 field ${field:x2}", actor.ReadByte(field), rom[guru + field]);
                    Compare("input", s.DisabledObjects, rom.ReadNativeByte(disabled));
                    Compare("menu", s.Memory.ReadField("wMenuDisabled"), rom.ReadNativeByte(menu));
                    Compare("room flags", s.Save.GetRoomFlags(group, room), rom.ReadNativeByte(roomFlags));
                    Compare("trade", s.Inventory.ObtainedTradeItem ?? -1,
                        (rom.ReadNativeByte(tradeFlags) & tradeMask) != 0 ? rom.ReadNativeByte(tradeItem) : -1);
                    Compare("dialogue", s.Dialogue.IsOpen ? s.Dialogue.SourceTextId ?? -1 : 0,
                        rom.ReadNativeByte(textActive) != 0 ? rom.Word(textIndex) - textOffset : 0);
                    Pixels(windmill, mill, blades);
                    Pixels(actor, guru, musician);
                    var boy = slots.Resolve(pupilSlot) as SeasonsTalkNpcRoomEntity;
                    bool present = rom[pupil + enabled] != 0 && rom[pupil + id] == SeasonsInteractionId.ZeldaVillagerBc;
                    FailIf((boy != null) != present, $"$bc:$04 presence differs on update {tick}.");
                    if (boy == null) return;
                    Pixels(boy, pupil, apprentice);
                    Compare("pupil animation", boy.Npc.CurrentAnimationCounter, rom[pupil + animation]);
                    Compare("secret number", boy.ReadByte(secretNumber), rom[pupil + secretNumber]);
                    Compare("secret begun", boy.ReadByte(begun), rom[pupil + begun]);
                    Compare("begun flag", s.Save.HasGlobalFlag(pupilFlag) ? pupilMask : 0, rom.ReadNativeByte(flags) & pupilMask);
                    Compare("short secret", s.Save.ReadField("wShortSecretIndex"), rom.ReadNativeByte(secretIndex));
                });
            }

            void Pixels(NativeNpcRoomEntity actor, int page, (LinkCollisionRom Graphics, int TileBase) sheet)
            {
                var frames = SomariaPrivate<List<NpcCharacterAnimationFrame>>(actor.Npc, "CurrentAnimation");
                var pose = frames[actor.Npc.CurrentAnimationFrame];
                CompareSeasonsInteractionPixels(rom, sheet.Graphics, pose.Texture, pose.Offset, page + enabled,
                    $"Seasons $0:$da ${actor.Npc.Record.Id:x2} update {tick}", sheet.TileBase);
            }

            void Talk(int expected, int? choice = null)
            {
                Step(keys: attack);
                Text(expected, choice);
            }

            void Text(int expected, int? choice = null)
            {
                for (int i = 0; i < timeout && !s.Dialogue.IsOpen; i++) Step();
                FailIf(!s.Dialogue.IsOpen || s.Dialogue.SourceTextId != expected,
                    $"Seasons $0:$da update {tick} expected TX_{expected:x4}, got {s.Dialogue.IsOpen} TX_{s.Dialogue.SourceTextId:x4}.");
                if (expected == secret)
                {
                    string code = string.Concat(Enumerable.Range(0, secretLength).Select(i => symbols[rom.Text(secretBuffer + i)]));
                    FailIf(!s.Dialogue.CurrentMessage.Contains(DialogueBox.PlainText(code)),
                        $"TX_530e missing ROM secret '{code}' in '{s.Dialogue.CurrentMessage}'.");
                }
                // Blades keep turning while the two speakers freeze. Stage the choice and dismissal.
                const int openUpdates = 3;
                Step(openUpdates);
                if (choice.HasValue)
                {
                    s.Dialogue.SubmitChoiceForValidation(choice.Value);
                    rom.SetNativeByte(option, (byte)choice.Value);
                }
                else s.Dialogue.Close();
                rom.SetNativeByte(textActive, 0);
            }
        }
        finally { root.Free(); }
    }
}
