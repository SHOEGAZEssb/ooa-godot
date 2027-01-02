namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsPoisonMothReturn()
    {
        CheckPoisonMothEssenceReturn(false);
        CheckPoisonMothEssenceReturn(true);
    }

    private void CheckPoisonMothEssenceReturn(bool linked)
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var session = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            session.Inventory.GiveTreasure(TreasureId.Essence, 0);
            session.Inventory.GiveTreasure(TreasureId.Essence, 1);
            session.Save.SetRoomFlag(0, 0x81, 0x80);
            session.Save.SetLinkedGame(linked);
            session.Memory.SetField("wIsLinkedGame", (byte)(linked ? 1 : 0));
            session.DebugTravel(4, 0x40);
            var essence = session.Entities.Entities<DungeonEssence>().Single();
            FailIf(essence.EssenceIndex != 2 || essence.ExitWarp is not
            { SourceGroup: 4, SourceRoom: 0x40, DestinationGroup: 0, DestinationRoom: 0x60, DestinationPosition: 0x25, DestinationTransition: 1 },
                "Bright Sun must select the third Essence warp.");
            session.Link.WarpTo(new(120, 88));
            for (int i = 0; i < 200 && !session.Dialogue.IsOpen; i++) app.Step(1, Vector2.Up);
            FailIf(!session.Dialogue.IsOpen || session.Dialogue.SourceTextId != 0x0010 ||
                !session.Dialogue.CurrentMessage.Contains("Bright Sun", StringComparison.Ordinal) ||
                !session.Save.HasRoomFlag(4, 0x40, 0x20) || session.Inventory.Essences != 7,
                $"Bright Sun must grant bit 2, keep earlier Essences, and show TX_0010. Text {session.Dialogue.SourceTextId:x4}, bits {session.Inventory.Essences}. ");
            session.Dialogue.Close();
            for (int i = 0; i < 1500 && !session.Dialogue.IsOpen; i++) app.Step(1, Vector2.Zero);
            int advice = linked ? 0x1724 : 0x1709;
            FailIf(session.Rooms.ActiveGroup != 0 || session.RoomId != 0x60 || !session.Dialogue.IsOpen ||
                session.Dialogue.SourceTextId != advice || !session.Save.HasRoomFlag(0, 0x60, 0x40),
                $"Bright Sun must return to $0:60 and play TX_{advice:x4}. Got {session.Rooms.ActiveGroup}:{session.RoomId:x2}, text {session.Dialogue.SourceTextId:x4}.");
            session.Dialogue.Close();
            app.Step(180, Vector2.Zero);
            FailIf(session.DisabledObjects != 0 || session.Hud.StatusBarHidden || session.Fading,
                "Maku must return control and the HUD after the third Essence.");
            session.DebugTravel(0, 0x60);
            app.Step(180, Vector2.Zero);
            FailIf(session.Dialogue.IsOpen || session.DisabledObjects != 0 || session.Hud.StatusBarHidden,
                "The Maku cutscene must retire on a third visit to the cleared exterior.");
        }
        finally { root.Free(); }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsPoisonMothTrampoline()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            s.Inventory.GiveTreasure(TreasureId.Feather, 1);
            s.Inventory.EquipA(TreasureId.Feather);
            s.DebugTravel(4, 0x3e);
            s.Link.WarpTo(new(88, 78));
            app.Step(6, Vector2.Zero);
            void CheckLaunch(Vector2 direction, Vector2 center, bool blocked)
            {
                int sourceRoom = s.RoomId;
                app.Step(1, direction, ["attack"], ["attack"]);
                for (int tick = 0; tick < 60 && !s.Link.TrampolineActive; tick++)
                    app.Step(1, tick < 17 ? direction : Vector2.Zero);
                FailIf(!s.Link.TrampolineActive || s.Link.Position != center,
                    $"INTERAC $7c in $4:{s.RoomId:x2} must launch Link at {center}, got {s.Link.Position}.");

                // stage linkState09 immediately after trampoline_bounce copies the
                // trampoline position. Compare through rebound or warp request.
                const int linkState09 = 0x4fc4;
                var native = new LinkCollisionRom(game: OracleGame.Seasons);
                native[0xffad] = 0xd0;
                native[0xd004] = 9;
                native.Word(0xd00a, (int)(s.Link.PrecisePosition.Y * 256));
                native.Word(0xd00c, (int)(s.Link.PrecisePosition.X * 256));
                native.Word(0xd00e, s.Link.ObjectZFixed);
                native[0xd008] = (byte)OracleObjectMath.StrictCardinalDirectionIndex(s.Link.FacingVector);
                foreach (int offset in new[] { 0x20, 0x21, 0x22, 0x23, 0x30, 0x31 })
                    native[0xd000 + offset] = s.Memory.ReadWramByte(0xd000 + offset);
                native[0xcc6b] = (byte)(blocked ? 1 : 0);
                native[0xcc48]=native[0xcd17]=0xd0;
                native[0xcc49]=4; native[0xcd16]=0;
                native[0xcd0e]=80; native[0xcd0f]=48;
                // This bounded state09 fixture begins from the declared
                // launch center. Stage a common camera reset once, before
                // either handler owns motion; the native camera evolves
                // independently from this point.
                s.Transitions.ResetCamera();
                native.Call(0x4214,bank:1); // calculateCameraPosition
                native[0xcd00]=1;
                void FollowNativeCamera()
                {
                    // bank0.updateCamera only invokes updateCameraPosition
                    // while wScrollMode & $05 is nonzero. State09 launch
                    // sets zero, freezing camera even while Z changes.
                    if ((native[0xcd00]&5)!=0) native.Call(0x41bf,bank:1);
                }
                void CompareCamera()
                {
                    var current=-s.Transitions.WorldToGameplayScreen(Vector2.Zero);
                    FailIf(current!=new Vector2(native[0xffaa],native[0xffa8]),
                        $"Trampoline state09: native camera {native[0xffaa]},{native[0xffa8]} vs {current}.");
                }


                if (blocked)
                {
                    native[0xcf58] = 0x07; // trampoline pushed right from $57.
                    native[0xce68] = 0x0f; // solid south neighbor forces a west rebound.
                }
                // First normal Link visit accepts the state request without
                // dispatching its handler, then substate0 initializes speed.
                var requested = s.Link.PrecisePosition;
                app.Step(1, Vector2.Zero);
                FollowNativeCamera(); CompareCamera();
                FailIf(s.Link.PrecisePosition != requested || s.Link.ObjectZFixed != native.Word(0xd00e),
                    "Trampoline request must preserve the fractional XYZ bytes until state09 initializes.");
                native.Call(linkState09);
                FollowNativeCamera();
                app.Step(1, Vector2.Zero);
                CompareCamera();
                for (int tick = 1; tick <= 100; tick++)
                {
                    // objectGetZAboveScreen samples the moving camera on every visit.
                    native.Call(linkState09);
                    FollowNativeCamera();
                    app.Step(1, Vector2.Zero);
                    CompareCamera();
                    int z = (sbyte)native[0xd00f];
                    FailIf(s.Link.RoomWarpFallZ != z || s.Link.BodyDrawOffsetY != z ||
                        s.Link.RoomWarpFallCollapsed != (native[0xd005] is 3 or 4) ||
                        s.Link.ObjectZFixed != unchecked((short)native.Word(0xd00e)) ||
                        s.Memory.ReadWramByte(0xd030) != native[0xd030] || s.Link.LinkAnimationCounter != native[0xd020],
                        $"linkState09 update {tick} at {center}, substate ${native[0xd005]:x2}, expected Z {z}, got {s.Link.RoomWarpFallZ}, draw offset {s.Link.BodyDrawOffsetY}.");
                    if (blocked && native[0xd005] == 6) return;
                    if (!blocked && native[0xcc67] == 3)
                    {
                        FailIf(!s.Transitions.IsTransitioning || z >= 0, "Open ceiling must initiate the warp above the screen.");
                        // The original request ends with the first whiteout
                        // palette visit (offset 1). The actual native thread
                        // must finish before the following cutscene03 load.
                        var palette = new BraceletRom(s.Room, s.Link.PrecisePosition,
                            OracleObjectMath.StrictCardinalDirectionIndex(s.Link.FacingVector), 0xff, game: OracleGame.Seasons);
                        palette.SetNativeByte(0xc4ab, 1); palette.SetNativeByte(0xc4ac, 1);
                        palette.SetNativeByte(0xc2ff, 1);
                        int fade = 0;
                        while (palette.ReadNativeByte(0xc4ab) != 0 && fade++ < 60)
                        {
                            FailIf(s.Link.BodyDrawOffsetY != z || s.RoomId != sourceRoom,
                                $"Link height or room changed before native fade visit {fade}.");
                            palette.AdvancePaletteThread();
                            app.Step(1, Vector2.Zero);
                        }
                        FailIf(palette.ReadNativeByte(0xc4ab) != 0 || s.RoomId != sourceRoom,
                            "Native terminal white palette visit must retain the source room.");
                        app.Step(1, Vector2.Zero);
                        FailIf(s.RoomId == sourceRoom, "Native next cutscene03 visit must load the destination.");
                        return;
                    }
                }
                throw new InvalidOperationException($"linkState09 did not reach the expected ceiling outcome at {center}.");
            }

            CheckLaunch(Vector2.Up, new(88, 56), blocked: false);
            FailIf(s.RoomId != 0x4d, $"Trampoline $35 must send Link to $4:4d. Got $4:{s.RoomId:x2}.");
            // The real destination is now loaded, before the first Link
            // handler. Execute the clean ROM's warpTransition6 with the
            // same input and collision map through its steerable arrival.
            var arrival = new BraceletRom(s.Room, s.Link.PrecisePosition,
                OracleObjectMath.StrictCardinalDirectionIndex(s.Link.FacingVector), 0xff, game: OracleGame.Seasons);
            arrival.LoadSave(s.Save);
            arrival.SetNativeByte(s.Memory.FieldAddress("wLinkAngle"), 8);
            arrival.InitializeWarpArrival(6, 0);
            app.Step(1, Vector2.Right);
            void CheckArrival(int visit)
            {
                FailIf(s.Link.PrecisePosition != new Vector2(arrival.Word(0xd00c), arrival.Word(0xd00a)) / 256 ||
                    s.Link.ObjectZFixed != unchecked((short)arrival.Word(0xd00e)) ||
                    OracleObjectMath.StrictCardinalDirectionIndex(s.Link.FacingVector) != arrival[0xd008] ||
                    s.Memory.ReadWramByte(0xd030) != arrival[0xd030] || s.Link.LinkAnimationCounter != arrival[0xd020],
                    $"warpTransition6 arrival visit{visit}: clone XYZ {s.Link.PrecisePosition}/{s.Link.ObjectZFixed}, " +
                    $"native {arrival.Word(0xd00c):x4}/{arrival.Word(0xd00a):x4}/{arrival.Word(0xd00e):x4}.");
            }
            int arrivalVisits = 1;
            CheckArrival(arrivalVisits);
            while (arrivalVisits < 34 && arrival[0xd004] == 0x0a)
            {
                // One diagonal visit guarantees nonzero low XY bytes at landing.
                // The native transition finishes the existing D0 without truncating them.
                bool diagonal=arrivalVisits==5;
                arrival.SetNativeByte(s.Memory.FieldAddress("wLinkAngle"),diagonal?(byte)12:(byte)8);
                arrival.UpdateLinkItems(s.Entities.FrameCounter, diagonal?(byte)0x90:(byte)0x10);
                app.Step(1, diagonal?new Vector2(1,1):Vector2.Right);
                CheckArrival(++arrivalVisits);
            }
            if (arrivalVisits < 34) app.Step(34 - arrivalVisits, Vector2.Right);
            app.Step(80, Vector2.Zero);
            FailIf(s.RoomId != 0x4d || s.Transitions.IsTransitioning || s.Link.TrampolineActive || s.Link.ObjectZHigh != 0,
                $"Warp transition $06 must land Link and return control. Room {s.RoomId:x2}, Link {s.Link.Position}.");
            s.Link.WarpTo(new(88, 72));
            for (int tick = 0; tick < 180 && s.RoomId == 0x4d; tick++) app.Step(1, Vector2.Up);
            app.Step(150, Vector2.Zero);
            FailIf(s.RoomId != 0x3e || s.Transitions.IsTransitioning || s.Link.TrampolineActive || s.Link.Position.Y <= 64,
                $"Falling onto the trampoline must rebound onto the adjacent floor. Room {s.RoomId:x2}, Link {s.Link.Position}.");
            s.DebugTravel(4, 0x3f);
            s.Link.WarpTo(new(104, 88));
            app.Step(6, Vector2.Zero);
            app.Step(64, Vector2.Right);
            app.Step(12, Vector2.Zero);
            FailIf(s.Room.Layout[0x57] != 0xa0 || s.Room.Layout[0x58] != 0x07,
                $"Push must move the trampoline one tile. Link {s.Link.Position}, tiles {s.Room.Layout[0x57]:x2}/{s.Room.Layout[0x58]:x2}.");
            s.Link.WarpTo(new(114, 88));
            app.Step(6, Vector2.Zero);
            CheckLaunch(Vector2.Right, new(136, 88), blocked: true);
            app.Step(150, Vector2.Zero);
            FailIf(s.RoomId != 0x3f || s.Link.TrampolineActive || s.Link.Position.X >= 128,
                $"Blocked ceiling at $58 must rebound toward the vacant $57. Link {s.Link.Position}.");

            // cutscene03 sets SCROLLMODE_01 before enemyBoss_initializeRoom.
            // Mothula must leave warpTransition6 in control until Link lands.
            s.DebugTravel(4, 0x43);
            s.Link.WarpTo(new(120, 110));
            app.Step(6, Vector2.Zero);
            CheckLaunch(Vector2.Up, new(120, 88), blocked: false);
            FailIf(s.RoomId != 0x53, $"Trampoline $4:43 at $57 must lead to Mothula, got $4:{s.RoomId:x2}.");
            var boss = s.Entities.Entities<MothulaCharacter>().Single();
            bool sawArrival = false;
            for (int tick = 0; tick < 90 && s.Transitions.IsTransitioning; tick++)
            {
                app.Step(1, Vector2.Right);
                if (boss.State == 0) continue;
                sawArrival |= s.Link.RoomWarpFallZ < 0;
                FailIf((s.Memory.ReadField("wScrollMode") & 0x7f) != 1 || s.Memory.ReadField("wLinkForceState") != 0,
                    $"Mothula entry +{tick} must preserve warpTransition6. Scroll ${s.Memory.ReadField("wScrollMode"):x2}, forced state ${s.Memory.ReadField("wLinkForceState"):x2}.");
            }
            FailIf(!sawArrival || s.Transitions.IsTransitioning || s.Link.ObjectZHigh != 0 ||
                !s.Link.NativeNormalStateForInteraction || s.Link.Position.X <= 120 || s.RoomId != 0x53,
                $"Expected a steerable landing in Mothula's arena. Room $4:{s.RoomId:x2}, Link {s.Link.Position}.");
            for (int tick = 0; tick < 140 && boss.State == 8 && s.RoomId == 0x53; tick++)
                app.Step(1, Vector2.Zero);
            FailIf(s.RoomId != 0x53 || boss.State != 9,
                $"Expected Mothula to finish descending. Room $4:{s.RoomId:x2}, Link {s.Link.Position}, boss state ${boss.State:x2}, z {boss.ZHigh}.");
        }
        finally { root.Free(); }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsPoisonMothRewardsRom() => CheckSeasonsDungeonRewardsRom(3, 0x48, 0x53);

    [Godot.IgnoreMember]
    private void ValidateSeasonsEarlyDungeonRewardsRom()
    {
        CheckSeasonsDungeonRewardsRom(1, 0x0b, 0x12);
        CheckSeasonsDungeonRewardsRom(2, 0x21, 0x29);
    }

    private void CheckSeasonsDungeonRewardsRom(int dungeon, int miniboss, int boss)
    {
        const int portal = 0x7e, group4Flags = 0xc900;
        bool hasStairs = dungeon == 3;
        foreach (int room in new[] { miniboss, boss })
        {
            var root = StartSeasonsAfterImpa(false);
            try
            {
                var s = root._seasonsGameplay!;
                var app = new ApplicationValidationFixture(root);
                s.DebugTravel(4, room);
                s.Link.WarpTo(hasStairs ? new(120, 136) : new(56, 88));
                // hold enemies and present the same enemy-count boundary to
                // both interpreters. The combat scenarios cover its producer.
                s.Memory.SetField("wDisabledObjects", 4);
                var script = s.Entities.InteractionSlots.OccupiedSlots()
                    .Single(slot => slot.Entity is SeasonsDungeonScriptRoomEntity);
                int at = 0xd040 + script.Index * 256;
                int stairs = room == miniboss ? 0x9d : 0x14;
                int reward = room == miniboss ? portal : InteractionId.Treasure;
                var native = new BraceletRom(s.Room, s.Link.Position, 0, 0xff, game: OracleGame.Seasons);
                native.LoadSave(s.Save);
                native.LoadDungeon(dungeon);
                native.SetNativeByte(s.Memory.FieldAddress("wActiveGroup"), 4);
                native.SetNativeByte(s.Memory.FieldAddress("wActiveRoom"), (byte)room);
                native.SetNativeByte(s.Memory.FieldAddress("wScrollMode"), 1);
                if (dungeon == 5)
                {
                    // group4Map8c and group4Mapa2 place the two shutters before INTERAC $20.
                    // Preserve their physical slots so spawnitem gets the same first update.
                    native[0xd240] = native[0xd340] = 1;
                    native[0xd241] = native[0xd341] = 0x1e;
                    native[0xd242] = 8;
                    native[0xd24b] = 7;
                    native[0xd342] = (byte)(room == boss ? 10 : 11);
                    native[0xd34b] = (byte)(room == boss ? 0xa7 : 0x50);
                    native[0xd440] = 1;
                    native[0xd441] = InteractionId.DungeonScript;
                    native[0xd442] = (byte)(room == boss ? 3 : 2);
                    native[0xd44b] = 0x58;
                    native[0xd44d] = 0x78;
                }
                else
                    foreach (int offset in new[] { 0, 1, 2, 11, 13 })
                        native[at + offset] = s.Memory.ReadWramByte(at + offset);
                CompareDungeonScriptTasSlot(root._gameplaySession!, s.Link, native, at, "Seasons native dungeon script allocation");
                bool Spawned(int id) => Enumerable.Range(2, ObjectSlotPool.Capacity - 2)
                    .Any(i => native[0xd040 + i * 256] != 0 && native[0xd041 + i * 256] == id);
                bool puffSeen = false, rewardSeen = false;
                for (int tick = 0; tick < 80; tick++)
                {
                    if (tick == 3) s.Entities.SetNativeRoomEnemyCount(0);
                    native.SetNativeByte(s.Memory.FieldAddress("wNumEnemies"), dungeon >= 4 ? (byte)(tick < 3 ? 1 : 0) : (byte)s.Entities.RoomEnemyCount);
                    native.AdvanceInteractions(s.FrameCounter);
                    app.Step(1, Vector2.Zero);
                    bool puff = s.Entities.Entities<StationaryDebrisEffect>().Any();
                    bool spawned = room == miniboss ? s.Entities.Entities<MinibossPortal>().Any() :
                        s.Entities.Entities<GroundTreasurePickup>().Any();
                    bool ended = s.Entities.InteractionSlots.Resolve(script.Index) != script.Entity;
                    // a later interaction can reuse the retired page in this same pass.
                    bool nativeEnded = native[at] == 0 || native[at + 1] != InteractionId.DungeonScript;
                    if (!ended)
                        CompareDungeonScriptTasSlot(root._gameplaySession!, s.Link, native, at, $"Seasons dungeon script tick {tick}");
                    int flags = s.Save.GetRoomFlags(4, room);
                    FailIf(puff != Spawned(InteractionId.Puff) || spawned != Spawned(reward) ||
                        flags != native[group4Flags + room] || ended != nativeEnded ||
                        hasStairs && s.Room.Layout[stairs] != native[0xcf00 + stairs] ||
                        !ended && s.Memory.ReadWramByte(at + 6) != native[at + 6],
                        $"INTERAC $20 in $4:{room:x2} tick {tick}: puff {puff}/{Spawned(InteractionId.Puff)}, " +
                        $"flags ${flags:x2}/${native[group4Flags + room]:x2}, reward {spawned}/{Spawned(reward)}, stairs ${s.Room.Layout[stairs]:x2}/${native[0xcf00 + stairs]:x2}, " +
                        $"wait {s.Memory.ReadWramByte(at + 6)}/{native[at + 6]}, ended {ended}/{nativeEnded}, page ${native[at + 1]:x2}.");
                    puffSeen |= puff;
                    rewardSeen |= spawned;
                    if (ended) break;
                }
                FailIf(hasStairs && !puffSeen || !rewardSeen || s.Entities.InteractionSlots.Resolve(script.Index) == script.Entity,
                    $"INTERAC $20 in $4:{room:x2} must create its reward and retire (puff={puffSeen}).");
                if (hasStairs) continue;
                FailIf(!s.Save.HasRoomFlag(4, room, OracleSaveData.RoomFlag80), $"Uncleared room $4:{room:x2}.");
                Reload();
                if (room == miniboss)
                {
                    FailIf(s.Entities.Entities<MinibossPortal>().Count != 1,
                        $"Expected one persistent miniboss portal in $4:{room:x2}.");
                    continue;
                }
                var heart = s.Entities.Entities<GroundTreasurePickup>().Single();
                FailIf(heart.Position != new Vector2(0x78, dungeon is 1 or 4 or 5 ? 0x58 : 0x88),
                    $"Uncollected heart in $4:{room:x2} returned at {heart.Position}.");
                s.Save.SetRoomFlag(4, room, OracleSaveData.RoomFlagItem);
                Reload();
                FailIf(s.Entities.Entities<GroundTreasurePickup>().Any(), $"Collected heart respawned in $4:{room:x2}.");

                void Reload()
                {
                    s.DebugTravel(4, room);
                    s.Link.WarpTo(new(56, 88));
                    app.Step(40, Vector2.Zero);
                    FailIf(s.Entities.EntityAdapters<SeasonsDungeonScriptRoomEntity>().Any(),
                        $"INTERAC $20 did not retire on re-entry to $4:{room:x2}.");
                }
            }
            finally { root.Free(); }
        }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsPoisonMothBoss()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            s.DebugTravel(4, 0x53);
            Vector2 waitingPoint = new(120, 136);
            s.Link.WarpTo(waitingPoint);
            void WaitOnFloor()
            {
                // Use ordinary input to recover toward the safe floor strip
                // after a child or flame pushes Link away from the waiting point.
                Vector2 delta = waitingPoint - s.Link.Position;
                app.Step(1, new Vector2(Math.Abs(delta.X) > 3 ? Math.Sign(delta.X) : 0,
                    Math.Abs(delta.Y) > 3 ? Math.Sign(delta.Y) : 0));
            }
            var boss = s.Entities.Entities<MothulaCharacter>().Single();
            bool attack = false;
            for (int tick = 0; tick < 2400; tick++)
            {
                s.Inventory.RefillHealth();
                WaitOnFloor();
                attack |= s.Entities.Entities<MothulaChildCharacter>().Any() || s.Entities.Entities<MothulaFlameRoomEntity>().Any();
                if (attack && boss.State == 14) break;
            }
            FailIf(!attack, $"Mothula must complete an attack. State {boss.State}, position {boss.Position}, z {boss.ZHigh}.");
            s.Inventory.GiveTreasure(TreasureId.Sword, 1);
            s.Inventory.EquipA(TreasureId.Sword);
            for (int tick = 0; tick < 12000 && boss.Health > 0; tick++)
            {
                s.Inventory.RefillHealth();
                if (boss.State == 14)
                {
                    // Approach from the arena centre, not toward the edge/pit.
                    // The boss's legitimate movement may change which side is safe.
                    var side = boss.Position.X < 120 ? Vector2.Right : Vector2.Left;
                    s.Link.WarpTo(boss.Position.Floor() + side * 17);
                    s.Link.Face((Vector2I)(-side));
                    app.Step(2, Vector2.Zero);
                    app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
                    // Complete the sword collision before returning to the
                    // staged safe waiting point; do not idle beside the pit
                    // through an entire hostile-child or flame attack.
                    app.Step(10, Vector2.Zero);
                    s.Link.WarpTo(waitingPoint);
                    for (int wait = 0; wait < 24; wait++) WaitOnFloor();
                }
                else WaitOnFloor();
                FailIf(s.RoomId != 0x53, $"Link fell out of Mothula's arena to ${s.RoomId:x2} at tick {tick}, boss state {boss.State}, Link {s.Link.Position}.");
            }
            FailIf(boss.Health != 0, $"Sword hits during Mothula's rest must defeat the boss. Health {boss.Health}, state {boss.State}.");
            s.Link.WarpTo(new(120, 136));
            app.Step(420, Vector2.Zero);
            FailIf(!s.Save.HasRoomFlag(4, 0x53, 0x80) || !s.Save.HasRoomFlag(4, 0x43, 0x80) ||
                s.Room.Layout[0x14] != 0x45 || s.Entities.RoomEnemyCount != 0,
                $"Mothula death must open stairs and clear both floors. Count {s.Entities.RoomEnemyCount}, stairs {s.Room.Layout[0x14]:x2}.");
            var heart = s.Entities.Entities<GroundTreasurePickup>().Single();
            FailIf(heart.Position != new Vector2(120, 32), $"D3 heart at {heart.Position}.");
            s.Link.WarpTo(new(120, 44));
            app.Step(16, Vector2.Up);
            FailIf(!s.Save.HasRoomFlag(4, 0x53, OracleSaveData.RoomFlagItem), "D3 heart must set its room flag.");
            if (s.Dialogue.IsOpen) s.Dialogue.Close();
            app.Step(120, Vector2.Zero);
            s.DebugTravel(4, 0x53);
            app.Step(8, Vector2.Zero);
            FailIf(s.Room.Layout[0x14] != 0x45 || s.Entities.Entities<MothulaCharacter>().Any(),
                $"Mothula must stay defeated and stairs open. Tile {s.Room.Layout[0x14]:x2}.");

            // PART $42 accepts collision types $02/$03 but not the wooden shield.
            s.Link.WarpTo(new(88, 88));
            s.Link.Face(Vector2I.Right);
            foreach (int level in new[] { 1, 2, 3 })
            {
                s.Inventory.GiveTreasure(TreasureDatabase.For(SeasonsGameContent.AssetRoot).GetObject($"TREASURE_OBJECT_SHIELD_0{level - 1}"));
                s.Inventory.EquipA(TreasureId.Shield);
                s.Link.UpdateShieldForValidation(attackHeld: true, itemHeld: false);
                var edge = new Vector2(s.Link.ShieldCollisionBounds.End.X + 2, s.Link.ShieldCollisionBounds.GetCenter().Y);
                var flame = s.Entities.Spawn<MothulaFlameRoomEntity>(new MothulaFlameSpawn(edge, -6, false, Angle: 4));
                var frame = new RoomEntityFrame(s.Link, s.Entities.FrameCounter, false);
                flame.UpdateFrame(frame, []);
                flame.HandleLinkContact(s.Link);
                FailIf(flame.Finished, "PART $42 must wait for its next update to delete after contact.");
                flame.UpdateFrame(frame, []);
                FailIf(flame.Finished != (level >= 2), $"PART $42 shield level {level} gave the wrong deletion result.");
                s.Entities.RetireEntity(flame);
            }
            s.Link.WarpTo(new(72, 40));
            for (int tick = 0; tick < 160 && s.RoomId == 0x53; tick++) app.Step(1, Vector2.Up);
            app.Step(100, Vector2.Zero);
            FailIf(s.RoomId != 0x43 || s.Room.IsSolid(new(120, 8)),
                $"Stairs must descend to the open Essence door. Room {s.RoomId:x2}, tile {s.Room.Layout[7]:x2}.");
            s.Link.WarpTo(new(120, 24));
            for (int tick = 0; tick < 150 && s.RoomId == 0x43; tick++) app.Step(1, Vector2.Up);
            FailIf(s.RoomId != 0x40, "Cleared north shutter must admit Link to Bright Sun.");
        }
        finally { root.Free(); }
    }

    private static void EnterOmuaiRoom(SeasonsGameplaySession s)
    {
        s.Inventory.GiveTreasure(TreasureId.Bracelet, 1);
        s.Inventory.GiveTreasure(TreasureId.Sword, 1);
        s.Inventory.EquipA(TreasureId.Bracelet);
        s.DebugTravel(4, 0x48);
        s.Link.WarpTo(new(200, 104));
    }

    private static void ThrowOmuai(SeasonsGameplaySession s, ApplicationValidationFixture app, OmuaiCharacter boss)
    {
        for (int tick = 0; tick < 900 && !boss.Grabbable; tick++)
        {
            s.Inventory.RefillHealth();
            app.Step(1, Vector2.Zero);
        }
        if (!boss.Grabbable) throw new InvalidOperationException($"Omuai must surface. States {string.Join(',', s.Entities.Entities<OmuaiCharacter>().Select(o => o.State))}, shutter {s.Memory.ReadField("wcc93")}.");
        var side = boss.Position.X < 120 ? Vector2.Right : Vector2.Left;
        s.Link.WarpTo(boss.Position.Floor() + side * 14);
        s.Link.Face((Vector2I)(-side));
        app.Step(1, Vector2.Zero);
        app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
        app.Step(24, Vector2.Zero);
        FailIf(!s.Link.IsCarryingObject || boss.State != 2, $"Bracelet must lift Omuai. State {boss.State}, Link {s.Link.Position}, boss {boss.Position}.");
        app.Step(1, side, ["attack"], ["attack"]);
        for (int tick = 0; tick < 80 && boss.State == 2; tick++) app.Step(1, Vector2.Zero);
        FailIf(boss.State != 12, $"Omuai must be exposed after a throw. State {boss.State}, position {boss.Position}.");
        s.Inventory.EquipA(TreasureId.Sword);
    }

    private static void SwingAtOmuai(SeasonsGameplaySession s, ApplicationValidationFixture app, OmuaiCharacter boss)
    {
        s.Inventory.RefillHealth();
        var direction = boss.Position.Y < 88 ? Vector2.Down : Vector2.Up;
        s.Link.WarpTo(boss.Position.Floor() + direction * 16);
        s.Link.Face((Vector2I)(-direction));
        app.Step(1, Vector2.Zero);
        app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
        app.Step(34, Vector2.Zero);
    }

    private async System.Threading.Tasks.Task ValidateSeasonsPoisonMothOmuaiReturnRom()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            EnterOmuaiRoom(s);
            var allocated = s.Entities.EnemySlots.OccupiedSlots()
                .Where(slot => slot.Entity.Node is OmuaiCharacter).ToArray();
            FailIf(allocated.Length != 3, "Expected three original Omuai placements.");
            var initialization = SharedNativeEnemyReference(s.Rooms, s.Link, SeasonsEnemyId.Omuai);
            initialization.LoadDungeon(3);
            initialization.SetNativeByte(s.Memory.FieldAddress("wScrollMode"), 1);
            initialization.SetNativeByte(s.Memory.FieldAddress("wNumEnemies"), (byte)allocated.Length);
            foreach (var (entity, index) in allocated)
            {
                var actor = (OmuaiCharacter)entity.Node;
                int at = 0xd080 + index * 0x100;
                initialization[at] = 0x11;
                initialization[at + 1] = SeasonsEnemyId.Omuai;
                initialization[at + 11] = (byte)actor.Position.Y;
                initialization[at + 13] = (byte)actor.Position.X;
                FailIf(actor.Health != initialization[at + 0x29] || !actor.InitializationPending || actor.Visible,
                    $"Omuai slot {index} must remain uninitialized until the enemy update.");
            }
            app.Step(1, Vector2.Zero);
            initialization.AdvanceEnemies(s.Entities.FrameCounter);
            foreach (var (entity, index) in allocated)
            {
                var actor = (OmuaiCharacter)entity.Node;
                int at = 0xd080 + index * 0x100;
                FailIf(actor.Health != initialization[at + 0x29] || actor.State != initialization[at + 4],
                    $"Omuai slot {index} first dispatch health/state {actor.Health}/{actor.State}, original {initialization[at + 0x29]}/{initialization[at + 4]}.");
            }
            var boss = s.Entities.Entities<OmuaiCharacter>().First();
            ThrowOmuai(s, app, boss);
            int health = boss.Health;
            s.Link.WarpTo(new(200, 104));
            var adapter = s.Entities.EntityAdapters<CarryableBossRoomEntity>().Single(a => a.Node == boss);
            // Stage a real descending hop. The native sword child is at
            // zh=-2; the inclusive lower edge is enemy zh=-9. The original
            // height handler and collision scan independently determine the
            // first update that permits the nonlethal damaging hit.
            for (int tick = 0; tick < 140; tick++)
            {
                int speed = SomariaPrivate<int>(boss, "_speedZ");
                if (boss.ZFixed >> 8 < -9 && (boss.ZFixed + speed) >> 8 >= -9) break;
                app.Step(1, Vector2.Zero);
            }
            int speedZAtContact = SomariaPrivate<int>(boss, "_speedZ");
            FailIf(boss.State != 12 || boss.ZFixed >> 8 >= -9 || (boss.ZFixed + speedZAtContact) >> 8 < -9,
                "Omuai must reach the original descending sword height boundary.");
            var nativeHit = new LinkCollisionRom(bankedStack: true, game: OracleGame.Seasons);
            nativeHit[0xffac] = 0x80;
            nativeHit[0xd080] = 0x33; nativeHit[0xd081] = SeasonsEnemyId.Omuai;
            nativeHit[0xd084] = 12; nativeHit[0xd0a4] = 0xf2; nativeHit[0xd0a5] = 0x42;
            nativeHit[0xd0a6] = nativeHit[0xd0a7] = 6;
            nativeHit[0xd0a9] = (byte)health;
            Vector2 item = boss.Position.Floor();
            nativeHit[0xd08b] = nativeHit[0xd60b] = (byte)item.Y;
            nativeHit[0xd08d] = nativeHit[0xd60d] = (byte)item.X;
            nativeHit.Word(0xd08e, boss.ZFixed);
            nativeHit.Word(0xd094, speedZAtContact);
            nativeHit[0xd600] = 3; nativeHit[0xd601] = 5; nativeHit[0xd604] = 1;
            nativeHit[0xd60f] = 0xfe; nativeHit[0xd624] = 0x84;
            nativeHit[0xd626] = 6; nativeHit[0xd627] = 9; nativeHit[0xd628] = 0xfe;
            var bounds = new Rect2(item - new Vector2(9, 6), new(18, 12));
            nativeHit.Call(0x41b9, bank: 7);
            FailIf(nativeHit[0xd0a9] != health, "Original collision must reject the pre-dispatch height.");
            s.Entities.ApplySwordHit(bounds, item, 2, EnemyKnockbackStrength.Low, itemZ: -2);
            FailIf(boss.Health != health, "The sword must defer damage until after the enemy's object visit.");
            nativeHit[0xffac] = 0x80;
            nativeHit.Call(0x1f04, bank: 0, angle: 0x12);
            adapter.UpdateFrame(new(s.Link, s.Entities.FrameCounter, false), []);
            FailIf(boss.ZFixed != unchecked((short)nativeHit.Word(0xd08e)),
                "Omuai must reach the same native Z before collision.");
            nativeHit.Call(0x41b9, bank: 7);
            s.Entities.ResolvePostObjectCollisions(s.Link);
            FailIf(nativeHit[0xd0a9] != health - 2 || boss.Health != nativeHit[0xd0a9] ||
                boss.InvincibilityCounter != nativeHit[0xd0ab] || !boss.NativeHitPending,
                $"Omuai sword contact at native boundary: health {boss.Health}/{nativeHit[0xd0a9]}, invincibility {boss.InvincibilityCounter}/{nativeHit[0xd0ab]}.");
            FailIf(s.Entities.EnemySlots.IndexOf(adapter) != 0, "Omuai shadow fixture expects enemy page $d0.");
            bool sawHopShadow = false;
            for (int tick = 0; tick < 140 && boss.State == 12; tick++)
            {
                // bank0._drawObjectTerrainEffects tests frame XOR object page.
                bool expectedShadow = boss.ZFixed < 0 && ((s.Entities.FrameCounter ^ 0xd0) & 1) != 0;
                FailIf(boss.TerrainShadowDrawn != expectedShadow,
                    $"Omuai hop +{tick} at z{boss.ZFixed} expected shadow {expectedShadow}.");
                sawHopShadow |= boss.TerrainShadowDrawn;
                app.Step(1, Vector2.Zero);
            }
            FailIf(!sawHopShadow || boss.GetChildren().OfType<ObjectTerrainShadow>().Count() != 1,
                "Omuai must cast one shared terrain shadow while hopping.");
            FailIf(boss.State != 13, $"Expected Omuai's return jump, got state ${boss.State:x2}.");

            // enter enemyCode72@normalStatus after @stateC sets speedZ. The
            // other two slots can change pool availability until @stateD lands.
            const int normalStatus = 0x4a2e, enemyBank = 0x0e, layout = 0xcf00;
            const int state = 0xd084, y = 0xd08a, x = 0xd08c, z = 0xd08e, speedZ = 0xd094;
            var native = new LinkCollisionRom(game: OracleGame.Seasons);
            native[0xffac] = 0x80;
            native[0xffad] = 0xd0;
            native[0xd081] = SeasonsEnemyId.Omuai;
            native[state] = 13;
            native[0xd09a] = 0xc1; // objectSetVisiblec1 persists from the lift through @stateD.
            const int getObjectPositionOnScreen = 0x0f50, terrainEffectsSize = 0xff9e, frameCounter = 0xcc00;
            native[0xd0b5] = 1; // hit, so skip the extra hops around the pool.
            var start = OracleObjectPosition.FromPixels(boss.Position);
            native.Word(y, start.YFixed);
            native.Word(x, start.XFixed);
            native.Word(z, boss.ZFixed);
            native.Word(speedZ, -0x180);

            int drawnHeight = boss.ZFixed >> 8;
            boss.Draw += () => drawnHeight = boss.ZFixed >> 8;
            bool walked = false, dived = false;
            for (int tick = 1; tick <= 240 && boss.State != 9; tick++)
            {
                if (boss.State == 13)
                    for (int i = 0; i < s.Room.Layout.Length; i++) native[layout + i] = s.Room.Layout[i];
                native.Call(normalStatus, bank: enemyBank);
                app.Step(1, Vector2.Zero);
                var expected = new OracleObjectPosition((ushort)native.Word(y), (ushort)native.Word(x));
                int height = (short)native.Word(z);
                FailIf(boss.State != native[state] || boss.Position != expected.PrecisePosition || boss.ZFixed != height,
                    $"Omuai return +{tick} expected ${native[state]:x2} {expected.PrecisePosition} z{height}, got ${boss.State:x2} {boss.Position} z{boss.ZFixed}.");
                native[frameCounter] = (byte)s.Entities.FrameCounter;
                native[terrainEffectsSize] = 0;
                native.Call(getObjectPositionOnScreen, dataAddress: y + 1);
                FailIf(boss.TerrainShadowDrawn != (native[terrainEffectsSize] != 0),
                    $"Omuai return +{tick} in ${boss.State:x2} disagrees with the ROM shadow queue at z{height}.");
                walked |= boss.State == 14;
                dived |= boss.State == 17;
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                FailIf(boss.Visible != (boss.State != 9) || boss.Visible && drawnHeight != (height >> 8),
                    $"Omuai return +{tick} in ${boss.State:x2} drew z{drawnHeight}, expected {height >> 8}, visible {boss.Visible}.");
            }
            FailIf(!walked || !dived || boss.State != 9 || boss.Visible, "Omuai must walk, dive and disappear underwater.");
        }
        finally { root.Free(); }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsOmuaiEdgeHopRom()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            EnterOmuaiRoom(s);
            app.Step(1, Vector2.Zero);
            var boss = s.Entities.Entities<OmuaiCharacter>().First();
            ThrowOmuai(s, app, boss);
            s.Link.WarpTo(new(200, 104));
            for (int tick = 0; tick < 320 && boss.State != 14; tick++) app.Step(1, Vector2.Zero);
            FailIf(boss.State != 14, "The original pool-edge walk must precede the leap.");
            Vector2 previousTarget = SomariaPrivate<Vector2>(boss, "_target");
            int edge = (SomariaPrivate<int>(boss, "_edge") + 1) & 3;
            var hops = new PoisonMothData(s.Room.AssetRoot).Hops;
            var nativeHopTarget = new LinkCollisionRom(game: OracleGame.Seasons);
            nativeHopTarget.Word(0xd0b2, ((int)previousTarget.X << 8) | (int)previousTarget.Y);
            nativeHopTarget[0xc2a0] = (byte)hops[edge*2];
            nativeHopTarget[0xc2a1] = (byte)hops[edge*2+1];
            nativeHopTarget.Call(0x2362, bank: 0, objectOffset: 0xb2, dataAddress: 0xc2a0);
            for (int tick = 0; tick < 120 && (boss.State != 15 || boss.AnimationParameter != 0xff); tick++)
                app.Step(1, Vector2.Zero);
            FailIf(SomariaPrivate<Vector2>(boss, "_target") != new Vector2(nativeHopTarget[0xd0b3], nativeHopTarget[0xd0b2]),
                "Pool-edge target must preserve the carry between native packed Y/X bytes.");
            FailIf(boss.State != 15 || boss.AnimationParameter != 0xff,
                "An unhit Omuai must begin its original pool-edge leap.");
            const int at = 0xd080;
            var native = new LinkCollisionRom(game: OracleGame.Seasons);
            native[0xffac] = 0x80; native[0xffad] = 0xd0;
            native[at + 4] = 15; native[at + 0x10] = 0x19;
            native[at + 0x21] = 0xff;
            var target = SomariaPrivate<Vector2>(boss, "_target");
            native[at + 0x32] = (byte)target.Y; native[at + 0x33] = (byte)target.X;
            var start = OracleObjectPosition.FromPixels(boss.Position);
            native.Word(at + 10, start.YFixed); native.Word(at + 12, start.XFixed);
            native.Word(at + 14, boss.ZFixed);
            native.Word(at + 0x14, SomariaPrivate<int>(boss, "_speedZ"));
            bool distinguishedTarget = false, moved = false;
            for (int tick = 0; tick < 80; tick++)
            {
                int speedZ = SomariaPrivate<int>(boss, "_speedZ");
                if (speedZ > 0 && boss.ZFixed + speedZ >= 0) break;
                Vector2 before = boss.Position;
                int unadjustedAngle = OracleObjectMovement.Shared.RelativeAngle(before, target);
                native.Call(0x4a2e, bank: 0x0e);
                app.Step(1, Vector2.Zero);
                var expected = new OracleObjectPosition((ushort)native.Word(at+10), (ushort)native.Word(at+12));
                FailIf(boss.State != 15 || boss.Position != expected.PrecisePosition ||
                    boss.ZFixed != unchecked((short)native.Word(at+14)),
                    $"Omuai edge-hop +{tick}: clone {boss.Position}/{boss.ZFixed}, native {expected.PrecisePosition}/{unchecked((short)native.Word(at+14))}.");
                if (before == boss.Position) continue;
                moved = true;
                distinguishedTarget |= native[at+9] != unadjustedAngle;
            }
            FailIf(!moved || !distinguishedTarget,
                "The edge-hop proof must distinguish the ROM's lowered target from the unadjusted angle.");
        }
        finally { root.Free(); }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsOmuaiOrdinaryDeathRom()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            EnterOmuaiRoom(s);
            app.Step(1, Vector2.Zero);
            var boss = s.Entities.Entities<OmuaiCharacter>().First();
            ThrowOmuai(s, app, boss);
            s.Link.WarpTo(new(200, 104));
            for (int tick = 0; tick < 240 && boss.State != 14; tick++) app.Step(1, Vector2.Zero);
            FailIf(boss.State != 14, "The original return walk must be active before lethal contact.");
            Vector2 target = SomariaPrivate<Vector2>(boss, "_target");
            FailIf(boss.Position.Floor() == target || boss.Animation.RemainingUpdates <= 1,
                "The fixture needs an ordinary movement and animation countdown visit.");

            // Stage the post-collision bytes on the original enemy page. The
            // original updateEnemies dispatch handles JUST_HIT, clears bit7,
            // then dispatches NO_HEALTH on the following update.
            const int at = 0xd080, puff = 0xd0c0;
            var native = new LinkCollisionRom(bankedStack: true, game: OracleGame.Seasons);
            native[at] = 3; native[at + 1] = SeasonsEnemyId.Omuai;
            native[at + 4] = 14; native[at + 0x10] = ObjectSpeed.Speed100;
            native[at + 0x1a] = 0x82;
            native[at + 0x20] = (byte)boss.Animation.RemainingUpdates;
            native[at + 0x24] = 0x72;
            native[at + 0x2a] = 0x84; native[at + 0x2b] = 0x20;
            native[at + 0x32] = (byte)target.Y; native[at + 0x33] = (byte)target.X;
            // Another Omuai ID is resident; isolate its dispatch from the dying actor.
            native[0xd181] = SeasonsEnemyId.Omuai;
            var position = OracleObjectPosition.FromPixels(boss.Position);
            native.Word(at + 10, position.YFixed); native.Word(at + 12, position.XFixed);
            native.Word(at + 14, boss.ZFixed);
            FailIf(!boss.TakeSwordHit(boss.Position, boss.Health), "The exposed Omuai must accept lethal contact.");
            boss.DeferNativeHitStatus();

            var adapter = s.Entities.EntityAdapters<CarryableBossRoomEntity>().Single(a => a.Node == boss);
            var spawns = new List<RoomEntitySpawn>();
            native.Call(0x2e86, bank: 0, restoresBank: false);
            adapter.UpdateFrame(new(s.Link, s.Entities.FrameCounter, false), spawns);
            FailIf(boss.IsDead || !boss.Visible || boss.NativeHitPending || native[at] == 0 ||
                native[at + 0x2a] != 4 || boss.Position != new Vector2(native.Word(at + 12), native.Word(at + 10)) / 256 ||
                boss.Animation.RemainingUpdates != native[at + 0x20] || spawns.Count != 0,
                $"Omuai JUST_HIT must complete the original walk and not allocate a puff: clone {boss.Position}, native {native.Word(at + 12)/256f},{native.Word(at + 10)/256f}.");

            native.Call(0x2e86, bank: 0, restoresBank: false);
            adapter.UpdateFrame(new(s.Link, s.Entities.FrameCounter, false), spawns);
            FailIf(!boss.IsDead || !boss.OrdinaryDeath || native[at] != 0 ||
                native[puff] != 3 || native[puff + 1] != 2 || native[puff + 2] != SeasonsEnemyId.Omuai || native[puff + 7] != 0x81 ||
                spawns.SingleOrDefault() is not EnemyDeathPuffSpawn { EnemyId: SeasonsEnemyId.Omuai, DecrementsRoomCount: true, DropsItem: false } death ||
                death.Position.Floor() != new Vector2(native.Word(puff + 12), native.Word(puff + 10)) / 256,
                $"Omuai NO_HEALTH must retire through enemyDie_withoutItemDrop: clone dead {boss.IsDead}, ordinary {boss.OrdinaryDeath}, spawns [{string.Join(',', spawns)}], native enemy {native[at]}, part {native[puff]:x2}:{native[puff+1]:x2}:{native[puff+2]:x2}, flags {native[puff+7]:x2}, XY {native.Word(puff+12)/256f},{native.Word(puff+10)/256f}.");
        }
        finally { root.Free(); }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsPoisonMothOmuai()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            EnterOmuaiRoom(s);
            app.Step(1, Vector2.Zero); // native state zero publishes health before combat.
            for (int remaining = 3; remaining > 0; remaining--)
            {
                var enemies = s.Entities.Entities<OmuaiCharacter>();
                FailIf(enemies.Count != remaining, $"Expected {remaining} Omuai, got {enemies.Count}.");
                var boss = enemies.First();
                for (int attempt = 0; attempt < 6 && boss.Health > 0; attempt++)
                {
                    ThrowOmuai(s, app, boss);
                    for (int swing = 0; swing < 12 && boss.Health > 0 && boss.State is >= 12 and <= 15; swing++)
                        SwingAtOmuai(s, app, boss);
                    s.Inventory.EquipA(TreasureId.Bracelet);
                }
                FailIf(boss.Health != 0, $"Expected sword damage after lifting Omuai. State {boss.State}, health {boss.Health}, z {boss.ZFixed}, Link {s.Link.Position}.");
                app.Step(remaining == 1 ? 420 : 60, Vector2.Zero);
                FailIf(s.Save.HasRoomFlag(4, 0x48, 0x80) != (remaining == 1), "Only the last Omuai can clear the room.");
            }
            FailIf(s.Room.Layout[0x9d] != 0x44, $"Expected Omuai stairs at $9d, got {s.Room.Layout[0x9d]:x2}.");
            void WalkIntoPortal(int destination)
            {
                var portal = s.Entities.EntityAdapters<MinibossPortalRoomEntity>().Single().Node;
                s.Link.WarpTo(portal.Position + new Vector2(0, 20));
                app.Step(2, Vector2.Zero);
                for (int tick = 0; tick < 200 && s.RoomId != destination; tick++) app.Step(1, Vector2.Up);
                FailIf(s.RoomId != destination, $"The miniboss portal must deliver Link to $4:${destination:x2}. Got $4:${s.RoomId:x2} at {s.Link.Position}.");
                app.Step(150, Vector2.Zero);
            }
            WalkIntoPortal(0x4b);
            if (s.Dialogue.IsOpen) s.Dialogue.Close();
            WalkIntoPortal(0x48);
            app.Step(8, Vector2.Zero);
            FailIf(s.Room.Layout[0x9d] != 0x44 || s.Entities.Entities<OmuaiCharacter>().Any(),
                $"Omuai stairs must persist. Tile {s.Room.Layout[0x9d]:x2}.");
        }
        finally { root.Free(); }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsPoisonMothPuzzles()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            s.Inventory.GiveTreasure(TreasureId.Bracelet, 1);
            // stage only the approach. INTERAC $20 runs state zero during scroll preload,
            // then state one retires the one-shot door script.
            void ScrollInto(int source, int destination, Vector2 start, Vector2 direction, bool batched)
            {
                s.DebugTravel(4, source);
                s.Link.WarpTo(start);
                for (int tick = 0; tick < 120 && !s.Scrolling; tick++) app.Step(1, direction);
                FailIf(!s.Scrolling || s.RoomId != destination,
                    $"Expected scroll $4:{source:x2} to $4:{destination:x2}. Got ${s.RoomId:x2} at {s.Link.Position}.");
                for (int tick = 0; tick < 160 && s.Scrolling; tick += 2)
                    app.Step(2, Vector2.Zero, batched: batched);
                FailIf(s.Scrolling || s.RoomId != destination,
                    $"INTERAC $20 must allow the scroll into $4:{destination:x2} to finish.");
            }
            ScrollInto(0x42, 0x43, new(216, 136), Vector2.Right, batched: false);
            // state0 leaves scriptend in the slot until the first state1 dispatch.
            app.Step(1, Vector2.Zero);
            FailIf(!s.Room.IsSolid(new(120, 8)) || s.Entities.EntityAdapters<SeasonsDungeonScriptRoomEntity>().Any(),
                "Before Mothula's defeat, INTERAC $20:$04 must retire with the $4:43 north shutter closed.");
            ScrollInto(0x4a, 0x49, new(24, 104), Vector2.Left, batched: true);
            s.Link.WarpTo(new(216, 104));
            app.Step(16, Vector2.Zero);
            FailIf(s.Room.Layout[0x72] != 0x4e, "The hallway must wait for the $6c button.");
            app.Step(16, Vector2.Left);
            app.Step(30, Vector2.Zero);
            FailIf(s.Room.Layout[0x72] != 0xf4 || s.Room.Layout[0x62] != 0xf4 || s.Room.Layout[0x6b] != 0x4e,
                $"Expected trap to spread from $72 north first. Tiles {s.Room.Layout[0x72]:x2}, {s.Room.Layout[0x62]:x2}, {s.Room.Layout[0x6b]:x2}, trigger {s.Entities.ActiveTriggers}.");
            ScrollInto(0x59, 0x58, new(24, 88), Vector2.Left, batched: false);
            app.Step(6, Vector2.Zero);
            void Push(int packed, Vector2 direction)
            {
                var place = new Vector2((packed & 15) * 16 + 8, (packed & 0xf0) + 8);
                var statue = s.Room.GetMetatile(place);
                s.Link.WarpTo(place - direction * 16);
                app.Step(4, Vector2.Zero);
                app.Step(32, direction);
                app.Step(42, Vector2.Zero);
                FailIf(statue is not (0x2c or 0x2d) || s.Room.GetMetatile(place + direction * 16) != statue,
                    $"Statue ${statue:x2} at ${packed:x2} must move {direction}. Link {s.Link.Position}, tile {s.Room.GetMetatile(place):x2}.");
            }
            Push(0x74, Vector2.Down);
            Push(0x75, Vector2.Down);
            Push(0x77, Vector2.Down);
            Push(0x79, Vector2.Down);
            Push(0x76, Vector2.Up);
            Push(0x66, Vector2.Right);
            Push(0x67, Vector2.Right);
            Push(0x78, Vector2.Left);
            Push(0x77, Vector2.Left);
            Push(0x76, Vector2.Down);
            Push(0x68, Vector2.Down);
            FailIf(s.Entities.ActiveTriggers != 0, "Five statues cannot open the shutter.");
            Push(0x78, Vector2.Down);
            app.Step(64, Vector2.Zero);
            FailIf(s.Entities.ActiveTriggers != 1 || s.Room.IsSolid(new(8, 88)),
                "Matching the statue order must open the west shutter.");
        }
        finally { root.Free(); }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsPoisonMothFeather()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            s.Inventory.GiveTreasure(TreasureId.Sword, 1);
            s.Inventory.EquipA(TreasureId.Sword);
            s.DebugTravel(4, 0x50);
            app.Step(6, Vector2.Zero);
            FailIf(s.Entities.RoomEnemyCount != 4 || s.Room.Layout[0x57] == ChestDatabase.ClosedTile,
                "The Feather must wait for the four Arm Mimics.");
            // stage the actors on the central island. The rotating blade is uncounted.
            for (int swing = 0; swing < 8 && s.Entities.RoomEnemyCount > 0; swing++)
            {
                s.Inventory.RefillHealth();
                s.Link.WarpTo(new(120, 104));
                s.Link.Face(Vector2I.Up);
                foreach (var mimic in s.Entities.Entities<ArmMimicCharacter>().Where(enemy => !enemy.IsDead))
                    mimic.Position = new(120, 88);
                app.Step(2, Vector2.Zero);
                app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
                app.Step(35, Vector2.Zero);
            }
            app.Step(60, Vector2.Zero);
            FailIf(s.Room.Layout[0x57] != ChestDatabase.ClosedTile,
                $"Expected Feather chest at $57. Count {s.Entities.RoomEnemyCount}, tile {s.Room.Layout[0x57]:x2}.");
            s.Link.WarpTo(new(120, 104));
            app.Step(16, Vector2.Up);
            app.Step(2, Vector2.Zero);
            app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
            app.Step(45, Vector2.Zero);
            FailIf(!s.Inventory.HasTreasure(TreasureId.Feather) || !s.Save.HasRoomFlag(4, 0x50, OracleSaveData.RoomFlagItem),
                "Opening the $4:50 chest must grant Roc's Feather.");
        }
        finally { root.Free(); }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsMothulaChildSwordRom()
    {
        WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
        {
            var session = root._gameplaySession!;
            var world = session.Entities;
            var rooms = session.Rooms;
            var player = root._scene.Player;
            root._seasonsGameplay!.DebugTravel(4, 0x34);
            world.Clear();
            player.ClearNativeItemParents();
            var room = rooms.CurrentRoom;
            // Flat combat fixture isolates the ordinary post-object collision path.
            for (int y = 2; y <= 6; y++)
            for (int x = 2; x <= 8; x++)
                room.SetPositionTileAndCollision(new(x * 16 + 8, y * 16 + 8), 0xa0, 0, 0);
            player.WarpTo(new(72, 72));
            player.Face(Vector2I.Right);
            player.Inventory.GiveTreasure(TreasureId.Sword, 1);
            player.Inventory.EquipA(TreasureId.None);
            player.Inventory.EquipB(TreasureId.Sword);
            world.Spawn<MothulaChildCharacter>(new MothulaChildSpawn(new(92, 72), 0, false, 24));
            var child = world.Entities<MothulaChildCharacter>().Single();
            int slot = 0xd080 + world.EnemySlots.OccupiedSlots().Single(x => x.Entity.Node == child).Index * 256;
            var random = world.Random.CaptureState();
            var native = SharedNativeEnemyReference(rooms, player, SeasonsEnemyId.MothulaChild);
            native[0xcbca] = 0;
            native[0xff94] = random.Rng1;
            native[0xff95] = random.Rng2;
            native[0xcd00] = native[0xcdd1] = 1;
            native[0xd008] = ObjectDirection.Right;
            native.InitializeWalkingAnimation();
            native.SetNativeByte(0xcc1a, 0x1a);
            native[slot] = 1;
            native[slot + 1] = SeasonsEnemyId.MothulaChild;
            native[slot + 9] = 24;
            native.Word(slot + 0x0c, 92 * 256);
            native.Word(slot + 0x0a, 72 * 256);
            FailIf(child.Health != native[slot + 0x29], "Mothula child must not publish health before its state-zero visit.");
            var app = new ApplicationValidationFixture(root);
            for (int i = 0; i < 2; i++)
            {
                app.StepLogicalUpdates(1, Vector2.Zero, batched: batched);
                native.AdvanceEnemies(world.FrameCounter);
                FailIf(child.Health != native[slot + 0x29] || child.NativeStandardRandom != native[slot + 0x3d],
                    $"Mothula child initialization update {i}: native health and standard RNG must match.");
            }
            int update = 0;
            bool hit = false, recoiled = false, retired = false;
            void Compare()
            {
                native.UpdateCombatFrame(world.FrameCounter, ++update == 1 ? 2 : 0);
                retired = native[slot] == 0;
                FailIf(!world.Entities<MothulaChildCharacter>().Contains(child) != retired,
                    $"Mothula child update {update}: retirement must occur on the native slot visit.");
                if (retired) return;
                bool pending = (native[slot + 0x2a] & 0x80) != 0;
                int recoil = native[slot + 0x2d];
                hit |= pending;
                recoiled |= hit && !pending && recoil > 0;
                FailIf(child.Health != native[slot + 0x29] || child.NativeHitPending != pending ||
                    child.InvincibilityCounter != (sbyte)native[slot + 0x2b] || child.KnockbackCounter != recoil ||
                    child.Position != new Vector2(native.Word(slot + 0x0c), native.Word(slot + 0x0a)) / 256,
                    $"Mothula child update {update}: post-movement JUST_HIT or recoil diverged; HP {child.Health}/{native[slot+0x29]}, HIT {child.NativeHitPending}/{pending}, recoil {child.KnockbackCounter}/{recoil}, position {child.Position}/{native.Word(slot+0x0c)/256f},{native.Word(slot+0x0a)/256f}.");
            }
            app.StepLogicalUpdates(1, Vector2.Zero, ["item"], ["item"], batched, Compare);
            for (int i = 0; i < 80 && !retired; i++)
                app.StepLogicalUpdates(1, Vector2.Zero, batched: batched, afterUpdate: Compare);
            FailIf(!hit || !recoiled || !retired, "A real sword strike must publish JUST_HIT before recoil and retirement.");
        });
    }

    private async System.Threading.Tasks.Task ValidateSeasonsPoisonMothFlightRom()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            s.DebugTravel(4, 0x53);
            var boss = s.Entities.Entities<MothulaCharacter>().Single();
            s.Link.WarpTo(new(120, 144));
            s.Link.BeginCutsceneControl();
            var native = SharedNativeEnemyReference(s.Rooms, s.Link, SeasonsEnemyId.Mothula);
            native.LoadDungeon(3);
            int at = 0xd080 + s.Entities.EnemySlots.OccupiedSlots().Single(slot => slot.Entity.Node == boss).Index * 256;
            native[at] = 0x11;
            native[at + 1] = SeasonsEnemyId.Mothula;
            native[at + 11] = (byte)boss.Position.Y;
            native[at + 13] = (byte)boss.Position.X;
            FailIf(boss.Health != native[at + 0x29] || boss.Health != 0 || !boss.InitializationPending,
                "Mothula allocation must leave health zero until the shared enemy state-zero visit.");
            native.SetNativeByte(s.Memory.FieldAddress("wScrollMode"), 1);
            native.SetNativeByte(s.Memory.FieldAddress("wNumEnemies"), 1);
            var seed = s.Entities.Random.CaptureState();
            native[0xff94] = seed.Rng1;
            native[0xff95] = seed.Rng2;
            int attacks = 0, drawnZ = 0;
            Texture2D? drawnTexture = null;
            boss.Draw += () => { drawnZ = boss.ZHigh; drawnTexture = boss.CurrentDrawTexture; };
            var patterns = new HashSet<(int Children, int Flames)>();
            var heldPose = false;
            for (int tick = 0; tick < 6500 && attacks < 5; tick++)
            {
                var camera = -s.Entities.ToScreen(Vector2.Zero);
                native[0xffa8] = (byte)camera.Y;
                native[0xffaa] = (byte)camera.X;
                int before = boss.State;
                // stage the post-collision bytes during flight. $10 still selects
                // four attackers, while $0e selects six. Real sword contact and
                // the lethal hit run separately in ValidateSeasonsPoisonMothBoss.
                if (before == 11 && (attacks == 0 && boss.Health == 26 || attacks == 2 && boss.Health == 16))
                {
                    int damage = attacks == 0 ? 10 : 2;
                    FailIf(!boss.TakeSwordHit(s.Link.Position, damage), "Mothula must accept a nonlethal sword hit.");
                    boss.DeferNativeHitStatus();
                    native[at + 0x29] -= (byte)damage;
                    native[at + 0x2a] = 0x84;
                    native[at + 0x2b] = 32;
                }
                app.Step(1, Vector2.Zero);
                native.AdvanceEnemies(s.Entities.FrameCounter);
                native.AdvanceParts();
                var rng = s.Entities.Random.CaptureState();
                FailIf(rng.Rng1 != native[0xff94] || rng.Rng2 != native[0xff95] || rng.Calls - seed.Calls != native.RandomCalls,
                    $"Mothula update {tick} changed RNG consumption. Calls {rng.Calls - seed.Calls}/{native.RandomCalls}.");
                var position = new Vector2(native.Word(at + 12) / 256f, native.Word(at + 10) / 256f);
                FailIf(boss.State != native[at + 4] || boss.Position != position || boss.ZHigh != (sbyte)native[at + 15] ||
                    boss.Health != native[at + 0x29] || boss.InvincibilityCounter != native[at + 0x2b] ||
                    boss.Animation.RemainingUpdates != native[at + 0x20],
                    $"Mothula update {tick}, state {boss.State}/{native[at + 4]}, position {boss.Position}/{position}, z {boss.ZHigh}/{(sbyte)native[at + 15]}, HP {boss.Health}/{native[at + 0x29]}, animation counter {boss.Animation.RemainingUpdates}/{native[at + 0x20]}.");
                // compare drawn heights and alternating palettes even when the
                // animation stays on one frame. A queued redraw runs between visits.
                if (boss.Visible && (boss.State == 8 && tick <= 36 || boss.State == 14 && native[at + 6] is >= 70 and < 90 && attacks < 2))
                {
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    int palette = native[at + 0x1c] & 7;
                    FailIf(drawnZ != boss.ZHigh || drawnTexture != boss.Animation.CurrentTextureForPalette(palette),
                        $"Mothula update {tick} expected palette {palette}, height {boss.ZHigh}, drew height {drawnZ}.");
                }
                heldPose |= boss.State == 10 && boss.AnimationIndex == 8 && boss.AnimationFrame > 0;
                var pattern = CompareMothulaSpawns(s.Entities, native, tick);
                if (before == 14 && boss.State == 15)
                {
                    patterns.Add(pattern);
                    attacks++;
                }
            }
            FailIf(!heldPose || !patterns.SetEquals([(4, 0), (0, 4), (6, 0), (0, 6)]),
                $"Expected Mothula's attack animation to continue and both attack sizes. Observed {string.Join(", ", patterns)}.");
        }
        finally { root.Free(); }
    }

    private static (int Children, int Flames) CompareMothulaSpawns(RoomEntityManager entities, BraceletRom native, int tick)
    {
        int children = 0, flames = 0;
        Vector2 PositionAt(int address) => new(native.Word(address + 12) / 256f, native.Word(address + 10) / 256f);
        for (int slot = 0; slot < ObjectSlotPool.Capacity; slot++)
        {
            int enemy = 0xd080 + slot * 256, part = 0xd0c0 + slot * 256;
            var child = entities.EnemySlots.Resolve(slot)?.Node as MothulaChildCharacter;
            FailIf((child != null) != (native[enemy] != 0 && native[enemy + 1] == 0x47),
                $"Mothula ENEMY $47 update {tick}, slot {slot} allocation differs.");
            if (child != null)
            {
                children++;
                FailIf(child.NativeSubid != native[enemy + 2] || child.Health != native[enemy + 0x29] ||
                    child.Position != PositionAt(enemy) || child.Animation.RemainingUpdates != native[enemy + 0x20] ||
                    child.Visible != ((native[enemy + 0x1a] & 0x80) != 0),
                    $"Mothula child update {tick}, slot {slot}, position {child.Position}/{PositionAt(enemy)}, subid {child.NativeSubid:x2}/{native[enemy + 2]:x2}, HP {child.Health}/{native[enemy + 0x29]}.");
            }
            var actor = entities.PartSlots.Resolve(slot)?.Node;
            int id = native[part] == 0 ? 0 : native[part + 1];
            FailIf((actor is MothulaFlameRoomEntity) != (id == 0x42) ||
                (actor is ZoraFireProjectile) != (id == 0x31) || (actor is BossShadowEffect) != (id == 0x07),
                $"Mothula PART update {tick}, slot {slot}, expected ${id:x2}, got {actor?.GetType().Name}.");
            int height = (sbyte)native[part + 15];
            bool visible = (native[part + 0x1a] & 0x80) != 0;
            switch (actor)
            {
                case MothulaFlameRoomEntity flame:
                    flames++;
                    FailIf(flame.Position != PositionAt(part) || flame.CollisionZ != height || flame.Visible != visible,
                        $"PART $42 update {tick}, slot {slot}, flame {flame.Position}/{PositionAt(part)}, z {flame.CollisionZ}/{height}.");
                    break;
                case ZoraFireProjectile fire:
                    FailIf(fire.Position != PositionAt(part).Floor() || fire.ZHigh != height || fire.Visible != visible ||
                        fire.Angle != native[part + 9] || fire.State != native[part + 4],
                        $"PART $31 update {tick}, slot {slot}, fireball {fire.Position}/{PositionAt(part)}, angle {fire.Angle}/{native[part + 9]}.");
                    break;
                case BossShadowEffect shadow:
                    FailIf(shadow.Position != PositionAt(part) || shadow.Visible != visible,
                        $"PART $07 update {tick}, shadow {shadow.Position}/{PositionAt(part)}, visible {shadow.Visible}/{visible}.");
                    break;
            }
        }
        return (children, flames);
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsPoisonMothKeys()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            void Open(int room, int packed)
            {
                s.DebugTravel(4, room);
                s.Link.WarpTo(new((packed & 15) * 16 + 8, (packed & 0xf0) + 24));
                app.Step(16, Vector2.Up);
                app.Step(2, Vector2.Zero);
                app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
                app.Step(45, Vector2.Zero);
                FailIf(s.Room.Layout[packed] != ChestDatabase.OpenedTile || !s.Save.HasRoomFlag(4, room, OracleSaveData.RoomFlagItem),
                    $"D3 chest $4:{room:x2} at ${packed:x2} must open. Link {s.Link.Position}, tile {s.Room.Layout[packed]:x2}.");
                if (s.Dialogue.IsOpen) s.Dialogue.Close();
                app.Step(100, Vector2.Zero);
            }
            Open(0x51, 0x54);
            Open(0x4d, 0x57);
            FailIf(!s.Inventory.HasDungeonMap(3) || !s.Inventory.HasDungeonCompass(3), "Expected D3 Map and Compass.");
            Open(0x4c, 0x68);
            Open(0x4f, 0x29);
            FailIf(s.Inventory.GetDungeonSmallKeys(3) != 2, "Both Small Keys must belong to Dungeon 3.");
            Open(0x46, 0x28);
            FailIf(!s.Inventory.HasDungeonBossKey(3), "The $4:46 chest must grant the D3 Boss Key.");
            s.DebugTravel(4, 0x57);
            s.Link.WarpTo(new(120, 24));
            for (int tick = 0; tick < 160 && s.RoomId == 0x57; tick++) app.Step(1, Vector2.Up);
            FailIf(s.RoomId != 0x53, $"Boss Key must open the north door. Link {s.Link.Position}, tile {s.Room.Layout[7]:x2}.");
            var boss = s.Entities.Entities<MothulaCharacter>().Single();
            for (int tick = 0; tick < 240 && (s.Scrolling || boss.State < 9); tick++)
                app.Step(1, s.Scrolling || s.Link.Position.Y > 140 ? Vector2.Up : Vector2.Zero);
            FailIf(boss.State < 9, $"Mothula must descend after a scrolling entry. State {boss.State}, z {boss.ZHigh}.");
        }
        finally { root.Free(); }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsPoisonMothRooms()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            List<string> errors = [];
            // stage room admission independently of traversal. Exercise the
            // original object stream, including deferred Moldorm allocation.
            for (int id = 0x3a; id <= 0x59; id++)
            {
                int group = id <= 0x3d ? 6 : 4;
                try
                {
                    s.Entities.ClearRecentEnemyDefeats();
                    s.DebugTravel(group, id);
                    s.Link.WarpTo(new(120, 136));
                    app.Step(4, Vector2.Zero);
                    FailIf(s.Rooms.CurrentDungeonIndex != 3 || s.RoomId != id,
                        $"Expected D3, got dungeon {s.Rooms.CurrentDungeonIndex}, room ${s.RoomId:x2}.");
                    if (group == 6)
                        FailIf(s.Entities.EntityAdapters<MovingSideScrollPlatformRoomEntity>().Count() !=
                            (id == 0x3b ? 3 : id == 0x3d ? 2 : 1), "Incorrect INTERAC $a1 count.");
                    if (id == 0x4a)
                        FailIf(!s.Entities.Entities<ArmMimicCharacter>().Any() || !s.Entities.Entities<WhispCharacter>().Any(),
                            "Expected ENEMY $19 and $4e.");
                    if (id == 0x56)
                        FailIf(s.Entities.Entities<MoldormCharacter>().Count() != 2 ||
                            s.Entities.Entities<MoldormTailCharacter>().Count() != 4, "Expected two ENEMY $4f heads and four tails.");
                    if (id == 0x57)
                        FailIf(s.Entities.Entities<PeahatCharacter>().Count() != 4, "Expected four ENEMY $3e.");
                }
                catch (Exception ex) { errors.Add($"D3 ${group}:{id:x2} {ex.Message}"); }
            }
            FailIf(errors.Count != 0, string.Join("\n", errors));
        }
        finally { root.Free(); }
    }
}
