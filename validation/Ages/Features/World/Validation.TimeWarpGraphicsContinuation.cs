namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateAgesHarpWarpPhysicalClearRom()
    {
        WithGameplayCheckpoint(OracleGame.Ages, (root, _) =>
        {
            var session=root._gameplaySession!;
            var rooms=session.Rooms;
            var world=session.Entities;
            var player=root._scene.Player;
            var transitions=(AgesRoomTransitionController)session.Transitions;
            root.LoadDebugRoom(1,0x09);
            world.Clear();
            player.WarpTo(new(64.9375f,84.9375f));
            var position=player.PrecisePosition;
            var memory=rooms.RuntimeState;
            var native=new BraceletRom(rooms.CurrentRoom,player.Position,ObjectDirection.Down,0xff);
            native.LoadSave(rooms.SaveData);
            LinkNativeAnimationDatabase.For(rooms.AssetRoot).Set(memory,0x10);
            native.InitializeWalkingAnimation();
            memory.SetWramByte(0xd020,1); native[0xd020]=1;
            memory.SetField("wPegasusSeedCounter",0x80);
            memory.SetField("wPegasusSeedCounter",0x02,1);
            int timer=memory.FieldAddress("wPegasusSeedCounter");
            native.SetNativeByte(timer,0x80); native.SetNativeByte(timer+1,0x02);
            var pegasus=((PlayerWorld)player.World).Satchel.Pegasus;
            world.RequestPegasusDust(pegasus,signal:false);
            native[0xdf00]=3; native[0xdf01]=0x1a;
            StageHarpWarpRequest(transitions, player, player.Position);
            native.ClearPhysicalItems();
            FailIf(!transitions.TimeWarpActive || player.PrecisePosition!=position ||
                world.ReservedPegasusDust is not null || native[0xdf00]!=0 ||
                pegasus.RawCounter!=(native.ReadNativeByte(timer)|native.ReadNativeByte(timer+1)<<8),
                "Direct Harp timewarp must clear reserved physical dust while retaining Link position and seed timer.");
            foreach(int address in new[]{0xd020,0xd021,0xd022,0xd023,0xd030,0xd031})
                FailIf(memory.ReadWramByte(address)!=native[address],
                    "Direct Harp timewarp must use native grounded WALK restart.");
        });
    }

    [Godot.IgnoreMember]
    private void ValidateAgesTimeWarpActiveLandingRom()
    {
        WithGameplayCheckpoint(OracleGame.Ages, (root, batched) =>
        {
            var session = root._gameplaySession!;
            var rooms = session.Rooms;
            var player = root._scene.Player;
            var transitions = (AgesRoomTransitionController)session.Transitions;
            var app = new ApplicationValidationFixture(root);
            foreach (bool harp in new[] { true, false })
            {
                root.LoadDebugRoom(0, 0x06);
                session.Entities.Clear();
                var landing = new TimeWarpLandingDatabase();
                var destination = rooms.GetRoom(1, 0x06);
                var point = Enumerable.Range(2, 5).SelectMany(y => Enumerable.Range(1, 8)
                    .Select(x => new Vector2(x * 16 + 8, y * 16 - 2)))
                    .First(p => landing.CanStandOnTile(destination, OracleRoomData.MetatileCenter(rooms.CurrentRoom.GetPackedPosition(p)), false) &&
                        landing.CanStandOnTile(destination, OracleRoomData.MetatileCenter(rooms.CurrentRoom.GetPackedPosition(p + new Vector2(0, 5))), false));
                player.WarpTo(point);
                player.World.UpdateActiveLinkTile(point, airborne: false);
                byte active = rooms.RuntimeState.ReadField("wActiveTilePos");
                byte center = (byte)rooms.CurrentRoom.GetPackedPosition(point);
                FailIf(active != center + 0x10, "Timewarp boundary fixture must straddle the active/center tile rows.");
                var native = new TimeWarpStateRom();
                byte expected = native.Destination(harp ? active : center, center, occupied: false);
                FailIf(native.Destination(active, center, occupied: true) != center,
                    "Occupied source active tile must fall back to Link's saved short position in the ROM.");
                if (harp) transitions.ApplyHarpTimeWarp(player, point);
                else transitions.ApplyTimePortalWarp(player, point);
                FailIf(rooms.RuntimeState.ReadField("wActiveTilePos") != (harp ? active : center),
                    "Harp must retain Link's active tile; portal contact must publish its own short position.");
                for (int visit = 0; visit < 600 && rooms.ActiveGroup != 1; visit++)
                    app.StepHostUpdates(1, Vector2.Zero, batched: batched);
                FailIf(rooms.ActiveGroup != 1 || rooms.RuntimeState.ReadField("wWarpDestPos") != expected ||
                    player.Position != OracleRoomData.MetatileCenter(expected),
                    $"Timewarp destination must match original state3 position ${expected:x2}, harp={harp}.");
                for (int visit = 0; visit < 1000 && transitions.IsTransitioning; visit++)
                    app.StepHostUpdates(1, Vector2.Zero, batched: batched);
                FailIf(transitions.IsTransitioning, "Timewarp landing fixture did not finish.");
            }
        });
    }

    [Godot.IgnoreMember]
    private void ValidateAgesTimeWarpGraphicsContinuation()
    {
        WithGameplayCheckpoint(OracleGame.Ages, (root, batched) =>
        {
            var session = root._gameplaySession!;
            var transitions = (AgesRoomTransitionController)session.Transitions;
            var rooms = session.Rooms;
            var world = session.Entities;
            var player = root._scene.Player;
            // Room 1:54 places three original Octoroks from its object
            // stream; the opposite era contains no ordinary enemy list.
            root.LoadDebugRoom(0, 0x54);
            world.Clear();
            var destination = rooms.GetRoom(1, 0x54);
            var landing = new TimeWarpLandingDatabase();
            var point = Enumerable.Range(1, 6).SelectMany(y => Enumerable.Range(1, 8)
                .Select(x => new Vector2(x * 16 + 8, y * 16 + 8)))
                .First(p => !rooms.CurrentRoom.IsSolid(p) && landing.CanStandOnTile(destination, p, false));
            player.WarpTo(point);
            int headers = rooms.RuntimeState.FieldAddress("wLoadedObjectGfx");
            for (int i = 0; i < 16; i++) rooms.RuntimeState.SetWramByte(headers + i, 0);
            StageHarpWarpRequest(transitions, player, player.Position);
            var app = new ApplicationValidationFixture(root);
            for (int frame = 0; frame < 600 && !transitions.TransitionObjectPassSuspended; frame++)
                app.StepHostUpdates(1, Vector2.Zero, batched: batched);
            byte timewarpHeader = InteractionGraphicsHeaders.For(rooms.AssetRoot).Get(0xdd, 0);
            FailIf(!session.ObjectPassSuspended || rooms.ActiveGroup != 0 ||
                !Enumerable.Range(0, 8).Any(slot => rooms.RuntimeState.ReadWramByte(headers + slot * 2) == timewarpHeader),
                "Cold native source timewarp must suspend for its own imported graphics header before room loading.");
            for (int frame = 0; frame < 600 && !(rooms.ActiveGroup == 1 && transitions.TransitionObjectPassSuspended); frame++)
                app.StepHostUpdates(1, Vector2.Zero, batched: batched);
            FailIf(!session.ObjectPassSuspended || !transitions.TransitionObjectPassSuspended || rooms.ActiveGroup != 1,
                $"Cold destination enemy must suspend actual Ages timewarp pass; phase {transitions.TimeWarpPhaseName}, " +
                $"group {rooms.ActiveGroup}, Octoroks {world.Entities<OctorokCharacter>().Count}, pending {transitions.TransitionObjectPassSuspended}, " +
                $"session pending {session.ObjectPassSuspended}.");
            byte clock = rooms.SaveData.ReadField("wPlaytimeCounter");
            int phaseFrame = transitions.TimeWarpPhaseFrame;
            Vector2 linkPosition = player.PrecisePosition;
            int transfers = 0;
            while (session.ObjectPassSuspended && transfers++ < ObjectSlotPool.Capacity)
            {
                app.StepHostUpdates(1, Vector2.Zero, batched: batched);
                FailIf(rooms.SaveData.ReadField("wPlaytimeCounter") != clock ||
                    transitions.TimeWarpPhaseFrame != phaseFrame || player.PrecisePosition != linkPosition,
                    "Timewarp graphics continuation must not repeat Link, phase logic or main-thread clock.");
            }
            byte header = EnemyDefinitionDatabase.For(rooms.AssetRoot).GraphicsHeader(EnemyId.Octorok);
            FailIf(session.ObjectPassSuspended || transfers == 0 || !Enumerable.Range(0, 8)
                .Any(slot => rooms.RuntimeState.ReadWramByte(headers + slot * 2) == header),
                "The actual timewarp continuation must finish the native Octorok header transfer.");
            app.StepHostUpdates(1, Vector2.Zero, batched: batched);
            FailIf(rooms.SaveData.ReadField("wPlaytimeCounter") != unchecked((byte)(clock + 1)),
                "The first following logical timewarp update must advance the clock once.");
            for (int visit = 0; visit < 200 && transitions.IsTransitioning; visit++)
                app.StepHostUpdates(1, Vector2.Zero, batched: batched);
            FailIf(transitions.IsTransitioning, "The preceding timewarp must finish before the next test.");
            // Execute the original warpTransition6 completion visit, with
            // its last flicker counter and the normal special-object dispatcher.
            var native = new BraceletRom(rooms.CurrentRoom, player.PrecisePosition, ObjectDirection.Down, 0xff, game: OracleGame.Ages);
            native.LoadSave(rooms.SaveData);
            native.SetNativeByte(rooms.RuntimeState.FieldAddress("wActiveGroup"), (byte)rooms.ActiveGroup);
            native.InitializeWarpArrival(6, 1);
            native[0xd004] = 0x0a; native[0xd005] = 3; native[0xd006] = 1;
            native[0xd02b] = 0;
            native.UpdateLinkItems(world.FrameCounter, 0);
            FailIf(native[0xd004] != 1 || native[0xd02b] != 0x89 ||
                player.InvincibilityFrames != unchecked((sbyte)native[0xd02b]),
                $"Ages timewarp completion must consume the first protection visit: clone {player.InvincibilityFrames}, original {unchecked((sbyte)native[0xd02b])}, state {native[0xd004]}.");

            // The past-to-present transfer has a cold male villager $3a:$03
            // and era banner. Each requests its original graphics header.
            root.LoadDebugRoom(1, 0x48);
            world.Clear();
            player.WarpTo(new(88, 72));
            transitions.ApplyTimePortalWarp(player, player.Position);
            for (int visit = 0; visit < 600 && rooms.ActiveGroup != 0; visit++)
                app.StepHostUpdates(1, Vector2.Zero, batched: batched);
            FailIf(rooms.ActiveGroup != 0 || transitions.TimeWarpPhaseName != "TimeWarpArrivalFadeIn",
                "Past-to-present timewarp must reach the native arrival handler.");
            int transfersForVillager = 0;
            app.StepHostUpdates(1, Vector2.Zero, batched: batched);
            while (session.ObjectPassSuspended && transfersForVillager++ < ObjectSlotPool.Capacity)
                app.StepHostUpdates(1, Vector2.Zero, batched: batched);
            byte villager = InteractionGraphicsHeaders.For(rooms.AssetRoot).Get(AgesInteractionId.MaleVillager, 3);
            FailIf(transfersForVillager != 2 || !Enumerable.Range(0, 8)
                .Any(slot => rooms.RuntimeState.ReadWramByte(headers + slot * 2) == villager),
                $"Past-to-present timewarp must transfer villager and era banner; actual {transfersForVillager}.");
        });
    }
}
