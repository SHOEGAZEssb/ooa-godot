using System.Threading.Tasks;

namespace Oracles;

public sealed partial class ValidationRoot
{
    private readonly record struct OldManCave(byte Room, byte SubId, byte Exterior, byte Stairs,
        Vector2 Approach, int RupeeChange);

    [Godot.IgnoreMember]
    private void ValidateSeasonsOldManPlacementRom() => WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
    {
        const int id = 0x99, slot = 2, page = 0xd200, enabled = 0x40, x = 0x4d, y = 0x4b, wait = 0x46;
        const int attack = 1, up = 0x40, approach = 40, settle = 8, timeout = 320;
        const int wallet = 0xc6a5, selector = 0xcbe5, displayed = 0xcbe6, rupeeCue = 0x61;
        const int textActive = 0xcba0, textIndex = 0xcba2, textOffset = 0x400, offer = 0x1f03;
        var s = root._seasonsGameplay!;
        var app = new ApplicationValidationFixture(root);
        var sounds = s.Sound.AttachPlayRequestAudit();
        var (graphics, tileBase) = LoadSeasonsNpcGraphics(id);
        s.Inventory.EquipA(0);
        // bank $11 uses opcode $01 in the cave and $02 at the other $99:$00 root.
        foreach (var (group, room, stream, flags) in new (byte, byte, int, int)[]
            { (5, 0x01, 0x6cae, 0xca01), (1, 0x9a, 0x6cdf, 0xc89a) })
        {
            string context = $"Seasons ${group}:${room:x2} $99:$00 batched={batched}";
            s.Inventory.AddRupees(-s.Inventory.Rupees);
            s.Save.SetRoomFlag(group, room, OracleSaveData.RoomFlag40, false);
            s.LoadRoom(room, 0, group: group);
            s.StatusBar.SynchronizeRupees();
            Vector2 start = new(0x80, 0x58);
            FailIf(s.Collision.Collides(start), $"{context} blocked approach at {start}.");
            s.Link.WarpTo(start);
            s.Link.Face(Vector2I.Up);
            var rom = new BraceletRom(s.Room, start, ObjectDirection.Up, s.Inventory.ActiveRing, game: OracleGame.Seasons);
            rom.LoadSave(s.Save);
            rom.SetNativeByte(0xcc49, group);
            rom.SetNativeByte(0xcc4c, room);
            rom.SetNativeByte(0xcd00, 1);
            rom.SetNativeByte(selector, wallet & 0xff);
            rom.InitializeWalkingAnimation();
            rom.ParseObjectAddress(stream);
            var actor = CaveOldMan(s);
            FailIf(s.Entities.InteractionSlots.Resolve(slot) != actor || rom[page + 0x41] != id ||
                actor.ReadByte(x) != rom[page + x] || actor.ReadByte(y) != rom[page + y],
                $"{context} slot or initial placement differs from the ROM.");
            s.Sound.ClearPlayRequestAudit();
            int tick = 0;
            void Step(int count = 1, int keys = 0)
            {
                string[] buttons = keys == attack ? ["attack"] : [];
                app.Step(count, keys == up ? Vector2.Up : Vector2.Zero, buttons, buttons, batched, () =>
                {
                    rom.UpdateLinkItems(++tick, keys, interactions: true, statusBar: true);
                    void Compare(string field, int actual, int expected) =>
                        FailIf(actual != expected, $"{context} update {tick} {field} ${actual:x}/ROM ${expected:x}.");
                    foreach (int offset in new[] { 0x42, 0x44, wait, x, y, 0x66, 0x67, 0x70, 0x73 })
                        Compare($"+${offset:x2}", actor.ReadByte(offset), rom[page + offset]);
                    Compare("Link Y", (int)(s.Link.PrecisePosition.Y * 256), rom.Word(0xd00a));
                    Compare("mask", s.DisabledObjects, rom.ReadNativeByte(0xcca4));
                    Compare("flags", s.Save.GetRoomFlags(group, room), rom.ReadNativeByte(flags));
                    Compare("dialogue", s.Dialogue.IsOpen ? s.Dialogue.SourceTextId ?? -1 : 0,
                        rom.ReadNativeByte(textActive) != 0 ? rom.Word(textIndex) - textOffset : 0);
                    Compare("rupee cues", sounds.Requests.Count(cue => cue == rupeeCue), rom.Sounds.Count(cue => cue == rupeeCue));
                    for (int i = 0; i < 2; i++)
                    {
                        Compare("wallet", s.Save.ReadWramByte(wallet + i), rom.ReadNativeByte(wallet + i));
                        Compare("HUD", s.Memory.ReadField("wDisplayedRupees", i), rom.ReadNativeByte(displayed + i));
                    }
                    var frames = SomariaPrivate<List<NpcCharacterAnimationFrame>>(actor.Npc, "CurrentAnimation");
                    var pose = frames[actor.Npc.CurrentAnimationFrame];
                    CompareSeasonsInteractionPixels(rom, graphics, pose.Texture, pose.Offset, page + enabled, context, tileBase);
                });
            }
            Step(settle);
            Step(approach, up);
            Step(keys: attack);
            for (int i = 0; i < settle && !s.Dialogue.IsOpen; i++) Step();
            FailIf(!s.Dialogue.IsOpen || s.Dialogue.SourceTextId != offer, $"{context} expected TX_1f03 at {s.Link.Position}.");
            s.Dialogue.Close();
            rom.SetNativeByte(textActive, 0);
            for (int i = 0; i < timeout && actor.Script!.InputDisabled; i++) Step();
            Step();
            FailIf(s.Inventory.Rupees != 300 || !s.Save.HasRoomFlag(group, room, OracleSaveData.RoomFlag40) ||
                actor.Script!.InputDisabled, $"{context} expected 300 rupees, flag $40 and control release.");
        }
    });

    private async Task ValidateSeasonsOldManPaymentRom(int first, int count)
    {
        // warpSources.s, warpDestinations.s and scriptHelper.s:oldMan_rupeeValues.
        OldManCave[] caves =
        [
            new(0x01, 0x00, 0x28, 0x52, Vector2.Down, 300),
            new(0x02, 0x01, 0x66, 0x55, Vector2.Up, 200),
            new(0x04, 0x03, 0xd2, 0x12, Vector2.Up, 300),
            new(0x05, 0x04, 0xf9, 0x62, Vector2.Down, 100),
            new(0x06, 0x05, 0x02, 0x18, Vector2.Up, -200),
            new(0x07, 0x06, 0x8f, 0x32, Vector2.Up, -50),
            new(0x08, 0x07, 0xa4, 0x56, Vector2.Right, -100)
        ];
        int cases = 0;
        foreach (var cave in caves.Skip(first).Take(count))
        foreach (int wallet in cave.RupeeChange > 0 ? new[] { 0, 245, 950, 999 } : new[] { 0, 1, -cave.RupeeChange, 245 })
        foreach (bool batched in new[] { false, true })
        {
            var root = StartSeasonsAfterImpa(batched);
            try { await CheckOldManPayment(root, batched, cave, wallet); }
            finally { root.Free(); }
            cases++;
        }
        VerifyValidationMatrixCases(nameof(ValidateSeasonsOldManPaymentRom), first, count, caves.Length, cases, count * 8);
    }

    private async Task CheckOldManPayment(FrontendValidationRoot root, bool batched, OldManCave cave, int wallet)
    {
        var s = root._seasonsGameplay!;
        var app = new ApplicationValidationFixture(root);
        var disk = root.FileSlotSnapshot(0, OracleGame.Seasons);
        var (room, subId, exterior, stairs, approach, change) = cave;
        bool gift = change > 0, completes = gift || wallet > 0;
        const int demand = 0x1f00, paid = 0x1f01, broke = 0x1f02, offer = 0x1f03, claimed = 0x1f07;
        int repeat = gift ? claimed : paid;
        const int walletAddress = 0xc6a5, displayed = 0xcbe6, group5Flags = 0xca00, paymentResult = 0x7f;
        int flags = group5Flags + room;
        string context = $"Seasons $5:{room:x2} INTERAC $99:${subId:x2}, wallet {wallet}, batched={batched}";
        Vector2 entrance = PackedPosition(stairs);
        // $0:$28 only has the cave tree in its winter layout.
        const int mountain = 0x28, winter = 3;
        if (exterior == mountain) s.Memory.SetField("wRoomStateModifier", winter);
        s.Save.SetRoomFlag(0, exterior, OracleSaveData.RoomFlag80, !gift);
        s.DebugTravel(0, exterior);
        s.Link.WarpTo(entrance - approach * OracleRoomData.MetatileSize);
        if (gift)
        {
            FailIf(s.Room.GetPackedStorageMetatile(stairs) != 0xcb, $"{context}: missing burnable tree at ${stairs:x2}.");
            s.Inventory.GiveTreasure(TreasureId.SeedSatchel, 1);
            s.Inventory.GiveTreasure(TreasureId.EmberSeeds, 8);
            s.Inventory.SelectSatchelSeeds(0);
            s.Inventory.EquipA(TreasureId.SeedSatchel);
            s.Inventory.EquipB(0);
            s.Link.Face((Vector2I)approach);
            app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
            // The satchel child must land and finish burning before the tile breaks.
            for (int i = 0; i < 120 && s.Entities.Entities<EmberSeedEffect>().Count != 0; i++)
                app.Step(1, Vector2.Zero);
            FailIf(!s.Save.HasRoomFlag(0, exterior, OracleSaveData.RoomFlag80),
                $"{context}: expected stairs at ${stairs:x2} and flag $80 after the Ember Seed, got tile ${s.Room.GetPackedStorageMetatile(stairs):x2}, " +
                $"seeds ${s.Inventory.EmberSeeds:x2}, Link {s.Link.Position}.");
        }
        s.Inventory.AddRupees(wallet - s.Inventory.Rupees);
        s.StatusBar.SynchronizeRupees();
        s.Save.SetTextSpeed(4);
        s.Dialogue.MessageSpeed = 4;

        void Enter()
        {
            // room flag $80 restores the uncovered stairs. Walk in from adjacent floor.
            FailIf(s.Collision.Collides(s.Link.Position) || s.Room.GetPackedStorageMetatile(stairs) != 0xe7,
                $"{context}: expected open approach and stairs at $0:{exterior:x2}/${stairs:x2}, Link={s.Link.Position}, tile=${s.Room.GetPackedStorageMetatile(stairs):x2}.");
            for (int i = 0; i < 32 && !s.Transitions.IsTransitioning; i++) app.Step(1, approach);
            app.Step(160, Vector2.Zero, batched: batched);
            FailIf(s.Rooms.ActiveGroup != 5 || s.RoomId != room || s.Link.Position != new Vector2(184, 120),
                $"{context}: $0:{exterior:x2}/${stairs:x2} must lead to $5:{room:x2}/$7b, got {s.Rooms.ActiveGroup}:{s.RoomId:x2} {s.Link.Position}.");
            FailIf(s.Entities.RoomEnemyCount != 0 ||
                s.Entities.Entities<ItemDropProducer>().SingleOrDefault()?.Position != new Vector2(136, 120),
                $"{context}: missing uncounted ENEMY $59:$05 at ($88,$78).");
            ApproachCaveOldMan(s, app, batched);
        }

        Enter();
        var actor = CaveOldMan(s);
        var rom = new DialogueRom(s.Save);
        rom[0xcc49] = 5; rom[0xcc4c] = room;
        rom[0xd00b] = (byte)s.Link.Position.Y;
        rom[0xd00d] = (byte)s.Link.Position.X;
        rom[0xcbe5] = 0xa5; // loadCommonGraphics selects wNumRupees.
        rom[displayed] = rom[walletAddress];
        rom[displayed + 1] = rom[walletAddress + 1];
        rom.AddNpc(1, 0x99, subId, 0, 0);
        for (int i = 0; i < 8; i++) rom.InitializeNpcInteractions();
        FailIf(!actor.Npc.Visible || actor.Npc.Position != new Vector2(rom[0xd14d], rom[0xd14b]) ||
            actor.Npc.Record.SubId != rom[0xd142] || actor.ReadByte(0x70) != rom[0xd170] || actor.ReadByte(0x73) != rom[0xd173],
            $"{context}: placement or text page differs from ROM initialization.");

        int tick = 0;
        int? Step(bool press = false, bool talk = false)
        {
            string[] buttons = press ? ["attack"] : [];
            app.Step(1, Vector2.Zero, buttons, buttons);
            int? opened = rom.AdvanceTalkInteractions(press ? 1 : 0, talk);
            rom.UpdateStatusBar();
            tick++;
            FailIf(s.Dialogue.IsOpen != rom.Active || opened.HasValue && s.Dialogue.SourceTextId != opened ||
                s.DisabledObjects != rom[0xcca4],
                $"{context} +{tick}: text {s.Dialogue.IsOpen}/{rom.Active} {s.Dialogue.SourceTextId:x4}/{opened:x4}, mask ${s.DisabledObjects:x2}/${rom[0xcca4]:x2}.");
            FailIf(s.Save.ReadWramByte(walletAddress) != rom[walletAddress] || s.Save.ReadWramByte(walletAddress + 1) != rom[walletAddress + 1] ||
                s.Memory.ReadField("wDisplayedRupees") != rom[displayed] || s.Memory.ReadField("wDisplayedRupees", 1) != rom[displayed + 1],
                $"{context} +{tick}: wallet {s.Inventory.Rupees}/BCD${rom.Word(walletAddress):x4}, HUD {s.StatusBar.DisplayedRupees}/BCD${rom.Word(displayed):x4}.");
            const int total = 0xc627; // wTotalRupeesCollected includes the full award even at the wallet cap.
            FailIf(s.Save.ReadWramByte(total) != rom[total] || s.Save.ReadWramByte(total + 1) != rom[total + 1],
                $"{context} +{tick}: total collected {s.Inventory.TotalRupeesCollected}/BCD${rom.Word(total):x4}.");
            FailIf(actor.ReadByte(paymentResult) != rom[0xd17f] || s.Save.GetRoomFlags(5, room) != rom[flags],
                $"{context} +{tick}: var3f {actor.ReadByte(paymentResult)}/{rom[0xd17f]}, flags ${s.Save.GetRoomFlags(5, room):x2}/${rom[flags]:x2}.");
            return opened;
        }

        async Task Message(int text, bool talk)
        {
            int? opened = Step(talk, talk);
            for (int i = 0; i < 40 && !opened.HasValue; i++) opened = Step();
            FailIf(opened != text, $"{context}: expected TX_{text:x4}, got {opened:x4}.");
            for (int i = 0; i < 400 && s.Dialogue.IsOpen; i++)
            {
                Step(i % 4 == 2);
                if (!batched && wallet == 0 && s.Dialogue.IsPageComplete)
                    await CaptureSeasonsOpeningScreen($"old-man-5-{room:x2}-{text:x4}", root.GetViewport());
            }
            FailIf(s.Dialogue.IsOpen, $"{context}: TX_{text:x4} did not close.");
        }

        await Message(gift ? offer : demand, true);
        if (!completes) await Message(broke, false);
        // allow one HUD update per rupee plus the script wait and flag/input handoff.
        const int paymentWait = 8, handoffUpdates = 2;
        for (int i = 0; i < Math.Abs(change) + paymentWait + handoffUpdates && actor.Script!.InputDisabled; i++) Step();
        int balance = Math.Clamp(wallet + change, 0, 999);
        FailIf(actor.Script!.InputDisabled || s.Inventory.Rupees != balance ||
            s.Save.HasRoomFlag(5, room, OracleSaveData.RoomFlag40) != completes,
            $"{context}: expected balance {balance}, flag $40 on completion and restored input.");
        Step();
        await Message(repeat, true);
        Step();
        ExitCave(s, app, batched);
        FailIf(s.Rooms.ActiveGroup != 0 || s.RoomId != exterior || s.Link.Position != entrance,
            $"{context}: exit must return to $0:{exterior:x2}/${stairs:x2}, got {s.Rooms.ActiveGroup}:{s.RoomId:x2} {s.Link.Position}.");
        app.Step(OracleRoomData.MetatileSize, -approach, batched: batched);
        Enter();
        app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
        app.Step(4, Vector2.Zero, batched: batched);
        FailIf(!s.Dialogue.IsOpen || s.Dialogue.SourceTextId != (completes ? repeat : demand) ||
            s.Inventory.Rupees != balance || !root.FileSlotSnapshot(0, OracleGame.Seasons).SequenceEqual(disk),
            $"{context}: re-entry must retry only an unpaid fee and leave the file slot unchanged.");
    }

    private static NativeNpcRoomEntity CaveOldMan(SeasonsGameplaySession session) =>
        session.Entities.EntityAdapters<NativeNpcRoomEntity>().Single(actor => !actor.Finished && actor.Npc.Record.Id == 0x99);

    private static void ApproachCaveOldMan(SeasonsGameplaySession session, ApplicationValidationFixture app, bool batched)
    {
        var actor = CaveOldMan(session);
        app.Step(48, Vector2.Up, batched: batched);
        int updates = 0;
        while (session.Link.Position.X > 128 && updates++ < 90) app.Step(1, Vector2.Left);
        while (actor.FindTalkTarget(session.Link) is null && updates++ < 150) app.Step(1, Vector2.Up);
        FailIf(actor.FindTalkTarget(session.Link) is null || actor.Npc.BlocksLinkCenter(session.Link.PrecisePosition),
            $"$5:{session.RoomId:x2} old man must be reachable outside his hitbox: Link={session.Link.Position}.");
    }

    private static void ExitCave(SeasonsGameplaySession session, ApplicationValidationFixture app, bool batched)
    {
        app.Step(48, Vector2.Down, batched: batched);
        int updates = 0;
        while (!session.Transitions.IsTransitioning && session.Link.Position.X < 184 && updates++ < 90) app.Step(1, Vector2.Right);
        while (!session.Transitions.IsTransitioning && updates++ < 180) app.Step(1, Vector2.Down);
        FailIf(!session.Transitions.IsTransitioning, $"$5:{session.RoomId:x2} must initiate the return warp.");
        app.Step(160, Vector2.Zero, batched: batched);
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsOldManCave()
    {
        foreach (bool batched in new[] { false, true })
        {
            var root = StartSeasonsAfterImpa(batched);
            try
            {
                var session = root._seasonsGameplay!;
                var app = new ApplicationValidationFixture(root);
                byte[] disk = root.FileSlotSnapshot(0, OracleGame.Seasons);
                // the native cave is under a burnt tree; room flag $80 restores its stairs.
                session.Save.SetRoomFlag(0, 0x97, 0x80);
                session.Inventory.GiveTreasure(TreasureId.Sword, 1);
                session.Inventory.EquipA(ItemId.Sword);
                session.DebugTravel(0, 0x97);
                session.Link.WarpTo(new(72, 56));
                FailIf(session.Collision.Collides(session.Link.Position),
                    "The $0:97 cave approach must start on actual floor east of the bush below stairs $23.");
                CutBush(Vector2I.Left);
                app.Step(16, Vector2.Left, batched: batched);
                Enter();
                var oldMan = CaveOldMan(session);
                FailIf(oldMan.Npc.Position != new Vector2(128, 56) || oldMan.ReadByte(0x73) != 0x1f ||
                    !oldMan.Npc.Visible || session.Entities.RoomEnemyCount != 0 ||
                    session.Entities.Entities<ItemDropProducer>().Single().Position != new Vector2(136, 120),
                    $"$5:03 must initialize INTERAC$99:$02 at XY($80,$38), text page $1f and its uncounted ENEMY$59:$05 at XY($88,$78): NPC={oldMan.Npc.Position}, text=${oldMan.ReadByte(0x73):x2}, visible={oldMan.Npc.Visible}, enemies={session.Entities.RoomEnemyCount}, drop={session.Entities.Entities<ItemDropProducer>().Single().Position}.");
                ApproachCaveOldMan(session, app, batched); Talk(0x1f03);
                int beforeCancellation = session.Inventory.Rupees;
                session.DebugTravel(0, 0x97);
                FailIf(session.Dialogue.IsOpen || oldMan.Script!.InputDisabled || session.DisabledObjects != 0 ||
                    session.Inventory.Rupees != beforeCancellation || session.Save.HasRoomFlag(5, 3, 0x40),
                    "Replacing the cave during TX_1f03 must cancel input/dialogue without granting money or completing the gift.");
                session.Link.WarpTo(new(72, 56)); CutBush(Vector2I.Left);
                app.Step(16, Vector2.Left, batched: batched);
                Enter(); oldMan = CaveOldMan(session);
                ApproachCaveOldMan(session, app, batched);
                Talk(0x1f03);
                int wallet = session.Inventory.Rupees;
                Vector2 talkingPosition = session.Link.PrecisePosition;
                app.Step(4, Vector2.Right, batched: batched);
                FailIf(session.Link.PrecisePosition != talkingPosition || session.Inventory.Rupees != wallet ||
                    session.Save.HasRoomFlag(5, 3, 0x40),
                    "The gift must wait for TX_1f03 to close while dialogue holds Link and leaves room flag $40 clear.");
                session.Dialogue.Close();
                app.Step(1, Vector2.Zero);
                FailIf(session.Inventory.Rupees != wallet + 100 || !oldMan.Script!.InputDisabled ||
                    session.Save.HasRoomFlag(5, 3, 0x40),
                    "oldMan_giveRupees subid $02 must grant 100 once before wait 8 and the displayed-wallet gate.");
                app.Step(7, Vector2.Right, batched: batched);
                FailIf(session.Link.PrecisePosition != talkingPosition || session.Save.HasRoomFlag(5, 3, 0x40),
                    "The old man must retain input ownership and delay flag $40 through the reward wait.");
                int updates = 0;
                while (!session.Save.HasRoomFlag(5, 3, 0x40) && updates++ < 240)
                    app.Step(1, Vector2.Zero);
                FailIf(!session.Save.HasRoomFlag(5, 3, 0x40) || !oldMan.Script!.InputDisabled ||
                    session.StatusBar.DisplayedRupees != wallet + 100,
                    "The old man must commit room flag $40 after the displayed wallet catches up; orroomflag yields before enableinput.");
                app.Step(1, Vector2.Zero);
                FailIf(oldMan.Script.InputDisabled || session.DisabledObjects != 0,
                    "The update after orroomflag must execute enableinput and release Link.");
                Talk(0x1f07);
                session.Dialogue.Close(); app.Step(2, Vector2.Zero, batched: batched);
                FailIf(session.Inventory.Rupees != wallet + 100, "Repeat talk must not grant another 100 rupees.");
                Exit();
                Enter();
                ApproachCaveOldMan(session, app, batched); Talk(0x1f07);
                session.Dialogue.Close(); app.Step(2, Vector2.Zero, batched: batched);
                FailIf(session.Inventory.Rupees != wallet + 100 || !session.Save.HasRoomFlag(5, 3, 0x40),
                    "Re-entering $5:03 must retain the reward flag and select the completed dialogue.");
                FailIf(!root.FileSlotSnapshot(0, OracleGame.Seasons).SequenceEqual(disk),
                    "The cave visit must not write the file slot without an explicit save.");

                void Enter()
                {
                    int updates = 0;
                    while (!session.Transitions.IsTransitioning && updates++ < 120) app.Step(1, Vector2.Up);
                    FailIf(!session.Transitions.IsTransitioning, "$0:97's original doorway must initiate the cave warp.");
                    app.Step(160, Vector2.Zero, batched: batched);
                    // warpSources.s:group0WarpSources $97 -> group5WarpDestTable $8c.
                    FailIf(session.Rooms.ActiveGroup != 5 || session.RoomId != 3 || session.Transitions.IsTransitioning ||
                        session.Room.Width != 240 || session.Room.Height != 176 || session.Rooms.CurrentDungeonIndex != -1 ||
                        session.Link.Position != new Vector2I(184, 120),
                        $"Cave entry must resolve $5:03, packed destination $7b: group={session.Rooms.ActiveGroup}, room=${session.RoomId:x2}, XY={session.Link.Position}.");
                    app.Step(2, Vector2.Zero, batched: batched);
                }
                void Talk(int text)
                {
                    app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
                    for (int update = 0; update < 4 && !session.Dialogue.IsOpen; update++) app.Step(1, Vector2.Zero);
                    FailIf(!session.Dialogue.IsOpen || session.Dialogue.SourceTextId != text,
                        $"INTERAC$99:$02 must show TX_{text:x4}, got {session.Dialogue.SourceTextId:x4}.");
                }
                void CutBush(Vector2I direction)
                {
                    app.Step(2, Vector2.Zero, batched: batched);
                    session.Link.Face(direction);
                    app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
                    app.Step(24, Vector2.Zero, batched: batched);
                    FailIf(session.Room.GetPackedStorageMetatile(0x33) != 0x04,
                        $"The real sword caller must clear bush $c4 at $33 before approaching or leaving the cave stairs: tile=${session.Room.GetPackedStorageMetatile(0x33):x2}, Link={session.Link.Position}, mask=${session.DisabledObjects:x2}.");
                }
                void Exit()
                {
                    ExitCave(session, app, batched);
                    // group5WarpSources $03 -> group0WarpDestTable $6b ($97/$23).
                    FailIf(session.Rooms.ActiveGroup != 0 || session.RoomId != 0x97 || session.Transitions.IsTransitioning ||
                        session.Link.Position != new Vector2I(56, 40),
                        "The cave exit must return to $0:97 XY($38,$28).");
                    CutBush(Vector2I.Down);
                    app.Step(16, Vector2.Down, batched: batched);
                }
            }
            finally { root.Free(); }
        }
    }
}
