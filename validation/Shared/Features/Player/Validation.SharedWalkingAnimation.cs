
namespace Oracles;

public sealed partial class ValidationRoot
{
    private static void CheckSharedWalkingAnimation(FrontendValidationRoot root, bool batched)
    {
        var rooms = root._gameplaySession!.Rooms;
        var entities = root._gameplaySession!.Entities;
        var player = root._scene.Player;
        var memory = rooms.RuntimeState;
        var game = rooms.SaveData.Game;
        var inventory = player.Inventory;
        int originalGroup = rooms.ActiveGroup, originalRoom = rooms.CurrentRoom.Id;
        var app = new ApplicationValidationFixture(root);
        var transitions = root._gameplaySession.Transitions;
        int? force = null, shield = null, walls = null, keys = null;
        bool vine = false;
        int turning = 0, visits = 0;
        try
        {
            if (game == OracleGame.Ages) root.LoadDebugRoom(0, 0x45);
            else root._seasonsGameplay!.DebugTravel(0, 0xb6);
            entities.Clear();
            inventory.SetScriptedEquippedItems(0, 0);
            var room = rooms.CurrentRoom;
            for (int y = 16; y < 112; y += 16)
            for (int x = 16; x < 144; x += 16)
                room.SetPositionTileAndCollision(new(x + 8, y + 8),
                    (byte)(game == OracleGame.Ages ? 0x3a : 0x04), (byte)(x == 96 ? 15 : 0), 0);
            player.WarpTo(new(72, 72)); player.Face(Vector2I.Right);
            app.Step(1, Vector2.Zero, batched: batched);
            // a real interaction-slot visit publishes after Link. Observe the
            // source reset before writing overrides, then consume at the tail.
            entities.AddEntity(new ItemPhaseValidationEntity(() =>
            {
                FailIf(memory.ReadField("wForceLinkPushAnimation") is not (0 or 0x80) ||
                    memory.ReadField("wLinkClimbingVine") != 0 ||
                    (memory.ReadField("wLinkTurningDisabled") & 0x80) != 0,
                    $"{game}: force/vine/turning signals survived their next special-object reset.");
                visits++;
                if (force is { } f) memory.SetField("wForceLinkPushAnimation", (byte)f);
                if (shield is { } s) memory.SetField("wUsingShield", (byte)s);
                if (walls is { } w) memory.SetWramByte(0xd033, (byte)w);
                if (keys is { } k) memory.SetField("wGameKeysPressed", (byte)k);
                memory.SetField("wLinkClimbingVine", vine ? (byte)1 : (byte)0);
                memory.SetField("wLinkTurningDisabled", (byte)turning);
            }));
            for (int repeat = 0; repeat < 2; repeat++)
            {
                app.Step(32, Vector2.Right, batched: batched);
                FailIf(room.IsSolid(player.Position) || player.Position != new Vector2(92, 72) || (memory.ReadWramByte(0xd033) & 3) != 3,
                    $"{game}: WALK repeat{repeat} must reach the wall through collision geometry: XY={player.PrecisePosition}, walls=${memory.ReadWramByte(0xd033):x2}, solid={player.World.Collides(player.Position)}, masks=${memory.ReadField("wDisabledObjects"):x2}, visits={visits}.");
                Require(0x10, 1, "held wall contact");
                FailIf(!player.NativeWalkVariantPublished, $"{game}: a live wall-contact visit must publish its WALK variant.");
                transitions.BeginNativeWhiteFade(true);
                app.Step(3, Vector2.Right, batched: batched, afterUpdate: () => Require(0, 0xff, "normal palette gate publishes suppression"));
                transitions.CancelNativeWhiteFade(clearPresentation: true);
                force = 0x80;
                app.Step(3, Vector2.Right, batched: batched, afterUpdate: () => Require(0, 0xff, "bit7 suppression"));
                force = 2;
                app.Step(3, Vector2.Right, batched: batched, afterUpdate: () => Require(0x10, 1, "nonforcing byte permits wall test"));
                force = 1; walls = 0; keys = 0;
                app.Step(3, Vector2.Zero, batched: batched, afterUpdate: () => Require(0x10, 1, "late force without wall/input"));
                vine = true;
                app.Step(1, Vector2.Zero, batched: batched);
                Require(0x10, 1, "push publication precedes vine-facing normalization");
                FailIf(player.FacingVector != Vector2I.Up || !player.SideScrollClimbing,
                    $"{game}: the raw vine byte must select final up facing through the animation tail.");
                vine = false; turning = 0x80; player.Face(Vector2I.Right);
                app.Step(1, Vector2.Zero, batched: batched);
                Require(0, 0xff, "turning suppression takes precedence over force1");
                turning = 0; force = null; walls = null; keys = null;
                app.Step(1, Vector2.Zero, batched: batched);
                Require(0, 0xff, "next-pass override expiry");
            }
            // the shield parent publishes its level, and text retains that
            // byte even if inventory is edited while the parent cannot run.
            inventory.GiveTreasure(TreasureId.Shield, 1); inventory.SetScriptedEquippedItems(0, TreasureId.Shield);
            app.Step(1, Vector2.Zero, held: ["attack"], pressed: ["attack"], batched: batched);
            Require(0x1c, 0xff, "native shield parent level1");
            FailIf(memory.ReadField("wUsingShield") != 1 || !player.IsUsingShield,
                $"{game}: shield use must publish the native level byte.");
            root._scene.Dialogue.ShowGameplayMessage("Walking signal pause", 100);
            inventory.GiveTreasure(TreasureId.Shield, 2);
            app.Step(3, Vector2.Zero, batched: batched, afterUpdate: () => Require(0x1c, 0xff, "shield level retained during text"));
            root._scene.Dialogue.Close();
            app.Step(1, Vector2.Zero, held: ["attack"], batched: batched);
            Require(0x20, 0xff, "parent republishes level2 after text");
            inventory.SetScriptedEquippedItems(0, 0);
            app.Step(1, Vector2.Zero, batched: batched);
            Require(0, 0xff, "shield release");
            // raw aliases must be consumed at this same late boundary; a
            // second selection during drawing would observe the later edit.
            shield = 1;
            app.Step(1, Vector2.Zero, batched: batched);
            Require(0x1c, 0xff, "late raw shield alias");
            memory.SetField("wUsingShield", 2);
            Require(0x1c, 0xff, "drawing retains the published style");
            shield = null;
            app.Step(1, Vector2.Zero, batched: batched);
            Require(0, 0xff, "normal parent clear after raw alias");
            FailIf(visits < 80, $"{game}: walking signal integration omitted actual repeated object visits.");
        }
        finally
        {
            root._scene.Dialogue.Close();
            transitions.CancelNativeWhiteFade(clearPresentation: true);
            memory.SetField("wLinkTurningDisabled", 0);
            memory.SetField("wUsingShield", 0);
            memory.SetField("wLinkClimbingVine", 0);
            if (game == OracleGame.Ages) root.LoadDebugRoom(originalGroup, originalRoom);
            else root._seasonsGameplay!.DebugTravel(originalGroup, originalRoom);
            entities.Clear();
        }

        void Require(int style, int pushing, string boundary)
        {
            FailIf(memory.ReadWramByte(0xd034) != style || player.World.TilePushingDirection != pushing ||
                player.IsPushing != (style == 0x10 && pushing != 0xff),
                $"{game}, batch={batched}, {boundary}: var34=${memory.ReadWramByte(0xd034):x2}, push=${player.World.TilePushingDirection:x2}, expected ${style:x2}/${pushing:x2}.");
            var fields = TasObjectSlots.CaptureSlot(root._gameplaySession!, player, true, "special", 0).fields;
            FailIf(player.NativeWalkVariantPublished
                ? !fields.TryGetValue("var34", out var value) || value is not int variant || variant != style
                : fields.ContainsKey("var34"),
                $"{game}, batch={batched}, {boundary}: TAS capture does not reflect the actual source WALK publication.");
            var body = player.CurrentWalkBodyFrame;
            Texture2D expected = style == 0x10 ? player.Sprites.PushTexture : style == 0 ? player.Sprites.WalkTexture : player.Sprites.ShieldLinkTexture;
            int column = style is 0x1c or 0x20 ? (style - 0x14) / 4 : 0;
            FailIf(body.Texture != expected || (int)body.Region.Position.X / 32 != column ||
                (int)body.Region.Position.Y / 16 != OracleObjectMath.StrictCardinalDirectionIndex(player.FacingVector),
                $"{game}: {boundary} did not consume the published native style in the actual body texture/region.");
        }
    }
    [Godot.IgnoreMember]
    private void ValidateSharedBombLiftWalkingRom()
    {
        foreach (OracleGame game in new[] { OracleGame.Ages, OracleGame.Seasons })
        foreach (int ring in new[] { 0xff, (int)RingId.Bombers })
        foreach (var releaseDirection in new[] { Vector2.Right, Vector2.Up })
            WithGameplayCheckpoint(game, (root, batched) => CheckBombLiftWalkingRom(root, batched, ring, releaseDirection));
        foreach (OracleGame game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) => CheckBombLiftWalkingRom(root, batched, 0xff, Vector2.Right, replaceThrow: false));
    }

    private static void CheckBombLiftWalkingRom(FrontendValidationRoot root, bool batched, int ring, Vector2 releaseDirection,
        bool replaceThrow = true)
    {
        var rooms = root._gameplaySession!.Rooms;
        var entities = root._gameplaySession.Entities;
        var player = root._scene.Player;
        var memory = rooms.RuntimeState;
        var inventory = player.Inventory;
        var app = new ApplicationValidationFixture(root);
        entities.Clear();
        var dry = FindDryItemDropApproach(player);
        FailIf(dry is null, $"{memory.Game}: Bomb lift requires dry native floor.");
        inventory.GiveTreasure(TreasureId.Bombs, 0x10);
        inventory.EquipA(TreasureId.Bombs);
        inventory.GiveTreasure(TreasureId.Sword, 1);
        inventory.EquipB(TreasureId.Sword);
        inventory.SetScriptedActiveRing(ring);
        player.WarpTo(dry!.Value + new Vector2(0.3125f, 0.6875f));
        player.Face(Vector2I.Right);
        app.Step(1, Vector2.Zero, batched: batched);
        var rom = new BraceletRom(rooms.CurrentRoom, player.PrecisePosition, 1, inventory.ActiveRing, game: memory.Game);
        rom.LoadSave(rooms.SaveData);
        rom.InitializeWalkingAnimation();
        rom[0xd004] = 0;
        rom[0xd009] = 0xff;
        rom.SetNativeByte(memory.FieldAddress("wActiveGroup"), (byte)rooms.ActiveGroup);
        rom.SetNativeByte(memory.FieldAddress("wActiveRoom"), (byte)rooms.CurrentRoom.Id);
        rom.UpdateLinkItems(entities.FrameCounter, 0);

        int liftVisits = 0, update = 0;
        bool resumed = false;
        Step(4, Vector2.Right);
        Step(1, Vector2.Right, action: "attack");
        Step(5, Vector2.Right);
        Step(2, Vector2.Zero); // idle input must still select the standing cursor while lifting.
        Step(8, Vector2.Right);
        FailIf(liftVisits < 10 || !resumed,
            $"{memory.Game}: expected native lock and same-visit release, observed {liftVisits} lift visits, resumed={resumed}.");

        Step(1, releaseDirection, action: "item"); // also release while changing facing from right to up.
        FailIf(rom[0xd201] != ItemId.Bomb || rom[0xd204] != 4,
            $"{memory.Game}: B must leave an active throw parent, with a released physical bomb.");
        if (!replaceThrow)
        {
            Step(8, Vector2.Zero);
            FailIf(rom[0xd204] != 4 || (rom[0xd221] & 0x80) == 0 ||
                ((PlayerWorld)player.World).Bombs.NativeParentState != 4,
                $"{memory.Game}: the terminal throw frame must remain active for this visit.");
            Step(1, Vector2.Zero);
            FailIf(rom[0xd200] != 0 || ((PlayerWorld)player.World).Bombs.NativeParentState.HasValue,
                $"{memory.Game}: state4 must retire on the visit after the terminal parameter.");
            return;
        }
        Step(1, Vector2.Right, action: "attack"); // replace the old parent before state4 advances.
        bool allowsSecond = ring == (int)RingId.Bombers;
        int expectedCount = allowsSecond ? 2 : 1;
        int expectedAmmo = allowsSecond ? 0x08 : 0x09;
        FailIf(rom[0xd204] != (allowsSecond ? 2 : 0) || entities.ActiveBombCount != expectedCount ||
            inventory.Bombs != expectedAmmo || rom.ReadNativeByte(memory.FieldAddress("wNumBombs")) != expectedAmmo,
            $"{memory.Game}: same-slot throw replacement must keep the original bomb and charge only a successful allocation.");
        Step(2, Vector2.Right);

        void Step(int count, Vector2 movement, string? action = null)
        {
            string[] keys = action is null ? [] : [action];
            int button = action == "item" ? 2 : action == "attack" ? 1 : 0;
            app.Step(count, movement, held: keys, pressed: keys,
                batched: batched, afterUpdate: () =>
                {
                    rom.UpdateLinkItems(entities.FrameCounter, (movement == Vector2.Right ? 0x10 :
                        movement == Vector2.Up ? 0x40 : 0) | button);
                    update++;
                    bool lifting = rom[0xd201] == ItemId.Bomb && rom[0xd204] == 2;
                    var slots = TasObjectSlots.Capture(root._gameplaySession!, player, true).Slots["special"];
                    if (rom[0xd201] == ItemId.Bomb && rom[0xd204] is 2 or 4)
                        CheckNativeLiftAnimation(slots[2], rom, memory.Game, update);
                    var capturedLink = slots[0];
                    bool holdingBomb = rom[0xd201] == ItemId.Bomb && rom[0xd204] is 2 or 3;
                    if (holdingBomb)
                        FailIf(!capturedLink.fields.TryGetValue("related_obj2", out var held) ||
                            held is not int pointer || pointer != rom.Word(0xd018),
                            $"{memory.Game}, batch={batched}: physical held Bomb relation differs at update {update}.");
                    else
                        FailIf(capturedLink.fields.ContainsKey("related_obj2"),
                            $"{memory.Game}, batch={batched}: released Bomb must not claim Link's live relation.");
                    if (rom[0xd700] != 0 && rom[0xd701] == ItemId.Bomb && rom[0xd705] is 1 or 3)
                    {
                        var bomb = entities.Entities<BombEffect>().First();
                        var expected = new Vector2(rom.Word(0xd70c) / 256f, rom.Word(0xd70a) / 256f);
                        FailIf(bomb.PrecisePosition != expected || bomb.ZFixed != unchecked((short)rom.Word(0xd70e)),
                            $"{memory.Game}, batch={batched}: held/released Bomb must match native full XYZ at update {update}: " +
                            $"{bomb.PrecisePosition}/{expected}, Z {bomb.ZFixed}/{unchecked((short)rom.Word(0xd70e))}.");
                    }
                    if (lifting)
                    {
                        liftVisits++;
                        FailIf(player.NativeDispatchAngle(1) != rom[0xd009] || player.NativeDispatchSpeed(1) != rom[0xd010],
                            $"{memory.Game}, batch={batched}: immobilized Bomb lift update {update}: angle/speed " +
                            $"{player.NativeDispatchAngle(1)}/{rom[0xd009]}, {player.NativeDispatchSpeed(1)}/{rom[0xd010]}.");
                    }
                    resumed |= rom[0xd201] == ItemId.Bomb && rom[0xd204] == 3 && rom[0xd010] != 0;
                    var expectedXY = new Vector2(rom.Word(0xd00c) / 256f, rom.Word(0xd00a) / 256f);
                    FailIf(player.PrecisePosition != expectedXY ||
                        memory.ReadWramByte(0xd030) != rom[0xd030] ||
                        player.LinkAnimationCounter != rom[0xd020] ||
                        memory.ReadWramByte(0xd031) != rom[0xd031] ||
                        memory.ReadField("wLinkGrabState") != rom.ReadNativeByte(memory.FieldAddress("wLinkGrabState")) ||
                        player.PatchCollisionsEnabled != ((rom[0xd024] & 0x80) != 0),
                        $"{memory.Game}, batch={batched}, Bomb lift update {update}: " +
                        $"XY {player.PrecisePosition}/{expectedXY}, underlying WALK counter " +
                        $"{player.LinkAnimationCounter}/{rom[0xd020]}, graphic {memory.ReadWramByte(0xd031):x2}/{rom[0xd031]:x2}, " +
                        $"grab {memory.ReadField("wLinkGrabState"):x2}/{rom.ReadNativeByte(memory.FieldAddress("wLinkGrabState")):x2}, " +
                        $"collisions {player.PatchCollisionsEnabled}/{((rom[0xd024] & 0x80) != 0)}.");
                });
        }
    }
    [Godot.IgnoreMember]
    private void ValidateSharedSwordPokeTilePhaseRom()
    {
        foreach (OracleGame game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, CheckSwordPokeTilePhaseRom);
    }

    private static void CheckSwordPokeTilePhaseRom(FrontendValidationRoot root, bool batched)
    {
        var rooms = root._gameplaySession!.Rooms;
        var entities = root._gameplaySession.Entities;
        var player = root._scene.Player;
        OracleGame game = rooms.SaveData.Game;
        if (game == OracleGame.Ages) root.LoadDebugRoom(4, 0x78);
        else root._seasonsGameplay!.DebugTravel(4, 0x0c);
        entities.Clear();
        var room = rooms.CurrentRoom;
        var memory = rooms.RuntimeState;
        var app = new ApplicationValidationFixture(root);
        player.Inventory.GiveTreasure(TreasureId.Sword, 1);
        player.Inventory.EquipA(0);
        player.Inventory.EquipB(TreasureId.Sword);
        // isolate the genuine dungeon pot/collision rule from room enemies.
        for (int y = 40; y <= 104; y += 16)
        for (int x = 56; x <= 136; x += 16)
            room.SetPositionTileAndCollision(new(x, y), 0xa0, 0, 0);
        Vector2 pot = new(120, 72);
        int packed = room.GetPackedPosition(pot);
        room.SetPositionTileAndCollision(pot, 0x21, 0x0f, 0);
        player.WarpTo(new(72, 64));
        player.Face(Vector2I.Right);
        app.Step(1, Vector2.Zero, batched: batched);

        var rom = new BraceletRom(room, player.PrecisePosition, 1, player.Inventory.ActiveRing, game: game);
        rom.LoadSave(rooms.SaveData);
        rom.InitializeWalkingAnimation();
        rom[0xd004] = 0;
        rom[0xd009] = 0xff;
        rom.SetNativeByte(memory.FieldAddress("wActiveGroup"), (byte)rooms.ActiveGroup);
        rom.SetNativeByte(memory.FieldAddress("wActiveRoom"), (byte)room.Id);
        rom.UpdateLinkItems(entities.FrameCounter, 0);
        byte hostBeforePost = 0;
        entities.AddEntity(new ItemPhaseValidationEntity(() => hostBeforePost = room.GetMetatile(pot)));
        bool broke = false;
        int update = 0;
        Step(1, Vector2.Zero, press: true);
        Step(26, Vector2.Zero);
        for (int tick = 0; tick < 50 && !broke; tick++) Step(1, Vector2.Right);
        FailIf(!broke, $"{game}: holding the sword into dungeon pot $21 must break it.");
        Step(12, Vector2.Zero); // observe retained child and the terminal poke reinitialization.

        void Step(int count, Vector2 movement, bool press = false)
        {
            app.Step(count, movement, held: ["item"], pressed: press ? ["item"] : [],
                batched: batched, afterUpdate: () =>
                {
                    byte sourceBeforePost = 0;
                    rom.UpdateLinkItems(entities.FrameCounter, 2 | (movement == Vector2.Right ? 0x10 : 0),
                        beforeInteractions: () => sourceBeforePost = rom[0xcf00 + packed]);
                    byte sourceAfterPost = rom[0xcf00 + packed];
                    update++;
                    if (rom[0xd600] != 0 && rom[0xd204] == 5)
                    {
                        var physical = TasObjectSlots.CaptureSlot(root._gameplaySession!, player,true, "item", 0);
                        foreach (var (field,offset) in new (string,int)[] { ("state",4),("var30",0x30),("collision_radius_y",0x26),("collision_radius_x",0x27) })
                            FailIf(!physical.fields.TryGetValue(field,out var value) || Convert.ToInt32(value) != rom[0xd600+offset],
                                $"{game}: physical sword poke update {update} {field} {value}/{rom[0xd600+offset]:x2}.");
                        foreach (var (field,offset) in new (string,int)[] { ("x_fixed",12),("y_fixed",10),("z_fixed",14) })
                            FailIf(!physical.fields.TryGetValue(field,out var value) || (Convert.ToInt32(value)&0xffff) != rom.Word(0xd600+offset),
                                $"{game}: physical sword poke update {update} {field} {value}/{rom.Word(0xd600+offset):x4}.");
                        if (rom[0xd604] == 3)
                            FailIf(player.NativeSwordChildFlashCounter != rom[0xd606], $"{game}: retained charged child flash countdown differs.");
                    }
                    FailIf(hostBeforePost != sourceBeforePost || room.GetMetatile(pot) != sourceAfterPost,
                        $"{game}, batch={batched}, sword poke update {update}: pot before/after ITEM post " +
                        $"${hostBeforePost:x2}/${room.GetMetatile(pot):x2} vs ${sourceBeforePost:x2}/${sourceAfterPost:x2}.");
                    if (sourceAfterPost != 0x21 && !broke)
                    {
                        FailIf(sourceBeforePost != 0x21 || rom[0xd204] != 5,
                            $"{game}: poke must break the pot only in ITEM post, while the parent is state 5.");
                        broke = true;
                    }
                });
        }
    }
}
