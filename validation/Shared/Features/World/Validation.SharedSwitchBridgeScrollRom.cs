namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedSwitchBridgeScrollRom()
    {
        WithGameplayCheckpoint(OracleGame.Ages, CheckSwitchBridgeScroll);
        WithGameplayCheckpoint(OracleGame.Seasons, CheckSwitchBridgeScroll);
        WithGameplayCheckpoint(OracleGame.Ages, CheckRetainedLinkScrollRegisters);
        WithGameplayCheckpoint(OracleGame.Seasons, CheckRetainedLinkScrollRegisters);
    }

    private static void CheckRetainedLinkScrollRegisters(FrontendValidationRoot root, bool batched)
    {
        var session = root._gameplaySession!;
        var rooms = session.Rooms;
        var entities = session.Entities;
        var memory = rooms.RuntimeState;
        var game = rooms.SaveData.Game;
        bool ages = game == OracleGame.Ages;
        if (ages) root.LoadDebugRoom(0, 0x44);
        else
        {
            root._seasonsGameplay!.Inventory.AssignAnimalCompanion(0x0b);
            root._seasonsGameplay.LoadRoom(0x57, 1);
        }
        entities.Clear();
        var link = root._scene.Player;
        link.ClearNativeItemParents(); link.Inventory.EquipA(0); link.Inventory.EquipB(0);
        Vector2 start = ages ? new(136, 117) : new(10, 72);
        Vector2I direction = ages ? Vector2I.Down : Vector2I.Left;
        link.WarpTo(start); link.Face(direction);
        var native = new BraceletRom(rooms.CurrentRoom, start, ages ? 2 : 3, 0xff, game: game);
        native.LoadSave(rooms.SaveData);
        native[0xcd00] = 1;
        link.ClearNativeLinkRegistersForRoomLoad(); link.RequestNativeLinkInitialization();
        native[0xd004] = 0;
        var app = new ApplicationValidationFixture(root);
        app.Step(1, Vector2.Zero, batched: batched);
        native.UpdateLinkItems(entities.FrameCounter, 0);
        app.Step(1, direction, batched: batched);
        native.UpdateLinkItems(entities.FrameCounter, ages ? 0x80 : 0x20);

        void Compare()
        {
            var slot = TasObjectSlots.Capture(session, link, true).Slots["special"][0];
            foreach (var (field, address) in new (string, int)[] {
                ("state",0xd004), ("substate",0xd005), ("angle",0xd009), ("speed",0xd010),
                ("visible_flags",0xd01a), ("oam_flags_backup",0xd01b), ("oam_flags",0xd01c),
                ("collision_type",0xd024), ("collision_radius_y",0xd026),
                ("collision_radius_x",0xd027), ("var33",0xd033) })
                FailIf(!slot.fields.TryGetValue(field,out var value) || Convert.ToInt32(value) != native[address],
                    $"{game}: normal Link must retain actual {field} through scroll, runtime={value}, native={native[address]}.");
        }
        FailIf(session.Transitions.ScrollActive || !link.NativePlanarMotionPublished,
            $"{game}: scroll fixture must publish actual normal movement before the transition.");
        Compare();
        session.Transitions.BeginValidationScroll(link, direction, ages ? 0x54 : 0x56);
        native.BeginScroll();
        for (int visit = 0; visit < 6; visit++)
        {
            FailIf(!session.Transitions.ScrollActive, $"{game}: expected live scroll, visit {visit}.");
            app.Step(1, -direction, batched: batched);
            native.UpdateLinkItems(entities.FrameCounter, ages ? 0x40 : 0x10);
            Compare();
        }
        // A state-zero destination actor may request the real forced pose
        // before finishScrollingTransition, as Maku's late-game entry does.
        // Execute the native force helper, then the native Link and terminal
        // scroll handlers, without inventing motion values.
        SomariaPrivate<LinkCollisionRom>(native,"_rom").Call(ages?0x2aad:0x29f4,bank:0);
        link.RequestNativeState08Control(root);
        memory.SetField("wDisabledObjects",1);
        native.SetNativeByte(memory.FieldAddress("wDisabledObjects"),1);
        int remaining=0;
        while(session.Transitions.ScrollActive&&remaining++<200)
        {
            app.Step(1,Vector2.Zero,batched:batched);
            native.UpdateLinkItems(entities.FrameCounter,0);
            if(!session.Transitions.ScrollActive)
            {
                native.FinishScroll();
                // The fixture runs object dispatch rather than the outer
                // scrolling thread; publish its normal-mode handoff.
                native[0xcd00] = 1;
            }
            Compare();
        }
        FailIf(session.Transitions.ScrollActive,$"{game}: forced-pose scroll did not finish.");
        for(int visit=0;visit<10;visit++)
        {
            app.Step(1,Vector2.Zero,batched:batched);
            native.UpdateLinkItems(entities.FrameCounter,0);
            Compare();
        }
        memory.SetField("wDisabledObjects",0);
        native.SetNativeByte(memory.FieldAddress("wDisabledObjects"),0);
        app.Step(1,Vector2.Zero,batched:batched);
        native.UpdateLinkItems(entities.FrameCounter,0);
        Compare();
    }

    private static void CheckSwitchBridgeScroll(FrontendValidationRoot root, bool batched)
    {
        var session = root._gameplaySession!;
        var rooms = session.Rooms;
        var entities = session.Entities;
        var game = rooms.SaveData.Game;
        bool ages = game == OracleGame.Ages;
        byte destination = ages ? (byte)0x54 : (byte)0x56;
        var direction = ages ? Vector2I.Down : Vector2I.Left;
        var link = root._scene.Player;
        var app = new ApplicationValidationFixture(root);
        rooms.SaveData.SetRoomFlag(0, destination, 0x40, false);
        if (ages) root.LoadDebugRoom(0, 0x44);
        else
        {
            root._seasonsGameplay!.Inventory.AssignAnimalCompanion(0x0b);
            root._seasonsGameplay.LoadRoom(0x57, 1);
        }
        link.WarpTo(ages ? new(136, 121) : new(6, 72));
        link.Face(direction);
        var native = new BraceletRom(rooms.CurrentRoom, link.Position, ages ? 2 : 3, 0xff, game: game);
        native.LoadSave(rooms.SaveData);
        if (ages) native[0xcc05] = 2;
        else native.SetNativeByte(0xcc4e, 1);
        native.GeneratePlacementBuffer();
        native.ParseObjectAddress(ages ? 0x5b5f : 0x6741);
        for (int tick = 0; tick < 8 && !session.Transitions.ScrollActive; tick++) app.Step(1, direction);
        string route = $"{game} bridge $0:${destination:x2}, batch={batched}";
        FailIf(!session.Transitions.ScrollActive || rooms.CurrentRoom.Id != destination ||
            !entities.OutgoingEntities<Node2D>().Any() || entities.InteractionSlots.Resolve(2) is not OverworldSwitchBridge ||
            entities.PartSlots.Resolve(0) != null, $"{route}: expected outgoing actors and pending bridge at {link.Position}.");

        native.BeginScroll();
        native[0xcc30] = destination;
        native[0xcd02] = (byte)(ages ? 2 : 3);
        native.GeneratePlacementBuffer();
        native.ParseObjectAddress(ages ? 0x5ba4 : 0x6734);
        int last = session.Transitions.ScrollTotalFrames, update = 0;
        app.Step(last + 2, Vector2.Zero, batched: batched, afterUpdate: () =>
        {
            if (++update == last + 1)
            {
                native.FinishScroll();
                native[0xcd00] = 1;
            }
            native.AdvanceParts();
            native.AdvanceInteractions(entities.FrameCounter);
            var watcher = TasObjectSlots.Capture(session, link, true).Slots["interaction"][2];
            foreach (var (field, offset) in new (string, int)[]
                { ("enabled",0), ("id",1), ("subid",2), ("state",4), ("counter1",6) })
                FailIf(!watcher.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != native[0xd240+offset],
                    $"{route} update {update}: bridge physical {field} differs.");
            var button = entities.PartSlots.Resolve(0) as DungeonSwitchRoomEntity;
            FailIf(session.Transitions.ScrollActive != (update < last) || native[0xd244] != 1 ||
                rooms.RuntimeState.ReadWramByte(0xd244) != native[0xd244] || native[0xd0c1] != 5 ||
                button == null || SomariaPrivate<bool>(button, "_initialized") != (native[0xd0c4] != 0) ||
                button.Position != new Vector2(native[0xd0cd], native[0xd0cb]),
                $"{route} update {update}: INTERAC $6b state {native[0xd244]}, PART ${native[0xd0c1]:x2} state {native[0xd0c4]}.");
        });
    }
}
