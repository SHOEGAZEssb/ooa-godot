namespace Oracles;

public sealed partial class ValidationRoot
{
    private static bool ShopFrameHasPixels(ShopItem item)
    {
        if (item.CurrentFrame is not { } frame) return false;
        using Image image = frame.Texture.GetImage();
        return image.GetUsedRect().HasArea();
    }

    private static int ShopDigitColorCount(ShopItem item)
    {
        using Image image = item.PriceDigits[0].GetImage();
        byte[] pixels = image.GetData();
        var colors = new HashSet<uint>();
        for (int offset = 0; offset < pixels.Length; offset += 4)
            colors.Add(BitConverter.ToUInt32(pixels, offset));
        return colors.Count;
    }

    [Godot.IgnoreMember]
    private void ValidateShopStockGraphicsRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, root =>
            {
                var session = root._gameplaySession!;
                var world = session.Entities;
                var memory = session.Rooms.RuntimeState;
                var save = session.Rooms.SaveData;
                var inventory = root._inventory;
                bool ages = game == OracleGame.Ages;
                foreach (int variant in Enumerable.Range(0, ages ? 5 : 4))
                {
                    bool equipped = variant != 0, flute = variant == 2, linked = variant == 3;
                    if (equipped)
                    {
                        inventory.GiveTreasure(TreasureId.Sword, 1);
                        inventory.GiveTreasure(TreasureId.Bombs, 1);
                    }
                    if (ages) save.SetGlobalFlag(new LynnaShopDatabase().GlobalCanBuyFlute, flute);
                    else save.WriteField("wEssencesObtained", flute ? (byte)2 : (byte)0);
                    save.SetLinkedGame(linked);
                    memory.SetField("wIsLinkedGame", linked ? (byte)1 : (byte)0);
                    save.WriteField("wBoughtShopItems2", 0);
                    bool advance = ages && variant == 4;
                    int group = ages && !advance ? 2 : 3;
                    int room = advance ? 0xfe : ages ? 0x5e : 0xa6;
                    session.DebugRooms.Load(group, room);
                    var stock = world.EntityAdapters<IRoomEntity>()
                        .Where(actor => actor.PresentationNode is ShopItem).ToArray();
                    FailIf(stock.Length != 3, $"{game}/{variant}: native shop placement count differs.");
                    var keeper = world.EntityAdapters<IRoomEntity>().Single(actor =>
                        actor.PresentationNode is NpcCharacter { Record.Id: InteractionId.Shopkeeper });
                    foreach (var other in world.EntityAdapters<IRoomEntity>().Except(stock.Append(keeper)).ToArray())
                        world.RetireEntity(other);
                    world.ObjectGraphics.ClearResidentHeaders();
                    int headers = memory.FieldAddress("wLoadedObjectGfx");
                    memory.SetWramByte(headers - 2, 0);
                    var native = new DialogueRom(save);
                    // Relative NPC draw priority reads real Link coordinates.
                    // Give the bounded object pass the same starting pose.
                    native[0xd00b] = (byte)root._scene.Player.NativeObjectPriorityY;
                    native[0xd00d] = (byte)root._scene.Player.Position.X;
                    native[memory.FieldAddress("wActiveGroup")] = (byte)group;
                    native[memory.FieldAddress("wActiveRoom")] = (byte)room;
                    native[memory.FieldAddress("wInShop")] = 2;
                    native[memory.FieldAddress("wIsLinkedGame")] = linked ? (byte)1 : (byte)0;
                    var placements = ages
                        ? new LynnaShopDatabase(advance: advance).Placements.Select(p => (p.SubId, p.X, p.Y)).ToArray()
                        : new[] { (1, 128, 40), (3, 104, 40), (4, 80, 40) };
                    for (int i = 0; i < placements.Length; i++)
                    {
                        var (id, x, y) = placements[i];
                        native.AddNpc(i + 1, InteractionId.ShopItem, id, x, y);
                    }
                    var keeperNpc = keeper.PresentationNode as NpcCharacter ??
                        throw new InvalidOperationException("Missing native shopkeeper presentation.");
                    native.AddNpc(placements.Length + 1, InteractionId.Shopkeeper, keeperNpc.Record.SubId,
                        (int)keeperNpc.Position.X, (int)keeperNpc.Position.Y);
                    // Pending header selection must be a pure predicate, even
                    // when the flute or Bombchu bits will change on state zero.
                    byte flags = save.ReadField("wBoughtShopItems2");
                    foreach (var actor in stock.Cast<INativeObjectGraphicsInitialization>())
                        _ = actor.PendingGraphicsHeader;
                    FailIf(save.ReadField("wBoughtShopItems2") != flags,
                        $"{game}/{variant}: querying a pending header mutated save memory.");
                    // Same LCD-off object phase in the real room and bounded ROM.
                    // Deletion can terminate the native interaction pass early.
                    for (int visit = 0; visit < 4; visit++)
                    {
                        native.InitializeNpcInteractions();
                        world.UpdateNativeInteractionPass(root._scene.Player, world.FrameCounter, lcdDisabled: true);
                        for (int offset = -2; offset < 16; offset++)
                        {
                            if (offset == -1) continue;
                            int address = headers + offset;
                            FailIf(memory.ReadWramByte(address) != native[address],
                                $"{game}/{variant}/{visit}: native stock graphics byte ${address:x4} " +
                                $"clone ${memory.ReadWramByte(address):x2}, ROM ${native[address]:x2}.");
                        }
                        var live = world.EntityAdapters<IRoomEntity>().ToHashSet();
                        for (int i = 0; i < stock.Length; i++)
                        {
                            int address = 0xd140 + i * 0x100;
                            bool occupied = native[address] != 0;
                            if (occupied && live.Contains(stock[i]))
                            {
                                int index = world.InteractionSlots.RequireIndex(stock[i]);
                                var physical = TasObjectSlots.CaptureSlot(session, root._scene.Player, true, "interaction", index);
                                foreach (var (field, offset) in new (string, int)[] { ("enabled",0), ("id",1), ("subid",2) })
                                    FailIf(!physical.fields.TryGetValue(field,out var value) || Convert.ToInt32(value) != native[address+offset],
                                        $"{game}/{variant}/{visit}: actual shop stock {field} differs.");
                                if (game == OracleGame.Ages && native[address+4] != 0)
                                    foreach(var (field,offset) in new (string,int)[] { ("visible_flags",0x1a),("oam_flags",0x1c) })
                                        FailIf(!physical.fields.TryGetValue(field,out var value) || Convert.ToInt32(value) != native[address+offset],
                                            $"{game}/{variant}/{visit}: actual shop stock {field} differs.");
                            }
                            FailIf(live.Contains(stock[i]) != occupied ||
                                occupied && ((ShopItem)stock[i].PresentationNode!).Initialized != (native[address + 4] != 0),
                                $"{game}/{variant}/{visit}: native shop slot {i} must retire or initialize on the same visit.");
                        }
                        int keeperAt = 0xd040+(placements.Length+1)*256;
                        var actualKeeper = TasObjectSlots.CaptureSlot(session, root._scene.Player, true, "interaction", world.InteractionSlots.RequireIndex(keeper));
                        foreach (var (field, offset) in new (string, int)[] { ("enabled",0), ("id",1) })
                            FailIf(!actualKeeper.fields.TryGetValue(field,out var value) || Convert.ToInt32(value) != native[keeperAt+offset],
                                $"{game}/{variant}/{visit}: actual shopkeeper {field} differs.");
                        if (game == OracleGame.Ages && keeperNpc.Record.SubId is 0 or 2)
                        {
                            FailIf(!actualKeeper.fields.TryGetValue("subid", out var subtype) || Convert.ToInt32(subtype) != native[keeperAt+2],
                                $"Ages shopkeeper original subtype {subtype}/{native[keeperAt+2]}.");
                            if (native[keeperAt+4] != 0 && (native[keeperAt+0x1a] & 0x80) != 0)
                                foreach(var (field,offset) in new (string,int)[] { ("visible_flags",0x1a),("oam_flags",0x1c) })
                                    FailIf(!actualKeeper.fields.TryGetValue(field,out var value) || Convert.ToInt32(value) != native[keeperAt+offset],
                                        $"Ages shopkeeper {field} differs: {value}/{native[keeperAt+offset]}.");
                        }

                    }
                    var expected = Enumerable.Range(1, placements.Length)
                        .Select(i => 0xd040 + i * 0x100).Where(address => native[address] != 0)
                        .Select(address => ((int)native[address + 2], (int)native[address + 0x0d])).ToArray();
                    var actualItems = world.Entities<ShopItem>();
                    foreach (var item in actualItems)
                    {
                        FailIf(item.CurrentFrame is null || !ShopFrameHasPixels(item),
                            $"{game}/{variant}: actual stock has no rendered frame.");
                        AnimationFrameDefinition sourceFrame = OracleGraphicsCache.GetAnimationDefinition(item.Record.Animation).Frames[0];
                        var source = OracleGraphicsCache.LoadImage(item.AssetRoot + $"gfx/{item.Record.Sprite}.png");
                        var expectedFrame = OracleOamCompositor.ComposeUncached(
                            new(source, sourceFrame.EncodedOam, item.Record.TileBase, true, 0,
                                CompositionMode.Positioned), item.Record.Palette, null, null);
                        using Texture2D expectedTexture = expectedFrame.Texture;
                        using Image expectedPixels = expectedTexture.GetImage();
                        using Image actualPixels = item.CurrentFrame!.Value.Texture.GetImage();
                        FailIf(expectedFrame.Offset != item.CurrentFrame.Value.Offset ||
                            !expectedPixels.GetData().AsSpan().SequenceEqual(actualPixels.GetData()),
                            $"{game}/{variant}: shop stock does not draw the initial source frame.");
                    }
                    var actual = actualItems.Select(item => (item.Record.SubId, (int)item.Position.X)).ToArray();
                    FailIf(!expected.SequenceEqual(actual) || save.ReadField("wBoughtShopItems2") !=
                        native[memory.FieldAddress("wBoughtShopItems2")],
                        $"{game}/{variant}: graphics selection must follow the actual native stock and replacements.");
                }
            });
    }

    [Godot.IgnoreMember]
    private void ValidateShopPickupMovementRom()
    {
        InitializeCompletedIntroRoom(2, 0x5e, clearEntities: false);
        ComparePickup(this);
        var root = StartSeasonsAfterImpa(false);
        try
        {
            root._inventory.GiveTreasure(TreasureId.Sword, 1);
            EnterSeasonsNpcRoom(root._seasonsGameplay!, 3, 0xa6);
            ComparePickup(root);
        }
        finally { root.Free(); }

        void ComparePickup(GameRoot root)
        {
            var game = root._saveData.Game;
            bool ages = game == OracleGame.Ages;
            var app = new ApplicationValidationFixture(root);
            var memory = root._entities.RuntimeState;
            var link = root._scene.Player;
            app.Step(6, Vector2.Zero);
            var item = root._entities.Entities<ShopItem>().Single(i => i.Record.SubId == 1);
            foreach (string button in new[] { "attack", "item" })
            {
                link.SetScriptedPosition(item.ShelfPosition + Vector2.Down * 20);
                link.Face(Vector2I.Up);
                app.Step(1, Vector2.Zero);
                app.Step(5, Vector2.Up);
                FailIf(memory.ReadWramByte(0xd031) == 0x54 || !item.CanPickup(link, 7, 6, 6, 5),
                    $"{game} {button}: expected a non-standing walk frame in pickup range at {link.Position}.");
                // Stage the same Link cursor and a grabbable $47 slot at the
                // shelf. Both source routines run unmodified in both ROMs.
                var rom = new LinkCollisionRom(bankedStack: true, game: game);
                for (int offset = 0; offset < 0x40; offset++)
                    rom[0xd000 + offset] = memory.ReadWramByte(0xd000 + offset);
                rom.Word(0xd00a, (int)(link.PrecisePosition.Y * 256));
                rom.Word(0xd00c, (int)(link.PrecisePosition.X * 256));
                rom[0xd008] = (byte)OracleObjectMath.StrictCardinalDirectionIndex(link.FacingVector);
                rom[0xd026] = rom[0xd027] = 6;
                int buffer = ages ? 0xcc74 : 0xcc8e; // wGrabbableObjectBuffer
                rom[buffer] = 0x40;
                rom[buffer + 1] = 0xd2;
                rom[0xd240] = 1;
                rom[0xd241] = 0x47;
                rom[0xd244] = 1;
                rom[0xd24b] = (byte)item.ShelfPosition.Y;
                rom[0xd24d] = (byte)item.ShelfPosition.X;
                rom[0xd266] = rom[0xd267] = 7;
                rom[memory.FieldAddress("wGameKeysJustPressed")] = button == "attack" ? (byte)1 : (byte)2;
                rom.Call(ages ? 0x49da : 0x497f, bank: 6); // checkShopInput
                FailIf(rom[memory.FieldAddress("wLinkGrabState")] != 0x83 || rom[0xd244] != 2,
                    $"{game} {button}: native pickup did not claim the staged shop slot at Link {link.Position}, stock {item.ShelfPosition}; grab ${rom[memory.FieldAddress("wLinkGrabState")]:x2}, state ${rom[0xd244]:x2}.");
                rom.Call(ages ? 0x5ad0 : 0x59bf, angle: 0, speed: 0); // linkUpdateMovement, c=0 (standing)
                app.Step(1, Vector2.Zero, [button], [button]);
                FailIf(item.NativeGrabReservation != ((rom[0xd240] & 2) != 0),
                    $"{game} {button}: shop pickup reservation differs from original.");
                FailIf(!item.Held || !link.GrabStateActive,
                    $"{game} {button}: clone did not claim stock.");
                foreach (int address in new[] { 0xd020, 0xd021, 0xd030, 0xd031 })
                    FailIf(memory.ReadWramByte(address) != rom[address],
                        $"{game} {button}: pickup update animation ${address:x4} clone ${memory.ReadWramByte(address):x2} ROM ${rom[address]:x2}.");
                app.Step(1, Vector2.Zero);
                app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
                app.Step(1, Vector2.Zero);
                FailIf(item.Held, $"{game} {button}: could not reset the stock to its shelf.");
            }
        }
    }

    [Godot.IgnoreMember]
    private void ValidateAdvanceShopOfferRom()
    {
        InitializeCompletedIntroRoom(3, 0xfe, clearEntities: false);
        var app = new ApplicationValidationFixture(this);
        var link = _scene.Player;
        var memory = _entities.RuntimeState;
        _inventory.AddRupees(100 - _inventory.Rupees);
        _inventory.RefillHealth(); // nonzero keeper subid skips capacity, even at full health
        app.Step(6, Vector2.Zero);
        var item = _entities.Entities<ShopItem>().Single(i => i.Record.SubId == 0x0e);
        link.SetScriptedPosition(item.ShelfPosition + Vector2.Down * 16);
        link.Face(Vector2I.Up);
        app.Step(1, Vector2.Zero);
        app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
        app.Step(1, Vector2.Zero);
        FailIf(!item.Held, "Advance $47:$0e: could not lift Gasha stock.");
        link.SetScriptedPosition(new(68, 72));
        link.Face(Vector2I.Left);
        app.Step(1, Vector2.Zero);

        var rom = new DialogueRom(_saveData);
        rom[memory.FieldAddress("wActiveGroup")] = 3;
        rom[memory.FieldAddress("wActiveRoom")] = 0xfe;
        rom[memory.FieldAddress("wInShop")] = 2;
        rom[0xd00d] = 68;
        rom[0xd00b] = 72;
        rom[0xd008] = 3;
        rom.AddNpc(2, 0x47, 0x0e, (int)item.ShelfPosition.X, (int)item.ShelfPosition.Y);
        rom.AddNpc(5, 0x46, 2, 40, 72);
        rom.InitializeNpcInteractions();
        rom[0xd244] = 2;
        rom[0xd24d] = 68;
        rom[0xd24b] = 72;
        rom[0xd018] = 0x40;
        rom[0xd019] = 0xd2;
        rom[memory.FieldAddress("wLinkGrabState")] = 0x83;
        rom.InitializeNpcInteractions();

        // The native state2 loads the same product dispatch as ordinary stock
        // and sets the price/capacity inputs before showing the nonexitable choice.
        for (int tick = 0; tick < 8; tick++)
        {
            string[] keys = tick == 0 ? ["attack"] : [];
            app.Step(1, Vector2.Zero, keys, keys);
            int? opened = rom.AdvanceTalkInteractions(tick == 0 ? 1 : 0, tick == 0);
            FailIf(_dialogue.IsOpen != rom.Active ||
                memory.ReadField("wDisabledObjects") != rom[memory.FieldAddress("wDisabledObjects")],
                $"Advance offer update {tick}: clone box {_dialogue.IsOpen}, ROM {rom.Active}, native keeper state ${rom[0xd544]:x2}.");
            if (!rom.Active) continue;
            FailIf(opened != 0x0e1d || _dialogue.SourceTextId != 0x0e1d ||
                memory.ReadField("wShopHaveEnoughRupees") != 0 || rom[0xd578] != 0,
                "Advance Gasha offer must use TX_0e1d and native price/capacity predicates.");
            return;
        }
        throw new InvalidOperationException("Advance keeper never opened the original Gasha offer.");
    }

    [Godot.IgnoreMember]
    private void ValidateShopCheckoutRom()
    {
        InitializeCompletedIntroRoom(2, 0x5e, clearEntities: false);
        CompareShop(this);
        var root = StartSeasonsAfterImpa(false);
        try
        {
            root._inventory.GiveTreasure(TreasureId.Sword, 1);
            EnterSeasonsNpcRoom(root._seasonsGameplay!, 3, 0xa6);
            CompareShop(root);
        }
        finally { root.Free(); }

        void CompareShop(GameRoot root)
        {
            var save = root._saveData;
            bool ages = save.Game == OracleGame.Ages;
            var app = new ApplicationValidationFixture(root);
            var inventory = root._inventory;
            var link = root._scene.Player;
            var text = root._scene.Dialogue;
            var memory = root._entities.RuntimeState;
            save.SetTextSpeed(4);
            text.MessageSpeed = 4;
            app.Step(6, Vector2.Zero);
            // Include the overlap to exercise the script's price-before-capacity order.
            foreach (var (full, rupees) in new[] { (true, 20), (false, 0), (true, 0), (false, 20) })
            {
                bool purchase = !full && rupees != 0;
                if (purchase && !ages) continue;
                bool expectContinuation = full && rupees != 0;
                inventory.RefillHealth();
                if (!full) inventory.ApplyDamage(4);
                inventory.AddRupees(rupees - inventory.Rupees);
                var item = root._entities.Entities<ShopItem>().Single(i => i.Record.SubId == 1);
                var slotOwner = root._entities.EntityAdapters<IRoomEntity>()
                    .Single(entity => ReferenceEquals(entity.PresentationNode, item));
                link.SetScriptedPosition(item.ShelfPosition + Vector2.Down * 16);
                link.Face(Vector2I.Up);
                app.Step(1, Vector2.Zero);
                app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
                app.Step(1, Vector2.Zero);
                FailIf(!item.Held, $"{save.Game}: could not lift $47:$01.");
                int x = ages ? 108 : 68, y = ages ? 88 : 72;
                link.SetScriptedPosition(new(x, y));
                link.Face(ages ? Vector2I.Right : Vector2I.Left);
                app.Step(1, Vector2.Zero);
                var rom = new DialogueRom(save);
                if (purchase)
                    rom.InitializeGameplay(_currentRoom, _random.CaptureState(), x, y);
                rom[memory.FieldAddress("wActiveGroup")] = ages ? (byte)2 : (byte)3;
                rom[memory.FieldAddress("wActiveRoom")] = ages ? (byte)0x5e : (byte)0xa6;
                rom[memory.FieldAddress("wInShop")] = 2;
                rom[0xd00d] = (byte)x;
                rom[0xd00b] = (byte)y;
                rom[0xd008] = ages ? (byte)1 : (byte)3;
                // Stage the lifted $47 at the counter. The ROM owns the A-button
                // probe, keeper, item slot, script and textbox from here on.
                rom.AddNpc(2, 0x47, 1, 128, 40);
                rom.AddNpc(5, 0x46, 0, ages ? 136 : 40, y);
                rom.InitializeNpcInteractions();
                rom[0xd244] = 2;
                rom[0xd240] |= 2; // real checkShopInput reservation, verified by pickup fixture
                rom[0xd24d] = (byte)x;
                rom[0xd24b] = (byte)y;
                rom[0xd018] = 0x40;
                rom[0xd019] = 0xd2;
                rom[memory.FieldAddress("wLinkGrabState")] = 0x83;
                rom.InitializeNpcInteractions();
                int tick = 0;
                bool prompt = false, refusal = false, itemText = false;
                int disabled = memory.FieldAddress("wDisabledObjects");
                int grab = memory.FieldAddress("wLinkGrabState");
                int wallet = memory.FieldAddress("wNumRupees");
                int force = memory.FieldAddress("wLinkForceState");
                int previous = 0;
                void Step(bool press = false, bool talk = false)
                {
                    tick++;
                    string[] keys = press ? ["attack"] : [];
                    // Hold Down through dismissal to probe the first movable state01 update.
                    int held = (press ? 1 : 0) | (itemText ? 0x80 : 0);
                    app.Step(1, itemText ? Vector2.Down : Vector2.Zero, keys, keys);
                    var opened = purchase
                        ? rom.AdvanceGameplay(held & ~previous, held, itemText ? 16 : 0xff, tick)
                        : rom.AdvanceTalkInteractions(press ? 1 : 0, talk);
                    previous = held;
                    int active = text.IsOpen ? text.PrintingComplete ? 0x80 : 1 : 0;
                    string at = $"{save.Game} $46:$00 full={full}, rupees={rupees}, update {tick}";
                    if (opened == 0x0e02) prompt = true;
                    if (opened == 0x004c) itemText = true;
                    // TX_0e06 starts a fresh thread. TX_0e05 is selected by
                    // textOptionCode@state03 using command $08/$0f and wcbad.
                    bool continuation = rom[0xcba1] == 1 && rom.State == 4;
                    if (continuation || opened == 0x0e06)
                    {
                        refusal = true;
                        FailIf(continuation != expectContinuation || continuation && (rom[0xcbad] != 2 || rom.Word(0xcba2) != 0x1205),
                            $"{at}: unexpected native continuation TX_{rom.Word(0xcba2)-0x400:x4}.");
                    }
                    int expectedText = itemText ? 0x004c : refusal ? (expectContinuation ? 0x0e05 : 0x0e06) : 0x0e02;
                    bool carried = rom[grab] != 0;
                    bool onShelf = rom[0xd244] == 1;
                    if (rom[0xd240] != 0)
                        FailIf(item.NativeGrabReservation != ((rom[0xd240] & 2) != 0),
                            $"{at}: stock reservation differs from original.");
                    if (purchase)
                    {
                        int health = rom[AgesWramAddress.wLinkHealth];
                        Vector2 position = new(rom.Word(0xd00c) / 256f, rom.Word(0xd00a) / 256f);
                        bool slotOccupied = root._entities.InteractionSlots.IndexOf(slotOwner) >= 0;
                        FailIf(slotOccupied != (rom[0xd240] != 0),
                            $"{at}: bought stock slot occupancy clone {slotOccupied}, ROM ${rom[0xd240]:x2}.");
                        FailIf(inventory.HealthQuarters != health || item.Removed != (rom[0xd240] == 0) ||
                            memory.ReadField("wLinkForceState") != rom[force] ||
                            link.NativeNormalStateForInteraction != (rom[0xd004] == 1) ||
                            link.IsHoldingItemTwoHands != (rom[0xd004] == 4 && rom[0xd005] == 1) ||
                            link.PrecisePosition != position,
                            $"{at}: $47:$01 health {inventory.HealthQuarters}/{health}, removed {item.Removed}/{rom[0xd240] == 0}, " +
                            $"force {memory.ReadField("wLinkForceState")}/{rom[force]}, normal {link.NativeNormalStateForInteraction}, " +
                            $"two hands {link.IsHoldingItemTwoHands}, native state ${rom[0xd004]:x2}:${rom[0xd005]:x2}, XY {link.PrecisePosition}/{position}.");
                    }
                    // The last option cursor survives the return to standard text state $0f.
                    bool cursor = rom[0xcba1] == 1 && rom.State == 2 ||
                        purchase && !itemText && rom[0xcba1] == 0 && rom.State == 0x0f && rom.Active;
                    FailIf(active != rom[0xcba0] || rom.Active && text.SourceTextId != expectedText ||
                        cursor != (text.ChoiceCursorVisible && active == 1) ||
                        memory.ReadField("wDisabledObjects") != rom[disabled] || memory.ReadField("wMenuDisabled") != rom[0xcc02] ||
                        tick >= 2 && memory.ReadField("wcbad") != rom[0xcbad] ||
                        item.Held != carried || link.IsCarryingObject != carried ||
                        !item.Removed && ((item.Position == item.ShelfPosition) != onShelf || item.Position.X != rom[0xd24d]) ||
                        save.ReadWramByte(wallet) != rom[wallet] || save.ReadWramByte(wallet + 1) != rom[wallet + 1],
                        $"{at}: textbox ${active:x2}/${rom[0xcba0]:x2} TX_{text.SourceTextId:x4}/{expectedText:x4}, " +
                        $"cursor {text.ChoiceCursorVisible}/{rom[0xcba1]}:{rom.State}, lock ${memory.ReadField("wDisabledObjects"):x2}/${rom[disabled]:x2}, " +
                        $"wallet BCD ${save.ReadWramByte(wallet + 1):x2}{save.ReadWramByte(wallet):x2}/${rom.Word(wallet):x4}, " +
                        $"held {item.Held}/{carried}, XY {item.Position}, native X {rom[0xd24d]} state ${rom[0xd244]:x2}.");
                }
                Step(true, true);
                while (tick < 150 && !(rom[0xcba1] == 1 && rom.State == 2)) Step(tick % 4 == 0);
                FailIf(tick >= 150, $"{save.Game} no native shop cursor.");
                Step(true);
                if (purchase)
                {
                    while (tick < 220 && rom.Word(0xd00a) == y * 256)
                        Step(rom.State == 0x0f && tick % 4 == 0);
                    FailIf(!prompt || refusal || !itemText || rom.Active || rom[disabled] != 0 || rom[0xcc02] != 0 ||
                        !item.Removed || inventory.Rupees != rupees - 10 || inventory.HealthQuarters != inventory.MaxHealthQuarters ||
                        !link.NativeNormalStateForInteraction || link.PrecisePosition.Y <= y,
                        $"Ages $2:$5e $47:$01: expected TX_004c, 10 rupees spent, full health and movement by update {tick}.");
                    continue;
                }
                while (tick < 220 && (rom.Active || rom[0xd244] != 1))
                    Step(rom.State == 0x0f && tick % 4 == 0);
                Step();
                FailIf(!prompt || !refusal || rom.Active || rom[disabled] != 0 || rom[0xd244] != 1 ||
                    item.Position != item.ShelfPosition || inventory.Rupees != rupees,
                    $"{save.Game}: $47:$01 refusal did not complete without charging Link.");
            }
        }
    }
}
