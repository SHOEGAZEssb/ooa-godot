
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedNativeDirectRoomLoadRom()
    {
        foreach (bool carrying in new[] { false, true })
        foreach (bool forcePose in carrying ? new[] { false } : new[] { false, true })
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                bool ages = game == OracleGame.Ages;
                var source = rooms.CurrentRoom;
                int target = ages ? 0xca : 0xc4;
                var link = root._scene.Player;
                var memory = rooms.RuntimeState;
                var app = new ApplicationValidationFixture(root);
                rooms.SaveData.SetGlobalFlag(GlobalFlag.IntroDone);
                rooms.SaveData.SetGlobalFlag(ages ? AgesGlobalFlag.SuppressEraInfoOnce : 0x2f, true);
                var bracelet = ((PlayerWorld)link.World).Bracelet;
                if (carrying)
                {
                    session.Entities.Clear();
                    byte floor = ages ? (byte)0x3a : (byte)0x04;
                    byte pot = ages ? (byte)0xc3 : (byte)0xe5;
                    for (int y = 40; y <= 88; y += 16)
                    for (int x = 56; x <= 120; x += 16)
                        source.SetPositionTileAndCollision(new(x, y), floor, 0, 0);
                    source.SetPositionTileAndCollision(new(88, 56), pot, 0x0f, 0);
                    source.SetUnderlyingMetatile(new(88, 56), floor);
                    link.WarpTo(new(88, 66));
                    link.Face(Vector2I.Up);
                    link.Inventory.GiveTreasure(TreasureId.Bracelet, 1);
                    link.Inventory.EquipA(TreasureId.Bracelet);
                    link.Inventory.EquipB(0);
                    app.Step(1, Vector2.Zero, batched: batched);
                }
                else link.Face(Vector2I.Left);
                var native = new BraceletRom(source, link.PrecisePosition, carrying ? 0 : 3, 0xff, game: game);
                native.LoadSave(rooms.SaveData);
                if (carrying)
                {
                    native.Probe();
                    void Step(int angle = 0xff, bool held = false, bool pressed = false)
                    {
                        app.Step(1, angle == 0xff ? Vector2.Zero : OracleObjectMath.StrictCardinalVector(angle),
                            held: held ? ["attack"] : [], pressed: pressed ? ["attack"] : [], batched: batched);
                        native.Update(angle, held, pressed);
                    }
                    Step(held: true, pressed: true);
                    for (int visit = 0; visit < 11; visit++) Step(16, held: true);
                    for (int visit = 0; visit < 13; visit++) Step();
                    FailIf(!bracelet.HoldingTile || native[0xd204] != 3 || !native.ChildActive,
                        $"{game}: cave-warp fixture must begin with a real carried tile.");
                    Step(held: true, pressed: true);
                    FailIf(bracelet.State != BraceletState.Throwing || bracelet.LiftedObject is not { Thrown: true } ||
                        native[0xd204] != 4 || native[0xdc04] != 3,
                        $"{game}: source drop must leave the parent and physical child active until loadingRoom.");
                }
                void Write(string field, byte value) => native.SetNativeByte(memory.FieldAddress(field), value);
                Write("wActiveGroup", (byte)rooms.ActiveGroup);
                Write("wActiveRoom", (byte)source.Id);
                Write("wWarpDestGroup", 0x80);
                Write("wWarpDestRoom", (byte)target);
                var transition = carrying ? WarpDestinationTransition.EnterScreen : WarpDestinationTransition.Basic;
                byte destination = carrying ? (byte)0xff : (byte)0x44;
                Write("wWarpTransition", (byte)(0x80 | transition));
                Write("wWarpDestPos", destination);
                Write("wWarpTransition2", 1);
                var initialPosition = link.PrecisePosition;
                var sourceFields = TasObjectSlots.Capture(session, link, true).Slots["special"][0].fields;
                native.ApplyRequestedWarp();
                session.Transitions.ApplyWarp(link, new Warp(rooms.ActiveGroup, source.Id, -1, 0, 0,
                    0, target, destination, 0, transition, DirectRoomLoad: true));
                FailIf(native.ReadNativeByte(0xc2ee) /* wGameState */ != 1 ||
                    native.ReadNativeByte(memory.FieldAddress("wActiveRoom")) != source.Id ||
                    !ReferenceEquals(rooms.CurrentRoom, source) || !session.Transitions.NativeRoomLoadPending ||
                    link.PrecisePosition != initialPosition,
                    $"{game}: direct request must select loadingRoom without initializing the destination yet.");
                var pendingFields = TasObjectSlots.Capture(session, link, true).Slots["special"][0].fields;
                foreach (string field in new[] { "state", "substate", "angle", "speed", "var33", "visible_flags", "oam_flags", "collision_radius_y", "collision_radius_x" })
                    if (sourceFields.TryGetValue(field, out var prior) && prior is not null)
                        FailIf(!pendingFields.TryGetValue(field, out var value) || !Equals(prior,value),
                            $"{game}: selecting loadingRoom must retain the actual source {field}.");
                if (carrying)
                    FailIf(!native.ChildActive || native[0xd200] == 0 || bracelet.LiftedObject == null ||
                        bracelet.State != BraceletState.Throwing,
                        $"{game}: selecting loadingRoom must leave the source Bracelet slots intact.");
                native.LoadRequestedRoom();
                app.StepHostUpdates(1, Vector2.Zero, batched: batched);
                if (carrying)
                {
                    var parents = new ParentItemSlotState[4];
                    link.CollectLiveParentSlots(parents);
                    FailIf(native.ChildActive || native[0xd200] != 0 || bracelet.State != BraceletState.Idle ||
                        bracelet.LiftedObject != null || parents[0].Enabled != 0,
                        $"{game}: full cave room load must clear both physical Bracelet slots before arrival objects.");
                }
                FailIf(native.ReadNativeByte(memory.FieldAddress("wActiveRoom")) != target || rooms.CurrentRoom.Id != target ||
                    link.PrecisePosition != new Vector2(native.Word(0xd00c) / 256f, native.Word(0xd00a) / 256f) ||
                    session.Transitions.PhaseName != "RoomLoadColumnReveal",
					$"{game}: native loadingRoom and the shared destination publication differ.");
                CompareLocalWarpRespawn(game, link, memory, native, "loadingRoom");
                void CompareClearedOrStanding(string phase)
                {
                    var physical = TasObjectSlots.Capture(session, link, true).Slots["special"][0];
                    foreach (var (field, offset) in new (string, int)[]
                    { ("state",4), ("angle",9), ("speed",0x10), ("var33",0x33) })
                        FailIf(!physical.fields.TryGetValue(field,out var value) || Convert.ToInt32(value) != native[0xd000+offset],
                            $"{game}: native {phase} {field} differs: {value}/{native[0xd000+offset]}.");
                }
                CompareClearedOrStanding("cleared destination");
                var cleared = TasObjectSlots.Capture(session, link, true).Slots["special"][0];
                foreach (var (field, offset) in new (string, int)[]
                { ("substate",5), ("visible_flags",0x1a), ("oam_flags",0x1c), ("oam_flags_backup",0x1b), ("oam_tile_base",0x1d) })
                    FailIf(!cleared.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != native[0xd000 + offset],
                        $"{game}: cleared destination {field} differs from actual loadingRoom.");
                if (!carrying)
                {
                    // Independently execute the original first standing object
                    // pass and every restricted reveal visit, not a guessed
                    // frame offset or copy of the native reference bytes.
                    for (int visit = 0; !native.RevealFinished && visit < 200; visit++)
                    {
                        string RegisterContext() => $"phase={session.Transitions.PhaseName} active={session.Transitions.NativeStationaryArrivalNormalLink} scroll={memory.ReadField("wScrollMode")} palette={memory.ReadField("wPaletteThread_mode")} mask={memory.ReadField("wDisabledObjects")} dispatch={link.NativeDispatchState} known={link.NativePlanarMotionPublished} angle={link.NativePlanarAngle} speed={link.NativePlanarSpeed} wall={memory.ReadWramByte(0xd033)}/{link.NativeWallProbeComparable}";
                        string before = RegisterContext();
                        app.StepLogicalUpdates(1, Vector2.Zero, batched: batched);
                        native.UpdateLinkItems(session.Entities.FrameCounter, 0);
                        native.AdvanceRoomReveal();
                        if (native[0xd004] == 1) CompareClearedOrStanding($"standing reveal visit {visit}, before [{before}], after [{RegisterContext()}]");
                        if (forcePose && visit == 1)
                        {
                            // Source interaction requests state08 while the
                            // column reveal still owns the state01 gates.
                            SomariaPrivate<LinkCollisionRom>(native, "_rom").Call(ages ? 0x2aad : 0x29f4, bank: 0);
                            link.RequestNativeState08Control(this);
                            memory.SetField("wDisabledObjects",1);
                            Write("wDisabledObjects",1);
                        }
                    }
                    FailIf(!native.RevealFinished || session.Transitions.RoomLoadColumnRevealActive,
                        $"{game}: basic arrival reveal boundary differs.");
                }
                if (carrying)
                {
                    // loadingRoom installed the force-state and the cleared
                    // Link slot. Run the independent original dispatcher and
                    // native bank1 reveal tail for each actual update.
                    int visits = 0, paletteVisits = 0;
                    while (!native.RevealFinished && visits++ < 200)
                    {
                        app.StepLogicalUpdates(1, Vector2.Zero, batched: batched);
                        native.UpdateLinkItems(session.Entities.FrameCounter, 0);
                        native.AdvanceRoomReveal();
                        CompareWalkingWarp();
                    }
                    FailIf(!native.RevealFinished || session.Transitions.RoomLoadColumnRevealActive,
                        $"{game}: direct walking arrival's reveal boundary differs.");
                    for (int visit = 0; visit < RoomTransitionController.WarpEnterFrames; visit++)
                    {
                        app.StepLogicalUpdates(1, Vector2.Zero, batched: batched);
                        native.AdvanceWarpArrival();
                        if (native[0xd006] != 0) CompareWalkingWarp();
                    }
                    FailIf(paletteVisits == 0, $"{game}: destination walking fixture must observe the initialized palette.");
                    FailIf(native[0xd006] != 0 || link.PrecisePosition !=
                        new Vector2(native.Word(0xd00c) / 256f, native.Word(0xd00a) / 256f),
                        $"{game}: direct arrival's final counter and displacement must match.");
                    void CompareWalkingWarp()
                    {
                        var slot = TasObjectSlots.Capture(session, link, true).Slots["special"][0];
                        FailIf(native[0xd004] != 0x0a || native[0xd005] != 1 ||
                            link.PrecisePosition != new Vector2(native.Word(0xd00c) / 256f, native.Word(0xd00a) / 256f),
                            $"{game}: walking arrival must retain native state, substate and position.");
                        foreach (var (field, offset) in new (string, int)[]
                        {
                            ("substate", 5), ("counter1", 6), ("angle", 9), ("speed", 0x10)
                        })
                            FailIf(!slot.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != native[0xd000 + offset],
                                $"{game}: walking destination actual {field} {value}/{native[0xd000 + offset]}.");
                        if ((native[0xd01a] & 0x80) != 0)
                        {
                            paletteVisits++;
                            foreach (var (field, offset) in new[] { ("oam_flags", 0x1c), ("oam_flags_backup", 0x1b),
                                ("visible_flags", 0x1a), ("collision_type", 0x24), ("collision_radius_y", 0x26), ("collision_radius_x", 0x27) })
                                FailIf(!slot.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != native[0xd000 + offset],
                                    $"{game}: walking destination retained {field} differs: {value}/{native[0xd000 + offset]}.");
                        }
                    }
                }
                for (int visit = 0; session.Transitions.IsTransitioning && visit < 200; visit++)
                    app.StepHostUpdates(1, Vector2.Zero, batched: batched);
                FailIf(session.Transitions.IsTransitioning, $"{game}: direct arrival did not complete.");
                if (!carrying) CompareLocalWarpRespawn(game, link, memory, native, "after basic arrival");
                if (carrying)
                {
                    // warpTransition3's zero-count visit uses
                    // warpUpdateRespawnPoint -> initLinkStateAndAnimateStanding.
                    // It does not initialize D0 again or write angle/speed.
                    var physical = TasObjectSlots.Capture(session,link,true).Slots["special"][0];
                    foreach (var (field,offset) in new (string,int)[] { ("state",4),("substate",5),("angle",9),("speed",0x10),("var33",0x33),("visible_flags",0x1a),("collision_type",0x24) })
                        FailIf(!physical.fields.TryGetValue(field,out var value) || Convert.ToInt32(value)!=native[0xd000+offset],
                            $"{game}: terminal walking arrival retained {field} {value}/{native[0xd000+offset]:x2}.");
                }
                if (forcePose)
                {
                    FailIf(memory.ReadField("wLinkForceState") != native.ReadNativeByte(memory.FieldAddress("wLinkForceState")) ||
                        link.NativeDispatchState != native[0xd004],
                        $"{game}: native room reveal completion must preserve the admitted queued forced pose: request {memory.ReadField("wLinkForceState"):x2}/{native.ReadNativeByte(memory.FieldAddress("wLinkForceState")):x2}, state {link.NativeDispatchState:x2}/{native[0xd004]:x2}.");
                    for (int visit = 0; visit < 6; visit++)
                    {
                        app.StepLogicalUpdates(1, Vector2.Zero, batched: batched);
                        native.UpdateLinkItems(session.Entities.FrameCounter,0);
                        var physical = TasObjectSlots.Capture(session, link,true).Slots["special"][0];
                        foreach (var (field,offset) in new (string,int)[] { ("state",4),("substate",5),("angle",9),("speed",0x10) })
                            FailIf(!physical.fields.TryGetValue(field,out var value) || Convert.ToInt32(value) != native[0xd000+offset],
                                $"{game}: post-reveal forced pose visit {visit}, {field} {value}/{native[0xd000+offset]}.");
                    }
                    memory.SetField("wDisabledObjects",0); Write("wDisabledObjects",0);
                }
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedNativeCutsceneWarpRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        foreach (int delay in new[] { 1, 4 })
        foreach (bool direct in new[] { false, true })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                bool ages = game == OracleGame.Ages;
                var source = rooms.CurrentRoom;
                int target = ages ? 0xca : 0xc4;
                var link = root._scene.Player;
                var memory = rooms.RuntimeState;
                var app = new ApplicationValidationFixture(root);
                rooms.SaveData.SetGlobalFlag(GlobalFlag.IntroDone);
                rooms.SaveData.SetGlobalFlag(ages ? AgesGlobalFlag.SuppressEraInfoOnce : 0x2f, true);
                link.Face(Vector2I.Left);
                var native = new BraceletRom(source, link.PrecisePosition, 3, 0xff, game: game);
                native.LoadSave(rooms.SaveData);
                void Write(string field, byte value) => native.SetNativeByte(memory.FieldAddress(field), value);
                int activeRoom = memory.FieldAddress("wActiveRoom"), mode = memory.FieldAddress("wPaletteThread_mode");
                Write("wActiveGroup", (byte)rooms.ActiveGroup);
                Write("wActiveRoom", (byte)source.Id);
                Write("wWarpDestGroup", 0x80);
                Write("wWarpDestRoom", (byte)target);
                Write("wWarpTransition", 0);
                Write("wWarpDestPos", 0x44);
                Write("wWarpTransition2", delay == 4 ? (byte)0x83 : (byte)3);
                if (ages) native.SetNativeByte(0xcc05, 0xff);
                // Stage the actual admitted normal Link without copying
                // source-game bytes into the clone. The direct cutscene
                // must retain the physical D0 state and geometry.
                app.Step(1, Vector2.Zero, batched: batched);
                native.InitializeWalkingAnimation();
                native.Update();
                FailIf(link.NativeDispatchState != 1 || native[0xd004] != 1,
                    $"{game}: direct fade requires an admitted normal Link on both sides.");
                native.ApplyRequestedWarp();
                FailIf(native.ReadNativeByte(mode) != (delay == 4 ? 9 : 1),
                    $"{game}: native warp delay {delay} must select its source palette mode.");

                var warp = new Warp(rooms.ActiveGroup, source.Id, -1, 0, 0, 0, target, 0x44, 0,
                    WarpDestinationTransition.Basic, DirectFadeOut: direct, NativeFadeDelay: delay);
                if (direct)
                {
                    session.Transitions.ApplyWarp(link, warp);
                    native.AdvancePaletteThread();
                }
                else session.Transitions.ApplyNativeCutsceneWarp(link, warp);
                // The native handler polls the palette before its room load.
                // Execute that handler, then the independent palette visit.
                for (int visit = direct ? 2 : 1; visit <= 1 + 31 * delay; visit++)
                {
                    FailIf(native.ReadNativeByte(mode) == 0,
                        $"{game}: source mode cleared before native visit {visit}.");
                    native.UpdateFadeOutWarp();
                    native.AdvancePaletteThread();
                    app.StepHostUpdates(1, Vector2.Zero, batched: batched);
                    FailIf(native.ReadNativeByte(activeRoom) != source.Id ||
                        !ReferenceEquals(rooms.CurrentRoom, source),
                        $"{game}: the source fade loaded the destination on palette visit {visit}.");
                    var fields = TasObjectSlots.Capture(session, link, true).Slots["special"][0].fields;
                    foreach (var (name, offset) in new (string, int)[]
                        { ("state", 4), ("substate", 5), ("collision_radius_y", 0x26), ("collision_radius_x", 0x27) })
                        FailIf(!fields.TryGetValue(name, out var value) || Convert.ToInt32(value) != native[0xd000 + offset],
                            $"{game}: direct fade retained {name} {value}/{native[0xd000 + offset]:x2} at visit {visit}.");
                }
                FailIf(native.ReadNativeByte(mode) != 0 ||
                    session.Transitions.PhaseName != "LoadFadedRoom",
                    $"{game}: terminal palette update must return before loading room.");
                native.UpdateFadeOutWarp();
                // The independent palette thread takes its first mode-$07 visit
                // when the LCD is restored, before destination main dispatch.
                native.AdvancePaletteThread();
                app.StepHostUpdates(1, Vector2.Zero, batched: batched);
                FailIf(native.ReadNativeByte(activeRoom) != target || rooms.CurrentRoom.Id != target ||
                    ReferenceEquals(rooms.CurrentRoom, source) || session.ObjectPassSuspended,
                    $"{game}: next native cutscene03 visit must load destination without advancing its objects.");
                CompareLocalWarpRespawn(game, link, memory, native, "cutscene03");
                void CompareArrivalPalette(int visit)
                {
                    int? offset = native.ReadNativeByte(mode) == 7 ? native.ReadNativeByte(0xc2ff) : null;
                    FailIf(session.Transitions.NativeArrivalPaletteOffset != offset,
                        $"{game}, source delay {delay}, direct={direct}, arrival host {visit}: palette offset port={session.Transitions.NativeArrivalPaletteOffset}, ROM={offset}.");
                }
                CompareArrivalPalette(0);
                var phases = SomariaPrivate<IGameplayForegroundPhases>(session, "_phases");
                FailIf(session.Transitions.NativeOrdinaryArrivalPass,
                    $"{game}: destination cutscene00 is not yet a cutscene01 request pass.");
                int completedArrivalPasses = 0;
                for (int visit = 1; session.Transitions.IsTransitioning && visit < 200; visit++)
                {
                    native.AdvancePaletteThread();
                    app.StepHostUpdates(1, Vector2.Zero, batched: batched);
                    CompareArrivalPalette(visit);
                    if (!session.ObjectPassSuspended && session.Transitions.NativeArrivalPaletteOffset is not null &&
                        completedArrivalPasses < 2)
                    {
                        FailIf(phases.CutsceneRequestsAllowed != (completedArrivalPasses == 1),
                            $"{game}: only the second destination main pass (cutscene01) may consume cutscene requests during mode-$07 fade.");
                        completedArrivalPasses++;
                    }
                }
                FailIf(completedArrivalPasses != 2, $"{game}: fixture must exercise both destination dispatch phases.");
                FailIf(session.Transitions.IsTransitioning, $"{game}: faded arrival did not complete.");
                CompareLocalWarpRespawn(game, link, memory, native, "after basic arrival");
            });
    }

    private static void CompareLocalWarpRespawn(OracleGame game, Player link, OracleRuntimeState memory, BraceletRom native, string phase)
    {
        var position = new Vector2(native.ReadNativeByte(memory.FieldAddress("wLinkLocalRespawnX")),
            native.ReadNativeByte(memory.FieldAddress("wLinkLocalRespawnY")));
        int direction = native.ReadNativeByte(memory.FieldAddress("wLinkLocalRespawnDir"));
        FailIf(link.LocalRespawnPosition != position ||
            CarriedObjectMotion.DirectionIndex(link.LocalRespawnFacingVector) != direction,
            $"{game} {phase}: local respawn {link.LocalRespawnPosition}/{link.LocalRespawnFacingVector}, ROM {position}/{direction}.");
    }

    [Godot.IgnoreMember]
    private void ValidateSharedStationaryArrivalMenuRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var memory = rooms.RuntimeState;
                var player = root._scene.Player;
                var transitions = session.Transitions;
                var menus = session.Menus;
                var app = new ApplicationValidationFixture(root);
                rooms.SaveData.SetGlobalFlag(GlobalFlag.IntroDone);
                session.Entities.Clear();
                int group = rooms.ActiveGroup, roomId = rooms.CurrentRoom.Id;
                const int packed = 0x22;
                transitions.ApplyWarpWithFadeOut(player, new Warp(group, roomId, packed, 0,
                    WarpSourceTransition.FadeOut, group, roomId, packed, 0, WarpDestinationTransition.Basic));
                app.Step(1, Vector2.Zero, MenuRomActions(8), MenuRomActions(8), batched);
                FailIf(menus.Lifecycle.IsActive, $"{game}: source fade must not admit inventory.");
                app.Step((int)RoomTransitionController.WarpFadeFrames - 1, Vector2.Zero, batched: batched);
                app.Step(1, Vector2.Zero, batched: batched);
                FailIf(!transitions.IsTransitioning || !player.Visible,
                    $"{game}: fixture must reach the initialized stationary arrival, before its palette finishes.");

                // The native menu dispatcher reads the scroll and input gates,
                // not the active palette mode. Compare a staged arrival fade.
                var native = new MenuRom(rooms.SaveData, rooms.CurrentRoom);
                int palette = memory.FieldAddress("wPaletteThread_mode");
                int scroll = memory.FieldAddress("wScrollMode");
                int opened = memory.FieldAddress("wOpenedMenuType");
                native[palette] = 7; native[scroll] = 2;
                native.Update(8, 8, 0);
                FailIf(native[opened] != 0, $"{game}: native scrolling must reject inventory admission.");
                native[scroll] = 1;
                native.Update(8, 8, 1);
                FailIf(native[opened] != 1 || native[palette] != 1,
                    $"{game}: native Start must replace the stationary arrival palette with menu fade-out.");

                var position = player.PrecisePosition;
                app.Step(1, Vector2.Zero, MenuRomActions(8), MenuRomActions(8), batched);
                FailIf(menus.Inventory.IsActive != (native[opened] == 1) ||
                    menus.Lifecycle.CurrentPhase != Phase.OpeningFadeOut,
                    $"{game}: stationary arrival must admit the same inventory edge as the ROM.");
                app.Step(1, Vector2.Zero, batched: batched);
                FailIf(transitions.IsTransitioning || !menus.Inventory.IsActive || player.PrecisePosition != position,
                    $"{game}: menu ownership must finish the old arrival fade without moving Link.");
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedRewardMenuAdmissionRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var memory = rooms.RuntimeState;
                var player = root._scene.Player;
                var dialogue = root._scene.Dialogue;
                var app = new ApplicationValidationFixture(root);
                session.Entities.Clear();
                rooms.SaveData.SetGlobalFlag(GlobalFlag.IntroDone);
                player.ClearNativeItemParents();
                player.Inventory.LoseTreasure(TreasureId.Feather);
                player.Inventory.EquipA(0); player.Inventory.EquipB(0);
                player.WarpTo(player.PrecisePosition);
                memory.SetField("wDisabledObjects", 0);
                memory.SetField("wMenuDisabled", 0);
                var grant = new GroundTreasureGrantRequest(rooms.ActiveGroup, rooms.CurrentRoom.Id, 0,
                    (int)player.Position.Y, (int)player.Position.X, "TREASURE_OBJECT_FEATHER_00",
                    "treasure.s:grabMode2 menu admission after text closes") { GrabMode = TreasureGrabMode.TwoHands };
                var reward = session.Entities.Spawn<GroundTreasurePickup>(new GroundTreasureRecordSpawn(
                    grant.Resolve(TreasureDatabase.For(rooms.AssetRoot))));
                for (int visit = 0; visit < 12 && (memory.ReadWramByte(0xd030) != 0x0f || !dialogue.IsOpen); visit++)
                    app.Step(1, Vector2.Zero, batched: batched);
                FailIf(!reward.Held || !dialogue.IsOpen || memory.ReadWramByte(0xd030) != 0x0f,
                    $"{game}: native held treasure must still own its get-item pose.");
                var native = new MenuRom(rooms.SaveData, rooms.CurrentRoom);
                int opened = memory.FieldAddress("wOpenedMenuType"), text = memory.FieldAddress("wTextIsActive");
                native[memory.FieldAddress("wScrollMode")] = 1;
                native[memory.FieldAddress("wMenuDisabled")] = 0;
                native[memory.FieldAddress("wDisableLinkCollisionsAndMenu")] = 0;
                native[memory.FieldAddress("wDisabledObjects")] = memory.ReadField("wDisabledObjects");
                native[text] = 1;
                native.Update(12, 12, 0);
                app.Step(1, Vector2.Zero, MenuRomActions(12), MenuRomActions(12), batched);
                FailIf(native[opened] != 0 || session.Menus.Lifecycle.IsActive, $"{game}: text must reject the save-menu chord.");
                app.Step(1, Vector2.Zero, batched: batched);
                native.Update(0, 0, 1);
                dialogue.Close(); native[text] = 0;
                native.Update(12, 12, 2);
                app.Step(1, Vector2.Zero, MenuRomActions(12), MenuRomActions(12), batched);
                FailIf(native[opened] != 3 || !session.Menus.Inventory.IsActive ||
                    session.Menus.Lifecycle.CurrentPhase != Phase.OpeningFadeOut || memory.ReadWramByte(0xd030) != 0x0f || !reward.Held,
                    $"{game}: the first text-closed menu edge must open save/quit before the Link or treasure visit.");
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedPackedWalkArrivalRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var player = root._scene.Player;
                var memory = rooms.RuntimeState;
                var room = rooms.CurrentRoom;
                var transitions = session.Transitions;
                var app = new ApplicationValidationFixture(root);
                session.Entities.Clear();
                player.Inventory.EquipA(0);
                player.Inventory.EquipB(0);
                int group = rooms.ActiveGroup, roomId = room.Id;
                const int packed = 0x22;
                Vector2 spawn = new(40, 40);
                foreach (int mode in new[] { WarpDestinationTransition.EnterScreen, WarpDestinationTransition.Basic })
                foreach (int parameter in new[] { 0, 4 })
                {
                    // compare the same valid packed arrival, independent of source selection or input timing
                    transitions.ApplyWarpWithFadeOut(player, new Warp(group, roomId, packed, 0,
                        WarpSourceTransition.FadeOut, group, roomId, packed, parameter, mode));
                    app.Step((int)RoomTransitionController.WarpFadeFrames, Vector2.Zero, batched: batched);
                    FailIf(!transitions.IsTransitioning || player.PrecisePosition != spawn ||
                        mode == WarpDestinationTransition.EnterScreen && player.FacingVector != Vector2I.Up || memory.ReadWramByte(0xd01e) != 0,
                        $"{game}: room load must place the packed destination before Link initializes direction and animation.");

                    var cleared = new LinkCollisionRom(bankedStack: true, game: game);
                    cleared[0xd01a] = 0xc1;
                    cleared.Call(game == OracleGame.Ages ? 0x3597 : 0x3519, bank: 0);
                    FailIf(player.Visible != ((cleared[0xd01a] & 0x80) != 0),
                        $"{game}: destination Link must remain invisible after native clearWramBank1.");
                    var rom = new BraceletRom(rooms.CurrentRoom, spawn, ObjectDirection.Up, 0xff, game: game);
                    rom.LoadSave(rooms.SaveData);
                    rom.SetNativeByte(memory.FieldAddress("wWarpDestPos"), packed);
                    rom[0xd01a] = cleared[0xd01a];
                    rom.InitializeWarpDestinationFromStateZero(mode | (parameter << 4));
                    var facing = (Vector2I)OracleObjectMath.StrictCardinalVector(rom[0xd008] * 8);
                    app.Step(1, Vector2.Zero, batched: batched);
                    FailIf(player.FacingVector != facing || player.Visible != ((rom[0xd01a] & 0x80) != 0) ||
                        !player.NativeLinkVisibilityPublished || memory.ReadWramByte(0xd01a) != rom[0xd01a] ||
                        mode == WarpDestinationTransition.EnterScreen && rom[0xd008] != (parameter == 4 ? ObjectDirection.Down : ObjectDirection.Up) ||
                        player.PrecisePosition != new Vector2(rom.Word(0xd00c), rom.Word(0xd00a)) / 256 ||
                        memory.ReadWramByte(0xd01e) != rom[0xd01e] || player.LinkAnimationCounter != rom[0xd020],
                        $"{game}: first packed destination visit mode {mode:x2}/{parameter:x2}: facing {player.FacingVector}/{facing}, visible {player.Visible}/{rom[0xd01a]:x2}, known {player.NativeLinkVisibilityPublished}, flags {memory.ReadWramByte(0xd01a):x2}/{rom[0xd01a]:x2}, XY {player.PrecisePosition}/{rom.Word(0xd00c)/256f},{rom.Word(0xd00a)/256f}, d01e {memory.ReadWramByte(0xd01e):x2}/{rom[0xd01e]:x2}, clock {player.LinkAnimationCounter}/{rom[0xd020]}, state {player.NativeDispatchState}/{rom[0xd004]}.");
                    // A destination interaction may write the original script
                    // protection byte before the palette completes. Compare the
                    // original counter on every subsequent live object visit.
                    int protectionVisit = 0;
                    rom[0xd02b] = 0x80;
                    player.ApplyInteractionInvincibility(0x80);
                    app.Step((int)RoomTransitionController.WarpFadeInFrames - 1, Vector2.Zero, batched: batched, afterUpdate: () =>
                    {
                        rom.UpdateLinkItems(++protectionVisit, 0);
                        FailIf(unchecked((byte)(int)player.InvincibilityFrames) != rom[0xd02b],
                            $"{game}: packed arrival must retain native script protection during palette completion: port={unchecked((byte)(int)player.InvincibilityFrames):x2} ROM={rom[0xd02b]:x2}.");
                    });
                    FailIf(transitions.IsTransitioning, $"{game}: packed arrival must release control by the end of the fade.");
                    FailIf(!player.NativeLinkVisibilityPublished || memory.ReadWramByte(0xd01a) != rom[0xd01a],
                        $"{game}: packed arrival fade completion must retain the actual source draw byte.");
                }
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedStandingWaterArrivalRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                bool seasons = game == OracleGame.Seasons;
                int roomId = seasons ? 0x3d : 0x00;
                int packed = seasons ? 0x66 : 0x14;
                if (seasons) root._seasonsGameplay!.DebugTravel(0, roomId);
                else root.LoadDebugRoom(0, roomId);
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var link = root._scene.Player;
                var transitions = session.Transitions;
                var app = new ApplicationValidationFixture(root);
                link.Inventory.GiveTreasure(TreasureId.Flippers, 0);
                link.Inventory.EquipA(0);
                link.Inventory.EquipB(0);
                var spawn = PackedPosition(packed);
                foreach (var (mode, parameter) in new (int, int)[]
                    { (WarpDestinationTransition.Basic, 0), (WarpDestinationTransition.SetRespawn, 0), (0x0a, 0),
                      (WarpDestinationTransition.EnterScreen, 0), (WarpDestinationTransition.EnterScreen, 4),
                      (WarpDestinationTransition.UnknownC, 0) })
                {
                    session.Entities.Clear();
                    link.WarpTo(spawn);
                    link.SetNativeCutsceneAngle(ObjectAngle.Left);
                    transitions.ApplyWarpWithFadeOut(link, new Warp(0, roomId, packed, 0,
                        WarpSourceTransition.FadeOut, 0, roomId, packed, parameter, mode,
                        PreserveDestinationSeason: true));
                    app.Step((int)RoomTransitionController.WarpFadeFrames, Vector2.Zero, batched: batched);
                    FailIf(!transitions.IsTransitioning || link.PrecisePosition != spawn ||
                        link.World.GetActiveTerrain(spawn).Terrain.Hazard != HazardType.Water,
                        $"{game}: native standing water arrival must stage a cleared object on water.");
                    // The native full-room initializer clears w1Link before
                    // applyWarpDest; standing handler $0a never rewrites angle.
                    var native = new BraceletRom(rooms.CurrentRoom, spawn, ObjectDirection.Up, 0xff, game: game);
                    native.LoadSave(rooms.SaveData);
                    native.SetNativeByte(rooms.RuntimeState.FieldAddress("wActiveGroup"), 0);
                    native.SetNativeByte(rooms.RuntimeState.FieldAddress("wWarpDestPos"), (byte)packed);
                    native.InitializeWarpArrival(mode | parameter << 4, 0);
                    int expectedAngle = mode == WarpDestinationTransition.EnterScreen && parameter == 4 ? ObjectAngle.Down : ObjectAngle.Up;
                    FailIf(native[0xd009] != expectedAngle, $"{game}: native arrival ${mode:x2} angle differs from its handler.");
                    session.Entities.Clear();
                    int visits = 0;
                    for (int i = 0; i < 80 && visits < 12; i++)
                    {
                        app.Step(1, Vector2.Zero, batched: batched);
                        if (transitions.IsTransitioning)
                        {
                            if (link.NativeDispatchState == 1)
                            {
                                var physical = TasObjectSlots.Capture(session, link, true).Slots["special"][0];
                                foreach (var (field, offset) in new (string, int)[] { ("angle",9), ("speed",0x10) })
                                    FailIf(!physical.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != native[0xd000+offset],
                                        $"{game}: standing arrival ${mode:x2} actual {field} {value}/{native[0xd000+offset]}.");
                            }
                            continue;
                        }
                        native.UpdateLinkItems(++visits, 0);
                        var expected = new Vector2(native.Word(0xd00c), native.Word(0xd00a)) / 256;
                        FailIf(link.PrecisePosition != expected || link.TopDownSwimmingState != native[0xcc5d] ||
                            link.TopDownSwimAngle != native[0xd009] || link.LinkAnimationCounter != native[0xd020],
                            $"{game}: arrival ${mode:x2} visit {visits} XY {link.PrecisePosition}/{expected}, swim {link.TopDownSwimmingState}/{native[0xcc5d]}, angle {link.TopDownSwimAngle}/{native[0xd009]}.");
                    }
                    FailIf(visits != 12, $"{game}: standing water arrival must regain control.");
                }
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedLedgeLandingWarpRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                bool seasons = game == OracleGame.Seasons;
                int group = 0, roomId = seasons ? 0x1e : 0x47;
                if (seasons) root._seasonsGameplay!.DebugTravel(group, roomId);
                else root.LoadDebugRoom(group, roomId);
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var link = root._scene.Player;
                var memory = rooms.RuntimeState;
                var transitions = session.Transitions;
                var app = new ApplicationValidationFixture(root);
                session.Entities.Clear();
                link.Inventory.EquipA(0); link.Inventory.EquipB(0);
                // Actual warp points from the two native routes. Stage the
                // last falling visit without inventing a room-specific handler.
                Vector2 start = seasons ? new(19800 / 256f, 22060 / 256f) : new(88, 43);
                int packed = rooms.CurrentRoom.GetPackedPosition(start + new Vector2(0, 4));
                var data = WarpDatabase.For(rooms.AssetRoot);
                byte tile = rooms.CurrentRoom.GetMetatile(start + new Vector2(0, 4));
                FailIf(!data.TryGetTileWarpSource(group, roomId, packed, out _) ||
                    !data.IsWarpTile(rooms.CurrentRoom.ActiveCollisions, tile) ||
                    !RoomTransitionController.LinkWithinTileWarpBounds(rooms.CurrentRoom, packed, start),
                    $"{game}: landing fixture must be inside the actual warp tile ${tile:x2}, position {start}, packed ${packed:x2}.");
                link.WarpTo(start);
                link.Face(Vector2I.Down);
                transitions.ClearDeactivatedWarp();
                memory.SetField("wMenuDisabled", 0);
                memory.SetField("wDisabledObjects", 0);
                var rom = new BraceletRom(rooms.CurrentRoom, start, ObjectDirection.Down, 0xff, game: game);
                rom.LoadSave(rooms.SaveData);
                rom.SetNativeByte(memory.FieldAddress("wActiveGroup"), (byte)group);
                rom.SetNativeByte(memory.FieldAddress("wActiveRoom"), (byte)roomId);
                rom.SetNativeByte(memory.FieldAddress("wEnteredWarpPosition"), 0xff);
                rom.SetNativeByte(memory.FieldAddress("wScrollMode"), 1);
                // State00 installs the actual D0 collision type; a ledge
                // never rewrites it, including its terminal state01 visit.
                rom.InitializeLinkOamVariables();
                link.InitializeNativeLinkCollisionProperties();
                rom[0xd004] = 0x12; rom[0xd005] = 1; rom[0xd009] = ObjectAngle.Down;
                rom[0xd010] = 0; rom.Word(0xd00e, 0); rom.Word(0xd014, 0x20);
                rom.SetLinkAnimation(0x18);
                link.StartLedgeHop(new LedgeJumpPlan(Vector2I.Down, ObjectAngle.Down, 1, ObjectSpeed.Speed0,
                    false, rooms.CurrentRoom.Height - 7, start, 0x20, -0x100, 0x20, SoundId.SndJump, SoundId.SndLand));
                // Start with stale walls from the airborne approach. The landing
                // handler must publish the new mask before later interactions run.
                memory.SetWramByte(0xd033, 0xff);
                rom[0xd033] = 0xff;
                app.Step(1, Vector2.Zero, batched: batched);
                // Bound the native comparison to linkState12 and the original
                // warp selector; the synthetic room has no live camera scroll.
                // The native screen-boundary dispatcher is tested separately.
                rom.AdvanceLedgeHandler();
                var landedPhysical = TasObjectSlots.Capture(session, link, true).Slots["special"][0];
                FailIf(!landedPhysical.fields.TryGetValue("collision_type", out var bodyType) ||
                    Convert.ToInt32(bodyType) != rom[0xd024],
                    $"{game}: state12 terminal visit must retain actual collision type {bodyType}/{rom[0xd024]:x2}.");
                FailIf(link.TopDownAirSpeedZ!=unchecked((short)rom.Word(0xd014)),
                    $" {game}: state12 must retain shared vertical velocity after landing.");
                FailIf(memory.ReadWramByte(0xd033) != rom[0xd033] || rom[0xd033] == 0xff,
                    $"{game}: ledge landing wall mask must refresh, native ${rom[0xd033]:x2}, clone ${memory.ReadWramByte(0xd033):x2}.");
                var landed = new Vector2(rom.Word(0xd00c), rom.Word(0xd00a)) / 256;
                FailIf(landed != start || rom[0xd004] != 1, $"{game}: native final ledge handler XY {landed}/{start}, state ${rom[0xd004]:x2}.");
                rom.CheckTileWarps();
                int requested = rom.ReadNativeByte(memory.FieldAddress("wLinkForceState"));
                FailIf(requested != Player.WarpingState || !transitions.IsTransitioning ||
                    memory.ReadField("wLinkForceState") != requested || link.LedgeJumpPhase != LedgeJumpState.None ||
                    link.PrecisePosition != new Vector2(rom.Word(0xd00c), rom.Word(0xd00a)) / 256,
                    $"{game}: native landing must select its warp in the same post-object visit, native request ${requested:x2}, clone {transitions.IsTransitioning}, Link ${rom[0xd004]:x2}/${rom[0xd005]:x2}, tile ${tile:x2}, scroll {rom.ReadNativeByte(memory.FieldAddress("wScrollMode"))}, native XY {rom.Word(0xd00c):x4}/{rom.Word(0xd00a):x4}, clone {link.PrecisePosition}.");
                app.Step(1, Vector2.Zero, batched: batched);
                rom.UpdateLinkItems(session.Entities.FrameCounter, 0);
                FailIf(link.PrecisePosition != new Vector2(rom.Word(0xd00c), rom.Word(0xd00a)) / 256 ||
                    memory.ReadWramByte(0xd030) != rom[0xd030] || link.LinkAnimationCounter != rom[0xd020],
                    $"{game}: grounded warp must initialize on the next original Link visit.");
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedStairFadeTimeline()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                bool ages = game == OracleGame.Ages;
                int sourceRoom = ages ? 0x1b : 0x0a;
                int destinationRoom = ages ? 0x10 : 0x09;
                int packedSource = ages ? 0x2b : 0x57;
                Vector2 selected = ages ? new(47833 / 256f, 8247 / 256f) : new(29786 / 256f, 22962 / 256f);
                if (ages) root.LoadDebugRoom(4, sourceRoom);
                else root._seasonsGameplay!.DebugTravel(4, sourceRoom);
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var player = root._scene.Player;
                var memory = rooms.RuntimeState;
                var transitions = session.Transitions;
                var app = new ApplicationValidationFixture(root);

                // stages the accepted stair key seen in the clean-US TAS traces:
                // Ages update 42585 at $4:1b, Seasons update 23441 at $4:0a
                session.Entities.Clear();
                player.Inventory.EquipA(0);
                player.Inventory.EquipB(0);
                var data = WarpDatabase.For(rooms.AssetRoot);
                // Establish an actual normal source visit, before moving
                // the test fixture onto the original staircase.
                var safe = Enumerable.Range(1,rooms.CurrentRoom.HeightInTiles-2)
                    .SelectMany(y=>Enumerable.Range(1,rooms.CurrentRoom.WidthInTiles-2)
                        .Select(x=>new Vector2(x*16+8,y*16+8)))
                    .First(point=>rooms.CurrentRoom.GetTerrainInfo(point) is {Collision:0,Hazard:HazardType.None} &&
                        !data.IsWarpTile(rooms.CurrentRoom.ActiveCollisions,rooms.CurrentRoom.GetMetatile(point)));
                player.WarpTo(safe);
                app.Step(1,Vector2.Zero,batched:batched);
                var native = new BraceletRom(rooms.CurrentRoom,safe,CarriedObjectMotion.DirectionIndex(player.FacingVector),0xff,game:game);
                native.LoadSave(rooms.SaveData);
                native.SetNativeByte(memory.FieldAddress("wActiveGroup"),4);
                native.SetNativeByte(memory.FieldAddress("wActiveRoom"),(byte)sourceRoom);
                native.SetNativeByte(memory.FieldAddress("wWarpDestPos"),(byte)rooms.CurrentRoom.GetPackedPosition(safe));
                native.InitializeWarpDestinationFromStateZero(WarpDestinationTransition.Basic);
                FailIf(!player.NativeLinkVisibilityPublished || memory.ReadWramByte(0xd01a)!=native[0xd01a],
                    $"{game}: source fixture requires the matching admitted Link draw byte before the transition.");
                player.SetScriptedPosition(selected);
                native.Word(0xd00a,(int)(selected.Y*256)); native.Word(0xd00c,(int)(selected.X*256));
                native[0xd004] = Player.WarpingState; native[0xd005] = 0;
                native.SetNativeByte(memory.FieldAddress("wWarpTransition"),2);
                native.UpdateLinkItems(session.Entities.FrameCounter,0);
                FailIf(native.ReadNativeByte(memory.FieldAddress("wWarpTransition2"))!=3,
                    $"{game}: original fade source Link handler must request a fade.");
                int sourceDrawFlags = native[0xd01a];

                FailIf(!data.TryGetTileWarpSource(4, sourceRoom, packedSource, out var warp) ||
                    warp.SourceTransition != WarpSourceTransition.FadeOut,
                    $"{game}: test requires the imported ordinary staircase.");
                memory.SetField("wWarpTransition2", 0);
                transitions.ApplyWarp(player, warp);
                FailIf(!transitions.IsTransitioning || memory.ReadField("wLinkForceState") != Player.WarpingState ||
                    memory.ReadField("wWarpTransition2") != 0,
                    $"{game}: stair selection must queue Link before starting the fade.");

                // the source Link visit starts mode $01. cutscene03 sees it
                // active through visit 32, then commits the destination at 33.
                for (int visit = 1; visit <= 33; visit++)
                {
                    app.Step(1, Vector2.Zero, batched: batched);
                    int expectedGroup = visit < 33 ? 4 : 6;
                    int expectedRoom = visit < 33 ? sourceRoom : destinationRoom;
                    Vector2 expectedPosition = visit < 33 ? selected : new(40, 8);
                    if (visit < 33)
                    {
                        var fields = TasObjectSlots.Capture(session,player,true).Slots["special"][0].fields;
                        FailIf(!fields.TryGetValue("visible_flags",out var flags) || Convert.ToInt32(flags)!=sourceDrawFlags,
                            $"{game}: original source fade retains the admitted draw register at visit {visit}: {flags}/{sourceDrawFlags}.");
                    }

                    FailIf(rooms.ActiveGroup != expectedGroup || rooms.CurrentRoom.Id != expectedRoom ||
                        player.PrecisePosition != expectedPosition,
                        $"{game}: source fade visit {visit} must retain the original room and Link position until the load boundary.");
                }
            });
    }

    private static void CheckSharedWarpState(FrontendValidationRoot root, bool batched)
    {
        var engine = root._gameplaySession!;
        var rooms = engine.Rooms;
        var entities = root._gameplaySession!.Entities;
        var player = root._scene.Player;
        var transitions = engine.Transitions;
        var app = new ApplicationValidationFixture(root);
        OracleGame game = rooms.SaveData.Game;
        byte sourceMenu = rooms.RuntimeState.ReadField("wMenuDisabled");
        var native = new WarpDestinationRom(game);
        int group = rooms.ActiveGroup, room = rooms.CurrentRoom.Id;
        player.Inventory.EquipA(0); player.Inventory.EquipB(0);
        if (game == OracleGame.Seasons)
        {
            int pack = root._seasonsGameplay!.World.RoomPack(room);
            int baseline = native.ResolveSeason(rooms.SaveData,pack,0);
            int sourceSeason = (baseline + 1) & 3;
            foreach (bool preserve in new[] { false,true,false })
            {
                entities.Clear(); player.WarpTo(new(72,80));
                rooms.RuntimeState.SetField("wRoomStateModifier",(byte)sourceSeason);
                bool selectsSeason = native.Apply(group,rooms.CurrentDungeonIndex,0x80 | group | (preserve ? 0x40 : 0),room,0x54);
                int expected = selectsSeason ? native.ResolveSeason(rooms.SaveData,pack,sourceSeason) : sourceSeason;
                // the diagnostic source group is deliberately stale; native uses
                // the live room owner at applyWarpDest_b04, not that request copy.
                transitions.ApplyWarpWithFadeOut(player,new Warp(3,room,0x54,0,0,group,room,0x54,0,0,
                    PreserveDestinationSeason:preserve));
                app.Step(31,Vector2.Zero,batched:batched);
                FailIf(rooms.RuntimeState.ReadField("wRoomStateModifier") != sourceSeason,
                    "Seasons destination season must remain unchanged through source fade update 31.");
                app.Step(1,Vector2.Zero,batched:batched);
                FailIf(rooms.RuntimeState.ReadField("wRoomStateModifier") != expected ||
                    rooms.RuntimeState.ReadField("wRoomPack") != pack || rooms.RuntimeState.ReadField("wLoadingRoomPack") != pack,
                    $"Seasons: native destination bit $40 and live source identity must select season {expected}, preserve={preserve}.");
                app.Step(33,Vector2.Zero,batched:batched);
                FailIf(transitions.IsTransitioning,"Season-preserving arrival must finish through the common lifecycle.");
            }
        }
        else
        {
            foreach (int origin in new[] { 0,1 })
            {
                root.LoadDebugRoom(origin,0x39); entities.Clear(); player.WarpTo(new(40,40));
                byte originalFlags = rooms.RuntimeState.ReadField("wTilesetFlags");
                FailIf(originalFlags != rooms.CurrentRoom.TilesetFlags,
                    "The common room load must publish the imported native tileset flags before timewarp.");
                byte liveFlags = (byte)(originalFlags ^ 0x80); // declared live input change after the warp request.
                rooms.RuntimeState.SetField("wcc50",0x55);
                var age = (AgesRoomTransitionController)transitions;
                // Seed the actual source state-zero draw/geometry publication
                // in each engine, then execute the admitted normal handler
                // under the original time-warp masks without moving Link.
                player.InitializeNativeLinkCollisionProperties();
                player.PublishNativeLinkVisibility(0xc1);
                var sourceLink = new BraceletRom(rooms.CurrentRoom, player.PrecisePosition, ObjectDirection.Down, 0xff);
                sourceLink.LoadSave(rooms.SaveData);
                sourceLink.SetNativeByte(rooms.RuntimeState.FieldAddress("wWarpDestPos"), 0x22);
                sourceLink.InitializeWarpDestinationFromStateZero(WarpDestinationTransition.Basic);
                sourceLink.SetNativeByte(rooms.RuntimeState.FieldAddress("wDisabledObjects"), 0x6d);
                StageHarpWarpRequest(age, player, player.Position);
                app.Step(AgesRoomTransitionController.TimeWarpInitializeFrames + AgesRoomTransitionController.TimeWarpDissolveFrames,
                    Vector2.Zero,batched:batched,afterUpdate:() =>
                    {
                        sourceLink.SetNativeByte(rooms.RuntimeState.FieldAddress("wScrollMode"), rooms.RuntimeState.ReadField("wScrollMode"));
                        sourceLink.UpdateLinkItems(entities.FrameCounter, 0);
                        var fields = TasObjectSlots.Capture(root._gameplaySession!, player, true).Slots["special"][0].fields;
                        foreach (var (field, offset) in new (string, int)[] { ("state", 4), ("substate", 5),
                            ("visible_flags", 0x1a), ("collision_radius_y", 0x26), ("collision_radius_x", 0x27) })
                            FailIf(!fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != sourceLink[0xd000 + offset],
                                $"Timewarp source Link retains {field} {value}/{sourceLink[0xd000 + offset]}.");
                    });
                FailIf(age.TimeWarpPhaseName != "TimeWarpSetup" || rooms.RuntimeState.ReadField("wcc50") != 0x55,
                    "Ages time-warp request/dissolve must not publish the source palette selector early.");
                rooms.RuntimeState.SetField("wTilesetFlags",liveFlags);
                app.Step(1,Vector2.Zero,batched:batched);
                FailIf(rooms.RuntimeState.ReadField("wcc50") != 0x55,"The first tilemap setup update must retain the selector byte.");
                var stateNative = new TimeWarpStateRom();
                byte selector = stateNative.PublishSource(liveFlags,0x55);
                app.Step(1,Vector2.Zero,batched:batched);
                var source = age.ActiveTimeWarpEffect ?? throw new InvalidOperationException("Native source effect was not created.");
                FailIf(age.TimeWarpPhaseName != "TimeWarpSourceEffect" || rooms.RuntimeState.ReadField("wcc50") != selector ||
                    source.UsesIndoorBeamPalette != (selector == 2),"Source-effect birth must publish and capture native wcc50 from live tileset flags.");
                rooms.RuntimeState.SetField("wTilesetFlags",originalFlags);
                byte changed = (byte)(selector == 1 ? 2 : 1);
                rooms.RuntimeState.SetField("wcc50",changed);
                app.Step(4,Vector2.Zero,batched:batched);
                FailIf(source.UsesIndoorBeamPalette != (selector == 2),"An existing native effect retains its own copied var03.");
                for (int update = 0; update < 600 && age.TimeWarpPhaseName != "TimeWarpArrivalEffect"; update++)
                    app.Step(1,Vector2.Zero,batched:batched);
                byte copied = stateNative.CopyArrival(changed);
                FailIf(age.TimeWarpPhaseName != "TimeWarpArrivalEffect" || age.ActiveTimeWarpEffect is not { } arrival ||
                    ReferenceEquals(arrival,source) || arrival.UsesIndoorBeamPalette != (copied == 2) ||
                    rooms.RuntimeState.ReadField("wcc50") != changed,"Arrival effects must copy the current native selector instead of a controller's earlier snapshot.");
                for (int update = 0; update < 1000 && transitions.IsTransitioning; update++) app.Step(1,Vector2.Zero,batched:batched);
                FailIf(transitions.IsTransitioning,"Selector publication fixture must finish the same native time-warp protocol.");
            }
            root.LoadDebugRoom(group,room);
        }
        var database = WarpDatabase.For(rooms.AssetRoot);
        Warp request = default;
        bool found = false;
        for (int sourceGroup = 0; sourceGroup < 8 && !found; sourceGroup++)
        for (int sourceRoom = 0; sourceRoom < 256 && !found; sourceRoom++)
        {
            if (!database.TryGetTileWarpSource(sourceGroup,sourceRoom,0x44,out var candidate) ||
                candidate.DestinationGroup != group || candidate.SourceTransition is not (2 or 3 or 4)) continue;
            native.Apply(group,rooms.CurrentDungeonIndex,candidate.DestinationGroup,candidate.DestinationRoom,0);
            if (!rooms.HasRoom(native.Group,native.Room) || candidate.DestinationRoom == native.Room ||
                (native.Transition & 15) is not (1 or 4 or 0x0e)) continue;
            request = candidate; found = true;
        }
        FailIf(!found,$"{game}: deferred-load fixture requires an actual native indexed standing destination.");
        int expectedGroup = native.Group, expectedRoom = native.Room;
        Vector2 expectedPosition = native.Position;
        byte expectedMarker = native.SetEnteredWarpPosition((int)expectedPosition.X, (int)expectedPosition.Y);
        if ((native.Transition & 15) == 0x0e) expectedPosition.X -= 8;
        entities.Clear(); player.WarpTo(new(72,80));
        int loads = 0;
        void Loaded(int changedGroup,OracleRoomData changedRoom) => loads++;
        rooms.RoomChanged += Loaded;
        try
        {
            // a staged native source request isolates commit timing; this is
            // not a natural doorway-approach or new-content admission claim.
            transitions.ApplyWarpWithFadeOut(player,request);
            app.Step(31,Vector2.Zero,batched:batched);
            FailIf(loads != 0,"An indexed destination must remain pending through fade update 31.");
            app.Step(1,Vector2.Zero,batched:batched);
            FailIf(loads != 1 || rooms.ActiveGroup != expectedGroup || rooms.CurrentRoom.Id != expectedRoom ||
                rooms.RuntimeState.ReadField("wEnteredWarpPosition") != expectedMarker,
                $"{game}: the load boundary must resolve the native index into its actual destination room.");
            app.Step(1,Vector2.Zero,batched:batched);
            FailIf(player.PrecisePosition != expectedPosition,$"{game}: the first destination Link update must use the resolved native position/mode.");
            app.Step(32,Vector2.Zero,batched:batched);
            FailIf(transitions.IsTransitioning,"Indexed standing arrival must finish its shared lifecycle.");
        }
        finally { rooms.RoomChanged -= Loaded; }
        rooms.RuntimeState.SetField("wEnteredWarpPosition", 0x54);
        rooms.SetLoadedRoom(rooms.ActiveGroup, rooms.CurrentRoom);
        byte clearedMarker = native.ClearScrollingRoomVariables(0x54);
        FailIf(rooms.RuntimeState.ReadField("wEnteredWarpPosition") != clearedMarker || clearedMarker != 0,
            $"{game}: scrolling activation must clear the raw marker in func_49c9's shared-variable range.");
        rooms.RuntimeState.SetField("wEnteredWarpPosition", 0x54);
        rooms.Load(rooms.ActiveGroup, rooms.CurrentRoom.Id);
        FailIf(rooms.RuntimeState.ReadField("wEnteredWarpPosition") != 0,
            $"{game}: full loading must clear the same raw marker before its destination writer.");
        if (game == OracleGame.Ages) root.LoadDebugRoom(group,room);
        else root._seasonsGameplay!.DebugTravel(group,room);
        entities.Clear(); player.WarpTo(new(72,80));
        byte marker = native.SetEnteredWarpPosition(72, 80);
        transitions.DeactivateWarpAtPlayerPosition(player);
        FailIf(rooms.RuntimeState.ReadField("wEnteredWarpPosition") != marker || marker != 0x54,
            $"{game}: typed warp deactivation must publish the native packed position to the shared byte.");
        rooms.RuntimeState.SetField("wEnteredWarpPosition", 0x22);
        transitions.CheckTileWarp(player);
        FailIf(rooms.RuntimeState.ReadField("wEnteredWarpPosition") != 0xff,
            $"{game}: checking a different standing tile must clear a raw-written deactivated marker.");
        rooms.RuntimeState.SetField("wEnteredWarpPosition", marker);
        FailIf(transitions.CheckTileWarp(player) || rooms.RuntimeState.ReadField("wEnteredWarpPosition") != marker,
            $"{game}: a raw-written current tile marker must suppress warp activation and retain its byte.");
        transitions.ClearDeactivatedWarp();
        FailIf(rooms.RuntimeState.ReadField("wMenuDisabled") != sourceMenu,
            $"{game}: returning from the warp fixture must release the interrupted room script's native menu byte.");
    }
}
