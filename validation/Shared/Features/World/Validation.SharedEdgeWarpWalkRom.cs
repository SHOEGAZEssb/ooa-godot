namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedEdgeWarpWalkRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        foreach (bool pegasus in new[] { false, true })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                bool ages = game == OracleGame.Ages;
                if (ages) root.LoadDebugRoom(4, 0xbb);
                else root._seasonsGameplay!.DebugTravel(0, 0xd9);
                var session = root._gameplaySession!;
                var room = session.Rooms.CurrentRoom;
                var player = root._scene.Player;
                var memory = session.Rooms.RuntimeState;
                var transitions = session.Transitions;
                session.Entities.Clear();
                player.ClearNativeItemParents();
                player.Inventory.EquipA(0);
                player.Inventory.EquipB(0);
                player.Inventory.SetScriptedActiveRing(0xff);
                var direction = ages ? Vector2I.Down : Vector2I.Up;
                int nativeDirection = ages ? ObjectDirection.Down : ObjectDirection.Up;
                Vector2 lip = ages
                    ? new Vector2(120 + 0x94 / 256f, ScreenBoundaryController.Bottom(room) + 0x88 / 256f)
                    : new Vector2(67 + 0x94 / 256f, 6 + 0x88 / 256f);
                FailIf(!WarpDatabase.For(session.Rooms.AssetRoot).TryGetEdgeWarp(session.Rooms.ActiveGroup,
                    room.Id, direction, lip, out var warp) || warp.SourceTransition != WarpSourceTransition.LeaveScreen,
                    $"{game}: test must use an imported walking edge.");
                player.WarpTo(lip);
                player.Face(direction);
                var rom = new BraceletRom(room, lip, nativeDirection, 0xff, game: game);
                rom.LoadSave(session.Rooms.SaveData);
                // Stage the same active native seed timer in both games. A
                // walking warp must latch its speed on the initial visit.
                memory.SetField("wPegasusSeedCounter", pegasus ? (byte)1 : (byte)0);
                memory.SetField("wPegasusSeedCounter", pegasus ? (byte)2 : (byte)0, 1);
                rom.SetNativeByte(memory.FieldAddress("wPegasusSeedCounter"), pegasus ? (byte)1 : (byte)0);
                rom.SetNativeByte(memory.FieldAddress("wPegasusSeedCounter") + 1, pegasus ? (byte)2 : (byte)0);
                rom.InitializeWalkingAnimation();
                rom.SetNativeByte(memory.FieldAddress("wActiveRoom"), (byte)room.Id);
                rom.SetNativeByte(memory.FieldAddress("wActiveGroup"), (byte)session.Rooms.ActiveGroup);
                rom[0xcd00] = 1;
                rom[0xcd04] = 2;
                rom[0xcd0c] = (byte)(room.Width - 6);
                rom[0xcd0d] = (byte)(room.Height - 7);
                rom.SetNativeByte(memory.FieldAddress("wEnteredWarpPosition"), 0xff);
                memory.SetField("wScrollMode", 1);

                void Check(int visit)
                {
                    int x = (int)(player.PrecisePosition.X * 256) & 0xffff;
                    int y = (int)(player.PrecisePosition.Y * 256) & 0xffff;
                    FailIf(x != rom.Word(0xd00c) || y != rom.Word(0xd00a) ||
                        player.LinkAnimationCounter != rom[0xd020] ||
                        player.NativeNormalStateForInteraction != (rom[0xd004] == 1) ||
                        memory.ReadWramByte(0xd031) != rom[0xd031],
                        $"{game}/batch{batched}/pegasus={pegasus}/edge visit{visit}: Link {x:x4}/{y:x4} cursor " +
                        $"{memory.ReadWramByte(0xd031):x2}/{player.LinkAnimationCounter}; ROM " +
                        $"{rom.Word(0xd00c):x4}/{rom.Word(0xd00a):x4} {rom[0xd031]:x2}/{rom[0xd020]}.");
                    if (rom[0xd004] == Player.WarpingState && rom[0xd005] == 1)
                    {
                        var physical = TasObjectSlots.Capture(session, player, true).Slots["special"][0];
                        foreach (var (field, offset) in new (string, int)[]
                        {
                            ("substate", 5), ("counter1", 6), ("angle", 9), ("speed", 0x10), ("visible_flags", 0x1a)
                        })
                            FailIf(!physical.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != rom[0xd000 + offset],
                                $"{game}/batch{batched}/pegasus={pegasus}/edge visit{visit}: actual {field} {value}/{rom[0xd000 + offset]}.");
                    }
                    var dust = session.Entities.ReservedPegasusDust;
                    FailIf((dust is null) != (rom[0xdf00] == 0) || dust is not null &&
                        (dust.NativeSubid != rom[0xdf02] || dust.Substate != rom[0xdf05] ||
                        dust.NativeAnimationCounter != rom[0xdf20] || dust.NativeAnimationParameter != rom[0xdf21] ||
                        dust.Visible != ((rom[0xdf1a] & 0x80) != 0) ||
                        !dust.Clouds.SequenceEqual(Enumerable.Range(0,8).Select(offset => rom[0xdf30 + offset]).ToArray())),
                        $"{game}/batch{batched}/pegasus={pegasus}/edge visit{visit}: reserved dust must follow only native animation signals.");
                    foreach (string field in new[] { "wScrollMode", "wLinkForceState", "wDisabledObjects" })
                        FailIf(memory.ReadField(field) != rom.ReadNativeByte(memory.FieldAddress(field)),
                            $"{game}/batch{batched}/pegasus={pegasus}/edge visit{visit}: {field} differs.");
                }

                // At a legal edge warp coordinate but not yet beyond the
                // threshold, neither selector may treat the room as exited.
                transitions.CommitRoomExit(player);
                rom.SelectScreenEdgeWarp();
                FailIf(transitions.IsTransitioning || rom.ReadNativeByte(memory.FieldAddress("wLinkForceState")) != 0,
                    $"{game}: a clamped position alone must not select an edge warp.");

                var app = new ApplicationValidationFixture(root);
                bool selected = false;
                for (int visit = 0; visit <= 16; visit++)
                {
                    int phase = visit;
                    app.Step(1, visit == 0 ? (Vector2)direction : Vector2.Zero, batched: batched, afterUpdate: () =>
                    {
                        rom.UpdateLinkItems(session.Entities.FrameCounter, phase == 0 ? ages ? 0x80 : 0x40 : 0);
                        if (phase == 0)
                        {
                            rom.AdvanceScreenBoundary();
                            rom.SelectScreenEdgeWarp();
                            selected = rom.ReadNativeByte(memory.FieldAddress("wLinkForceState")) == Player.WarpingState;
                            FailIf(!selected || !transitions.IsTransitioning,
                                $"{game}: outward approach must select the imported warp on this object tail.");
                        }
                        Check(phase);
                    });
                }
                FailIf(!selected || !transitions.IsTransitioning || session.Rooms.CurrentRoom.Id != room.Id,
                    $"{game}: source walk must remain in the old room for all fifteen moves.");
            });

        // The large-room source uses the real $30 edge qualifier. Its
        // counter-zero visit requests a white fade, retaining state0a:01
        // until loadingRoom clears the physical D0 page.
        WithGameplayCheckpoint(OracleGame.Ages, (root, batched) =>
        {
            root.LoadDebugRoom(7, 0x05);
            var session = root._gameplaySession!;
            var room = session.Rooms.CurrentRoom;
            var player = root._scene.Player;
            var memory = session.Rooms.RuntimeState;
            session.Entities.Clear();
            player.ClearNativeItemParents(); player.Inventory.EquipA(0); player.Inventory.EquipB(0);
            var lip = new Vector2(48, 6);
            player.WarpTo(lip); player.Face(Vector2I.Up);
            player.InitializeNativeLinkCollisionProperties();
            player.PublishNativeLinkVisibility(0xc1);
            var rom = new BraceletRom(room,lip,ObjectDirection.Up,0xff);
            rom.LoadSave(session.Rooms.SaveData);
            rom.InitializeLinkOamVariables(); rom[0xd01a] = 0xc1;
            rom.InitializeWalkingAnimation();
            rom.SetNativeByte(memory.FieldAddress("wActiveRoom"), (byte)room.Id);
            rom.SetNativeByte(memory.FieldAddress("wActiveGroup"), 7);
            rom.SetNativeByte(memory.FieldAddress("wEnteredWarpPosition"), 0xff);
            rom[0xcd00] = 4;
            rom.SetNativeByte(memory.FieldAddress("wScreenTransitionDirection"), 0);
            rom.SetNativeByte(memory.FieldAddress("wScreenTransitionState"), 3);
            rom[0xcd0c] = (byte)(room.Width-6); rom[0xcd0d] = (byte)(room.Height-7);
            rom.SelectScreenEdgeWarp();
            bool found=WarpDatabase.For(session.Rooms.AssetRoot).TryGetEdgeWarp(7,room.Id,Vector2I.Up,lip,out var edge);
            FailIf(rom.ReadNativeByte(memory.FieldAddress("wLinkForceState")) != Player.WarpingState || !found,
                "Actual side-view edge source must queue the original walking-warp handler.");
            session.Transitions.ApplyWarp(player,edge);
            var app = new ApplicationValidationFixture(root);
            int visits=0;
            while (rom.ReadNativeByte(memory.FieldAddress("wWarpTransition2")) == 0 && visits++ < 20)
            {
                app.Step(1,Vector2.Zero,batched:batched);
                rom.UpdateLinkItems(session.Entities.FrameCounter,0);
            }
            FailIf(rom.ReadNativeByte(memory.FieldAddress("wWarpTransition2"))!=3 ||
                rom[0xd004]!=Player.WarpingState || rom[0xd005]!=1 || rom[0xd006]!=0,
                "The original side-view source must select fade from state0a:01/counter zero.");
            for (int visit=0;visit<8;visit++)
            {
                app.Step(1,Vector2.Zero,batched:batched);
                var fields=TasObjectSlots.Capture(session,player,true).Slots["special"][0].fields;
                foreach (var (field,offset) in new (string,int)[] { ("state",4),("substate",5),("counter1",6),("visible_flags",0x1a),("oam_flags",0x1c) })
                    FailIf(!fields.TryGetValue(field,out var value) || Convert.ToInt32(value)!=rom[0xd000+offset],
                        $"Side-view edge fade visit {visit}: actual retained Link {field} {value}/{rom[0xd000+offset]}.");
            }
        });

        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                bool ages = game == OracleGame.Ages;
                if (ages) root.LoadDebugRoom(4, 0xbb);
                else root._seasonsGameplay!.DebugTravel(0, 0xd9);
                var session = root._gameplaySession!;
                var room = session.Rooms.CurrentRoom;
                var memory = session.Rooms.RuntimeState;
                var player = root._scene.Player;
                var direction = ages ? Vector2I.Down : Vector2I.Up;
                Vector2 lip = ages ? new(120, ScreenBoundaryController.Bottom(room)) : new(67, 6);
                player.WarpTo(lip);
                FailIf(!WarpDatabase.For(session.Rooms.AssetRoot).TryGetEdgeWarp(
                    session.Rooms.ActiveGroup, room.Id, direction, lip, out _),
                    $"{game}: pending-text fixture requires a real edge-warp source.");
                memory.SetField("wLinkForceState", 0);
                memory.SetField("wScrollMode", 4);
                memory.SetField("wScreenTransitionState", 3);
                memory.SetField("wScreenTransitionDirection", ages ? (byte)2 : (byte)0);
                root._scene.Dialogue.ShowMessage("Pending text.", lip.Y);
                FailIf(root._scene.Dialogue.IsOpen || !root._scene.Dialogue.NativeTextActive,
                    $"{game}: rejected text must retain the main-thread request only.");
                root._scene.Dialogue.AdvanceApplicationUpdate();
                FailIf(root._scene.Dialogue.NativeTextActive, $"{game}: rejected request did not retire.");
                memory.SetField("wScrollMode", 1);
                root._scene.Dialogue.ShowMessage("Text requested before the boundary.", lip.Y);
                FailIf(!root._scene.Dialogue.NativeTextActive,
                    $"{game}: showText must immediately publish the main-thread flag.");
                memory.SetField("wScrollMode", 4);

                var native = new LinkCollisionRom(bankedStack: true, game: game);
                native[memory.FieldAddress("wScrollMode")] = 4;
                native[memory.FieldAddress("wScreenTransitionDirection")] = ages ? (byte)2 : (byte)0;
                native[memory.FieldAddress("wActiveGroup")] = (byte)session.Rooms.ActiveGroup;
                native[memory.FieldAddress("wActiveRoom")] = (byte)room.Id;
                native[memory.FieldAddress("wLinkObjectIndex")] = 0xd0;
                native[0xd000] = 3; native[0xd004] = 1;
                native[0xd00b] = (byte)lip.Y; native[0xd00d] = (byte)lip.X;
                native[memory.FieldAddress("wTextIsActive")] = 1;
                native.Call(ages ? 0x60e9 : 0x5f84, bank: 1);
                session.Transitions.CommitRoomExit(player);
                FailIf(native[memory.FieldAddress("wLinkForceState")] == Player.WarpingState ||
                    memory.ReadField("wLinkForceState") == Player.WarpingState ||
                    session.Transitions.AwaitingLinkWarpState,
                    $"{game}: pending text must suppress the edge warp: native force={native[memory.FieldAddress("wLinkForceState")]:x2}, clone force={memory.ReadField("wLinkForceState"):x2}, awaiting={session.Transitions.AwaitingLinkWarpState}.");
                native[memory.FieldAddress("wTextIsActive")] = 0;
                native.Call(ages ? 0x60e9 : 0x5f84, bank: 1);
                FailIf(native[memory.FieldAddress("wLinkForceState")] != Player.WarpingState,
                    $"{game}: the same original-ROM source must select its warp without the text request.");
                // Complete the text-thread visit against the admitted
                // scrolling mode even if this fixture has no map neighbor.
                if (!session.Transitions.ScrollActive) memory.SetField("wScrollMode", 4);
                root._scene.Dialogue.AdvanceApplicationUpdate();
                FailIf(root._scene.Dialogue.NativeTextActive || root._scene.Dialogue.IsOpen,
                    $"{game}: the following text-thread visit must discard the request.");
            });
    }
}
