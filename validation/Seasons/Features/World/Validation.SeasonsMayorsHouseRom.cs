namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsMayorsHouseRom()
    {
        foreach (bool batched in BothRomHostSchedules)
            ReplaySeasonsMayorsHouse(batched);
    }

    private void ReplaySeasonsMayorsHouse(bool batched)
    {
        const int group = 3, west = 0x85, east = 0x86, exterior = 0xc8, approach = 0x54, passage = 0x58;
        const int mayor = 0, woman = 3, id = 0x24, firstSlot = 2, secondSlot = 3;
        const int activeGroup = 0xcc49, activeRoom = 0xcc4c, scrollMode = 0xcd00, linkedGame = 0xcc01;
        const int interaction = 0x40, counter = 0x46, actorId = 0x41, actorSubId = 0x42, objectBase = 0xd000, pageSize = 0x100;
        const int roomFlags = 0xc800, seedFlag = 0x20, seeds = 0xc6ba, box = 0xc6c6, number = 0xcba8;
        const int globalFlags = 0xc6ca, done = 0x63, secretIndex = 0xc6e6, secretBuffer = 0xd478, symbolCount = 5;
        const int secretInput = 0xcca2, inputResult = 0xcca3, ruul = 0x29, ruulInput = 0xa9, ruulReturn = 0x39;
        const int disabled = 0xcca4, menuDisabled = 0xcc02, textActive = 0xcba0, textIndex = 0xcba2;
        const int textOffset = 0x400, textOption = 0xcba5, yes = 0, no = 1, settle = 8, timeout = 240;
        const int introduction = 0x310b, seedText = 0x004b, planting = 0x310c, repeat = 0x3100;
        const int offer = 0x3102, declined = 0x3103, cancelled = 0x3104, accepted = 0x3105;
        const int newBox = 0x3109, upgrade = 0x3108, boxText = 0x0058, upgradeText = 0x0034;
        const int returnCode = 0x3106, goodbye = 0x3107;
        var root = StartSeasonsAfterImpa(batched);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            var codes = LinkedGameNpcDatabase.For(SeasonsGameContent.AssetRoot);
            var (graphics, tileBase) = LoadSeasonsNpcGraphics(id);
            int slot = 0, page = 0, room = 0, update = 0;
            BraceletRom rom = null!;

            void Enter(int destination, bool visible)
            {
                room = destination;
                slot = room == west ? secondSlot : firstSlot;
                page = objectBase + slot * pageSize;
                int subid = room == west ? woman : mayor;
                s.LoadRoom(room, 0, group: group);
                const int westNpc = 0x36, eastNpc = 0x25, talkDistance = 11;
                s.Link.WarpTo(PackedPosition(room == west ? westNpc : eastNpc) + Vector2.Down * talkDistance);
                s.Link.Face(Vector2I.Up);
                rom = new BraceletRom(s.Room, s.Link.Position, ObjectDirection.Up, s.Inventory.ActiveRing, game: OracleGame.Seasons);
                rom.LoadSave(s.Save);
                rom.SetNativeByte(activeGroup, group);
                rom.SetNativeByte(activeRoom, (byte)room);
                rom.SetNativeByte(scrollMode, 1);
                rom.SetNativeByte(linkedGame, s.Memory.ReadField("wIsLinkedGame"));
                rom.InitializeWalkingAnimation();
                rom.ParseObjectAddress(NativeObjectStreamDatabase.For(s.Rooms.AssetRoot).Root(group, room));
                FailIf(rom[page + actorId] != id || rom[page + actorSubId] != subid ||
                    s.Entities.InteractionSlots.Resolve(slot) is not NativeNpcRoomEntity npc ||
                    npc.Npc.Record.Id != id || npc.Npc.Record.SubId != subid,
                    $"Seasons $3:${room:x2} expected $24:${subid:x2} in slot {slot}.");
                update = 0;
                Step(settle);
                FailIf((rom[page + interaction] != 0) != visible, $"Seasons $3:${room:x2} unexpected ROM visibility for $24:${subid:x2}.");
                if (!visible) return;
                var actor = (NativeNpcRoomEntity)s.Entities.InteractionSlots.Resolve(slot)!;
                const int visibleFlags = 0x5a, visibleBit = 0x80;
                FailIf(!actor.Npc.Visible || (rom[page + visibleFlags] & visibleBit) == 0 || !actor.Npc.ScriptButtonSensitive,
                    $"Seasons $3:${room:x2} $24:${subid:x2} must be visible and accept A.");
                var frames = SomariaPrivate<List<NpcCharacterAnimationFrame>>(actor.Npc, "_scriptAnimation");
                var pose = frames[actor.Npc.CurrentAnimationFrame];
                CompareSeasonsInteractionPixels(rom, graphics, pose.Texture, pose.Offset, page + interaction,
                    $"Seasons $3:${room:x2} $24:${subid:x2}", tileBase);
            }

            void Step(int count = 1, bool talk = false)
            {
                string[] buttons = talk ? ["attack"] : [];
                app.Step(count, Vector2.Zero, buttons, buttons, batched, () =>
                {
                    rom.UpdateLinkItems(s.FrameCounter, talk ? 1 : 0, interactions: true);
                    string at = $"Seasons $3:${room:x2} slot {slot} update {++update} batched={batched}";
                    var npc = s.Entities.InteractionSlots.Resolve(slot) as NativeNpcRoomEntity;
                    FailIf((npc is { Finished: false }) != (rom[page + interaction] != 0), $"{at} visibility port {npc is { Finished: false }}/ROM {rom[page + interaction]}.");
                    if (npc is not { Finished: false }) return;
                    void Compare(string field, int actual, int expected) =>
                        FailIf(actual != expected, $"{at} {field} ${actual:x2}/ROM ${expected:x2}.");
                    Compare("wait", npc.ReadByte(counter), rom[page + counter]);
                    Compare("input", s.DisabledObjects, rom.ReadNativeByte(disabled));
                    Compare("menu", s.Memory.ReadField("wMenuDisabled"), rom.ReadNativeByte(menuDisabled));
                    Compare("room flags", s.Save.GetRoomFlags(group, room), rom.ReadNativeByte(roomFlags + room));
                    Compare("Gasha Seeds", s.Inventory.GashaSeeds, rom.ReadNativeByte(seeds));
                    Compare("Ring Box", s.Inventory.RingBoxLevel, rom.ReadNativeByte(box));
                    Compare("Ruul flag", s.Save.HasGlobalFlag(done) ? 1 : 0, (rom.ReadNativeByte(globalFlags + done / 8) >> (done % 8)) & 1);
                    Compare("secret", s.Save.ReadField("wShortSecretIndex"), rom.ReadNativeByte(secretIndex));
                    int text = rom.ReadNativeByte(textIndex) + (rom.ReadNativeByte(textIndex + 1) << 8) - textOffset;
                    Compare("dialogue", s.Dialogue.IsOpen ? s.Dialogue.SourceTextId ?? -1 : 0, rom.ReadNativeByte(textActive) != 0 ? text : 0);
                });
            }

            // Supply textbox dismissal and the selected option to both gameplay updates.
            void Text(int expected, int? choice = null)
            {
                for (int i = 0; i < timeout && !s.Dialogue.IsOpen; i++) Step();
                FailIf(!s.Dialogue.IsOpen || s.Dialogue.SourceTextId != expected,
                    $"Seasons $3:${room:x2} expected TX_{expected:x4}, got {s.Dialogue.IsOpen} TX_{s.Dialogue.SourceTextId:x4}.");
                if (expected == returnCode)
                {
                    string secret = string.Concat(Enumerable.Range(0, symbolCount).Select(i => codes.SecretSymbols[rom.Text(secretBuffer + i)]));
                    FailIf(!s.Dialogue.CurrentMessage.Contains(DialogueBox.PlainText(secret)), "TX_3106 differs from the ROM Ruul secret.");
                }
                if (choice.HasValue)
                {
                    s.Dialogue.SubmitChoiceForValidation(choice.Value);
                    rom.SetNativeByte(textOption, (byte)choice.Value);
                }
                else s.Dialogue.Close();
                rom.SetNativeByte(textActive, 0);
            }

            void Secret(bool submit)
            {
                Step(talk: true);
                Text(offer, yes);
                for (int i = 0; i < timeout && !s.SecretEntry.IsActive; i++) Step();
                FailIf(!s.SecretEntry.IsActive || s.Memory.ReadField("wSecretInputType") != ruulInput ||
                    rom.ReadNativeByte(secretInput) != ruulInput || s.Memory.ReadField("wTextInputResult") != 1 ||
                    rom.ReadNativeByte(inputResult) != 1, "Expected the Ruul secret menu ($a9) with a pending result.");
                // MENU_SECRET suspends the room. Supply its result to the ROM on return.
                var lifecycle = s.Menus!.Lifecycle;
                for (int i = 0; i < timeout && !lifecycle.IsOpenFor(s.SecretEntry); i++) app.Step(1, Vector2.Zero);
                if (submit) s.SecretEntry.Submit(codes.GenerateSecretValues(ruul, s.Save.Copy()));
                else lifecycle.BeginClosing(s.SecretEntry);
                for (int i = 0; i < timeout && s.SecretEntry.IsActive; i++) app.Step(1, Vector2.Zero);
                byte result = (byte)(submit ? 0 : 1);
                FailIf(s.SecretEntry.IsActive || s.Memory.ReadField("wTextInputResult") != result, "Ruul menu result differs.");
                rom.SetNativeByte(inputResult, result);
            }

            // Freeze the game ID so the return code does not depend on the divider at boot.
            const byte gameIdLow = 0x34, gameIdHigh = 0x12;
            s.Save.WriteField("wGameID", gameIdLow);
            s.Save.WriteField("wGameID", gameIdHigh, 1);
            s.LoadRoom(exterior, 0);
            void Walk(int start, Vector2 direction, int destination)
            {
                s.Link.WarpTo(PackedPosition(start));
                for (int i = 0; i < timeout && !s.Transitions.IsTransitioning; i++) app.Step(1, direction);
                for (int i = 0; i < timeout && s.Transitions.IsTransitioning; i++) app.Step(1, Vector2.Zero);
                FailIf(s.Rooms.ActiveGroup != group || s.RoomId != destination || s.Transitions.IsTransitioning,
                    $"Mayor's house expected $3:${destination:x2}, got ${s.Rooms.ActiveGroup:x}:${s.RoomId:x2} at {s.Link.Position}.");
            }
            Walk(approach, Vector2.Up, west);
            Walk(passage, Vector2.Right, east);

            s.Memory.SetField("wIsLinkedGame", 1);
            s.Save.SetGlobalFlag(SeasonsGlobalFlag.FinishedGame);
            Enter(west, false);
            Enter(east, true);
            s.Save.SetGlobalFlag(SeasonsGlobalFlag.ZeldaVillagersSeen);
            Enter(east, false);
            s.Save.SetGlobalFlag(SeasonsGlobalFlag.ZeldaKidnappedSeen);
            Enter(east, true);
            s.Memory.SetField("wIsLinkedGame", 0);
            s.Save.SetGlobalFlag(SeasonsGlobalFlag.FinishedGame, false);
            Enter(west, false);
            Enter(east, true);
            int before = s.Inventory.GashaSeeds;
            Step(talk: true);
            Text(introduction);
            Text(seedText);
            Text(planting);
            Step(settle);
            FailIf(s.Inventory.GashaSeeds != before + 1 || !s.Save.HasRoomFlag(group, east, seedFlag) || s.DisabledObjects != 0,
                "Ruul must give one Gasha Seed, set room flag $20 and return control.");
            Enter(east, true);
            Step(talk: true);
            Text(repeat);
            Step(settle);
            FailIf(s.Inventory.GashaSeeds != before + 1 || s.DisabledObjects != 0, "Ruul repeated the gift or held input.");

            s.Save.SetGlobalFlag(SeasonsGlobalFlag.FinishedGame);
            Enter(east, false);
            Enter(west, true);
            Step(talk: true);
            Text(offer, no);
            Text(declined);
            Step(settle);
            Secret(false);
            Text(cancelled);
            Step(settle);
            FailIf(s.Save.HasGlobalFlag(done) || s.Inventory.HasTreasure(TreasureId.RingBox), "Declining or cancelling awarded a Ring Box.");

            foreach (int level in new[] { 0, 1, 2, 3 })
            {
                s.Save.SetGlobalFlag(done, false);
                // The first pass leaves Link with a box. GiveTreasure uses SetMinimum,
                // so stage the next starting level directly before loading both sides.
                s.Save.WriteField("wRingBoxLevel", (byte)level);
                s.Save.WriteField("wShortSecretIndex", 0);
                FailIf(s.Inventory.HasTreasure(TreasureId.RingBox) != (level != 0), $"Wrong starting box state for level {level}.");
                Enter(west, true);
                Secret(true);
                Text(accepted);
                Text(level == 0 ? newBox : upgrade);
                Text(level == 0 ? boxText : upgradeText);
                if (level != 0)
                    FailIf(s.Memory.ReadField("wTextNumberSubstitution") != rom.ReadNativeByte(number) ||
                        s.Memory.ReadField("wTextNumberSubstitution", 1) != rom.ReadNativeByte(number + 1),
                        $"Ruul level {level} upgrade text capacity differs.");
                Text(returnCode, no);
                Text(returnCode, yes);
                Text(goodbye);
                Step(settle);
                FailIf(!s.Save.HasGlobalFlag(done) || s.Save.ReadField("wShortSecretIndex") != ruulReturn ||
                    s.Inventory.RingBoxLevel != (level <= 1 ? 2 : 3) || s.DisabledObjects != 0,
                    $"Ruul level {level} ended with box {s.Inventory.RingBoxLevel}, secret ${s.Save.ReadField("wShortSecretIndex"):x2}, " +
                    $"done={s.Save.HasGlobalFlag(done)}, input ${s.DisabledObjects:x2}.");
                Enter(west, true);
                Step(talk: true);
                Text(returnCode, yes);
                Text(goodbye);
                Step(settle);
            }
        }
        finally { root.Free(); }
    }
}
