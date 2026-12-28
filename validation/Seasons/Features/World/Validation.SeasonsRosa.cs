namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsStarOreRom()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            s.Inventory.GiveTreasure(TreasureId.Shovel, 1);
            s.Inventory.EquipB(TreasureId.Shovel);
            foreach (byte seed in new byte[] { 0, 2, 3, 1 })
            {
                s.LoadRoom(0x66, 0, group: 1);
                s.Link.WarpTo(new(72, 72));
                var state = s.Random.CaptureState() with { Rng1 = seed, Rng2 = 0 };
                s.Random.RestoreState(state);
                var native = new DialogueRom(s.Save);
                native[0xcc49] = 1;
                native[0xcc4c] = 0x66;
                native[0xff94] = seed;
                native[0xff95] = 0;
                native.AddNpc(2, 0x31, 2, 0, 0);
                native.InitializeNpcInteractions();
                app.Step(1, Vector2.Zero);
                var controller = s.Entities.EntityAdapters<StarOreSearch>().Single();
                FailIf(!controller.Npc.IsLogicOnly || controller.Npc.Visible ||
                    controller.Npc.CurrentAnimationCounter != native[0xd260] ||
                    controller.Npc.CurrentAnimationParameter != native[0xd261] ||
                    controller.Npc.NativeDrawFlags != native[0xd25a],
                    "Star Ore search owns an invisible native slot with no animation or graphics initialization.");
                int target = controller.ReadByte(0x70), tile = controller.ReadByte(0x71);
                FailIf(target != native[0xd270] || tile != native[0xd271] ||
                    s.Random.CaptureState().Rng1 != native[0xff94] || s.Random.CaptureState().Rng2 != native[0xff95],
                    $"Star Ore seed {seed}: selected ${target:x2}:${tile:x2}, ROM ${native[0xd270]:x2}:${native[0xd271]:x2}, RNG {s.Random.Calls-state.Calls} calls.");
                app.Step(4, Vector2.Zero);
                var buried = s.Entities.Entities<GroundTreasurePickup>();
                FailIf(buried.Count != (target == 0x66 ? 1 : 0), $"Star Ore ${target:x2}: wrong treasure count {buried.Count}.");
                if (target == 0x76)
                {
                    WalkSouthFromOreSearch(s, app);
                    var pickup = s.Entities.Entities<GroundTreasurePickup>().Single();
                    FailIf(s.Entities.EntityAdapters<StarOreSearch>().Single() != controller ||
                        pickup.Visible || pickup.Position != PackedPosition(tile),
                        $"The original beach search must bury Star Ore at $1:76 tile ${tile:x2} across the scroll.");
                }
            }

            CollectBeachOre(s, app);
            s.LoadRoom(0x66, 0, group: 1);
            app.Step(4, Vector2.Zero);
            FailIf(s.Entities.EntityAdapters<StarOreSearch>().Any() || s.Entities.Entities<GroundTreasurePickup>().Any(),
                "The beach search restarted after the Star Ore was collected.");
        }
        finally { root.Free(); }
    }

    private static void CollectBeachOre(SeasonsGameplaySession s, ApplicationValidationFixture app)
    {
        var ore = s.Entities.Entities<GroundTreasurePickup>().Single();
        FailIf(ore.Visible || ore.Position != PackedPosition(0x56), "Star Ore must start buried at $1:66 tile $56.");
        // parentItemCode_shovel adds (+6,+4) while facing right.
        s.Link.WarpTo(ore.Position + new Vector2(-12, -4));
        s.Link.Face(Vector2I.Right);
        app.Step(1, Vector2.Zero, ["item"], ["item"]);
        app.Step(50, Vector2.Zero);
        FailIf(!ore.Visible, $"Shovel did not uncover Star Ore at $56. Link {s.Link.Position}, shovel {s.Entities.Shovel?.ChildPosition}, ore {ore.Position}, tile ${s.Room.GetMetatile(PackedPosition(0x56)):x2}, state {ore.State}.");
        s.Link.WarpTo(ore.Position);
        app.Step(6, Vector2.Zero);
        FailIf(!s.Inventory.HasTreasure(0x45) || s.Dialogue.SourceTextId != 0x40 ||
            s.Save.HasGlobalFlag(0x0e), "Star Ore must grant TX_0040 before the global flag is latched on room change.");
        s.Dialogue.Close();
        app.Step(6, Vector2.Zero);
        WalkSouthFromOreSearch(s, app);
        FailIf(!s.Save.HasGlobalFlag(0x0e) || s.Memory.ReadField("wcc84") != 0,
            "Star Ore pickup was not latched after leaving $1:66.");
    }

    private static void WalkSouthFromOreSearch(SeasonsGameplaySession s, ApplicationValidationFixture app)
    {
        s.Link.WarpTo(new(104, 120));
        for (int i = 0; i < 30 && !s.Transitions.IsTransitioning; i++) app.Step(1, Vector2.Down);
        app.Step(140, Vector2.Zero);
        FailIf(s.RoomId != 0x76 || s.Transitions.IsTransitioning,
            $"Expected the beach scroll to $1:76, got room ${s.RoomId:x2}, Link {s.Link.Position}.");
    }

    private static void ChooseRosaOption(SeasonsGameplaySession s, ApplicationValidationFixture app, int option)
    {
        for (int i = 0; i < 900 && !s.Dialogue.ChoiceCursorVisible; i++)
        {
            string[] press = i % 2 == 0 ? ["attack"] : [];
            app.Step(1, Vector2.Zero, press, press);
        }
        FailIf(!s.Dialogue.ChoiceCursorVisible, $"TX_{s.Dialogue.SourceTextId:x4} never offered a choice.");
        app.Step(1, Vector2.Zero);
        if (option != 0) app.Step(1, Vector2.Right, ["move_right"], ["move_right"]);
        FailIf(s.Dialogue.SelectedChoice != option, "Choice cursor moved to the wrong option.");
        app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsMarketStateZeroRom()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var data = new SeasonsTalkNpcDatabase();
            const int slot = 15, page = 0xdf40;
            foreach (byte essences in new byte[] { 3, 7 })
            {
                s.Save.WriteField("wEssencesObtained", essences);
                var native = new DialogueRom(s.Save);
                const int shelf = 0x0d;
                native.AddNpc(slot, 0x81, shelf, 104, 72);
                var source = new NativeObjectInstruction(0, 0, 2, false, 0,
                    0x81, shelf, 72, 104, 0, 0, 0, 0, "subrosianShop.s");
                var actor = new SubrosianMarketItem(s, data, source, s.Room);
                try
                {
                    actor.BindNativeInteractionSlot(slot);
                    FailIf(actor.ReadByte(0x42) != native[page + 2] || actor.Npc.Visible ||
                        actor.ReadByte(0x44) != native[page + 4],
                        "The placed shelf subtype must survive allocation until its first update.");
                    native.InitializeNpcInteractions();
                    actor.UpdateFrame(new(s.Link, 0, false), []);
                    FailIf(actor.ReadByte(0x42) != native[page + 2] ||
                        actor.ReadByte(0x44) != native[page + 4] ||
                        actor.Npc.NativeDrawFlags != native[page + 0x1a] ||
                        actor.Npc.CurrentAnimationCounter != native[page + 0x20] ||
                        actor.ReadByte(0x77) != native[page + 0x37] ||
                        actor.ReadByte(0x78) != native[page + 0x38] ||
                        actor.ReadByte(0x79) != native[page + 0x39],
                        $"Market shelf state-zero stock for essence mask {essences:x2}: ROM subtype {native[page + 2]:x2}, clone {actor.ReadByte(0x42):x2}.");
                }
                finally { actor.ReleaseNativeInteractionSlot(); actor.Npc.Free(); }
            }
        }
        finally { root.Free(); }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsRosaMarketRom()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            foreach (var (hasOre, choice) in new[] { (false, 0), (true, 1), (true, 0) })
            {
                if (hasOre && !s.Inventory.HasTreasure(0x45)) s.Inventory.GiveTreasure(0x45, 0);
                EnterSeasonsNpcRoom(s, 1, 0xa0);
                var native = new DialogueRom(s.Save);
                native[0xcc49] = 3;
                native[0xcc4c] = 0xa0;
                native.AddNpc(1, 0x81, 0, 40, 40);
                native[0xd00b] = 40;
                native[0xd00d] = 54;
                native.InitializeNpcInteractions();
                s.Link.WarpTo(new(54, 40));
                s.Link.Face(Vector2I.Left);
                app.Step(5, Vector2.Zero);
                var stock = s.Entities.EntityAdapters<SubrosianMarketItem>().ToArray();
                int[] shelves = stock.Select(actor => actor.ReadByte(0x42)).ToArray();
                int shieldShelf = s.Inventory.HasTreasure(TreasureId.Shield) ? 0x0b : 0x0a;
                FailIf(!shelves.SequenceEqual([0, 4, shieldShelf, 0x0c, 0x0e]) ||
                    stock.Any(actor => actor.Script is not { HasState: true }),
                    $"Unexpected market stock or missing script, saw {string.Join(',', shelves)}.");
                var item = stock.Single(actor => actor.ReadByte(0x42) == 0);
                native[0xd171] = 1;
                for (int i = 0; i < 12 && !native.Active; i++) native.InitializeNpcInteractions();
                app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
                app.Step(5, Vector2.Zero);
                FailIf(!s.Dialogue.IsOpen || s.Dialogue.SourceTextId != 0x2b00 || native.Word(0xcba2) != 0x2f00 ||
                    native[0xd17b] != item.ReadByte(0x7b),
                    $"Ribbon offer: text {s.Dialogue.SourceTextId:x4}, ROM {native.Word(0xcba2):x4}, Link {s.Link.Position}, state {item.ReadByte(0x44)}, eligibility {item.ReadByte(0x7b)}/{native[0xd17b]}.");
                ChooseRosaOption(s, app, choice);
                native[0xcba5] = (byte)choice;
                native[0xcba0] = 0x80;
                for (int i = 0; i < 32; i++)
                {
                    native.InitializeNpcInteractions();
                    if (native[0xcba0] == 1 && native.Word(0xcba2) == 0x2f00) native[0xcba0] = 0;
                    if (native.Active && native.Word(0xcba2) != 0x2f00) break;
                }
                app.Step(32, Vector2.Zero);
                bool accepted = hasOre && choice == 0;
                FailIf(s.Save.ReadField("wBoughtSubrosianShopItems") != native[0xc642] ||
                    s.Inventory.HasTreasure(0x45) != ((native[0xc69a] & 0x20) != 0) ||
                    s.Inventory.HasTreasure(0x46) != ((native[0xc69a] & 0x40) != 0) ||
                    s.Inventory.HasTreasure(0x46) != accepted ||
                    (choice == 0 && (!s.Dialogue.IsOpen || s.Dialogue.SourceTextId != native.Word(0xcba2) - 0x400)) ||
                    (choice == 1 && s.Dialogue.IsOpen),
                    $"Ribbon trade ore={hasOre}, choice={choice}: bought {s.Save.ReadField("wBoughtSubrosianShopItems")}/{native[0xc642]}, text {s.Dialogue.SourceTextId:x4}/{native.Word(0xcba2):x4}, state {item.ReadByte(0x44)}/{native[0xd144]}, treasures {s.Save.ReadWramByte(0xc69a):x2}/{native[0xc69a]:x2}.");
                if (accepted)
                {
                    FailIf(!s.Link.IsHoldingItemTwoHands || s.Memory.ReadWramByte(0xd030) != 0x0f,
                        "The original shop requests shared Link state04 and its two-handed native animation.");
                    FailIf(item.ReadByte(0x46) != native[0xd146] || item.ReadByte(0x47) != native[0xd147],
                        "Ribbon purchase retains the two original physical slot counters during its receipt textbox.");
                }
                s.Dialogue.Close();
                app.Step(8, Vector2.Zero);
                FailIf(s.DisabledObjects != 0 || s.Link.IsHoldingItemTwoHands || s.Memory.ReadField("wMenuDisabled") != 0,
                    "Closing the market dialogue must restore control.");
            }
            EnterSeasonsNpcRoom(s, 1, 0xa0);
            app.Step(4, Vector2.Zero);
            var upgrade = s.Entities.EntityAdapters<SubrosianMarketItem>().Single(item => item.ReadByte(0x42) == 1);
            // the replacement shelf charges both packed-BCD bombs and ore.
            s.Inventory.GiveTreasure(TreasureId.OreChunks, 0x0b);
            s.Inventory.GiveTreasure(TreasureId.Bombs, 0x10);
            int capacity = s.Inventory.MaxBombs;
            s.Link.WarpTo(new(54, 40));
            s.Link.Face(Vector2I.Left);
            app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
            app.Step(5, Vector2.Zero);
            FailIf(s.Dialogue.SourceTextId != 0x2b02 || !s.Dialogue.CurrentMessage.Contains("50 Ore Chunks", StringComparison.Ordinal),
                $"The Bomb upgrade must quote 50 Ore Chunks in TX_2b02, saw '{s.Dialogue.CurrentMessage}'.");
            ChooseRosaOption(s, app, 0);
            app.Step(32, Vector2.Zero);
            FailIf(s.Dialogue.SourceTextId != 0x2b0d, "The upgrade must first ask Link to hold the bomb.");
            s.Dialogue.Close();
            // The fuse begins in the shop's state3/substate0 dispatch. Link
            // consumes the state04 request and initializes his pose on later visits.
            for (int i = 0; i < 32 && upgrade.ReadByte(0x45) != 2; i++) app.Step(1, Vector2.Zero);
            FailIf(upgrade.ReadByte(0x45) != 2 || upgrade.ReadByte(0x46) != 0x80 || upgrade.ReadByte(0x47) != 4 ||
                s.Inventory.OreChunks != 0 || s.Inventory.Bombs != 0,
                "The shop must take 50 Ore Chunks and 10 Bombs when it starts the fuse.");
            app.Step(2, Vector2.Zero);
            FailIf(!s.Link.IsHoldingItemTwoHands || s.Memory.ReadWramByte(0xd030) != 0x0f,
                "Link must initialize the shared get-item state during the fuse.");
            app.Step(125, Vector2.Zero);
            FailIf(upgrade.ReadByte(0x46) != 1 || upgrade.ReadByte(0x47) != 1 ||
                upgrade.Npc.Record.SpriteName != "spr_common_items", "Bomb fuse ended before update 128.");
            app.Step(1, Vector2.Zero);
            FailIf(upgrade.ReadByte(0x46) != 0 || upgrade.ReadByte(0x47) != 0x1e ||
                upgrade.Npc.Record is not { SpriteName: "spr_common_sprites", TileBase: 0x0c, Palette: 2 } ||
                upgrade.Npc.CurrentAnimationOpaquePixels == 0, "Bomb upgrade must show the explosion on fuse update 128.");
            app.Step(180, Vector2.Zero);
            FailIf(s.Dialogue.SourceTextId != 0x2b0e || s.Inventory.OreChunks != 0 ||
                s.Inventory.MaxBombs != capacity + 0x20 || s.Inventory.Bombs != s.Inventory.MaxBombs ||
                s.DisabledObjects != 0,
                $"Bomb upgrade: TX_{s.Dialogue.SourceTextId:x4}, {s.Inventory.OreChunks} ore, {s.Inventory.Bombs:x2}/{s.Inventory.MaxBombs:x2} bombs.");
            s.Dialogue.Close();
            app.Step(8, Vector2.Zero);
            FailIf(s.Link.IsHoldingItemTwoHands, "Shared Link state04 must release after the upgrade's last textbox.");
            CheckMarketRestocking(s, app);
        }
        finally { root.Free(); }
    }

    private static void CheckMarketRestocking(SeasonsGameplaySession s, ApplicationValidationFixture app)
    {
        const int membersCard = 0x0d, oreChunks = 0x0e, fiveOre = 0x03;
        s.Save.WriteField("wEssencesObtained", 0x03);
        Reenter("before third Essence", oreChunks);
        s.Save.WriteField("wEssencesObtained", 0x07);
        Reenter("after third Essence", membersCard);

        s.Inventory.GiveTreasure(TreasureId.OreChunks, fiveOre);
        s.Link.WarpTo(new(54, 104));
        s.Link.Face(Vector2I.Left);
        app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
        app.Step(5, Vector2.Zero);
        FailIf(s.Dialogue.SourceTextId != 0x2b10, $"Expected Member's Card offer, got TX_{s.Dialogue.SourceTextId:x4}.");
        ChooseRosaOption(s, app, 0);
        app.Step(32, Vector2.Zero);
        FailIf(!s.Inventory.HasTreasure(SeasonsTreasureId.MembersCard) || s.Inventory.OreChunks != 0,
            "The Member's Card purchase must spend five Ore Chunks and grant the card.");
        s.Dialogue.Close();
        app.Step(8, Vector2.Zero);
        Reenter("after Member's Card purchase", oreChunks);

        void Reenter(string phase, int lastShelf)
        {
            // group1Mapa0ObjectData supplies the initial sub-IDs. Let the native
            // shop interactions select replacements from the pre-entry save.
            int[] shelves = [0, 4, 0x0a, 0x0c, membersCard];
            var native = new DialogueRom(s.Save);
            native[0xcc49] = 3;
            native[0xcc4c] = 0xa0;
            for (int i = 0; i < shelves.Length; i++)
                native.AddNpc(i + 1, 0x81, shelves[i], 40, 40 + 16 * i);
            native.InitializeNpcInteractions();
            int[] expected = Enumerable.Range(1, shelves.Length).Select(slot => (int)native[0xd042 + slot * 0x100]).ToArray();
            EnterMarketDoorway(s, app);
            int[] actual = s.Entities.EntityAdapters<SubrosianMarketItem>().Select(item => item.ReadByte(0x42)).ToArray();
            FailIf(expected[^1] != lastShelf || !actual.SequenceEqual(expected),
                $"Market {phase}: stock [{string.Join(',', actual)}], ROM [{string.Join(',', expected)}].");
        }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsRosaDateRom()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            var disk = root.FileSlotSnapshot(0, OracleGame.Seasons);
            foreach (var (ribbon, choice) in new[] { (false, 0), (true, 1), (true, 0) })
            {
                if (ribbon && !s.Inventory.HasTreasure(0x46)) BuyBeachRibbon(root, s, app);
                EnterSeasonsNpcRoom(s, 1, 0x77);
                var native = new DialogueRom(s.Save);
                native[0xcc49] = 1;
                native[0xcc4c] = 0x77;
                native.AddNpc(1, 0x31, 0, 72, 72);
                native[0xd00b] = 86;
                native[0xd00d] = 72;
                s.Link.WarpTo(new(72, 86));
                s.Link.Face(Vector2I.Up);
                for (int i = 0; i < 8; i++) native.InitializeNpcInteractions();
                app.Step(8, Vector2.Zero);
                var rosa = s.Entities.EntityAdapters<RosaDate>().Single();
                FailIf(rosa.ReadByte(0x70) != native[0xd170] || rosa.ReadByte(0x73) != native[0xd173],
                    "Rosa's beach useTextID or textID+1 differs from the ROM.");
                native[0xd171] = 1;
                for (int i = 0; i < 8 && !native.Active; i++) native.InitializeNpcInteractions();
                app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
                app.Step(5, Vector2.Zero);
                FailIf(!s.Dialogue.IsOpen || s.Dialogue.SourceTextId != native.Word(0xcba2) - 0x400 ||
                    s.Dialogue.SourceTextId != (ribbon ? 0x2901 : 0x2900),
                    $"Rosa ribbon={ribbon}: text {s.Dialogue.SourceTextId:x4}/{native.Word(0xcba2):x4}, Link {s.Link.Position}, button {rosa.Npc.ScriptButtonSensitive}.");
                if (!ribbon) { s.Dialogue.Close(); continue; }
                ChooseRosaOption(s, app, choice);
                native[0xcba0] = 0;
                native[0xcba5] = (byte)choice;
                foreach (int text in choice == 1 ? new[] { 0x2902 } : new[] { 0x2903, 0x2904 })
                {
                    for (int i = 0; i < 120 && !native.Active; i++) native.InitializeNpcInteractions();
                    for (int i = 0; i < 120 && (!s.Dialogue.IsOpen || s.Dialogue.SourceTextId != text); i++) app.Step(1, Vector2.Zero);
                    FailIf(!s.Dialogue.IsOpen || s.Dialogue.SourceTextId != text || native.Word(0xcba2) != text + 0x400 ||
                        s.Inventory.HasTreasure(0x46) != ((native[0xc69a] & 0x40) != 0),
                        $"Rosa expected TX_{text:x4}, saw {s.Dialogue.SourceTextId:x4}/{native.Word(0xcba2):x4}.");
                    s.Dialogue.Close();
                    native[0xcba0] = 0;
                }
                if (choice == 0)
                {
                    // The running script changes subtype and state in the same slot.
                    // State zero is not a new allocation and still owns live graphics.
                    for (int i = 0; i < 8 && native[0xd142] != 1; i++) native.InitializeNpcInteractions();
                    for (int i = 0; i < 8 && rosa.ReadByte(0x42) != 1; i++) app.Step(1, Vector2.Zero);
                    int slot = rosa.Npc.NativeState!.Page & 15;
                    var captured = TasObjectSlots.Capture(s.Engine!, s.Link, true).Slots["interaction"][slot];
                    FailIf(native[0xd142] != 1 || native[0xd144] != 0 || rosa.ReadByte(0x42) != 1 || rosa.ReadByte(0x44) != 0 ||
                        !Equals(captured.fields["visible_flags"], (int)native[0xd15a]) ||
                        !Equals(captured.fields["anim_counter"], (int)native[0xd160]),
                        $"In-place native subtype change: native state/subtype {native[0xd144]}/{native[0xd142]}, clone {rosa.ReadByte(0x44)}/{rosa.ReadByte(0x42)}; visible ${native[0xd15a]:x2}/{captured.fields["visible_flags"]}, animation {native[0xd160]}/{captured.fields["anim_counter"]}.");
                }
                for (int i = 0; i < 8; i++) native.InitializeNpcInteractions();
                app.Step(8, Vector2.Zero);
                FailIf(s.Save.HasGlobalFlag(0x0b) != (choice == 0) || s.Save.HasGlobalFlag(0x0c) != (choice == 0) ||
                    s.Save.ReadWramByte(0xc6cb) != native[0xc6cb] || rosa.ReadByte(0x42) != native[0xd142] ||
                    s.DisabledObjects != 0, "Rosa date flags, slot transfer or input handoff differ from the ROM.");
            }
            var follower = s.Entities.EntityAdapters<RosaDate>().Single();
            var walk = new DialogueRom(s.Save);
            const int activeMusic = 0xcc51, roomMusic = 0xcc62;
            void CompareMusic(byte expected, string phase)
            {
                FailIf(walk[activeMusic] != expected || walk[roomMusic] != 0x28 ||
                    s.Sound.NativeActiveMusic != walk[activeMusic] || s.Sound.NativeRoomMusic != walk[roomMusic],
                    $"Rosa {phase}: active ${s.Sound.NativeActiveMusic:x2}/${walk[activeMusic]:x2}, " +
                    $"room ${s.Sound.NativeRoomMusic:x2}/${walk[roomMusic]:x2}.");
            }
            walk[0xcc49] = 1;
            walk[0xcc4c] = 0x77;
            walk[0xd00b] = (byte)s.Link.Position.Y;
            walk[0xd00d] = (byte)s.Link.Position.X;
            walk.AddNpc(1, 0x31, 1, 72, 72);
            walk.InitializeNpcInteractions();
            void CompareRosaPath(string phase, Vector2I scrollDirection = default)
            {
                if (scrollDirection != Vector2I.Zero) walk.UpdateLinkFollower(s.Link, scrollDirection);
                var expected = walk.UpdateLinkFollower(s.Link);
                int index = s.Memory.ReadField("wLinkPathIndex");
                FailIf(follower.Npc.Position != expected.Position || index != expected.Index ||
                    (scrollDirection == Vector2I.Zero && follower.ReadByte(0x48) != walk[0xd148]),
                    $"Rosa {phase}: path {index}/{expected.Index}, position {follower.Npc.Position}/{expected.Position}.");
            }
            for (int i = 0; i < 32; i++)
            {
                if (i == 10) s.Link.Face(Vector2I.Right);
                var input = i is 10 or 11 ? Vector2.Zero : Vector2.Up;
                app.Step(1, input);
                // Link's coordinates are inputs to the native post-object path walk.
                walk[0xd00b] = (byte)s.Link.Position.Y;
                walk[0xd00d] = (byte)s.Link.Position.X;
                walk.InitializeNpcInteractions();
                CompareRosaPath($"step {i}");
                FailIf(follower.ReadByte(0x70) != walk[0xd170] || follower.ReadByte(0x71) != walk[0xd171],
                    $"Rosa update {i}: native previous Y/X scratch {walk[0xd170]:x2}/{walk[0xd171]:x2}, clone {follower.ReadByte(0x70):x2}/{follower.ReadByte(0x71):x2}.");
            }
            void WalkThroughDoor(Vector2 direction, int group, int room)
            {
                for (int i = 0; i < 120 && !s.Transitions.IsTransitioning; i++) app.Step(1, direction);
                app.Step(240, Vector2.Zero);
                FailIf(s.RoomId != room || s.Rooms.ActiveGroup != group || s.Transitions.IsTransitioning,
                    $"Rosa route expected ${group}:${room:x2}, got ${s.Rooms.ActiveGroup}:${s.RoomId:x2} Link {s.Link.Position}, text {s.Dialogue.SourceTextId:x4}.");
            }
            void WalkUpTo(int group, int room) => WalkThroughDoor(Vector2.Up, group, room);
            CheckRosaFooting(s, follower, shoreline: true);
            for (int i = 0; i < 120 && !s.Transitions.ScrollActive; i++)
            {
                app.Step(1, Vector2.Up);
                CompareRosaPath($"scroll admission {i}");
            }
            FailIf(!s.Transitions.ScrollActive, "Rosa never reached the north beach scroll.");
            for (int i = 0; i < 120 && s.Transitions.ScrollActive; i++)
            {
                app.Step(1, Vector2.Zero);
                if (s.Transitions.ScrollActive) CompareRosaPath($"active scroll {i}");
            }
            FailIf(s.Transitions.ScrollActive || s.Rooms.ActiveGroup != 1 || s.RoomId != 0x67,
                "Rosa did not finish scrolling into $1:67.");
            CompareRosaPath("scroll reset", Vector2I.Up);
            app.Step(1, Vector2.Up);
            CompareRosaPath("first update after scroll");
            walk.EnterSeasonsMusicRoom(1, 0x67);
            walk.InitializeNpcInteractions(); // Clear Rosa's $73 latch north of the beach.
            app.Step(240, Vector2.Zero);
            CheckRosaFooting(s, follower, shoreline: false);
            CompareMusic(0x27, "$1:67 date");
            FailIf(s.Entities.EntityAdapters<RosaDate>().Single() != follower || !s.Save.HasGlobalFlag(0x0b),
                "The follower must survive scrolling into $1:67.");
            for (int i = 0; i < 80 && !s.Transitions.IsTransitioning; i++) app.Step(1, Vector2.Down);
            for (int i = 0; i < 300 && !s.Dialogue.IsOpen; i++) app.Step(1, Vector2.Zero);
            FailIf(s.RoomId != 0x77 || s.Dialogue.SourceTextId != 0x291a || s.Save.HasGlobalFlag(0x0b) ||
                !s.Save.HasGlobalFlag(0x0c) || s.Memory.ReadField("wFollowingLinkObject") != 0,
                $"Rosa farewell: room ${s.RoomId:x2}, text {s.Dialogue.SourceTextId:x4}, state {follower.ReadByte(0x44)}/{follower.ReadByte(0x45)}, position {follower.Npc.Position}.");
            // Stage the follower at the beach entrance. State 2 owns the farewell and music restore.
            walk.EnterSeasonsMusicRoom(1, 0x77);
            walk[0xd14b] = 8;
            walk[0xd14d] = 0x58;
            for (int i = 0; i < 120 && !walk.Active; i++) walk.InitializeNpcInteractions();
            FailIf(!walk.Active || walk.Word(0xcba2) != 0x291a + 0x400, "Rosa's ROM farewell did not reach TX_291a.");
            FailIf(follower.ReadByte(0x70) != walk[0xd170] || follower.ReadByte(0x73) != walk[0xd173],
                "Rosa's farewell must restore useTextID and textID+1 after following Link.");
            CompareMusic(0x27, "$1:77 farewell");
            walk[0xcba0] = 0;
            for (int i = 0; i < 120 && walk[0xd142] != 0; i++) walk.InitializeNpcInteractions();
            s.Dialogue.Close();
            app.Step(120, Vector2.Zero);
            CompareMusic(0x28, "$1:77 after farewell");
            FailIf(s.Entities.EntityAdapters<RosaDate>().Single() != follower || follower.ReadByte(0x42) != 0 ||
                s.DisabledObjects != 0 || walk[0xd142] != 0,
                "Rosa must resume her beach script with both music bytes restored to $28.");
            s.Link.WarpTo(follower.Npc.Position + Vector2.Down * 14);
            s.Link.Face(Vector2I.Up);
            app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
            app.Step(5, Vector2.Zero);
            FailIf(s.Dialogue.SourceTextId != 0x2905, "A repeat date must not require another Ribbon.");
            ChooseRosaOption(s, app, 0);
            app.Step(16, Vector2.Zero);
            FailIf(s.Dialogue.SourceTextId != 0x2906, "Rosa did not accept the second date.");
            s.Dialogue.Close();
            app.Step(10, Vector2.Zero);
            FailIf(!s.Save.HasGlobalFlag(0x0b) || follower.ReadByte(0x42) != 1, "The second date did not restore following.");
            // stage the intervening walk across Subrosia. Keep the date and season inventory live.
            s.DebugTravel(1, 0x12);
            s.Link.WarpTo(PackedPosition(0x68));
            app.Step(4, Vector2.Zero);
            WalkUpTo(5, 0xc6);
            FailIf(!s.Save.HasRoomFlag(1, 0x12, 0x40), "Rosa must unlock the $1:12 entrance.");
            s.DebugTravel(1, 0x35);
            s.Link.WarpTo(PackedPosition(0x56));
            app.Step(4, Vector2.Zero);
            WalkUpTo(4, 0xf9);
            FailIf(!s.Save.HasRoomFlag(1, 0x35, 0x40) || s.Save.HasRoomFlag(4, 0xf9, 4) ||
                s.Room.GetMetatile(PackedPosition(0xa4)) != 0x72 || !s.Entities.EntityAdapters<RosaDate>().Any(),
                "The right cave entrance must leave the west exit locked and bring Rosa inside.");
            s.Link.WarpTo(PackedPosition(0x94));
            app.Step(4, Vector2.Zero);
            WalkThroughDoor(Vector2.Down, 1, 0x35);
            FailIf(!s.Save.HasRoomFlag(4, 0xf9, 4) || s.Room.GetMetatile(PackedPosition(0x43)) != 0xe8 ||
                s.Room.GetMetatile(PackedPosition(0x46)) != 0xe8 || !s.Save.HasGlobalFlag(0x0b),
                "Opening the west exit must open the left cave mouth without relocking the right one or ending the date.");
            s.Link.WarpTo(PackedPosition(0x53));
            WalkUpTo(4, 0xf9);
            FailIf(s.Room.GetMetatile(PackedPosition(0xa4)) != 0xa0 || s.Room.IsSolid(PackedPosition(0xa4)),
                "Re-entering the cave must retain the unlocked exit.");
            s.Inventory.GiveTreasure(TreasureId.RodOfSeasons, 7);
            s.Inventory.GiveTreasure(TreasureId.RodOfSeasons, 3);
            s.DebugTravel(1, 0x08);
            s.Link.WarpTo(new(56, 104));
            app.Step(4, Vector2.Zero);
            WalkUpTo(5, 0xf6);
            FailIf(!s.Save.HasRoomFlag(1, 8, 0x40) || !s.Save.HasGlobalFlag(0x0b) ||
                !s.Entities.EntityAdapters<RosaDate>().Any(), "Rosa must open the Summer Tower and follow Link through its door.");
            // The native full-room initializer restores Rosa before parsing the
            // Summer Spirit controller. Both use the same physical allocation pool.
            var allocation = new LinkCollisionRom(bankedStack: true, game: OracleGame.Seasons);
            for (int address = 0xc5b0; address < 0xcb00; address++) allocation[address] = s.Save.ReadWramByte(address);
            allocation[0xcc49] = 5; allocation[0xcc4c] = 0xf8;
            allocation.Call(0x5f86, bank: 0x10); // updateRosaDateStatus
            s.DebugTravel(5, 0xf8);
            int rosaSlot = s.Entities.InteractionSlot(s.Entities.EntityAdapters<RosaDate>().Single().Npc);
            int controllerSlot = s.Entities.InteractionSlot(s.Entities.EntityAdapters<SeasonsTempleScriptRoomEntity>().Single().Npc);
            FailIf(rosaSlot != 2 || allocation[0xd241] != 0x31 || allocation[0xd242] != 1 || controllerSlot != 3,
                $"Rosa's restored physical slot must precede the placed temple controller; got {rosaSlot}/{controllerSlot}.");
            s.Link.WarpTo(new(112, 112));
            app.Step(2, Vector2.Zero);
            for (int i = 0; i < 80 && s.DisabledObjects == 0; i++) app.Step(1, Vector2.Up);
            for (int i = 0; i < 1600 && (!s.Save.HasRoomFlag(5, 0xf8, 0x40) || s.DisabledObjects != 0 || s.Dialogue.IsOpen); i++)
            {
                if (s.Dialogue.IsOpen) s.Dialogue.Close();
                app.Step(1, Vector2.Zero);
            }
            FailIf((s.Inventory.ObtainedSeasons & 2) == 0 || !s.Save.HasGlobalFlag(0x0b), "The Summer Spirit must grant Summer during the date.");
            s.DebugTravel(1, 0x57);
            s.Link.WarpTo(PackedPosition(0x32));
            app.Step(8, Vector2.Zero);
            WalkUpTo(0, 0xb0);
            FailIf(s.Save.HasGlobalFlag(0x0b) || !s.Save.HasGlobalFlag(0x0c) ||
                s.Entities.EntityAdapters<RosaDate>().Any(), "The portal must end the date and preserve Rosa's trade.");
            s.Save.SetRoomFlag(0, 0x81, 0x80);
            s.LoadRoom(0x70, 0);
            s.Inventory.EquipA(TreasureId.RodOfSeasons);
            s.Link.WarpTo(new(88, 8));
            for (int i = 0; i < 90 && s.Memory.ReadField("wActiveTileType") != 8; i++) app.Step(1, Vector2.Down);
            app.Step(24, Vector2.Zero);
            app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
            app.Step(140, Vector2.Zero);
            FailIf(s.Room.TilesetStateModifier != 1, $"Rod failed on $0:70 stump at {s.Link.Position}, season {s.Room.TilesetStateModifier}, powers {s.Inventory.ObtainedSeasons:x2}, tile {s.Memory.ReadField("wActiveTileType")}, mask {s.DisabledObjects:x2}.");
            WalkUpTo(0, 0x60);
            WalkUpTo(4, 0x4b);
            FailIf(s.Dialogue.SourceTextId != 0x0203, $"Expected Poison Moth's Lair title, got {s.Dialogue.SourceTextId:x4}.");
            FailIf(!root.FileSlotSnapshot(0, OracleGame.Seasons).SequenceEqual(disk), "Rosa must wait for an explicit save.");
        }
        finally { root.Free(); }
    }

    private static void CheckRosaFooting(SeasonsGameplaySession s, RosaDate follower, bool shoreline)
    {
        // stage the same foot position on both sides of the actual scroll.
        // bank0._drawObjectTerrainEffects samples packed $65 at (X, Y+5).
        const byte x = 88, y = 100;
        var rom = new FrontendRom(OracleGame.Seasons);
        rom[0xcc49] = 1;
        rom[0xcc4b] = rom[0xcc4c] = (byte)s.RoomId;
        rom[0xcd00] = 1;
        rom.Call(0x381a, 0); // loadTilesetData
        rom.Call(0x3894, 0); // loadRoomLayout
        rom[0xd14b] = y;
        rom[0xd14d] = x;
        rom[0xff8c] = y + 16;
        rom[0xff8d] = x + 8;
        rom[0xc4ba] = 0x17; // wPuddleAnimationPointer = puddleAnimationFrame0
        rom[0xc4bb] = 0x40;
        rom[0xff9d] = 0; // hOamTail
        // HL = Interaction.visible, B = camera Y, E = ground height.
        byte[] caller = [0x21, 0x5a, 0xd1, 0x06, 0, 0x1e, 0, 0xcd, 0xd2, 0x0e, 0xc9];
        for (int i = 0; i < caller.Length; i++) rom[0xc100 + i] = caller[i];
        rom.Call(0xc100, 0x13);

        var npc = follower.Npc;
        var position = npc.Position;
        npc.Position = new(x, y);
        var effect = npc.CurrentTerrainEffect?.Kind;
        npc.Position = position;
        FailIf(!npc.Visible || rom[0xcf65] != (shoreline ? 0xfb : 0x0f) ||
            rom[0xff9d] != (shoreline ? 8 : 0) || effect != (shoreline ? LinkTerrainEffectKind.Puddle : (LinkTerrainEffectKind?)null),
            $"Rosa $1:{s.RoomId:x2} tile $65: ROM tile ${rom[0xcf65]:x2}, OAM bytes {rom[0xff9d]}, port effect {effect?.ToString() ?? "none"}.");
    }

    private static void BuyBeachRibbon(FrontendValidationRoot root, SeasonsGameplaySession s, ApplicationValidationFixture app)
    {
        s.Save.SetRoomFlag(0, 0x81, 0x80);
        s.Inventory.GiveTreasure(TreasureId.Shovel, 1);
        s.Inventory.EquipB(TreasureId.Shovel);
        s.DebugTravel(0, 0xb0);
        s.Link.WarpTo(PackedPosition(0x37));
        app.Step(8, Vector2.Zero);
        WalkThroughPortal(root, false, Vector2.Left, 1, 0x07, 0x57, PackedPosition(0x22));
        // stage the walk from the portal to the search controller, preserving all quest flags.
        s.LoadRoom(0x66, 0, group: 1);
        s.Random.RestoreState(s.Random.CaptureState() with { Rng1 = 1, Rng2 = 0 });
        s.Link.WarpTo(new(72, 72));
        app.Step(5, Vector2.Zero);
        CollectBeachOre(s, app);
        EnterMarketDoorway(s, app);
        s.Link.WarpTo(new(54, 40));
        s.Link.Face(Vector2I.Left);
        app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
        app.Step(5, Vector2.Zero);
        ChooseRosaOption(s, app, 0);
        app.Step(32, Vector2.Zero);
        FailIf(!s.Inventory.HasTreasure(0x46) || s.Inventory.HasTreasure(0x45) || s.Dialogue.SourceTextId != 0x41,
            "The market must trade the dug-up Star Ore for a Ribbon.");
        s.Dialogue.Close();
        app.Step(8, Vector2.Zero);
    }

    private static void EnterMarketDoorway(SeasonsGameplaySession s, ApplicationValidationFixture app)
    {
        s.DebugTravel(1, 0x45);
        s.Link.WarpTo(PackedPosition(0x52));
        for (int i = 0; i < 50 && !s.Transitions.IsTransitioning; i++) app.Step(1, Vector2.Up);
        app.Step(240, Vector2.Zero);
        FailIf(s.Rooms.ActiveGroup != 3 || s.RoomId != 0xa0,
            $"Market doorway from $1:45 led to ${s.Rooms.ActiveGroup}:${s.RoomId:x2} at {s.Link.Position}.");
    }
}
