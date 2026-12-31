namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsBiggoronRom()
    {
        foreach (bool batched in BothRomHostSchedules) ReplayBiggoron(batched);
    }

    private void ReplayBiggoron(bool batched)
    {
        const int room = 0x08, group = 0, healed = 0x40, soup = 4, vase = 5, slot = 2, page = 0xd200;
        const int attack = 1, up = 0x40, linkX = 0x38, startY = 0x70, linkY = 0xd00a, stream = 0x69dc;
        const int active = 0xcba0, text = 0xcba2, option = 0xcba5, textOffset = 0x400, timeout = 480;
        const int request = 0x0b26, offer = 0x0b27, thanks = 0x0b28, repeat = 0x0b29, refusal = 0x0b2a;
        const int yes = 0, no = 1, settle = 8, vaseText = 0x005f, swordText = 0x006f;
        const int prompt = 0x0b52, declined = 0x0b53, enterSecret = 0x0b54, forge = 0x0b55, forged = 0x0b57;
        const int code = 0x28, returnCode = 0x38, password = 0x0b58, goodbye = 0x0b59;
        const int began = 0x58, done = 0x62, flags = 0xc6ca, secretResult = 0xcca3;
        const int animationState = 0xcd30, animationEnd = 0xcd3d, approachUpdates = 32;
        const int queueHead = 0xccfa, queueTail = 0xccfb;
        var root = StartSeasonsAfterImpa(batched);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            var codes = new LinkedGameNpcDatabase(SeasonsGameContent.AssetRoot);
            var sounds = s.Sound.AttachPlayRequestAudit();
            var (graphics, tileBase) = LoadSeasonsNpcGraphics(0x52, 0);
            graphics.Call(0x04e7, bank: 0, accumulator: 0x54); // PALH_TILESET_BIGGORON also loads OBJ palette 6.
            BraceletRom rom = null!;
            FrontendRom cpu = null!;
            SeasonsBiggoronRoomEntity actor = null!;
            int update = 0, soundStart = 0;
            s.Inventory.EquipA(0);
            s.Save.SetRoomFlag(group, room, healed, false);
            WalkIn();
            Enter();
            Talk(request, hold: 35);
            FailIf(cpu.VramDmaTransfers < 3, "Biggoron must animate the mouth while TX_0b26 is open.");
            Step(settle);
            FailIf(s.DisabledObjects != 0 || s.Inventory.ObtainedTradeItem != null, "Biggoron missing-soup release.");
            s.Inventory.GiveTreasure(TreasureId.TradeItem, soup);
            Enter();
            Talk(request);
            Text(offer, yes);
            Text(thanks);
            WithFullPool();
            FailIf(!s.Save.HasRoomFlag(group, room, healed) || s.Inventory.ObtainedTradeItem != soup || s.DisabledObjects != 0,
                "With no free slot, Biggoron must still set $40 without granting the vase.");
            s.Save.SetRoomFlag(group, room, healed, false);
            Enter();
            Talk(request);
            Text(offer, no);
            Text(refusal);
            Step(settle);
            FailIf(s.DisabledObjects != 0 || s.Inventory.ObtainedTradeItem != soup || s.Save.HasRoomFlag(group, room, healed),
                "Biggoron refusal must preserve Lava Soup.");
            Talk(offer, yes);
            Text(thanks);
            Text(vaseText);
            Step(settle);
            FailIf(s.Inventory.ObtainedTradeItem != vase || !s.Save.HasRoomFlag(group, room, healed) || s.DisabledObjects != 0,
                "Biggoron must grant the Goron Vase, set $40 and release Link.");
            Talk(repeat);
            Step(settle);
            Enter();
            Talk(repeat);
            Step(settle);

            s.Save.SetGlobalFlag(SeasonsGlobalFlag.FinishedGame);
            s.Inventory.GiveTreasure(TreasureId.TradeItem, soup);
            Enter();
            Talk(repeat);
            Step(settle);
            s.Inventory.GiveTreasure(TreasureId.TradeItem, vase);
            s.Save.SetRoomFlag(group, room, healed, false);
            Enter();
            Talk(prompt, no);
            Text(declined);
            Step(settle);
            Secret(cancel: true);
            Text(0x0b56);
            Step(settle);
            Secret(cancel: false);
            Text(forge);
            Text(forged);
            Text(swordText);
            Text(password, yes);
            Text(password, no);
            Text(goodbye);
            Step(settle);
            FailIf(!s.Save.HasGlobalFlag(done) || !s.Inventory.HasTreasure(TreasureId.BiggoronSword) ||
                s.DisabledObjects != 0 || sounds.Requests.Skip(soundStart).Count(cue => cue == 0xb4) != 3,
                "Biggoron sword reward, three hammer strikes or input release missing.");
            Enter();
            Talk(password, no);
            Text(goodbye);
            Step(settle);

            void WithFullPool()
            {
                var slots = s.Entities.InteractionSlots;
                var reservations = new List<EnemyAiSlotReservation>();
                try
                {
                    while (s.Entities.InteractionSlotAvailable)
                    {
                        int index = slots.FindFree(), at = 0xd040 + index * 256;
                        var reservation = new EnemyAiSlotReservation();
                        slots.Bind(reservation, index);
                        reservations.Add(reservation);
                        // initialized $4c:$09 decorations fill the ROM interaction slots.
                        rom[at] = 1;
                        rom[at + 1] = 0x4c;
                        rom[at + 2] = 9;
                        rom[at + 4] = 1;
                    }
                    Step(settle);
                }
                finally
                {
                    foreach (var reservation in reservations)
                    {
                        int at = 0xd040 + slots.Release(reservation) * 256;
                        for (int i = 0; i < 0x40; i++) rom[at + i] = 0;
                        reservation.Node.Free();
                    }
                }
            }

            void Secret(bool cancel)
            {
                Talk(prompt, yes);
                Text(enterSecret);
                for (int i = 0; i < timeout && !s.SecretEntry.IsActive; i++) Step();
                FailIf(!s.SecretEntry.IsActive || rom.ReadNativeByte(0xcca2) != (code | 0x80), "Biggoron secret $28 missing.");
                // stage the menu outcome at the ROM gameplay boundary.
                for (int i = 0; i < timeout && !s.Menus!.Lifecycle.IsOpenFor(s.SecretEntry); i++) app.Step(1, Vector2.Zero);
                if (cancel) s.Menus!.Lifecycle.BeginClosing(s.SecretEntry);
                else s.SecretEntry.Submit(codes.GenerateSecretValues(code, s.Save));
                for (int i = 0; i < timeout && s.SecretEntry.IsActive; i++) app.Step(1, Vector2.Zero);
                rom.SetNativeByte(secretResult, (byte)(cancel ? 1 : 0));
            }

            void WalkIn()
            {
                // the stairs from $0:$18 line up with column 3 in $0:$08.
                const int south = 0x18, edgeY = 6, scrollMode = 0xcd00;
                s.LoadRoom(south, 0);
                s.Link.WarpTo(new(linkX, edgeY));
                s.Link.Face(Vector2I.Up);
                for (int i = 0; i < settle && !s.Transitions.ScrollActive; i++) app.Step(1, Vector2.Up);
                FailIf(!s.Transitions.ScrollActive || s.Room.Id != room, $"Biggoron stairs from $0:$18 failed at {s.Link.Position}.");
                var reference = new BraceletRom(s.Room, new(linkX, startY), ObjectDirection.Up, s.Inventory.ActiveRing, game: OracleGame.Seasons);
                reference.LoadSave(s.Save);
                reference.SetNativeByte(0xcc49, group);
                reference.SetNativeByte(0xcc4c, room);
                reference.SetNativeByte(scrollMode, 8);
                reference.ParseObjectAddress(stream);
                int ticks = s.Transitions.ScrollTotalFrames;
                for (int i = 0; i <= ticks; i++)
                {
                    if (i == ticks) reference.SetNativeByte(scrollMode, 1);
                    app.Step(1, Vector2.Zero);
                    reference.AdvanceInteractions(s.FrameCounter);
                    var incoming = (SeasonsBiggoronRoomEntity)s.Entities.InteractionSlots.Resolve(slot)!;
                    FailIf(incoming.ReadByte(0x40) != reference[page + 0x40] || incoming.ReadByte(0x66) != reference[page + 0x66] ||
                        incoming.Npc.CurrentAnimationCounter != reference[page + 0x60],
                        $"Biggoron scroll update {i + 1} animation {incoming.Npc.CurrentAnimationCounter}/ROM {reference[page + 0x60]}.");
                }
                FailIf(s.Transitions.ScrollActive, "Biggoron stairs did not return to normal play.");
                app.Step(approachUpdates, Vector2.Up, batched: batched);
                app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
                for (int i = 0; i < settle && !s.Dialogue.IsOpen; i++) app.Step(1, Vector2.Zero);
                FailIf(!s.Dialogue.IsOpen || s.Dialogue.SourceTextId != request, $"Biggoron unreachable after scroll at {s.Link.Position}.");
                s.Dialogue.Close();
                app.Step(settle, Vector2.Zero);
            }

            void Enter()
            {
                s.LoadRoom(room, 0, group: group);
                s.Link.WarpTo(new(linkX, startY));
                s.Link.Face(Vector2I.Up);
                rom = new(s.Room, new(linkX, startY), ObjectDirection.Up, s.Inventory.ActiveRing, game: OracleGame.Seasons);
                rom.LoadSave(s.Save);
                rom.InitializeWalkingAnimation();
                rom.SetNativeByte(0xcc49, group);
                rom.SetNativeByte(0xcc4c, room);
                rom.SetNativeByte(0xcd00, 1);
                rom.ParseObjectAddress(stream); // Seasons $11:69dc group0Map08ObjectData
                // Both independent worlds start at the same live RNG state
                // before the cutscene creates its eight randomized energy beads.
                var rng = s.Random.CaptureState();
                rom[0xff94] = rng.Rng1;
                rom[0xff95] = rng.Rng2;
                cpu = new(OracleGame.Seasons) { VramDmaTransfersEnabled = true };
                cpu[0xcc49] = group;
                cpu[0xcc4c] = room;
                cpu.Call(0x381a, 0); // loadTilesetData
                cpu.Call(0x574c, 4); // initializeAnimations
                PublishAnimationState();
                cpu[0xcd00] = 1;
                actor = s.Entities.InteractionSlots.Resolve(slot) as SeasonsBiggoronRoomEntity ??
                    throw new InvalidOperationException("Missing $52:$00 in Seasons $0:$08.");
                soundStart = sounds.Requests.Count;
                Step(settle);
                Step(approachUpdates, up);
                FailIf(s.Link.Position.Y >= startY || rom.Word(linkY) != (int)(s.Link.PrecisePosition.Y * 256),
                    $"Biggoron approach {s.Link.PrecisePosition}/ROM {rom.Word(linkY)/256f}.");
            }

            void PublishAnimationState()
            {
                for (int i = animationState; i < animationEnd; i++) rom.SetNativeByte(i, cpu[i]);
                rom.SetNativeByte(queueHead, cpu[queueHead]);
                rom.SetNativeByte(queueTail, cpu[queueTail]);
            }

            void Step(int count = 1, int keys = 0)
            {
                string[] buttons = keys == attack ? ["attack"] : [];
                app.Step(count, keys == up ? Vector2.Up : Vector2.Zero, buttons, buttons, batched, () =>
                {
                    update++;
                    rom.AdvancePaletteThread();
                    rom.UpdateLinkItems(s.FrameCounter, keys, interactions: true, parts: true);
                    // loadAnimationData resets the queue cursors. The queued bytes live on the DMA-capable bus.
                    for (int i = animationState; i < animationEnd; i++) cpu[i] = rom.ReadNativeByte(i);
                    cpu[queueHead] = rom.ReadNativeByte(queueHead);
                    cpu[queueTail] = rom.ReadNativeByte(queueTail);
                    cpu.Call(0x575e, bank: 4); // animations.s:updateAnimations
                    PublishAnimationState();
                    void Compare(string name, int actual, int expected) => FailIf(actual != expected,
                        $"Seasons $0:$08 Biggoron update {update} {name} ${actual:x}/ROM ${expected:x}.");
                    foreach (int field in new[] { 0x40, 0x41, 0x42, 0x44, 0x46, 0x4b, 0x4d, 0x5a, 0x66, 0x67, 0x70, 0x73, 0x7f })
                        Compare($"interaction ${field:x2}", actor.ReadByte(field), rom[page + field]);
                    Compare("input", s.DisabledObjects, rom.ReadNativeByte(0xcca4));
                    Compare("sword", s.Inventory.HasTreasure(TreasureId.BiggoronSword) ? 1 : 0,
                        (rom.ReadNativeByte(0xc693) >> 4) & 1);
                    Compare("menu", s.Memory.ReadField("wMenuDisabled"), rom.ReadNativeByte(0xcc02));
                    Compare("flags", s.Save.GetRoomFlags(group, room), rom.ReadNativeByte(0xc708));
                    Compare("trade", s.Inventory.ObtainedTradeItem ?? -1,
                        (rom.ReadNativeByte(0xc69a) & 2) != 0 ? rom.ReadNativeByte(0xc6bc) : -1);
                    Compare("text", s.Dialogue.IsOpen ? s.Dialogue.SourceTextId ?? -1 : 0,
                        rom.ReadNativeByte(active) != 0 ? rom.Word(text) - textOffset : 0);
                    foreach (int flag in new[] { began, done })
                        Compare($"global flag ${flag:x2}", s.Save.HasGlobalFlag(flag) ? 1 : 0,
                            (rom.ReadNativeByte(flags + flag / 8) >> (flag % 8)) & 1);
                    foreach (int cue in new[] { 0xb4, 0x5c, 0x4c })
                        Compare($"cue ${cue:x2}", sounds.Requests.Skip(soundStart).Count(value => value == cue),
                            rom.Sounds.Count(value => value == cue));
                    const int child = 0xd340;
                    var sparkle = s.Entities.InteractionSlots.Resolve(slot + 1) as SeasonsTempleSparkleRoomEntity;
                    Compare("sparkle", sparkle == null ? 0 : 1, rom[child] != 0 && rom[child + 1] == 0x84 ? 1 : 0);
                    if (sparkle != null)
                        foreach (int offset in new[] { 0x46, 0x4b, 0x4d })
                            Compare($"sparkle ${offset:x2}", sparkle.ReadByte(offset), rom[child + offset - 0x40]);
                    var pickup = s.Entities.Entities<GroundTreasurePickup>().SingleOrDefault();
                    Compare("reward slot", pickup == null ? 0 : s.Entities.InteractionSlot(pickup),
                        rom[child] != 0 && rom[child + 1] == 0x60 ? slot + 1 : 0);
                    for (int i = 0; i < 8; i++)
                    {
                        int at = 0xd0c0 + 256 * i;
                        var bead = s.Entities.PartSlots.Resolve(i) as BlueEnergyBeadRoomEntity;
                        Compare($"swirl {i}", bead?.Duration ?? -1, rom[at] != 0 && rom[at + 1] == 0x53 ? rom[at + 6] : -1);
                        if (bead != null)
                        {
                            var captured = TasObjectSlots.Capture(s.Engine!, s.Link, true).Slots["part"][i];
                            foreach (var (field, offset) in new (string, int)[] {
                                ("id", 1), ("subid", 2), ("var03", 3), ("state", 4), ("substate", 5),
                                ("counter1", 6), ("counter2", 7), ("var30", 0x30) })
                                Compare($"swirl {i} {field}", captured.fields[field] is int value ? value : -1, rom[at + offset]);
                            if (bead.Initialized)
                            {
                                Compare($"swirl {i} angle", Convert.ToInt32(captured.fields["angle"]), rom[at + 9]);
                                Compare($"swirl {i} speed", Convert.ToInt32(captured.fields["speed"]), rom[at + 0x10]);
                            }
                        }

                    }
                    var frames = SomariaPrivate<List<NpcCharacterAnimationFrame>>(actor.Npc, "_scriptAnimation");
                    var pose = frames[actor.Npc.CurrentAnimationFrame];
                    CompareSeasonsInteractionPixels(rom, graphics, pose.Texture, pose.Offset, page + 0x40,
                        $"Biggoron update {update}", tileBase);
                    CheckMouth();
                });
            }

            void CheckMouth()
            {
                using var tiles = s.Room.CaptureLiveGraphics();
                // animation headers $34 and $35 write eight tiles starting at $8880.
                for (int tile = 8; tile < 16; tile++)
                for (int y = 0; y < 8; y++)
                for (int x = 0; x < 8; x++)
                {
                    int at = 0x8800 + tile * 16 + y * 2;
                    int native = ((cpu.VramByte(1, at) >> (7 - x)) & 1) | (((cpu.VramByte(1, at + 1) >> (7 - x)) & 1) << 1);
                    int shade = Mathf.RoundToInt((1 - tiles.GetPixel(tile * 8 + x, y).R) * 3);
                    FailIf(shade != native, $"Biggoron update {update} mouth ${tile:x2} pixel {x},{y} {shade}/ROM {native}.");
                }
            }

            void Talk(int expected, int? choice = null, int hold = 0)
            {
                Step(keys: attack);
                Text(expected, choice, hold);
            }

            void Text(int expected, int? choice = null, int hold = 0)
            {
                for (int i = 0; i < timeout && !s.Dialogue.IsOpen; i++) Step();
                FailIf(!s.Dialogue.IsOpen || s.Dialogue.SourceTextId != expected,
                    $"Biggoron update {update} expected TX_{expected:x4}, got TX_{s.Dialogue.SourceTextId:x4}, Link {s.Link.Position}.");
                if (hold > 0) Step(hold);
                if (expected == password)
                {
                    var secret = string.Concat(codes.GenerateSecretValues(returnCode, s.Save).Select(symbol => codes.SecretSymbols[symbol]));
                    FailIf(!s.Dialogue.CurrentMessage.Contains(DialogueBox.PlainText(secret)), "Biggoron wrong return secret.");
                }
                if (choice.HasValue)
                {
                    s.Dialogue.SubmitChoiceForValidation(choice.Value);
                    rom.SetNativeByte(option, (byte)choice.Value);
                }
                else s.Dialogue.Close();
                rom.SetNativeByte(active, 0);
            }
        }
        finally { root.Free(); }
    }
}
