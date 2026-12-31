
namespace Oracles;

public sealed partial class ValidationRoot
{
    private static Vector2 PackedPosition(int packed) => new(
        (packed & 0x0f) * OracleRoomData.MetatileSize + OracleRoomData.MetatileSize / 2,
        (packed >> 4) * OracleRoomData.MetatileSize + OracleRoomData.MetatileSize / 2);

    private static BraceletRom LargeRoomArrival(OracleRoomData room, OracleGame game, byte position, int transition)
    {
        var native = new BraceletRom(room, PackedPosition(position), 0, 0xff, game: game);
        native[0xcc2d] = (byte)room.Group; // wActiveGroup
        native[AgesWramAddress.wWarpDestPos] = position;
        native.InitializeWarpArrival(transition, 0);
        return native;
    }

    private const byte CaveEntrancePosition = 0xff;
    private const int CaveEntranceTransition = 0x13; // enter screen from below.
    private static Vector2 LargeCaveEntranceCamera(OracleRoomData room, OracleGame game) =>
        LargeRoomArrival(room, game, CaveEntrancePosition, CaveEntranceTransition).RevealCameraOrigin();

    // staged linkState0e caller. Only Seasons places the Dragon Key controller.
    [Godot.IgnoreMember]
    private void ValidateSharedBackgroundScrollLinkRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        WithGameplayCheckpoint(game, (root, batched) =>
        {
            bool ages = game == OracleGame.Ages;
            if (ages) root.LoadDebugRoom(0, 0x45);
            else root._seasonsGameplay!.DebugTravel(0, 0xb6);
            var session = root._gameplaySession!;
            var memory = session.Rooms.RuntimeState;
            var link = root._scene.Player;
            var app = new ApplicationValidationFixture(root);
            session.Entities.Clear();
            Vector2 start = new(72, 72);
            link.WarpTo(start);
            var rom = new BraceletRom(session.Rooms.CurrentRoom, start, 0, 0xff, game: game);
            rom.LoadSave(session.Rooms.SaveData);
            rom.InitializeWalkingAnimation();
            rom[0xcd00] = 1;
            rom[0xd01a] = 0xc2;
            memory.SetField("wLinkForceState", 0x0e);
            rom[0xcc4f] = 0x0e;
            int immobilized = memory.FieldAddress("wLinkImmobilized");
            const int damageFlags = 0x0d, protectionFrames = 9;
            int tick = 0;
            void Step(int count) => app.Step(count, Vector2.Down, batched: batched, afterUpdate: () =>
            {
                tick++;
                rom.UpdateLinkItems(session.Entities.FrameCounter, 0x80);
                FailIf(link.DamagePaletteActive != (rom[0xd01c] == damageFlags),
                    $"{game} Link $0e update {tick}: damage palette {link.DamagePaletteActive}, ROM flags ${rom[0xd01c]:x2}.");
                FailIf(link.InvincibilityFrames != unchecked((sbyte)rom[0xd02b]) ||
                    link.NativeContactSignal != (rom[0xd02a] != 0) ||
                    memory.ReadField("wLinkImmobilized") != rom.ReadNativeByte(immobilized) ||
                    (link.PendingContactDamageRaw & 0xff) != rom[0xd025],
                    $"{game} Link $0e update {tick}: invincibility {link.InvincibilityFrames}/{unchecked((sbyte)rom[0xd02b])}, " +
                    $"contact {link.NativeContactSignal}/{rom[0xd02a]}, immobilized ${memory.ReadField("wLinkImmobilized"):x2}/${rom.ReadNativeByte(immobilized):x2}, " +
                    $"pending damage ${link.PendingContactDamageRaw & 0xff:x2}/${rom[0xd025]:x2}.");
                var captured = TasObjectSlots.Capture(session, link, true).Slots["special"][0];
                if (rom[0xd005] is 1 or 2)
                    FailIf(captured.fields["var37"] is not int recordedRoom || recordedRoom != rom[0xd037],
                        $"{game} Link $0e update {tick}: recorded room used by background scroll differs from ROM.");
                else FailIf(captured.fields.ContainsKey("var37"), "Uninitialized background-scroll room must remain unknown.");
                FailIf(captured.fields["collision_mode"] is not int pending || pending != rom[0xd025],
                    $"{game} Link $0e update {tick}: TAS $25 must compare the retained pending-damage byte.");
                FailIf(!link.BackgroundScrollActive || rom[0xd004] != 0x0e ||
                    memory.ReadField("wLinkForceState") != rom[0xcc4f] ||
                    memory.ReadWramByte(0xd005) != rom[0xd005] ||
                    tick > 1 && memory.ReadWramByte(0xd037) != rom[0xd037] ||
                    link.Visible != ((rom[0xd01a] & 0x80) != 0) || link.PrecisePosition != start ||
                    rom.Word(0xd00a) != 72 * 256, $"{game} Link state $0e update {tick}, substate {memory.ReadWramByte(0xd005)}/{rom[0xd005]}, visibility {link.Visible}/{rom[0xd01a]:x2}.");
            });
            Step(1);
            // stage a contact after state selection. State $0e leaves damage pending
            // while updateSpecialObjects retires the signal and the upper lock bits.
            FailIf(!link.ApplyEnemyContactDamage(start - Vector2.Right * 8, 1, RingDamageSource.Generic,
                invincibilityFrames: protectionFrames, knockbackFrames: 0) || !link.NativeContactSignal,
                $"{game} Link $0e could not stage a pending contact.");
            rom[0xd025] = 0xfe;
            rom[0xd02a] = 1;
            rom[0xd02b] = protectionFrames;
            int expiryTick = tick + protectionFrames;
            memory.SetField("wLinkImmobilized", 0xa5);
            rom.SetNativeByte(immobilized, 0xa5);
            Step(1);
            // stage camera samples on both sides of the -7 pixel visibility boundary.
            foreach (byte y in new byte[] { 79, 80, 79 })
            {
                rom[ages ? 0xffaa : 0xffa8] = y;
                link.SetScrollingTransitionPosition(start, new(0, y));
                Step(1);
            }
            FailIf(!link.Visible || rom[0xd005] != 1, $"{game} Link did not reappear in his original room.");
            // cover all eight flash phases, expiry and the following update.
            Step(expiryTick + 1 - tick);
            link.ApplyInteractionInvincibility(2);
            rom[0xd02b] = 0xfe;
            Step(3);
        });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedLargeRoomRevealRom()
    {
        foreach (var game in new[] { OracleGame.Seasons, OracleGame.Ages })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var app = new ApplicationValidationFixture(root);
                var overlay = root._scene.RoomLoadReveal;
                bool seasons = game == OracleGame.Seasons;
                int destination = seasons ? 0xe7 : 0x04;
                if (seasons)
                {
                    var gameplay = root._seasonsGameplay!;
                    gameplay.Save.SetRoomFlag(3, 0xb5, SeasonsFloodgateRoomEntity.PoolDrained);
                    gameplay.LoadRoom(0x62, 0);
                }
                else root.LoadDebugRoom(0, 0x48);
                // warpSources.s: drained pool 0:62/$27 and cave 0:48/$21.
                root._scene.Player.WarpTo(PackedPosition(seasons ? 0x27 : 0x21));
                const int requestThroughLoad = 3;
                app.StepLogicalUpdates(requestThroughLoad, Vector2.Zero, batched: batched);
                FailIf(rooms.ActiveGroup != 4 || rooms.CurrentRoom.Id != destination || !overlay.Active ||
                    !ReferenceEquals(overlay.ClearedTilemap, rooms.CurrentRoom.ClearedTilemapTexture),
                    $"{game} expected reveal in 4:{destination:x2}, got {rooms.ActiveGroup}:{rooms.CurrentRoom.Id:x2}.");

                var native = seasons
                    ? LargeRoomArrival(rooms.CurrentRoom, game, 0x4a, WarpDestinationTransition.DontSetRespawn)
                    : LargeRoomArrival(rooms.CurrentRoom, game, CaveEntrancePosition, CaveEntranceTransition);
                Vector2 camera = native.RevealCameraOrigin();
                // destination initialization, camera reset, then bank1's column setup.
                app.StepLogicalUpdates(RoomTransitionController.RoomLoadRevealInitializationFrames, Vector2.Zero, batched: batched);
                native.AdvanceRoomReveal();
                FailIf(root._scene.Player.NativeNormalStateForInteraction != (native[0xd004] == 1),
                    $"{game}: destination state must match ROM during the column reveal.");
                FailIf(overlay.LoadedColumns != 0, $"{game} revealed a column before camera setup.");
                const int tileSize = RoomTransitionController.RoomLoadRevealColumnWidth;
                int left = OracleRoomData.ViewportWidth / 2, right = left;
                app.StepLogicalUpdates(RoomTransitionController.RoomLoadRevealColumnUpdates, Vector2.Zero, batched: batched, afterUpdate: () =>
                {
                    native.AdvanceRoomReveal();
                    int x = native.RevealColumn * tileSize - (int)camera.X;
                    if (x >= 0 && x < OracleRoomData.ViewportWidth)
                    {
                        left = Math.Min(left, x);
                        right = Math.Max(right, x + tileSize);
                    }
                    var bounds = RoomTransitionController.RoomLoadRevealBounds(overlay.LoadedColumns);
                    var origin = -session.Transitions.WorldToGameplayScreen(Vector2.Zero);
                    FailIf(!overlay.Visible || origin != camera || overlay.LoadedColumns != native.RevealColumnCount ||
                        bounds != (left, right),
                        $"{game} reveal: camera {origin}/{camera}, columns {overlay.LoadedColumns}/{native.RevealColumnCount}, bounds {bounds}/({left},{right}).");
                });
                // Stage a native initialized enemy at the last column. A fixed
                // Butterfly consumes RNG on every live visit, so this detects
                // any premature release of the enemy category during func_4000.
                var entities = session.Entities;
                entities.Clear();
                rooms.RuntimeState.SetField("wRoomStateModifier", 0);
                const byte x = 80, y = 64;
                var seed = entities.Random.CaptureState();
                var enemyRom = SharedNativeEnemyReference(rooms, root._scene.Player, EnemyId.Butterfly);
                enemyRom[0xff94] = seed.Rng1;
                enemyRom[0xff95] = seed.Rng2;
                enemyRom[0xcc32] = 0;
                enemyRom[0xcd00] = 2;
                enemyRom.ParseObjectStream([0xf7, 0, EnemyId.Butterfly, 0, y, x, 0xff]);
                var butterfly = new ButterflyCharacter(EnemyDefinitionDatabase.For(rooms.AssetRoot).Get(EnemyId.Butterfly, 0),
                    rooms.CurrentRoom, new Vector2(x, y), entities.Random);
                entities.AddEntity(new ButterflyRoomEntity(butterfly, entities, 0));
                butterfly.InitializeState(rooms.RuntimeState);
                enemyRom.AdvanceEnemies(entities.FrameCounter);
                var initialized = entities.Random.CaptureState();
                FailIf(initialized.Rng1 != enemyRom[0xff94] || initialized.Rng2 != enemyRom[0xff95] ||
                    butterfly.InitializationPending || enemyRom[0xd084] != 1,
                    $"{game} staged butterfly initialization differs from ROM.");
                // The native category samples scroll mode $02 before the
                // terminal reveal visit sets mode $01. It must not move yet.
                enemyRom.AdvanceEnemies(entities.FrameCounter + 1);
                native.AdvanceRoomReveal();
                app.StepLogicalUpdates(1, Vector2.Zero, batched: batched);
                FailIf(!native.RevealFinished || overlay.Active, $"{game} reveal release differs from ROM.");
                void CompareEnemy(string visit)
                {
                    var random = entities.Random.CaptureState();
                    FailIf(random.Rng1 != enemyRom[0xff94] || random.Rng2 != enemyRom[0xff95] ||
                        butterfly.Position != new Vector2(enemyRom.Word(0xd08c) / 256f, enemyRom.Word(0xd08a) / 256f),
                        $"{game} {visit}: butterfly position/RNG differs from ROM.");
                }
                CompareEnemy("terminal reveal");
                enemyRom[0xcd00] = native[0xcd00];
                enemyRom.AdvanceEnemies(entities.FrameCounter + 1);
                app.StepLogicalUpdates(1, Vector2.Zero, batched: batched);
                CompareEnemy("first normal visit");
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedDoorwayHandoff()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var memory = rooms.RuntimeState;
                var link = root._scene.Player;
                var app = new ApplicationValidationFixture(root);
                int exterior = game == OracleGame.Ages ? 0x58 : 0xe8;
                int interior = game == OracleGame.Ages ? 0xee : 0x91;
                int group = game == OracleGame.Ages ? 2 : 3;
                if (game == OracleGame.Ages) root.LoadDebugRoom(0, exterior);
                else root._seasonsGameplay!.DebugTravel(0, exterior);
                link.WarpTo(new(88, 100));
                app.Step(8, Vector2.Zero, batched: batched);
                void Right(int count) => app.Step(count, Vector2.Right, batched: batched);

                // both clean US ROMs select tile $45 at (88,75). Offsets below
                // count runGameLogic visits from initiateWarp, including zero.
                app.Step(25, Vector2.Up, batched: batched);
                FailIf(!session.Transitions.IsTransitioning || rooms.CurrentRoom.Id != exterior ||
                    link.Position != new Vector2(88, 75) || memory.ReadField("wDisabledObjects") != 0x1e ||
                    memory.ReadField("wLinkForceState") != 0x0a, $"{game} doorway +0: source request.");
                Right(1);
                FailIf(rooms.CurrentRoom.Id != exterior || memory.ReadField("wLinkForceState") != 0 ||
                    session.Entities.InitializedInteractionUpdatesAllowed || link.Position != new Vector2(88, 75),
                    $"{game} doorway +1: masked source pass.");
                // construction already assigns graphics. Mark the real actor after
                // construction; its next update publishes priority relative to Link.
                NpcCharacter Vasu() => session.Entities.Entities<NpcCharacter>().Single(n => n.Record is { Id: InteractionId.Vasu, SubId: 0 });
                void MarkVasu() => Vasu().ZIndex = 4095;
                session.Transitions.CommonGraphicsReloadRequested += MarkVasu;
                Right(1);
                session.Transitions.CommonGraphicsReloadRequested -= MarkVasu;
                FailIf(rooms.ActiveGroup != group || rooms.CurrentRoom.Id != interior ||
                    !session.Transitions.RoomLoadColumnRevealActive || link.Position != new Vector2(248, 248) ||
                    memory.ReadField("wWarpTransition") != 0x93 || memory.ReadField("wLinkForceState") != 0x0a,
                    $"{game} doorway +2: room {rooms.ActiveGroup:x}:{rooms.CurrentRoom.Id:x2}, XY {link.Position}, warp {memory.ReadField("wWarpTransition"):x2}, forced {memory.ReadField("wLinkForceState"):x2}.");
                var vasu = Vasu();
                FailIf(vasu.ZIndex != 4095, $"{game} doorway +2: Vasu ran on the load visit.");
                Right(1);
                FailIf(vasu.ZIndex != ObjectDrawPriority.RelativeToLink(vasu.Position.Y, link.Position.Y) ||
                    link.Position != new Vector2(80, 128) || memory.ReadField("wScrollMode") != 2 ||
                    memory.ReadField("wLinkForceState") != 0 || memory.ReadField("wMenuDisabled") != 1,
                    $"{game} doorway +3: Vasu's first visit and Link's entrance initialization.");
                Right(35);
                FailIf(link.Position != new Vector2(80, 128), $"{game} doorway +38: Link moved during the reveal.");
                Right(1);
                FailIf(link.Position != new Vector2(80, 127), $"{game} doorway +39: first automatic step.");
                Right(26);
                FailIf(!session.Transitions.IsTransitioning || link.Position != new Vector2(80, 101),
                    $"{game} doorway +65: final automatic step.");
                Right(1);
                FailIf(session.Transitions.IsTransitioning || link.Position != new Vector2(80, 101) ||
                    memory.ReadField("wMenuDisabled") != 0, $"{game} doorway +66: zero-counter release.");
                Right(1);
                FailIf(link.Position != new Vector2(81, 101) || link.FacingVector != Vector2I.Right,
                    $"{game} doorway +67: first accepted Right.");
            });
    }

    private static void CheckSharedTransitions(FrontendValidationRoot root, bool batched)
    {
        var engine = root._gameplaySession!;
        var rooms = engine.Rooms;
        var entities = root._gameplaySession!.Entities;
        var transitions = engine.Transitions;
        var player = root._scene.Player;
        var app = new ApplicationValidationFixture(root);
        var game = rooms.SaveData.Game;
        int initialGroup = rooms.ActiveGroup, initialRoom = rooms.CurrentRoom.Id;
        bool rejected = false;
        try { engine.BindTransitions(transitions, root._seasonsGameplay?.Collision ?? root._collision); } catch (ArgumentException) { rejected = true; }
        FailIf(!rejected || !transitions.UsesOwners(rooms,entities),$"{game}: a session must retain one authoritative transition binding.");
        entities.Clear(); player.Inventory.EquipA(0); player.Inventory.EquipB(0);
        var floor = Enumerable.Range(0,80).Select(index => new Vector2(index % 10 * 16 + 8,index / 10 * 16 + 8))
            .First(point => point.X is >= 24 and <= 136 && point.Y is >= 24 and <= 104 &&
                !player.World.Collides(point) && player.World.GetActiveTerrain(point).Terrain.Hazard == HazardType.None);
        player.WarpTo(floor);
        int position = rooms.CurrentRoom.GetPackedPosition(floor);
        int sourceCalls = 0;
        var sourceProbe = new ItemPhaseValidationEntity(() => sourceCalls++);
        entities.AddEntity(sourceProbe);
        var warp = new Warp(initialGroup,initialRoom,position,0,2,initialGroup,initialRoom,position,0,0);
        transitions.ApplyWarpWithFadeOut(player,warp);
        app.Step(31,Vector2.Zero,batched:batched);
        FailIf(!transitions.IsTransitioning || transitions.PhaseName != "FadeOut" || sourceCalls != 0,
            $"{game}: native ordinary fade-out must omit objects through update 31.");
        app.Step(1,Vector2.Zero,batched:batched);
        FailIf(transitions.PhaseName != "FadeIn" || sourceCalls != 0 || player.Position != floor,
            $"{game}: terminal fade-out update 32 must load the exact anchor and omit the destination object pass.");
        // This isolated probe tests the base fade owner without unrelated cold
        // destination graphics. Dedicated room-arrival tests cover the original
        // loader's VBlank yields. First prove that load retired the source.
        FailIf(entities.EntityAdapters<IRoomEntity>().Contains(sourceProbe),
            $"{game}: load must retire the original object stream.");
        foreach (var actor in entities.EntityAdapters<IRoomEntity>().ToArray())
            entities.RetireEntity(actor);
        int destinationCalls = 0;
        entities.AddEntity(new ItemPhaseValidationEntity(() => destinationCalls++));
        app.Step(32,Vector2.Zero,batched:batched);
        FailIf(!transitions.IsTransitioning || destinationCalls != 32 || sourceCalls != 0,
            $"{game}: destination objects must advance once per fade-in update, with the source stream retired.");
        app.Step(1,Vector2.Zero,batched:batched);
        FailIf(transitions.IsTransitioning || destinationCalls != 33,$"{game}: ordinary fade-in must release ownership on native update 33.");
        transitions.ApplyWarpWithFadeOut(player,warp);
        app.Step(5,Vector2.Zero,batched:batched);
        transitions.CancelPendingFadeOutWarp(initialGroup,initialRoom);
        app.Step(1,Vector2.Zero,batched:batched);
        FailIf(transitions.IsTransitioning || destinationCalls != 34 || rooms.CurrentRoom.Id != initialRoom,
            $"{game}: cancelling an uncommitted fade must resume the current room without replacing its objects.");
        entities.Clear();
        var trees = new GaleTreeWarpDatabase(rooms.AssetRoot);
        // clean-US warpTransition5_01 reads the landing tile only in Seasons;
        // Ages' missing read leaves A=$00 and always takes the collapsed hold.
        FailIf(rooms.CurrentRoom.ActiveCollisions != 0,"Fall landing fixture requires native overworld collision mode $00.");
        transitions.ApplyWarp(player,new Warp(initialGroup,initialRoom,position,0,0,initialGroup,initialRoom,position,0,5));
        entities.Clear();
        byte originalTile = rooms.CurrentRoom.GetMetatile(floor);
        byte originalCollision = rooms.CurrentRoom.GetTerrainInfo(floor).Collision;
        rooms.CurrentRoom.SetPositionTileAndCollision(floor,(byte)(game == OracleGame.Ages ? 0xfa : 0xfd),0,0);
        var landingSounds = root._sound.AttachPlayRequestAudit();
        app.Step(1,Vector2.Zero,batched:batched);
        for (int update = 0; update < 80 && player.IsRoomWarpFalling && !player.RoomWarpFallCollapsed; update++)
            app.Step(1,Vector2.Zero,batched:batched);
        FailIf(game == OracleGame.Ages ? !player.RoomWarpFallCollapsed || landingSounds.RequestsFor(SoundId.SndSplash) != 1 :
            player.IsRoomWarpFalling || landingSounds.RequestsFor(SoundId.SndSplash) != 0,
            $"{game}: native landing on water must retain Ages' collapsed/splash bug and Seasons' direct standing return.");
        rooms.CurrentRoom.SetPositionTileAndCollision(floor,originalTile,originalCollision,0);
        for (int update = 0; update < 100 && transitions.IsTransitioning; update++) app.Step(1,Vector2.Zero,batched:batched);
        FailIf(transitions.IsTransitioning,"Controlled hazard arrival must release its transition owner.");
        entities.Clear(); player.WarpTo(floor);
        if (game == OracleGame.Seasons)
        {
            // controlled native inputs: an off-center chimney tile and live
            // invincibility. Ordinary tile centering would reject this point.
            // Use the bound Vasu doorway rather than another group's missing interior.
            root._seasonsGameplay!.DebugTravel(0,0xe8);
            var sourceRoom = rooms.CurrentRoom;
            byte chimneyOriginalTile = sourceRoom.GetMetatile(floor);
            byte chimneyOriginalCollision = sourceRoom.GetTerrainInfo(floor).Collision;
            Vector2 chimneyPoint = floor - new Vector2(7,0);
            sourceRoom.SetPositionTileAndCollision(floor,0xeb,0,0);
            player.WarpTo(chimneyPoint); transitions.ClearDeactivatedWarp();
            FailIf(RoomTransitionController.LinkWithinTileWarpBounds(sourceRoom,position,chimneyPoint),
                "Chimney fixture must fail ordinary tile centering.");
            var native = new WarpLookupRom(game).Lookup(rooms.ActiveGroup,sourceRoom.Id,position);
            FailIf(!native.Found,"Native Seasons chimney must select its source/default warp.");
            var rom = ValidationRom.LoadCleanUs(game);
            int Word(int at) => rom.Span[at] | rom.Span[at + 1] << 8;
            int index = native.Group == 2 ? (native.Index + rooms.SaveData.ReadWramByte(0xc6df)) & 255 : native.Index;
            int targetAt = 4 * 0x4000 + (Word(4 * 0x4000 + 0x2d4e + native.Group * 2) & 0x3fff) + index * 3;
            int nativeRoom = rom.Span[targetAt];
            bool unavailable = !rooms.HasRoom(native.Group,nativeRoom), diagnosed = false;
            player.ApplyInteractionInvincibility(0x20);
            try { app.Step(1,Vector2.Zero,batched:batched); }
            catch (NotSupportedException exception) when (unavailable && exception.Message.Contains("bank4.applyWarpDest_b04",StringComparison.Ordinal))
            { diagnosed = true; }
            FailIf(unavailable ? !diagnosed || transitions.IsTransitioning : !transitions.IsTransitioning,
                "Chimney must bypass centering and either start its native destination or diagnose its missing room content.");
            FailIf(player.InvincibilityFrames != 0,"Native chimney entry must reset Link invincibility before warp initiation.");
            sourceRoom.SetPositionTileAndCollision(floor,chimneyOriginalTile,chimneyOriginalCollision,0);
            for (int update = 0; update < 200 && transitions.IsTransitioning; update++) app.Step(1,Vector2.Zero,batched:batched);
            if (rooms.CurrentRoom.Id != initialRoom) root._seasonsGameplay!.DebugTravel(initialGroup,initialRoom);
            entities.Clear(); player.WarpTo(floor);
        }
        var target = trees.Get(rooms,0);
        rooms.SaveData.SetRoomFlag(initialGroup,target.Room,OracleSaveData.RoomFlagVisited);
        FailIf(target.Room == initialRoom,"Gale handoff fixture needs a distinct source and target room.");
        var approach = (from index in Enumerable.Range(0,80)
            let point = new Vector2(index % 10 * 16 + 8,index / 10 * 16 + 8)
            from direction in new[] { Vector2I.Up,Vector2I.Right,Vector2I.Down,Vector2I.Left }
            where Enumerable.Range(0,41).All(distance =>
            {
                Vector2 sample = point + (Vector2)direction * distance;
                return sample.X is >= 16 and <= 144 && sample.Y is >= 16 and <= 112 &&
                    !player.World.Collides(sample) && player.World.GetActiveTerrain(sample).Terrain.Hazard == HazardType.None;
            })
            select new { Point = point,Direction = direction }).FirstOrDefault();
        FailIf(approach is null,$"{game}: Gale input fixture needs a clear native floor approach.");
        floor = approach!.Point;
        CheckPunchContact(root, floor, approach.Direction, batched);
        EnsureSeedSatchel(player.Inventory);
        player.Inventory.GiveTreasure(TreasureId.GaleSeeds,0x20);
        player.Inventory.SelectSatchelSeeds(3); player.Inventory.EquipA(0); player.Inventory.EquipB(TreasureId.SeedSatchel);
        void OpenPhysicalGale()
        {
            entities.Clear(); player.WarpTo(floor);
            player.Face(approach.Direction);
            int ammo = player.Inventory.GaleSeeds;
            app.Step(1,Vector2.Zero,held:["item"],pressed:["item"],batched:batched);
            FailIf(!player.IsUsingSeedSatchel || entities.Entities<EmberSeedEffect>().Count != 1 ||
                player.Inventory.GaleSeeds != ammo - ((ammo & 15) == 0 ? 7 : 1),
                $"{game}: fresh Gale Satchel input must allocate its child and consume one BCD seed.");
            (string Field, byte Value)[] gates = [("wWarpsDisabled", 1), ("wMenuDisabled", 1),
                ("wDisableLinkCollisionsAndMenu", 1), ("wcc95", 0x80), ("wLinkGrabState2", 0x4f), ("wDisableWarpTiles", 1)];
            int gateIndex = 0;
            for (int update = 0; update < 220 && !engine.Menus.Map.IsOpen; update++)
            {
                Vector2 movement = Vector2.Zero;
                var child = entities.Entities<EmberSeedEffect>().FirstOrDefault();
                if (!player.GaleActive && child is { State: not EmberState.Flying } &&
                    (child.PrecisePosition - player.PrecisePosition).Dot((Vector2)approach.Direction) > 4)
                    movement = approach.Direction;
                if (gateIndex < gates.Length && child is { State: EmberState.Gale, GaleSubstate: 0 } &&
                    (child.PrecisePosition - player.PrecisePosition).Length() <= 9)
                {
                    var (field, value) = gates[gateIndex++];
                    byte previous = rooms.RuntimeState.ReadField(field);
                    rooms.RuntimeState.SetField(field, value);
                    app.Step(1,movement,batched:batched);
                    rooms.RuntimeState.SetField(field, previous);
                    FailIf(player.GaleActive != (field == "wDisableWarpTiles"),
                        $"{game}: outdoor Gale capture with {field}=${value:x2} differs from galeSeedTryToWarpLink.");
                }
                else app.Step(1,movement,batched:batched);
            }
            FailIf(gateIndex != gates.Length, $"{game}: Gale gate fixture missed outdoor overlap.");
            FailIf(!engine.Menus.Map.IsOpen || !player.GaleActive || !engine.Menus.Pause.IsLeased ||
                root._scene.MapScreen.CursorRoom != target.Room,
                $"{game}: physical Gale capture must reach the shared menu and native first visited tree.");
            FailIf(player.NativeDispatchState != 7 || player.NativeDispatchSubstate(7) != 2,
                $"{game}: the physical seed item must publish Link substate $02 before the menu opens.");
        }
        void ConfirmGalePrompt(bool cancel)
        {
            string open = cancel ? "item" : "attack";
            var dialogue = root._scene.Dialogue;
            app.Step(1, Vector2.Zero, held:[open], pressed:[open], batched:batched);
            for (int tick = 0; tick < 600 && !dialogue.ChoiceCursorVisible; tick++)
            {
                bool next = dialogue.IsPageComplete && dialogue.HasNextMessage && !dialogue.IsScrollingText;
                app.Step(1, Vector2.Zero, held:next ? ["attack"] : [], pressed:next ? ["attack"] : [], batched:batched);
            }
            FailIf(!dialogue.ChoiceCursorVisible, $"{game}: Gale prompt must print and accept a choice.");
            if (cancel) app.Step(1, Vector2.Zero, held:["item"], pressed:["item"], batched:batched);
            FailIf(dialogue.SelectedChoice != (cancel ? 1 : 0), $"{game}: Gale prompt selected the wrong option.");
            app.Step(1, Vector2.Zero, held:["attack"], pressed:["attack"], batched:batched);
            app.Step(2, Vector2.Zero, batched:batched);
            FailIf(!dialogue.IsOpen || !engine.Menus.Map.IsOpen, $"{game}: the map must wait for the textbox closing updates.");
            app.Step(1, Vector2.Zero, batched:batched);
            FailIf(dialogue.IsOpen || !engine.Menus.Map.IsOpen, $"{game}: the map must consume the result after the textbox releases it.");
        }
        OpenPhysicalGale();
        ConfirmGalePrompt(cancel:true);
        app.Step(1,Vector2.Zero,batched:batched); app.Step(22,Vector2.Zero,batched:batched);
        FailIf(engine.Menus.Map.IsActive || !player.IsRoomWarpFalling || rooms.CurrentRoom.Id != initialRoom || transitions.IsTransitioning,
            $"{game}: Gale cancellation must return to the current room's Link-owned fall without starting another room warp.");
        for (int update = 0; update < 160 && player.IsRoomWarpFalling; update++) app.Step(1,Vector2.Zero,batched:batched);
        FailIf(player.IsRoomWarpFalling || player.GaleActive,$"{game}: Gale cancellation must finish and permit another capture.");
        OpenPhysicalGale();
        ConfirmGalePrompt(cancel:false);
        app.Step(1,Vector2.Zero,batched:batched); app.Step(31,Vector2.Zero,batched:batched);
        FailIf(!engine.Menus.Map.IsActive || rooms.CurrentRoom.Id != initialRoom,$"{game}: Gale travel must retain its source through white-fade update 31.");
        app.Step(1,Vector2.Zero,batched:batched);
        Vector2 anchor = new((target.Position & 15) * 16 + 8,(target.Position >> 4) * 16 + 8);
        FailIf(engine.Menus.Map.IsActive || engine.Menus.Pause.IsLeased || rooms.CurrentRoom.Id != target.Room ||
            !transitions.IsTransitioning || player.IsRoomWarpFalling || player.Position != anchor,
            $"{game}: Gale white update 32: map={engine.Menus.Map.IsActive}, pause={engine.Menus.Pause.IsLeased}, room=${rooms.CurrentRoom.Id:x2}/${target.Room:x2}, " +
            $"transition={transitions.IsTransitioning}/{transitions.PhaseName}, fall={player.IsRoomWarpFalling}, position={player.Position}/{anchor}.");
        // arrival graphics may suspend the first visit; Start belongs to the
        // following logical input sample, not the intervening VBlank.
        app.StepLogicalUpdates(1,Vector2.Zero,batched:batched);
        int initialZ = Math.Max((-(int)anchor.Y - 8) & 0xff,0x80);
        FailIf(!player.IsRoomWarpFalling || player.Position != anchor + new Vector2(0,-4) || player.ObjectZHigh != initialZ,
            $"{game}: first destination object update must sample objectGetZAboveScreen before subtracting Y=$04.");
        int z = player.RoomWarpFallZ;
        app.Step(1,Vector2.Zero,held:["inventory"],pressed:["inventory"],batched:batched);
        app.Step(22,Vector2.Zero,batched:batched);
        FailIf(!engine.Menus.Inventory.IsActive || !engine.Menus.Pause.IsLeased || player.RoomWarpFallZ != z,
            $"{game}: Start must pause an initialized falling arrival through the shared menu lifecycle.");
        app.Step(1,Vector2.Zero,held:["inventory"],pressed:["inventory"],batched:batched);
        app.Step(22,Vector2.Zero,batched:batched);
        for (int update = 0; update < 160 && transitions.IsTransitioning; update++) app.Step(1,Vector2.Zero,batched:batched);
        FailIf(transitions.IsTransitioning || player.IsRoomWarpFalling || player.GaleActive || engine.Menus.Pause.IsLeased,
            $"{game}: menu release must resume and complete the same arrival without a stale palette or pause owner.");
        app.Step(2,Vector2.Zero,batched:batched);
        if (game == OracleGame.Ages) root.LoadDebugRoom(initialGroup,initialRoom);
        else root._seasonsGameplay!.DebugTravel(initialGroup,initialRoom);
        entities.Clear(); player.WarpTo(floor);
    }
}
