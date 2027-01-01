namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsSubrosiaPortal()
    {
        foreach (bool batched in new[] { false, true })
        {
            var root = StartSeasonsAfterImpa(batched);
            try
            {
                var s = root._seasonsGameplay!;
                var app = new ApplicationValidationFixture(root);
                s.Save.SetRoomFlag(0, 0xcb, 0x80); s.Save.SetRoomFlag(0, 0x9a, 0x40);
                s.Inventory.GiveTreasure(TreasureId.Sword, 1);
                s.Inventory.EquipA(TreasureId.Sword); s.Inventory.EquipB(0);
                s.Memory.SetField("wRoomStateModifier", (byte)s.World.DefaultSeason(s.World.RoomPack(0x9a), s.Save.ReadField("wAnimalCompanion")));
                s.DebugTravel(0, 0x9a);
                var portal = s.Entities.EntityAdapters<SeasonsPortalSpawnerRoomEntity>().Single();
                FailIf(s.Room.GetPackedStorageMetatile(0x33) != 0xc5 || portal.Npc.Visible ||
                    s.Save.HasRoomFlag(0, 0x9a, OracleSaveData.RoomFlagPortalSpotDiscovered),
                    "Rosa's completed chase must leave its covered portal at $0:9a:$33.");
                var approach = (Direction: Vector2.Left, Position: new Vector2(104,56));
                FailIf(s.Collision.Collides(approach.Position), "The garden's eastern entrance must be collision-valid.");
                s.Link.WarpTo(approach.Position); s.Link.Face((Vector2I)approach.Direction);
                for (int swing = 0; swing < 4 && s.Room.GetPackedStorageMetatile(0x33) != 0xe6; swing++)
                {
                    app.Step(1, Vector2.Zero, held: ["attack"], pressed: ["attack"]);
                    app.Step(32, Vector2.Zero, batched: batched);
                    for (int walk = 0; walk < 24 && s.Link.PrecisePosition.DistanceTo(new(56,56)) > 16; walk++)
                    {
                        Vector2 before = s.Link.PrecisePosition;
                        app.Step(1, approach.Direction);
                        if (s.Link.PrecisePosition == before) break;
                    }
                }
                FailIf(s.Room.GetPackedStorageMetatile(0x33) != 0xe6 || !portal.Npc.Visible ||
                    !s.Save.HasRoomFlag(0, 0x9a, OracleSaveData.RoomFlagPortalSpotDiscovered),
                    $"Actual sword swings through the garden must uncover Rosa's portal at $0:9a:$33: tile=${s.Room.GetPackedStorageMetatile(0x33):x2}, Link={s.Link.Position}.");
                WalkThroughPortal(root, batched, approach.Direction, 1, 0x06, 0x05, new(72,40));
                FailIf(s.Entities.EntityAdapters<SeasonsPortalSpawnerRoomEntity>().Count() != 1 ||
                    s.Entities.EntityAdapters<SeasonsTalkNpcRoomEntity>().Count(actor => actor.Npc.Record.Id == 0x30) != 2 ||
                    s.Entities.EntityAdapters<SeasonsTempleFallenTextRoomEntity>().Single().Npc.Visible,
                    "Subrosia $1:05 must load its placed portal, two Subrosians and the source's uninitialized invisible $6b:$26 script owner.");
                app.Step(8, Vector2.Zero, batched: batched);
                FailIf(s.Transitions.IsTransitioning || s.Memory.ReadField("wEnteredWarpPosition") != 0x24,
                    "Arrival must suppress an immediate return while Link remains on the portal.");
                app.Step(16, Vector2.Down, batched: batched);
                WalkThroughPortal(root, batched, Vector2.Up, 0, 0x1a, 0x9a, new(56,56));
                app.Step(8, Vector2.Zero, batched: batched);
                FailIf(s.Transitions.IsTransitioning || !s.Entities.EntityAdapters<SeasonsPortalSpawnerRoomEntity>().Single().Npc.Visible,
                    "Returning to $0:9a must preserve the uncovered portal without immediately retriggering it.");
            }
            finally { root.Free(); }
            CheckSeasonsSubrosiaCancellation(batched);
        }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsLogicControllerGraphicsRom()
    {
        WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            foreach (var (group, room, id, subid) in new[] { (1, 0x05, 0x6b, 0x26), (3, 0xac, 0xe6, 0), (1, 0x29, 0x23, 0x40) })
            {
                s.DebugTravel(group, room);
                s.Link.WarpTo(group == 3 ? new(80, 96) : new(72, 40));
                var controller = s.Entities.EntityAdapters<NativeNpcRoomEntity>().Single(actor => actor.Npc.Record.Id == id && actor.Npc.Record.SubId == subid);
                var native = new BraceletRom(s.Room, s.Link.PrecisePosition, ObjectDirection.Down, s.Inventory.ActiveRing, game: OracleGame.Seasons);
                native.LoadSave(s.Save);
                native.SetNativeByte(s.Memory.FieldAddress("wActiveGroup"), (byte)group);
                native.SetNativeByte(s.Memory.FieldAddress("wScrollMode"), 1);
                var stream = NativeObjectStreamDatabase.For(s.Rooms.AssetRoot);
                native.ParseObjectAddress(stream.Root(group, room));
                int page = Enumerable.Range(2, 14).Single(i => native[0xd041 + i * 256] == id && native[0xd042 + i * 256] == subid);
                FailIf(s.Entities.InteractionSlots.RequireIndex(controller) != page || !controller.Npc.IsLogicOnly || controller.Npc.Visible,
                    $"Seasons ${id:x2}:${subid:x2} must own an invisible native slot without placeholder art.");
                for (int visit = 0; visit < 2; visit++)
                {
                    native.AdvanceInteractions(s.FrameCounter);
                    app.StepLogicalUpdates(1, Vector2.Zero, batched: batched);
                    var slot = TasObjectSlots.CaptureSlot(root._gameplaySession!, s.Link, true, "interaction", page);
                    foreach (var (name, offset) in new (string, int)[] { ("id", 1), ("subid", 2), ("state", 4), ("substate", 5), ("var03", 3), ("anim_counter", 0x20), ("anim_parameter", 0x21), ("visible_flags", 0x1a) })
                        FailIf(Convert.ToInt32(slot.fields[name]) != native[0xd040 + page * 256 + offset],
                            $"Seasons ${id:x2}:${subid:x2} visit {visit}: {name} {slot.fields[name]}/{native[0xd040 + page * 256 + offset]}.");
                }
            }
        });
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsPortalPlacementsRom()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            var streams = NativeObjectStreamDatabase.For(s.Rooms.AssetRoot);
            // objects/seasons/mainData.s: all $e1:$00 placements. The two
            // indoor aliases use group 3 and mark their overworld entrances.
            void Check(int group, int room, int season = 0, int? entrance = null)
            {
                int flagGroup = entrance.HasValue ? 0 : group, flagRoom = entrance ?? room;
                int flags = s.Memory.FieldAddress(flagGroup == 0 ? "wGroup0RoomFlags" : "wGroup1RoomFlags", flagRoom);
                s.Save.SetRoomFlag(flagGroup, flagRoom, OracleSaveData.RoomFlagPortalSpotDiscovered, false);
                byte initialFlags = s.Save.GetRoomFlags(flagGroup, flagRoom);
                s.LoadRoom(room, season, group: group);
                var native = new BraceletRom(s.Room, s.Link.PrecisePosition, ObjectDirection.Down,
                    s.Inventory.ActiveRing, game: OracleGame.Seasons);
                native.LoadSave(s.Save);
                // the native fixture begins at object parsing, after room entry
                // marks the current map visited. Indoor portals flag a different map.
                if (!entrance.HasValue) initialFlags |= OracleSaveData.RoomFlagVisited;
                native.SetNativeByte(flags, initialFlags);
                native.SetNativeByte(s.Memory.FieldAddress("wActiveGroup"), (byte)group);
                native.SetNativeByte(s.Memory.FieldAddress("wScrollMode"), 1);
                native.ParseObjectAddress(streams.Root(group, room));
                native.AdvanceInteractions(s.FrameCounter);
                app.Step(1, Vector2.Zero);
                const int firstPage = 0xd000, stride = 0x100, enabled = 0x40, id = 0x41, state = 0x44;
                const int y = 0x4b, x = 0x4d, visible = 0x5a;
                const int portalId = 0xe1, visibleBit = 0x80;
                int slot = Enumerable.Range(0, ObjectSlotPool.Capacity).Select(i => firstPage + i * stride)
                    .Single(at => native[at + enabled] != 0 && native[at + id] == portalId);
                var portal = s.Entities.EntityAdapters<SeasonsPortalSpawnerRoomEntity>().SingleOrDefault();
                FailIf(portal is null || portal.Npc.Position != new Vector2(native[slot + x], native[slot + y]) ||
                    portal.ReadByte(state) != native[slot + state] || portal.Npc.Visible != ((native[slot + visible] & visibleBit) != 0) ||
                    s.Save.GetRoomFlags(flagGroup, flagRoom) != native.ReadNativeByte(flags),
                    $"Seasons ${group:x1}:${room:x2} season {season}: portal {portal?.Npc.Position} vs ({native[slot+x]}, {native[slot+y]}), " +
                    $"state {portal?.ReadByte(state)}/{native[slot+state]}, flags ${s.Save.GetRoomFlags(flagGroup,flagRoom):x2}/${native.ReadNativeByte(flags):x2}.");
            }
            for (int season = 0; season < 4; season++) Check(0, 0xb0, season);
            foreach (int room in new[] { 0x1e, 0x25, 0x9a, 0xb9 }) Check(0, room);
            foreach (int room in new[] { 0x05, 0x13, 0x20, 0x4a, 0x53, 0x57, 0x72 }) Check(1, room);
            Check(3, 0xa8, entrance: 0x04);
            Check(3, 0xab, entrance: 0xf7);
        }
        finally { root.Free(); }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsOutgoingPortalScroll()
    {
        const int overworld = 0, garden = 0x9a, west = 0x99, chaseStart = 0xcb;
        const byte position = 0x33, covered = 0xc5, exposed = 0xe6;
        const byte discovered = OracleSaveData.RoomFlagPortalSpotDiscovered;
        const int approachLimit = 48, scrollLimit = 80;
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            s.Save.SetRoomFlag(overworld, chaseStart, OracleSaveData.RoomFlag80);
            s.Save.SetRoomFlag(overworld, garden, OracleSaveData.RoomFlag40);
            s.DebugTravel(overworld, garden);
            var source = s.Room;
            var portal = s.Entities.EntityAdapters<SeasonsPortalSpawnerRoomEntity>().Single();
            s.Link.WarpTo(PackedPosition(0x31));
            for (int tick = 0; tick < approachLimit && !s.Scrolling; tick++) app.Step(1, Vector2.Left);
            FailIf(!s.Transitions.ScrollActive || s.RoomId != west || !s.Entities.IsOutgoingEntity(portal) ||
                portal.Npc.Visible || source.GetPackedStorageMetatile(position) != covered ||
                s.Room.GetPackedStorageMetatile(position) == exposed ||
                s.Save.HasRoomFlag(overworld, garden, discovered) || s.Save.HasRoomFlag(overworld, west, discovered),
                $"Expected a covered outgoing portal at $0:9a:$33 while scrolling into $0:99, got ${s.RoomId:x2} at {s.Link.Position}.");

            // stage a reveal only in the outgoing layout after the session has
            // switched rooms. The normal scroll dispatcher must run the actor.
            source.SetPositionTileAndCollision(PackedPosition(position), exposed, null, (long)s.AnimationTicks);
            app.StepLogicalUpdates(1, Vector2.Zero);
            FailIf(!s.Transitions.ScrollActive || !s.Entities.IsOutgoingEntity(portal) || !portal.Npc.Visible ||
                !s.Save.HasRoomFlag(overworld, garden, discovered) || s.Save.HasRoomFlag(overworld, west, discovered),
                "The outgoing $e1:$00 must read $0:9a:$33 and mark discovery only in $0:9a.");

            for (int tick = 0; tick < scrollLimit && s.Scrolling; tick++) app.Step(1, Vector2.Zero);
            FailIf(s.Scrolling || s.RoomId != west || !portal.Finished || s.Entities.IsOutgoingEntity(portal) ||
                !s.Save.HasRoomFlag(overworld, garden, discovered) || s.Save.HasRoomFlag(overworld, west, discovered),
                "Arrival in $0:99 must retire the outgoing portal and preserve only $0:9a's discovery.");
        }
        finally { root.Free(); }
    }

    private async System.Threading.Tasks.Task ValidateSeasonsSpoolSwampPortalRom()
    {
        const int swamp = 0xb0, subrosia = 0x57;
        const byte swampTile = 0x35, subrosiaTile = 0x22;
        const byte portalTile = 0xe6, discovered = OracleSaveData.RoomFlagPortalSpotDiscovered;
        foreach (bool batched in new[] { false, true })
        {
            var root = StartSeasonsAfterImpa(batched);
            try
            {
                var s = root._seasonsGameplay!;
                var app = new ApplicationValidationFixture(root);
                void CheckPortal(byte tile)
                {
                    var portal = s.Entities.EntityAdapters<SeasonsPortalSpawnerRoomEntity>().SingleOrDefault();
                    FailIf(portal is null || portal.Npc.Position != PackedPosition(tile) || !portal.Npc.Visible ||
                        s.Room.GetPackedStorageMetatile(tile) != portalTile ||
                        !s.Save.HasRoomFlag(s.Rooms.ActiveGroup, s.RoomId, discovered),
                        $"Expected a visible, discovered portal at ${s.Rooms.ActiveGroup:x1}:${s.RoomId:x2} tile ${tile:x2}.");
                }

                s.DebugTravel(0, swamp);
                s.Link.WarpTo(PackedPosition(0x37));
                app.Step(8, Vector2.Zero, batched: batched);
                CheckPortal(swampTile);
                await CaptureSeasonsOpeningScreen("spool-swamp-portal", root.GetViewport());
                WalkThroughPortal(root, batched, Vector2.Left, 1, 0x07, subrosia, PackedPosition(subrosiaTile), verifyObjectOnlyPass: true);
                app.Step(8, Vector2.Zero, batched: batched);
                CheckPortal(subrosiaTile);
                FailIf(s.Transitions.IsTransitioning || s.Memory.ReadField("wEnteredWarpPosition") != subrosiaTile,
                    "Subrosia arrival must not retrigger the return warp.");
                app.Step(16, Vector2.Down, batched: batched);
                await CaptureSeasonsOpeningScreen("subrosia-swamp-portal", root.GetViewport());
                WalkThroughPortal(root, batched, Vector2.Up, 0, 0x1b, swamp, PackedPosition(swampTile));
                app.Step(8, Vector2.Zero, batched: batched);
                CheckPortal(swampTile);
                FailIf(s.Transitions.IsTransitioning || s.Memory.ReadField("wEnteredWarpPosition") != swampTile ||
                    !s.Save.HasRoomFlag(1, subrosia, discovered),
                    "The return to Spool Swamp must retain both discovery flags and suppress immediate re-entry.");
            }
            finally { root.Free(); }
        }
    }

    private static void WalkThroughPortal(FrontendValidationRoot root, bool batched, Vector2 direction,
        int group, byte destinationIndex, int room, Vector2 position, bool verifyObjectOnlyPass = false)
    {
        var s = root._seasonsGameplay!;
        var app = new ApplicationValidationFixture(root);
        int health = s.Inventory.HealthQuarters;
        const int approachLimit = 90;
        for (int tick = 0; tick < approachLimit && !s.Transitions.IsTransitioning; tick++) app.Step(1, direction);
        FailIf(!s.Transitions.IsTransitioning,
            $"Failed to enter portal in ${s.Rooms.ActiveGroup:x1}:${s.RoomId:x2}, Link={s.Link.Position}.");
        int ticks = 0, substates = 0;
        BraceletRom CreateNative()
        {
            var native = new BraceletRom(s.Room, s.Link.PrecisePosition, OracleObjectMath.StrictCardinalDirectionIndex(s.Link.FacingVector),
                s.Inventory.ActiveRing, game: OracleGame.Seasons);
            native.LoadSave(s.Save);
            native.InitializeWalkingAnimation();
            native.SetNativeByte(0xc2ef,0);
            native.SetNativeByte(0xcc03,s.Memory.ReadField("wCutsceneState"));
            native.SetNativeByte(0xcc49,(byte)s.Rooms.ActiveGroup); native.SetNativeByte(0xcc4c,(byte)s.RoomId);
            native.SetNativeByte(0xcc55,0xff); native.SetNativeByte(0xcc62,(byte)s.Sound.NativeRoomMusic);
            native.SetNativeByte(s.Memory.FieldAddress("wWarpDestGroup"), (byte)group);
            native.SetNativeByte(s.Memory.FieldAddress("wWarpDestRoom"), destinationIndex);
            native.SetNativeByte(0xcc65,8); native.SetNativeByte(0xd004,0x0a);
            native.SetNativeByte(s.Memory.FieldAddress("wRoomStateModifier"),s.Memory.ReadField("wRoomStateModifier"));
            for(int address=0xcbb3;address<=0xcbbf;address++) native.SetNativeByte(address,s.Memory.ReadWramByte(address));
            for(int address=0xc300;address<0xc400;address++) native.SetNativeByte(address,s.Memory.ReadWramByte(address));
            var seed = s.Random.CaptureState(); native.SetNativeByte(0xff94,seed.Rng1); native.SetNativeByte(0xff95,seed.Rng2);
            return native;
        }
        var native = CreateNative();
        var fullNative = verifyObjectOnlyPass ? CreateNative() : null;
        if (verifyObjectOnlyPass)
        {
            // Stage a released reserved ITEM $16 before the native portal
            // freezes it. The source loader must retire it, not move it to
            // the destination or leave a stale presentation owner.
            var bracelet = s.Entities.Bracelet!;
            FailIf(bracelet.LiftedObject is not null, "Portal item fixture requires a free reserved page.");
            var released = new BraceletLiftedObject();
            released.Initialize(s.Room.BuildMimickedMetatileTexture(s.Link.Position));
            released.BindMovementMemory(s.Memory);
            s.Link.AddChild(released);
            released.Release(root._scene.WorldRoot, s.Link.PrecisePosition, -0x1000, 0,
                Vector2I.Left, ObjectSpeed.Speed0);
            F1Set(bracelet, "_object", released);
            F1Set(bracelet, "_state", BraceletState.Projectile);
            fullNative![0xdc00] = 1; fullNative[0xdc01] = ItemId.Bracelet; fullNative[0xdc04] = 3;
        }
        native.ClearSounds(); s.Sound.AttachPlayRequestAudit(); s.Sound.ClearPlayRequestAudit();
        bool finished = false, bannerArrivalObserved = false;
        RoomInfoRom? bannerReference = null;
        int bannerPage = -1;
        void Compare()
        {
            if(finished)return;
            ticks++; substates |= 1 << s.Memory.ReadWramByte(0xd005);
            bool wave = native.ReadNativeByte(0xc2ef)==0x15 &&
                (native.ReadNativeByte(0xcc03)==1 && native.ReadNativeByte(0xcbb3)==1 ||
                 native.ReadNativeByte(0xcc03)==2 && native.ReadNativeByte(0xcbb3)==0);
            native.AdvanceSubrosiaBeforeLink(s.FrameCounter); native.AdvanceSubrosiaLink();
            if (fullNative is not null && fullNative.AdvanceSubrosiaObjectOnlyFrame(s.FrameCounter) &&
                fullNative.ReadNativeByte(0xcc49) == group && fullNative.ReadNativeByte(0xcc4c) == room)
            {
                var rng = s.Random.CaptureState();
                FailIf(rng.Rng1 != fullNative[0xff94] || rng.Rng2 != fullNative[0xff95],
                    $"Subrosia tick{ticks}: special-object/interaction pass RNG differs ({rng.Rng1:x2}/{rng.Rng2:x2}, ROM {fullNative[0xff94]:x2}/{fullNative[0xff95]:x2}).");
                FailIf(!s.Transitions.SubrosiaSpecialObjectPass || fullNative[0xdc00] != 0 ||
                    s.Entities.Bracelet!.LiftedObject is not null,
                    $"Subrosia tick{ticks}: full portal reload must retire the reserved projectile.");
                foreach (int offset in new[] { 4, 5, 6 })
                    FailIf(s.Memory.ReadWramByte(0xd000 + offset) != fullNative.ReadNativeByte(0xd000 + offset),
                        $"Subrosia tick{ticks}: full native object pass Link state/counter differs.");
            }
            if (group == 0 && native.ReadNativeByte(0xcc49) == group && native.ReadNativeByte(0xcc4c) == room)
            {
                if (!bannerArrivalObserved)
                {
                    bannerArrivalObserved = true;
                    bannerPage = Enumerable.Range(2, 14).FirstOrDefault(index =>
                        native[0xd040 + index * 256] != 0 && native[0xd041 + index * 256] == InteractionId.EraOrSeasonInfo, -1);
                    if (bannerPage >= 0)
                    {
                        // The cutscene reference already ran the loader's
                        // explicit interaction pass. Keep the ordinary banner
                        // dispatcher separate so it cannot change the isolated
                        // Link/palette/wave reference's bank or scratch state.
                        int pack = native.ReadNativeByte(s.Memory.FieldAddress("wLoadingRoomPack"));
                        int season = native.ReadNativeByte(s.Memory.FieldAddress("wRoomStateModifier"));
                        bannerReference = new RoomInfoRom(s.Save, s.Room, pack, season);
                        FailIf(!bannerReference.TryDisplay(), "Native portal arrival allocated a season banner.");
                        bannerReference.Update();
                        int address = 0xd040 + bannerPage * 256;
                        FailIf(bannerReference[4] != native[address + 4] || bannerReference[13] != native[address + 13],
                            "The native loader must dispatch the banner before the ordinary interaction pass.");
                    }
                }
                bannerReference?.Update(); // ordinary interaction walk, including the loader update.
                bool alive = bannerReference is not null && bannerReference[0] != 0;
                var banner = s.Entities.Entities<EraOrSeasonInfoDisplay>().SingleOrDefault();
                FailIf((banner is not null) != alive,
                    $"Subrosia tick{ticks}: destination season banner slot lifetime differs.");
                if (banner is not null && bannerReference is not null)
                    FailIf(s.Entities.InteractionSlot(banner) != bannerPage || (int)banner.Stage != bannerReference[4] ||
                        banner.Counter != bannerReference[6] ||
                        unchecked((byte)(int)banner.Position.X) != bannerReference[13],
                        $"Subrosia tick{ticks}: destination banner state/counter/position differs.");
            }
            int respawn = s.Memory.FieldAddress("wDeathRespawnBuffer");
            foreach (int address in Enumerable.Range(respawn, 6))
                FailIf(s.Save.ReadWramByte(address) != native.ReadNativeByte(address),
                    $"Subrosia tick{ticks}: respawn byte ${address:x4} differs, port ${s.Save.ReadWramByte(address):x2}, ROM ${native.ReadNativeByte(address):x2}.");
            foreach(int offset in new[]{4,5,6,8,0x0e,0x0f,0x14,0x15})
                FailIf(s.Memory.ReadWramByte(0xd000+offset)!=native.ReadNativeByte(0xd000+offset),
                    $"Subrosia ${group:x1}:${room:x2}/tick{ticks}: Link byte${offset:x2} differs: port${s.Memory.ReadWramByte(0xd000+offset):x2}, ROM${native.ReadNativeByte(0xd000+offset):x2}.");
            if (native[0xd004] == Player.WarpingState)
            {
                FailIf(s.Link.NativeDispatchSubstate(Player.WarpingState) != native[0xd005],
                    $"Subrosia tick{ticks}: authoritative warp substate differs.");
                if (native[0xd005] is 1 or 3 or 5)
                    FailIf(s.Link.NativeDispatchCounter1(Player.WarpingState) != native[0xd006],
                        $"Subrosia tick{ticks}: authoritative warp counter differs.");
                if (native[0xd005] is 1 or 2 or 5 or 6)
                    FailIf(s.Link.NativeDispatchSpeedZ(Player.WarpingState) != unchecked((short)native.Word(0xd014)),
                        $"Subrosia tick{ticks}: authoritative warp vertical speed differs.");
            }
            foreach(string field in new[]{"wCutsceneState","wGenericCutscene.cbb3","wGenericCutscene.cbbc","wGenericCutscene.cbbd","wDisabledObjects","wMenuDisabled"})
                FailIf(s.Memory.ReadField(field)!=native.ReadNativeByte(s.Memory.FieldAddress(field)),
                    $"Subrosia tick{ticks}: {field} differs: port${s.Memory.ReadField(field):x2}, ROM${native.ReadNativeByte(s.Memory.FieldAddress(field)):x2}.");
            FailIf(s.Link.PrecisePosition != new Vector2(native.Word(0xd00c)/256f,native.Word(0xd00a)/256f) ||
                s.Rooms.ActiveGroup!=native.ReadNativeByte(0xcc49) || s.RoomId!=native.ReadNativeByte(0xcc4c),
                $"Subrosia tick{ticks}: native room or exact Link position differs.");
            if(wave)
                for(int address=0xc300;address<0xc400;address++)
                    FailIf(s.Memory.ReadWramByte(address)!=native.ReadNativeByte(address),
                        $"Subrosia tick{ticks}: inverted native wave differs at ${address:x4}.");
            foreach(int cue in new[]{SoundId.SndFadeOut,SoundId.SndCtrlStopSfx})
                FailIf(s.Sound.PlayRequestsFor(cue)!=native.Sounds.Count(sound=>sound==cue),
                    $"Subrosia tick{ticks}: cue ${cue:x2} differs.");
            int paletteMode = native.ReadNativeByte(s.Memory.FieldAddress("wPaletteThread_mode"));
            FailIf(s.Transitions.NativePaletteThreadMode != paletteMode,
                $"Subrosia tick{ticks}: native delayed palette-thread lifetime differs.");
            if(paletteMode!=0)
                FailIf(!Mathf.IsEqualApprox(root._scene.WarpFade.Color.A, Math.Min((int)native.ReadNativeByte(0xc2ff),31)/31f),
                    $"Subrosia tick{ticks}: source palette offset $c2ff must drive the visible white fade.");
            finished=!s.Transitions.IsTransitioning;
        }
        while (s.Transitions.IsTransitioning && ticks < 400)
        {
            app.Step(batched ? 4 : 1, Vector2.Zero, batched: batched, afterUpdate: Compare);
        }
        FailIf(ticks >= 400 || s.Rooms.ActiveGroup != group || s.RoomId != room || s.Link.PrecisePosition != position ||
            s.DisabledObjects != 0 || s.Memory.ReadField("wMenuDisabled") != 0 || s.Link.SubrosiaWarpActive ||
            s.Link.FacingVector != Vector2I.Down || (substates & 0xfe) != 0xfe || s.Inventory.HealthQuarters != health,
            $"Subrosia portal must complete all eight native Link substates at ${group:x1}:${room:x2}, XY={position}: actual ${s.Rooms.ActiveGroup:x1}:${s.RoomId:x2}, XY={s.Link.PrecisePosition}, substateMask=${substates:x2}, tick={ticks}.");
    }

    private void CheckSeasonsSubrosiaCancellation(bool batched)
    {
        foreach (int updates in new[] { 0, 20, 150 })
        {
            var root = StartSeasonsAfterImpa(batched);
            try
            {
                var s = root._seasonsGameplay!;
                s.DebugTravel(0, 0x9a); s.Link.WarpTo(new(104,56));
                // stage only the source request: physical portal approach is covered above.
                s.Transitions.ApplyWarp(s.Link, new(0,0x9a,0x33,0,8,1,6,0,0,1,DestinationIsIndex:true));
                new ApplicationValidationFixture(root).Step(updates,Vector2.Zero,batched:batched);
                FailIf(!s.Link.SubrosiaWarpActive,"Cancellation fixture must retain the pending/source/arrival warp owner.");
                if(updates==20)
                { s.Memory.SetField("wDisabledObjects",0x44); s.Memory.SetField("wMenuDisabled",0x20); }
                s.Transitions.Dispose();
                FailIf(s.Link.SubrosiaWarpActive || s.Memory.ReadField("wLinkForceState") != 0 ||
                    s.Memory.ReadField("wDisabledObjects") != (updates==20?0x44:0) ||
                    s.Memory.ReadField("wMenuDisabled") != (updates==20?0x20:0) ||
                    s.Memory.ReadField("wCutsceneTrigger") == 0x15 || s.Memory.ReadWramByte(0xc2ef) == 0x15 ||
                    s.Transitions.NativePaletteFadeActive || SomariaPrivate<bool>(s.RoomView,"_waveActive"),
                    "Retiring a Subrosia warp must clear owned input/effects/requests while preserving later foreign mask writes.");
            }
            finally { root.Free(); }
        }
    }
}
