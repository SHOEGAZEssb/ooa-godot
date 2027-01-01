using System.Text;
using System.Threading.Tasks;

namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsOpeningAssets()
    {
        var data = new SeasonsOpeningData(new SeasonsWorldData());
        var save = OracleSaveData.CreateStandardGame(OracleGame.Seasons);
        byte[] bytes = save.Serialize();
        foreach (int slot in Enumerable.Range(0, 3))
            FailIf(OracleSaveStore.Save(save, OracleSaveStore.PathForSlot(slot, OracleGame.Ages)).Success,
                $"A Seasons image must not overwrite Ages slot ${slot:x2}.");
        FailIf(save.Game != OracleGame.Seasons || save.RespawnRoom != 0xa7 || save.RespawnX != 0x48 || save.RespawnY != 0x38 || save.RespawnFacing != 2 ||
            Encoding.ASCII.GetString(bytes, 2, 8) != "Z11216-0" || OracleSaveData.TryDeserialize(bytes, OracleGame.Ages, out _) ||
            !OracleSaveData.TryDeserialize(bytes, OracleGame.Seasons, out _),
            "Seasons new-file initialization must retain its own checkpoint, signature and save boundary.");
        var inventory = new InventoryState(new TreasureDatabase(SeasonsGameContent.AssetRoot), save, runtimeState: new(OracleGame.Seasons));
        var memory = new OracleRuntimeState(OracleGame.Seasons);
        memory.SetField("wDisabledObjects", 0x81);
        memory.SetField("wActiveTilePos", 0x44);
        FailIf(memory.ReadWramByte(0xcca4) != 0x81 || memory.ReadWramByte(0xcc8a) != 0 || memory.ReadWramByte(0xccb3) != 0x44,
            "Shared typed WRAM fields must bind to Seasons addresses while raw script reads retain physical addresses.");
        FailIf(!inventory.HasTreasure(TreasureId.Punch) || inventory.MaxHealthQuarters != 12 || inventory.HealthQuarters != 12,
            "Seasons inventory must resolve common treasure/health symbols to its own saved bytes.");
        var itemSave = OracleSaveData.CreateStandardGame(OracleGame.Seasons);
        // include/wram.s: Seasons' $c6b0-$c6b4 and shared seed selector $c6bf.
        itemSave.WriteWramByte(0xc6b0, 0x09);
        itemSave.WriteWramByte(0xc6b1, 2);
        itemSave.WriteWramByte(0xc6b2, 1);
        itemSave.WriteWramByte(0xc6b3, 2);
        itemSave.WriteWramByte(0xc6b4, 2);
        itemSave.WriteWramByte(0xc6bf, 3);
        var itemInventory = new InventoryState(TreasureDatabase.For(SeasonsGameContent.AssetRoot), itemSave);
        FailIf(itemInventory.ObtainedSeasons != 0x09 || itemInventory.BoomerangLevel != 2 ||
            itemInventory.MagnetGlovePolarity != 1 || itemInventory.SlingshotLevel != 2 ||
            itemInventory.FeatherLevel != 2 || itemInventory.SlingshotSelectedSeeds != 3,
            "Shared inventory must expose the Seasons scalar fields rather than Ages-only zero placeholders.");
        itemInventory.SelectSlingshotSeeds(4);
        FailIf(itemSave.ReadWramByte(0xc6bf) != 4 || itemSave.ReadWramByte(0xc6b0) != 0x09 ||
            itemSave.ReadWramByte(0xc6b1) != 2 || itemSave.ReadWramByte(0xc6b2) != 1 ||
            itemSave.ReadWramByte(0xc6b3) != 2 || itemSave.ReadWramByte(0xc6b4) != 2,
            "Changing Seasons seed selection must preserve its native weapon levels, season flags and magnet polarity.");
        // include/wram.s and both games' fileManagement.s use distinct fields.
        var fields = OracleSaveData.CreateStandardGame(OracleGame.Seasons);
        fields.NameChild("Pip");
        fields.MarkRingSecretGenerated();
        for (int index = 0; index < 0x12; index++) fields.AddGashaMaturity(0x100 - 1);
        fields.AddGashaMaturity(0x46);
        fields.SetGashaSpotPlanted(15, true);
        FailIf(!fields.ChildNamed || (fields.ReadWramByte(0xc6dc) & 1) == 0 ||
            fields.ReadWramByte(0xc6e2) != 0 || fields.GashaMaturity != 0x1234 ||
            fields.ReadWramByte(0xc65c) != 0x34 || fields.ReadWramByte(0xc65d) != 0x12 ||
            fields.ReadWramByte(0xc64b) != 0x80 || !fields.HasGlobalFlag(0x31) || fields.HasGlobalFlag(0x28),
            "Seasons child and Gasha fields must use $c6dc/$c65c-$c65d/$c64b, without writing the Ages locations.");
        var shadow = TerrainShadow.Load(SeasonsGameContent.AssetRoot);
        var terrain = new LinkTerrainEffectDatabase(SeasonsGameContent.AssetRoot);
        FailIf(shadow.Offset != new Vector2(-4, 3) || shadow.Texture.GetSize() != new Vector2(8, 16) ||
            terrain.FrameFor(0xf9, Vector2.Zero, 0)?.Kind != LinkTerrainEffectKind.Grass ||
            terrain.FrameFor(0xfa, Vector2.Zero, 0)?.Kind != LinkTerrainEffectKind.Puddle ||
            terrain.FrameFor(0xfc, Vector2.Zero, 0)?.Kind != LinkTerrainEffectKind.Puddle ||
            !TopDownAirDatabase.For(SeasonsGameContent.AssetRoot).Parameters.AnimationPhaseDurations.SequenceEqual(new[] { 9, 9, 6 }),
            "Seasons terrain IDs, raw shadow OAM and gameplay Link's jump phases must come from its own presentation data.");
        FailIf(data.LinkSprites.Record.TextId != 0x0c16 || data.LinkSprites.Record.InitialWaitFrames != 300 ||
            data.LinkSprites.Record.LinkSummonedFlag != 0x2a || data.LinkSprites.Record.PregameIntroDoneFlag != 0x21 ||
            !data.Text(0x0c16).Contains("Accept our\nquest, hero!"), "Seasons pregame lost its source text, flags or $012c wait.");
        var troupe = data.TroupePlacements();
        FailIf(data.CastleLightning.Length != 13 || data.CastleLightning[0] != (60,0,0x7f33) ||
            data.CastleLightning[4] != (120,0,0x7f3b) || data.CastleLightning[11] != (12,2,0x7f49),
            "INTERAC_88 lost the source flash sequence or its $78 pause.");
        FailIf(troupe.Count != 7 || troupe[0] != (0x4e,0,new Vector2(0x18,0x29)) ||
            troupe[6] != (0x4e,6,new Vector2(0x48,0x10)), "Seasons troupe placement order/coordinates differ from objectData7e4e.");
        foreach (int room in new[] { 0xa7,0x97,0x98,0xb6,0xb8,0xc6,0xc8 })
        foreach (int season in Enumerable.Range(0,4))
        {
            OracleRoomData loaded = data.World.LoadRoom(room, season);
            FailIf(loaded.Width != 160 || loaded.Height != 128 || loaded.Texture.GetSize() != new Vector2(160,128),
                $"Seasons opening room $00:${room:x2} season ${season:x2} lost its source geometry.");
        }
        foreach (int room in Enumerable.Range(0, 256))
        foreach (int season in Enumerable.Range(0, 4))
        {
            OracleRoomData loaded = data.World.LoadRoom(room, season);
            FailIf(loaded.Width != 160 || loaded.Height != 128,
                $"Seasons overworld room $00:${room:x2} must retain its 10-by-8 layout.");
        }
        var content = new SeasonsRoomContent(data.World);
        OracleRoomData camp = content.LoadRoom(0, 0x98, save, memory, 0, 0);
        byte[] campMappings = camp.CaptureBackgroundMappings(true);
        FailIf(camp.GetPackedStorageMetatile(0x14) != 0 || camp.GetPackedStorageMetatile(0x24) != 0 ||
            campMappings[0x10a * 2] != 0x30 || campMappings[0x10a * 2 + 1] != 4 ||
            campMappings[0x12a * 2] != 0x31 || campMappings[0x10b * 2 + 1] != 0x24 ||
            camp.GetTerrainInfo(new(0x58, 0x48)).Collision != 0x0f ||
            camp.GetTerrainInfo(new(0x58, 0x68)).Collision != 5,
            "roomGfxChanges.s must install the campfire wood at $10a/$12a, mirrored half, roadblocks and partial collision $65.");
        save.SetRoomFlag(0, 0x98, 0x40);
        camp = content.LoadRoom(0, 0x98, save, memory, 0, 0);
        FailIf(camp.CaptureBackgroundMappings(true)[0x10a * 2] == 0x30 ||
            camp.GetTerrainInfo(new(0x58, 0x48)).Collision == 0x0f,
            "The destroyed troupe must clear its visual and collision overlays on re-entry after room flag $40.");
        foreach (var (id, subid) in new[] { (0x4e,0),(0x4e,4),(0x4e,5),(0x4e,6),(0x4e,7),(0x4f,0),(0x4f,1),(0x4f,2),(0x4f,3),(0x4f,4),(0x9d,0),(0x9f,0),(0xa5,9),(0x27,0) })
        {
            var actor = data.CreateActor(id, subid, Vector2.Zero);
            try { FailIf(actor.CurrentAnimationOpaquePixels == 0, $"Seasons opening actor ${id:x2}:${subid:x2} has no visible source pixels."); }
            finally { actor.Free(); }
        }
        data.World.LoadRoom(0x98, 0);
        // counts from the source PNG cells with invert:false, independently of actors.tsv.
        foreach (var (subid, animation, opaque) in new[] { (2, 3, 104), (3, 6, 100), (0, 0x0e, 400) })
        {
            var actor = data.CreateActor(0x4f, subid, Vector2.Zero);
            try
            {
                actor.SetScriptAnimation(data.Animation(0x4f, animation));
                FailIf(actor.CurrentAnimationOpaquePixels != opaque,
                    $"Din imprisonment ${subid:x2} animation ${animation:x2} lost its native shade-zero transparency, including mixed-polarity appended crystal graphics.");
            }
            finally { actor.Free(); }
        }
        FailIf(data.World.Palettes.Resolve(2, 0) != new Color(1,1,0x0e / 31f) || data.World.Palettes.Resolve(2, 1) != new Color(0x0e / 31f,0x1c / 31f,2 / 31f) ||
            data.World.SpritePalettes[0, 3] != new Color(1,0x1a / 31f,0x11 / 31f),
            "Seasons spring PALH_10 and standard OBJ palettes lost their source RGB5 colors.");
    }

    private async Task ValidateSeasonsOpeningFlow()
    {
        byte[]? baseline = null;
        int baselineRng = 0;
        string[]? baselineTrace = null;
        foreach (bool batched in new[] { false, true })
        {
            var root = new FrontendValidationRoot();
            SubViewport? captureViewport = null;
            if (!string.IsNullOrEmpty(OS.GetEnvironment("OOA_SEASONS_SCREENSHOT_OUTPUT")))
            {
                captureViewport=new() {Size=new(160,144),Disable3D=true,
                    RenderTargetUpdateMode=SubViewport.UpdateMode.Always,
                    CanvasItemDefaultTextureFilter=Viewport.DefaultCanvasItemTextureFilter.Nearest};
                AddChild(captureViewport);captureViewport.AddChild(root);
            }
            else AddChild(root);
            try
            {
                GameSelectScreen selector = root.InitializeGameSelect();
                selector.RequestPointerSelection(OracleGame.Seasons, true); root.Step(1, false);
                root.CompleteBootToTitle(false);
                StartSeasonsFileForValidation(root, batched);
                var session = root._seasonsGameplay ?? throw new InvalidOperationException("Seasons selection did not start its new game.");
                // The opening importer must retain the actual source-bank
                // cursor for the selected frame, including original loops.
                foreach (var (id, subid, animation) in new (int, int, int?)[]
                {
                    (0x4e, 0, null), (0x4e, 6, null), (0x4e, 7, null),
                    (0x4e, 6, 6), (0x4f, 0, 0x0e), (0x4f, 3, 6), (0x4f, 1, null), (0xa5, 6, null), (0xa5, 9, null)
                })
                {
                    var data = session.OpeningData;
                    var actor = data.CreateActor(id, subid, Vector2.Zero);
                    try
                    {
                        int index = animation ?? actor.Record.DefaultAnimation;
                        if (animation.HasValue)
                            actor.SetScriptAnimation(data.Animation(id, index), frameSourceOffsets: null,
                                nativeAnimationCursors: data.AnimationCursors(id, index));
                        var native = new LinkCollisionRom(bankedStack: true, game: OracleGame.Seasons);
                        const int page = 0xd140;
                        native[page + 1] = (byte)id; native[page + 2] = (byte)subid;
                        native[0xffac] = 0x40; native[0xffad] = 0xd1;
                        native.Call(0x25cb, bank: 0, objectPage: 0xd1, accumulator: index);
                        for (int visit = 0; visit < 48; visit++)
                        {
                            FailIf(actor.CurrentNativeAnimationPointer != native.Word(page + 0x22) ||
                                actor.CurrentAnimationCounter != native[page + 0x20] ||
                                actor.CurrentAnimationParameter != native[page + 0x21],
                                $"Opening actor ${id:x2}:{subid:x2} animation ${index:x2} visit {visit}: actual cursor/counter/parameter differs.");
                            if (native[page + 0x21] == 0xff) break;
                            native.Call(0x25b8, bank: 0, objectPage: 0xd1);
                            actor.AdvanceAnimationUpdates(1);
                        }
                    }
                    finally { actor.Free(); }
                }
                // let Godot publish the new viewport/camera before inspecting
                // canvas transforms during many manually scheduled updates.
                var preparedFrame=session.FrameCounter;
                await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                FailIf(session.FrameCounter!=preparedFrame,"Viewport preparation must not advance controlled Seasons gameplay.");
                FailIf(selector.IsActive || session.Phase != SeasonsOpeningPhase.Pregame || root.FileSlotExists(0, OracleGame.Ages),
                    "Seasons must begin its own pregame without touching an Ages file slot.");
                int previousPlaytime = session.Save.ReadField("wPlaytimeCounter");
                int forestFadeUpdates = 0;
                int troupeArrivalTransfers = 0;
                bool sawForestFade = false, sawTroupeLoad = false;
                FrontendRom? danceVisibility = null;
                bool danceHidden = false;
                var sourceOamFlags = new Dictionary<(int Id,int Subid),byte>();
                void CompareOpeningOam(SeasonsOpeningActor actor, TasObjectSlot captured)
                {
                    if (!actor.Initialized || !actor.Node.Visible) return;
                    CompareSourceOam(actor.Id, actor.Subid, actor.Slot, captured);
                    FailIf(actor.NativeOamFlags != sourceOamFlags[(actor.Id, actor.Subid)],
                        "Opening actor must derive its full source attribute byte.");
                }
                void CompareSourceOam(int id, int subid, int slot, TasObjectSlot captured)
                {
                    if (!sourceOamFlags.TryGetValue((id,subid),out byte expected))
                    {
                        var native = new LinkCollisionRom(bankedStack:true,game:OracleGame.Seasons);
                        int page = 0xd0 + slot, address = (page << 8) | 0x40;
                        native[address] = 1; native[address+1]=(byte)id; native[address+2]=(byte)subid;
                        native[0xffac]=0x40; native[0xffad]=(byte)page;
                        native.Call(0x15e9,bank:8,objectPage:page); // actual interactionInitGraphics
                        sourceOamFlags[(id,subid)] = expected = native[address+0x1c];
                    }
                    FailIf(!captured.fields.TryGetValue("oam_flags",out var value) || Convert.ToInt32(value)!=expected,
                        $"Opening actor {id:x2}:{subid:x2}: source render attribute {value}/{expected:x2}.");
                }
                var application = new ApplicationValidationFixture(root, () =>
                {
                    foreach (var actor in session.Actors.Where(actor => actor.Initialized && actor.Node.Visible &&
                        actor.Id == 0xa5 && actor.Subid is 6 or 9))
                        if (!sourceOamFlags.ContainsKey((actor.Id,actor.Subid)))
                            CompareOpeningOam(actor, TasObjectSlots.CaptureSlot(root._gameplaySession!, session.Link, true, "interaction", actor.Slot));
                    foreach (var binding in session.Entities.InteractionSlots.OccupiedSlots())
                    {
                        if (binding.Entity?.Node.Visible != true) continue;
                        var identity = binding.Entity switch
                        {
                            ExclamationMarkRoomEntity { Initialized: true } => ((int)InteractionId.ExclamationMark, 0),
                            EraOrSeasonInfoRoomEntity { Node: EraOrSeasonInfoDisplay info } => ((int)InteractionId.EraOrSeasonInfo, info.SubId),
                            _ => (-1,-1)
                        };
                        if (identity.Item1 >= 0 && !sourceOamFlags.ContainsKey(identity))
                            CompareSourceOam(identity.Item1, identity.Item2,binding.Index,
                                TasObjectSlots.CaptureSlot(root._gameplaySession!, session.Link,true, "interaction", binding.Index));
                    }
                    if (session.Phase == SeasonsOpeningPhase.Troupe && session.Fading && (session.Signal(3) & 0x40) != 0)
                    {
                        var slot = TasObjectSlots.CaptureSlot(root._gameplaySession!, session.Link, true, "special", 0);
                        var native = new LinkCollisionRom(bankedStack: true, game: OracleGame.Seasons);
                        native[0xd000] = 3;
                        native.Call(0x41b5, bank: 5, objectPage: 0xd0);
                        native.Call(0x1dfa, bank: 0, objectPage: 0xd0);
                        FailIf(!slot.fields.TryGetValue("visible_flags", out var flags) ||
                            Convert.ToInt32(flags) != native[0xd01a] || session.Link.NativeDispatchState != 1,
                            "The actual normal Link palette gate must retain the preceding native draw byte.");
                    }
                    if (session.Link.NativeSeasonsDanceHandoffPending)
                    {
                        if (danceVisibility is null)
                        {
                            danceVisibility = new FrontendRom(OracleGame.Seasons);
                            var native = new LinkCollisionRom(bankedStack: true, game: OracleGame.Seasons);
                            native[0xd000] = 3;
                            native.Call(0x41b5, bank: 5, objectPage: 0xd0);
                            native.Call(0x1dfa, bank: 0, objectPage: 0xd0);
                            danceVisibility[0xd01a] = native[0xd01a];
                        }
                        if (!danceHidden && session.Opening!.Screen.Visible)
                        {
                            danceVisibility.ExecuteSeasonsDanceVisibilityWrite(reveal: false);
                            danceHidden = true;
                        }
                        var slot = TasObjectSlots.CaptureSlot(root._gameplaySession!, session.Link, true, "special", 0);
                        FailIf(!slot.fields.TryGetValue("visible_flags", out var flags) ||
                            Convert.ToInt32(flags) != danceVisibility[0xd01a],
                            "The original pending dance Link must carry the actual fullscreen D01a bit write.");
                    }
                    if (danceHidden && danceVisibility is not null && session.Opening?.Screen.Visible == false && !session.Link.NativeSeasonsDanceHandoffPending)
                    {
                        danceVisibility.ExecuteSeasonsDanceVisibilityWrite(reveal: true);
                        FailIf(!session.Link.NativeLinkVisibilityPublished || session.Memory.ReadWramByte(0xd01a) != danceVisibility[0xd01a],
                            "The original fullscreen restore and admitted Link must restore the physical draw byte.");
                        danceHidden = false;
                        danceVisibility = null;
                    }
                    if (session.Phase == SeasonsOpeningPhase.Arrival)
                        FailIf(!session.Hud.Visible || session.Hud.StatusBarHidden ||
                            session.Memory.ReadField("wDontUpdateStatusBar") != 0,
                            "linkSummonedCutscene must present the normal HUD from its initial room load.");
                    if (!sawTroupeLoad && session.Phase == SeasonsOpeningPhase.Troupe)
                    {
                        // Clean US $0a:$670b installs $80,$97,$00,$44,$83.
                        // The room ID changes 125 main updates after the first
                        // delayed white-fade step, not after a 32-update fade.
                        if (session.RoomId == 0xa7)
                        {
                            FailIf(!session.Transitions.IsTransitioning ||
                                !session.Save.HasGlobalFlag(SeasonsGlobalFlag.SeasonAlwaysSpring),
                                "Din's $83 warp must set permanent spring and keep the forest loaded under the source fade.");
                            var pose = SomariaPrivate<ObjectSpriteFrame?>(session.Link, "_cutsceneSpriteFrame");
                            FailIf(session.Link.NativeDispatchId != SpecialObjectId.LinkCutscene ||
                                session.Memory.ReadWramByte(0xd002) != 2,
                                "Forest source fade must retain the actual sleeping cutscene dispatch ID/subid until room reload.");
                            FailIf(!pose.HasValue || session.Link.FacingVector != Vector2I.Down ||
                                session.Memory.ReadWramByte(0xd030) != 0x09 ||
                                session.Memory.ReadWramByte(0xd031) != 0x22,
                                "The forest fade must keep drawing the native sleeping Link pose, not the standing fallback.");
                            forestFadeUpdates++;
                            sawForestFade = true;
                        }
                        else
                        {
                            bool correctDestination = session.Rooms.ActiveGroup == 0 && session.RoomId == 0x97;
                            FailIf(!sawForestFade || forestFadeUpdates != 125 || !correctDestination,
                                $"Din's $83 warp reached room ${session.RoomId:x2} after {forestFadeUpdates} source updates; expected $97 after 125.");
                            sawTroupeLoad = true;
                        }
                    }
                    int playtime = session.Save.ReadField("wPlaytimeCounter");
                    if (sawTroupeLoad && session.RoomId == 0x97 && root._gameplaySession!.ObjectPassSuspended)
                    {
                        // native cutscene00 yields once for the cold season-info graphics.
                        // Link's standing warp handler has run, but no second Link update has.
                        troupeArrivalTransfers++;
                        FailIf(session.Link.FacingVector != Vector2I.Down ||
                            session.Link.PrecisePosition != new Vector2(0x48, 0x48),
                            "Forest $83 selects a delayed fade, not EnterScreen; the $00 arrival stands facing down.");
                    }
                    if (playtime == previousPlaytime) return;
                    FailIf(playtime != ((previousPlaytime + 1) & 0xff) || session.FrameCounter != playtime,
                        "Seasons mainThread must publish playtime before native intro, scroll and normal object phases, once per original update.");
                    previousPlaytime = playtime;
                });
                int frontendRng = session.Random.Calls;
                FailIf(frontendRng != 34, "Seasons title must consume its shared RNG before the opening; boot preparation must not.");
                int chunk = batched ? 4 : 1;
                for (int update = 0; update < 2400; update += chunk)
                {
                    application.Step(chunk, Vector2.Zero, ["attack"], update % 4 == 0 ? ["attack"] : [], batched);
                    if (!batched && update == 400) await CaptureSeasonsOpeningScreen("pregame",root.GetViewport());
                    if (!batched && session.Phase == SeasonsOpeningPhase.Forest && session.Actors.Any(actor => actor is { Id: 0xa5 } && actor.Node.Position.Y is > 20 and < 48))
                        await CaptureSeasonsOpeningScreen("forest",root.GetViewport());
                }
                FailIf(session.Phase != SeasonsOpeningPhase.Troupe || !sawTroupeLoad,
                    "Seasons summoning/discovery failed to reach playable room $97 through its shared warp.");
                application.Step(40, Vector2.Zero, batched: batched);
                FailIf(troupeArrivalTransfers != 1 || session.DisabledObjects != 0 || session.Link.CutsceneControlled ||
                    session.Link.Position != new Vector2(0x48,0x48) || session.Link.FacingVector != Vector2I.Down,
                    "Forest warp must load at $44, yield once for cold graphics, and return control facing down without an entrance walk.");
                WalkSeasons(application, session, point => point.X == 154 && point.Y == 0x38);
                application.Step(2, Vector2.Right);
                FailIf(!session.Scrolling || session.RoomId != 0x98, "The troupe must be reachable through room $97's actual east boundary.");
                int rngBeforeScroll = session.Random.Calls;
                application.Step(47, Vector2.Zero, batched: batched);
                FailIf(session.Scrolling || session.Random.Calls != rngBeforeScroll, "Destination actors and placement RNG must remain frozen during scrolling.");
                application.Step(4, Vector2.Zero);
                if (!batched) await CaptureSeasonsOpeningScreen("troupe",root.GetViewport());
                var capturedTroupe = TasObjectSlots.Capture(root._gameplaySession!, session.Link, true).Slots["interaction"];
                foreach (var actor in session.Actors.Where(actor => actor.Id == 0x4e))
                {
                    var allocator = new LinkCollisionRom(bankedStack: true, game: OracleGame.Seasons);
                    for (int slot = 2; slot <= actor.Slot; slot++) allocator.Call(0x3ac6, bank: 0);
                    int address = 0xd040 + actor.Slot * 0x100;
                    var captured = capturedTroupe[actor.Slot];
                    CompareOpeningOam(actor,captured);
                    FailIf(captured.fields["id"] is not int id || id != actor.Id ||
                        captured.fields["subid"] is not int subid || subid != actor.Subid ||
                        captured.fields["state"] is not int state || state != (actor.Initialized ? 1 : 0) ||
                        captured.fields["enabled"] is not int enabled || enabled != allocator[address] ||
                        session.Memory.ReadWramByte(address) != allocator[address],
                        "The troupe must publish its own live native allocation, identity and handler state.");
                    if (actor.Initialized && actor.Subid is >= 0 and <= 6)
                    {
                        // The troupe's actual post-push priority helper reads
                        // the two live Y high bytes and writes the draw register.
                        allocator[0xffac] = 0x40; allocator[0xffad] = (byte)(0xd0 + actor.Slot);
                        allocator[0xd00b] = (byte)OracleObjectPosition.HighByte(session.Link.NativeObjectPriorityY);
                        allocator[address + 0x0b] = (byte)OracleObjectPosition.HighByte(actor.Node.Position.Y);
                        allocator[address + 0x0f] = unchecked((byte)(actor.ZFixed >> 8));
                        allocator.Call(0x229b, bank: 0, objectPage: 0xd0 + actor.Slot);
                        FailIf(captured.fields["visible_flags"] is not int flags || flags != allocator[address + 0x1a],
                            $"Troupe {actor.Subid}: source draw priority {allocator[address + 0x1a]:x2}, actual {captured.fields["visible_flags"]}.");
                        if (actor.Subid == 5)
                            allocator.Call(0x248d, bank: 0, objectPage: 0xd0 + actor.Slot, accumulator: 6);
                        else
                        {
                            // Run the real initial troupe scripts, whose first
                            // command installs the contact radii. Din has a
                            // wider vertical hitbox than the other actors.
                            int scriptAddress = new[] { 0x60c7, 0x60d4, 0x60e8, 0x60f5, 0x6102, 0, 0x611b }[actor.Subid];
                            allocator[address + 1] = 0x4e;
                            allocator[address + 2] = (byte)actor.Subid;
                            allocator.Call(0x24fe, bank: 8, objectPage: 0xd0 + actor.Slot, dataAddress: scriptAddress);
                            allocator.Call(0x250c, bank: 8, objectPage: 0xd0 + actor.Slot);
                        }
                        FailIf(captured.fields["collision_radius_y"] is not int radiusY || radiusY != allocator[address + 0x26] ||
                            captured.fields["collision_radius_x"] is not int radiusX || radiusX != allocator[address + 0x27],
                            $"Troupe {actor.Subid}: deployed contact radii must match the original initialization command.");
                    }
                }
                Vector2 troupeEntry = session.Link.PrecisePosition;
                // Clean US $0:$98, native update $083b: hold Right+Down at
                // ($6319,$3989). Link moves, then the $4e:$05 fire pushes X.
                session.Link.WarpTo(new(0x6319 / 256f, 0x3989 / 256f));
                application.Step(1, new(1, 1), ["move_right", "move_down"], ["move_down"], batched);
                FailIf(session.Link.PrecisePosition != new Vector2(0x64ce / 256f, 0x3a3e / 256f),
                    $"Troupe fire must resolve the diagonal after movement: {session.Link.PrecisePosition}.");
                session.Link.WarpTo(troupeEntry);
                foreach (int subid in new[] { 0,1,2,3,4,6 })
                {
                    TalkSeasons(application, session, subid);
                    int bit = subid == 6 ? 0x20 : 1 << subid;
                    FailIf((session.Signal(3) & bit) == 0, $"Troupe actor $4e:${subid:x2} did not publish its source conversation bit.");
                }
                FailIf(session.Signal(3) != 0x3f || session.Phase != SeasonsOpeningPhase.Troupe,
                    "All six initial conversations must unlock a separate final conversation with Din.");
                TalkSeasons(application, session, 6);
                var trace = new List<string>();
                int danceUpdates = 0, previousRng = session.Random.Calls;
                bool quakeWithoutExplosions = false;
                int previousLightningBits = 0, restoredLightningBits = 0;
                SeasonsOpeningPhase preceding = session.Phase;
                long leftTurnUpdate = -1;
                long upTurnUpdate = -1;
                long explosionInitUpdate = -1;
                bool checkedExplosionPhases = false;
                var nativeExplosions = new Dictionary<int, LinkCollisionRom>();
                int checkedExplosionFlicker = 0;
                bool checkedTornadoInitialization = false;
                int checkedCastleLightningRows = 0;
                int checkedTroupeShakes = 0, checkedTroupeFlee = 0;
                int checkedMainBeads = 0, checkedBeadArcs = 0, checkedBeadParticles = 0, checkedOscillator = 0;
                var previousBeads = new Dictionary<int, (int State, int Timer, int Angle, OracleObjectPosition Position)>();
                int? previousDinZ = null;
                LinkCollisionRom? particleReference = null;
                var previousTroupe = new Dictionary<int, (int State, OracleObjectPosition Position)>();
                (int State, OracleObjectPosition Position)? previousDancingDin = null;
                bool checkedDinMotion = false, checkedDinMove = false, checkedDinPartner = false;
                var checkedTempleFallPalettes = new HashSet<int>();
                void ObservePhase()
                {
                    var visibleOpeningActors=session.Actors.Where(actor => actor.Initialized && actor.Node.Visible &&
                        (actor.Id == 0x4e && actor.Subid is >= 0 and <= 7 || actor.Id == 0x4f && actor.Subid is >= 0 and <= 5)).ToArray();
                    if (visibleOpeningActors.Length != 0)
                    {
                        var physical= TasObjectSlots.Capture(root._gameplaySession!, session.Link,true).Slots["interaction"];
                        foreach (var actor in visibleOpeningActors) CompareOpeningOam(actor,physical[actor.Slot]);
                    }
                    foreach (var actor in session.Actors.Where(actor => actor.Id == 0x4e && actor.Subid is >= 0 and <= 4))
                    {
                        var position = OracleObjectPosition.FromPixels(actor.Node.Position);
                        if (actor.State == 2 && previousTroupe.TryGetValue(actor.Subid, out var previous) && previous.State == 1)
                        {
                            // Execute the actual source substate1 visit with
                            // the same pre-visit coordinate and fear signal.
                            // The script's wait prevents motion on this visit.
                            var rom = new LinkCollisionRom(bankedStack: true, game: OracleGame.Seasons);
                            int address = 0xd040 + actor.Slot * 0x100;
                            rom[address] = 1; rom[address + 1] = 0x4e;
                            rom[address + 2] = (byte)actor.Subid; rom[address + 4] = 1; rom[address + 5] = 1;
                            rom.Word(address + 0x0a, previous.Position.YFixed);
                            rom.Word(address + 0x0c, previous.Position.XFixed);
                            rom[0xcfd1] = (byte)(1 << actor.Subid);
                            rom[0xffac] = 0x40; rom[0xffad] = (byte)(0xd0 + actor.Slot);
                            rom.Call(0x75c5, bank: 8, objectPage: 0xd0 + actor.Slot);
                            var captured = TasObjectSlots.CaptureSlot(root._gameplaySession!, session.Link, true, "interaction", actor.Slot);
                            FailIf(captured.fields["x_fixed"] is not ushort x || x != rom.Word(address + 0x0c) ||
                                captured.fields["substate"] is not int substate || substate != rom[address + 5] ||
                                captured.fields["counter1"] is not int counter || counter != rom[address + 6],
                                $"Troupe {actor.Subid} must retain the original xh byte in xl when shaking: {captured.fields["x_fixed"]:x4}/{rom.Word(address + 0x0c):x4}, " +
                                $"substate {captured.fields["substate"]}/{rom[address + 5]}, countdown {captured.fields["counter1"]}/{rom[address + 6]}.");
                            checkedTroupeShakes |= 1 << actor.Subid;
                        }
                        if (actor.State == 3 && previousTroupe.TryGetValue(actor.Subid, out var beforeFlee) && beforeFlee.State == 2)
                        {
                            // The actual last shaking visit selects angle and
                            // speed before the first two-step flee movement.
                            var rom = new LinkCollisionRom(bankedStack: true, game: OracleGame.Seasons);
                            int address = 0xd040 + actor.Slot * 0x100;
                            rom[address + 1] = 0x4e; rom[address + 2] = (byte)actor.Subid;
                            rom[address + 4] = 1; rom[address + 5] = 2; rom[address + 6] = 1;
                            rom[0xffac] = 0x40; rom[0xffad] = (byte)(0xd0 + actor.Slot);
                            rom.Call(0x75ea, bank: 8, objectPage: 0xd0 + actor.Slot);
                            var captured = TasObjectSlots.CaptureSlot(root._gameplaySession!, session.Link, true, "interaction", actor.Slot);
                            FailIf(captured.fields["angle"] is not int angle || angle != rom[address + 9] ||
                                captured.fields["speed"] is not int speed || speed != rom[address + 0x10] ||
                                actor.State != rom[address + 5],
                                $"Troupe {actor.Subid}: original flee motion registers differ.");
                            checkedTroupeFlee |= 1 << actor.Subid;
                        }
                        previousTroupe[actor.Subid] = (actor.State, position);
                    }
                    if (session.Actors.SingleOrDefault(actor => actor is { Id: 0x4e, Subid: 6, Initialized: true }) is { } dancingDin)
                    {
                        var position = OracleObjectPosition.FromPixels(dancingDin.Node.Position);
                        if (!checkedDinPartner && session.Link.NativeSeasonsDancePartnerPage is int partnerPage)
                        {
                            var native = new LinkCollisionRom(bankedStack: true, game: OracleGame.Seasons);
                            int page = 0xd0 + dancingDin.Slot, address = (page << 8) | 0x40;
                            native[address] = 1; native[address + 1] = 0x4e; native[address + 2] = 6;
                            native[address + 4] = 1; native[address + 5] = 2;
                            native[0xd018] = 0xa5; native[0xffac] = 0x40; native[0xffad] = (byte)page;
                            native.Call(0x765e, bank: 8, objectPage: page);
                            var captured = TasObjectSlots.CaptureSlot(root._gameplaySession!, session.Link, true, "special", 0);
                            FailIf(native[0xd018] != 0xa5 || native[0xd019] != partnerPage ||
                                session.Memory.ReadWramByte(0xd019) != partnerPage ||
                                captured.fields["related_obj2_page"] is not int capturedPage || capturedPage != native[0xd019],
                                "The dance must retain the actual allocated Din page without comparing an unused low byte.");
                            checkedDinPartner = true;
                        }
                        if (dancingDin.State == 6 && previousDancingDin is { } prior &&
                            (prior.State == 5 && !checkedDinMotion || prior.State == 6 && !checkedDinMove))
                        {
                            var rom = new LinkCollisionRom(bankedStack: true, game: OracleGame.Seasons);
                            int address = 0xd040 + dancingDin.Slot * 0x100;
                            rom[address + 1] = 0x4e; rom[address + 2] = 6;
                            rom[address + 4] = 1; rom[address + 5] = (byte)prior.State;
                            rom.Word(address + 0x0a, prior.Position.YFixed);
                            rom.Word(address + 0x0c, prior.Position.XFixed);
                            rom[0xcfd0] = 7; rom[0xffac] = 0x40; rom[0xffad] = (byte)(0xd0 + dancingDin.Slot);
                            if (prior.State == 6)
                            {
                                rom[address + 9] = (byte)dancingDin.TroupeMotionAngle;
                                rom[address + 0x10] = (byte)dancingDin.TroupeMotionSpeed;
                            }
                            rom.Call(prior.State == 5 ? 0x7695 : 0x76a7, bank: 8, objectPage: 0xd0 + dancingDin.Slot);
                            var captured = TasObjectSlots.CaptureSlot(root._gameplaySession!, session.Link, true, "interaction", dancingDin.Slot);
                            FailIf(captured.fields["angle"] is not int angle || angle != rom[address + 9] ||
                                captured.fields["speed"] is not int speed || speed != rom[address + 0x10] ||
                                dancingDin.State != rom[address + 5] ||
                                position.XFixed != rom.Word(address + 0x0c) || position.YFixed != rom.Word(address + 0x0a),
                                "Dancing Din: native motion register handoff or movement differs.");
                            if (prior.State == 5) checkedDinMotion = true;
                            else checkedDinMove = true;
                        }
                        previousDancingDin = (dancingDin.State, position);
                    }
                    foreach (var bead in session.Actors.Where(actor => actor is { Id: 0x4f, Subid: 2, Initialized: true, State: 1 }))
                    {
                        if ((checkedMainBeads & (1 << bead.Variable)) != 0) continue;
                        // Execute actual allocation and source substate0,
                        // including the native fall-through decrement.
                        var rom = new LinkCollisionRom(bankedStack: true, game: OracleGame.Seasons);
                        for (int slot = 2; slot <= bead.Slot; slot++) rom.Call(0x3ac6, bank: 0);
                        int address = 0xd040 + bead.Slot * 0x100;
                        rom[address + 1] = 0x4f; rom[address + 2] = 2;
                        rom[address + 3] = (byte)bead.Variable; rom[address + 4] = 1;
                        rom[0xffac] = 0x40; rom[0xffad] = (byte)(0xd0 + bead.Slot);
                        // The actual state-zero visible81 byte is the input
                        // to the first state-one flicker, which flips bit 7.
                        rom.Call(0x1e1e, bank: 0, objectPage: 0xd0 + bead.Slot);
                        rom.Call(0x7814, bank: 8, objectPage: 0xd0 + bead.Slot);
                        var captured = TasObjectSlots.CaptureSlot(root._gameplaySession!, session.Link, true, "interaction", bead.Slot);
                        foreach (var (field, expected) in new (string, int)[]
                        {
                            ("enabled", rom[address]), ("substate", rom[address + 5]),
                            ("counter1", rom[address + 6]), ("angle", rom[address + 9]),
                            ("visible_flags", rom[address + 0x1a]),
                            ("x_fixed", rom.Word(address + 0x0c)), ("y_fixed", rom.Word(address + 0x0a))
                        })
                            FailIf(!captured.fields.TryGetValue(field, out object? observed) || observed is null ||
                                Convert.ToInt32(observed) != expected,
                                $"Imprisonment bead {bead.Variable}: source first visit {field} {observed}/{expected}.");
                        checkedMainBeads |= 1 << bead.Variable;
                    }
                    foreach (var bead in session.Actors.Where(actor => actor is { Id: 0x4f, Subid: 2, Initialized: true }))
                    {
                        var position = OracleObjectPosition.FromPixels(bead.Node.Position);
                        if (bead.State == 5 && previousBeads.TryGetValue(bead.Variable, out var previous) &&
                            previous.State == 5 && (checkedBeadArcs & (1 << bead.Variable)) == 0 &&
                            ((previous.Position.XFixed | previous.Position.YFixed) & 0xff) != 0)
                        {
                            var rom = new LinkCollisionRom(bankedStack: true, game: OracleGame.Seasons);
                            int address = 0xd040 + bead.Slot * 0x100;
                            rom[address + 2] = 2; rom[address + 3] = (byte)bead.Variable;
                            rom[address + 4] = 1; rom[address + 5] = 5;
                            rom[address + 6] = (byte)previous.Timer; rom[address + 9] = (byte)previous.Angle;
                            rom.Word(address + 0x0a, previous.Position.YFixed);
                            rom.Word(address + 0x0c, previous.Position.XFixed);
                            rom[0xffac] = 0x40; rom[0xffad] = (byte)(0xd0 + bead.Slot);
                            rom.Call(0x78a0, bank: 8, objectPage: 0xd0 + bead.Slot);
                            FailIf(position.XFixed != rom.Word(address + 0x0c) || position.YFixed != rom.Word(address + 0x0a),
                                $"Imprisonment bead {bead.Variable}: circular visit must retain actual XY fractions.");
                            checkedBeadArcs |= 1 << bead.Variable;
                        }
                        previousBeads[bead.Variable] = (bead.State, bead.ImprisonmentCounter1, bead.ImprisonmentAngle, position);
                    }
                    foreach (var particle in session.Actors.Where(actor => actor is { Id: 0x4f, Subid: 3, State: 0 }))
                    {
                        if ((checkedBeadParticles & (1 << particle.Variable)) != 0) continue;
                        if (particleReference is null)
                        {
                            particleReference = new(bankedStack: true, game: OracleGame.Seasons);
                            // The actual emitter stores its origin and lifetime,
                            // but leaves the allocated coordinate bytes zero.
                            particleReference.Call(0x7968, bank: 8, accumulator: 0xfe, angle: 0x48, speed: 0x82);
                        }
                        var reference = particleReference;
                        int address = Enumerable.Range(2, 8).Select(slot => 0xd040 + slot * 0x100)
                            .Single(at => reference[at + 1] == 0x4f && reference[at + 2] == 3 &&
                                reference[at + 3] == particle.Variable);
                        var position = OracleObjectPosition.FromPixels(particle.Node.Position);
                        FailIf(position.XFixed != particleReference.Word(address + 0x0c) ||
                            position.YFixed != particleReference.Word(address + 0x0a),
                            $"Imprisonment particle {particle.Variable}: initial hidden page must retain cleared coordinates.");
                        checkedBeadParticles |= 1 << particle.Variable;
                    }
                    if (session.Actors.SingleOrDefault(actor => actor is { Id: 0x4f, Subid: 0, Initialized: true }) is { } imprisonedDin)
                    {
                        if (imprisonedDin.State == 1 && session.Signal(0) == 0x0d && previousDinZ is int priorZ)
                        {
                            var rom = new LinkCollisionRom(bankedStack: true, game: OracleGame.Seasons);
                            int address = 0xd040 + imprisonedDin.Slot * 0x100;
                            int frame = session.FrameCounter;
                            rom[0xcc00] = (byte)frame;
                            rom.Word(address + 0x0e, priorZ);
                            rom.Call(0x50f6, bank: 8, objectPage: 0xd0 + imprisonedDin.Slot);
                            FailIf(imprisonedDin.ZFixed != unchecked((short)rom.Word(address + 0x0e)),
                                $"Imprisoned Din frame {frame}: native oscillator height {unchecked((short)rom.Word(address + 0x0e))}, actual {imprisonedDin.ZFixed}.");
                            checkedOscillator |= (frame & 7) == 0 ? 1 : 2;
                        }
                        previousDinZ = imprisonedDin.ZFixed;
                    }
                    if (session.Actors.SingleOrDefault(actor => actor is { Id: 0x88, Subid: 0, Initialized: true }) is { } lightning)
                    {
                        int row = SomariaPrivate<int>(lightning, "_lightningRow");
                        if ((checkedCastleLightningRows & (1 << row)) == 0)
                        {
                            // Execute the native row loader, including the duration increment.
                            var rom = new LinkCollisionRom(game: OracleGame.Seasons);
                            rom.Call(0x7f01, bank: 9, objectPage: 0xd1, dataAddress: 0x7f33 + row * 2);
                            FailIf(SomariaPrivate<int>(lightning, "_counter") != rom[0xd146],
                                $"INTERAC_88 lightning row {row} must load the native counter1 {rom[0xd146]}.");
                            checkedCastleLightningRows |= 1 << row;
                        }
                    }
                    if (!checkedTornadoInitialization &&
                        session.Actors.Any(actor => actor is { Id: 0x4e, Subid: 7, Initialized: true }))
                    {
                        var tornado = session.Actors.Single(actor => actor is { Id: 0x4e, Subid: 7 });
                        FailIf(tornado.Runner.Instruction != 0 || !tornado.Runner.Active,
                            "INTERAC_4e:07 state zero must bind the script and return before its first command.");
                        var allocated = new LinkCollisionRom(bankedStack: true, game: OracleGame.Seasons);
                        for (int slot = 2; slot <= tornado.Slot; slot++) allocated.Call(0x3ac6, bank: 0);
                        // Publish the actual source-bank destruction script
                        // and the always-update bit exactly as state00 does.
                        allocated.Call(0x24fe, bank: 8, objectPage: 0xd0 + tornado.Slot, dataAddress: 0x4a0f);
                        allocated.Call(0x26ac, bank: 0, objectPage: 0xd0 + tornado.Slot);
                        int address = 0xd040 + tornado.Slot * 0x100;
                        allocated[0xffac] = 0x40; allocated[0xffad] = (byte)(0xd0 + tornado.Slot);
                        allocated.Call(0x1e15, bank: 0, objectPage: 0xd0 + tornado.Slot); // objectSetVisible80
                        var captured = TasObjectSlots.CaptureSlot(root._gameplaySession!, session.Link, true, "interaction", tornado.Slot);
                        FailIf(captured.fields["enabled"] is not int enabled || enabled != allocated[address] ||
                            session.Memory.ReadWramByte(address) != allocated[address] || !tornado.AlwaysUpdate ||
                            captured.fields["counter1"] is not int counter || counter != allocated[address + 6] ||
                            captured.fields["substate"] is not int substate || substate != allocated[address + 5] ||
                            captured.fields["visible_flags"] is not int flags || flags != allocated[address + 0x1a],
                            "Tornado state zero must bind the native script wait/substate and always-update bit on its actual allocation.");
                        checkedTornadoInitialization = true;
                    }
                    if (session.Phase == SeasonsOpeningPhase.TempleSinking && session.Signal(3) == 0 &&
                        !checkedExplosionPhases)
                    {
                        var explosions = session.Actors.Where(actor => actor.Id == 0x86).ToArray();
                        if (explosions.Length == 5 && explosions.All(actor => actor.Initialized))
                        {
                            if (explosionInitUpdate < 0)
                            {
                                explosionInitUpdate = application.UpdateCount;
                                FailIf(explosions.Any(actor => actor.Node.CurrentAnimationFrame != 0),
                                    "Temple explosions must all display the native first frame before the stagger.");
                                foreach (var actor in explosions)
                                {
                                    var native = new LinkCollisionRom(bankedStack: true, game: OracleGame.Seasons);
                                    int page = 0xd0 + actor.Slot, address = (page << 8) | 0x40;
                                    native[address] = 1; native[address + 1] = 0x86; native[address + 2] = (byte)actor.Subid;
                                    native[0xffac] = 0x40; native[0xffad] = (byte)page;
                                    native.Call(0x7c57, bank: 9, objectPage: page);
                                    var captured = TasObjectSlots.CaptureSlot(root._gameplaySession!, session.Link, true, "interaction", actor.Slot);
                                    FailIf(captured.fields["visible_flags"] is not int flags || flags != native[address + 0x1a] ||
                                        captured.fields["oam_tile_base"] is not int tile || tile != native[address + 0x1d] ||
                                        captured.fields["oam_flags"] is not int palette || palette != native[address + 0x1c] ||
                                        captured.fields["animation_pointer"] is not int cursor || cursor != native.Word(address + 0x22),
                                        $"Temple explosion {actor.Subid}: original initialization draw flags, tile base, graphics palette/bank or retained animation cursor differs.");
                                    nativeExplosions.Add(actor.Subid, native);
                                }
                            }
                            if (application.UpdateCount > explosionInitUpdate && application.UpdateCount <= explosionInitUpdate + 6)
                            {
                                foreach (var actor in explosions)
                                {
                                    var native = nativeExplosions[actor.Subid];
                                    int page = 0xd0 + actor.Slot, address = (page << 8) | 0x40;
                                    native[0xcc00] = (byte)session.FrameCounter;
                                    native.Call(0x7c7e, bank: 9, objectPage: page);
                                    var captured = TasObjectSlots.CaptureSlot(root._gameplaySession!, session.Link, true, "interaction", actor.Slot);
                                    FailIf(captured.fields["visible_flags"] is not int flags || flags != native[address + 0x1a] ||
                                        captured.fields["oam_tile_base"] is not int tile || tile != native[address + 0x1d] ||
                                        captured.fields["oam_flags"] is not int palette || palette != native[address + 0x1c] ||
                                        captured.fields["animation_pointer"] is not int cursor || cursor != native.Word(address + 0x22),
                                        $"Temple explosion {actor.Subid}: source flicker must retain actual draw bucket, tile base, graphics palette/bank and animation cursor.");
                                    checkedExplosionFlicker |= 1 << (actor.Subid * 2 + ((native[address + 0x1a] & 0x80) != 0 ? 1 : 0));
                                }
                            }
                            if (application.UpdateCount == explosionInitUpdate + 6)
                            {
                                FailIf(explosions.Any(actor => actor.Node.CurrentAnimationFrame != actor.Subid + 1),
                                    "Temple explosions must load each subid's native next frame after the initial six updates.");
                                checkedExplosionPhases = true;
                            }
                        }
                    }
                    if (session.Phase == SeasonsOpeningPhase.Aftermath && !session.Dialogue.IsOpen &&
                        session.Dialogue.SourceTextId is 0x2500 or 0x2501 &&
                        session.Actors.FirstOrDefault(actor => actor.Id == 0x9d)?.Runner is
                            { CurrentCommand: CutsceneWaitCommand { Frames: 6 }, Counter: 6 } runner)
                    {
                        if (runner.ActorAngle("Self") == ObjectAngle.Left && leftTurnUpdate < 0)
                            leftTurnUpdate = application.UpdateCount;
                        if (runner.ActorAngle("Self") == ObjectAngle.Up && upTurnUpdate < 0)
                            upTurnUpdate = application.UpdateCount;
                    }
                    if (session.Phase == SeasonsOpeningPhase.Capture)
                    {
                        int[][] destruction = [[0x65,0x75],[0x07,0x08,0x18],[0x78],[0x66,0x67,0x76,0x77]];
                        for (int bit = 0; bit < 4; bit++)
                        {
                            if ((previousLightningBits & (1 << bit)) == 0) continue;
                            byte[] mappings = session.Room.CaptureBackgroundMappings(true);
                            foreach (int position in destruction[bit])
                            {
                                byte expectedTile = position is 0x65 or 0x07 or 0x08 or 0x18 ? (byte)4 : (byte)0x12;
                                byte[] expected = expectedTile == 4 ? [0x80,0xa3,0xa3,0x80,0x0d,0x2d,0x0d,0x0d] :
                                    [0xdb,0xdb,0xdb,0xdb,0x4c,0x4c,0x4c,0x4c];
                                FailIf(session.Room.GetPackedStorageMetatile((byte)position) != expectedTile,
                                    $"Lightning destruction at ${position:x2} must retain the source underlying tile ${expectedTile:x2}.");
                                for (int quarter = 0; quarter < 4; quarter++)
                                {
                                    int subtile = (position >> 4) * 64 + (position & 15) * 2 + (quarter >> 1) * 32 + (quarter & 1);
                                    FailIf(mappings[subtile * 2] != expected[quarter] || mappings[subtile * 2 + 1] != expected[quarter + 4],
                                        $"Lightning destruction at ${position:x2} quarter ${quarter:x1} must restore terrain mappings after removing scenery.");
                                }
                                if ((restoredLightningBits & (1 << bit)) == 0)
                                {
                                    // the dummy renderer returns the initial upload after ImageTexture.SetImage.
                                    using Image image = DisplayServer.GetName() == "headless"
                                        ? session.Room.RenderBackground() : session.Room.Texture.GetImage();
                                    byte[] pixels = image.GetData();
                                    int reference = expectedTile == 4 ? 0x40 : 0x58;
                                    for (int y = 0; y < 16; y++)
                                    {
                                        int actual = (((position >> 4) * 16 + y) * 160 + (position & 15) * 16) * 4;
                                        int referenceOffset = (((reference >> 4) * 16 + y) * 160 + (reference & 15) * 16) * 4;
                                        FailIf(!pixels.AsSpan(actual, 64).SequenceEqual(pixels.AsSpan(referenceOffset, 64)),
                                            $"Lightning destruction at ${position:x2} must render the same terrain pixels as ${reference:x2}.");
                                    }
                                }
                            }
                            restoredLightningBits |= 1 << bit;
                        }
                        previousLightningBits = session.Signal(2);
                    }
                    if (session.Opening?.Screen is { Visible: true, Dance: false })
                    foreach (var actor in session.Actors.Where(actor => actor.Id == 0x77 && actor.Initialized))
                    {
                        if (checkedTempleFallPalettes.Add(actor.Subid))
                        {
                            var native = new LinkCollisionRom(bankedStack: true, game: OracleGame.Seasons);
                            int page = 0xd0 + actor.Slot, address = (page << 8) | 0x40;
                            native[address] = 1; native[address + 1] = 0x77; native[address + 2] = (byte)actor.Subid;
                            native[0xffac] = 0x40; native[0xffad] = (byte)page;
                            native.Call(0x74a0, bank: 9, objectPage: page);
                            var captured = TasObjectSlots.CaptureSlot(root._gameplaySession!, session.Link, true, "interaction", actor.Slot);
                            FailIf(captured.fields["oam_flags"] is not int palette || palette != native[address + 0x1c],
                                "Temple fall: original graphics palette differs from the actual render palette.");
                        }
                        int minY = actor.Subid == 0 ? 8 : -8;
                        int priority = actor.Subid == 0 ? 9 : 8;
                        FailIf(actor.Node.GetGlobalTransformWithCanvas().Origin.Y + actor.Node.CurrentAnimationOffset.Y !=
                            actor.Node.Position.Y - session.Opening!.Screen.CameraY + minY || actor.Node.ZIndex != priority,
                            $"INTERAC_77 must retain its $82/$83 buckets and native OAM Y origin: " +
                            $"screenY={actor.Node.GetGlobalTransformWithCanvas().Origin.Y + actor.Node.CurrentAnimationOffset.Y}, " +
                            $"expected={actor.Node.Position.Y - session.Opening!.Screen.CameraY + minY}, priority={actor.Node.ZIndex}/{priority}, " +
                            $"camera={session.RoomCamera.Position}, current={session.RoomCamera.IsCurrent()}, " +
                            $"enabled={session.RoomCamera.Enabled}, tree={session.RoomCamera.IsInsideTree()}, " +
                            $"visible={session.WorldRoot.IsVisibleInTree()}, batch={batched}.");
                    }
                    if (session.Opening?.Screen is { Visible: true, Dance: true } && !session.Fading) danceUpdates++;
                    bool quake = session.Phase == SeasonsOpeningPhase.TempleSinking && session.Signal(3) == 0 &&
                        session.Actors.Count(actor => actor is { Id: 0x77 }) == 2 && !session.Actors.Any(actor => actor is { Id: 0x86 });
                    if (quake && quakeWithoutExplosions)
                        FailIf(session.Random.Calls - previousRng != 2, "Temple quake must consume one SCY and one WINY random sample per original update.");
                    previousRng = session.Random.Calls; quakeWithoutExplosions = quake;
                    if (session.Phase == preceding) return;
                    int index = session.Memory.ReadWramByte(NativeCutsceneRequest.IndexAddress);
                    if (session.Phase is SeasonsOpeningPhase.Dance or SeasonsOpeningPhase.Imprisonment or SeasonsOpeningPhase.TempleSinking)
                    {
                        int expected = session.Phase == SeasonsOpeningPhase.Dance ? 0x06 :
                            session.Phase == SeasonsOpeningPhase.Imprisonment ? 0x07 : 0x08;
                        FailIf(index != expected || session.Memory.ReadField("wCutsceneState") != 0 ||
                            session.Memory.ReadField("wCutsceneTrigger") != 0,
                            $"Seasons must enter cutscene ${expected:x2} at state zero with its request consumed.");
                    }
                    if (session.Phase == SeasonsOpeningPhase.Imprisonment)
                    {
                        // cutscene06Funcf calls clearLinkObject before switching scenes.
                        var native = new LinkCollisionRom(game: OracleGame.Seasons);
                        for (int offset = 0; offset < 0x40; offset++) native[0xd000 + offset] = 0xff;
                        native.Call(0x353c);
                        FailIf(session.Link.NativeObjectSlotAllocated != (native[0xd000] != 0) ||
                            session.Link.Visible || session.Link.PrecisePosition != Vector2.Zero,
                            "The castle cutscene must retire Link's object, position and visibility.");
                        foreach (int address in new[] { 0xd008, 0xd020, 0xd021, 0xd022, 0xd023, 0xd030, 0xd031 })
                            FailIf(session.Memory.ReadWramByte(address) != native[address],
                                $"The castle cutscene must clear Link's native field ${address:x4}.");
                    }
                    if (session.Phase == SeasonsOpeningPhase.Aftermath)
                        FailIf(session.RoomId != 0xb6 || session.Room.TilesetStateModifier != 3 || !session.Link.NativeObjectSlotAllocated,
                            "The temple ending must load the winter $b6 checkpoint and allocate Link again.");
                    preceding = session.Phase;
                    trace.Add($"{application.UpdateCount}:{session.Phase}:${session.Signal(0):x2}:{session.Random.Calls}");
                }
                bool checkedReturnInitialization = false;
                for (int update = 0; update < 12000; update += chunk)
                {
                    // linkCutscene2 requests the ordinary Link object. Test the
                    // very next visit, before the rest of the neutral replay.
                    bool checkReturnInitialization = !batched && session.Complete && !checkedReturnInitialization;
                    var beforeStep = session.Link.PrecisePosition;
                    application.Step(chunk, checkReturnInitialization ? Vector2.Right : Vector2.Zero,
                        ["attack"], update % 4 == 0 ? ["attack"] : [], batched, ObservePhase);
                    if (checkReturnInitialization)
                    {
                        FailIf(session.Link.PrecisePosition != beforeStep,
                            "Held input moved Link during the native return initialization update.");
                        checkedReturnInitialization = true;
                    }
                    if (!batched)
                    {
                        var screen = session.Opening?.Screen;
                        if (screen is null) continue;
                        if (screen.Visible && screen.Dance && update > 40) await CaptureSeasonsOpeningScreen("dance",root.GetViewport());
                        if (session.Phase == SeasonsOpeningPhase.Capture && session.Signal(0) == 5) await CaptureSeasonsOpeningScreen("tornado",root.GetViewport());
                        if (session.Phase == SeasonsOpeningPhase.Capture && session.Dialogue.SourceTextId == 0x0c08 && session.Dialogue.IsPageComplete) await CaptureSeasonsOpeningScreen("lightning-cleared",root.GetViewport());
                        if (session.Phase == SeasonsOpeningPhase.Imprisonment && session.Signal(0) == 0x0a && session.Dialogue.IsPageComplete) await CaptureSeasonsOpeningScreen("onox",root.GetViewport());
                        if (session.Phase == SeasonsOpeningPhase.Imprisonment && session.Signal(0) == 0x0d && !screen.CastleCleared && !session.Dialogue.IsOpen && !session.Fading) await CaptureSeasonsOpeningScreen("crystal",root.GetViewport());
                        if (session.Phase == SeasonsOpeningPhase.TempleSinking && session.Actors.Any(actor => actor is { Id: 0x86 }) && !session.Fading) await CaptureSeasonsOpeningScreen("temple",root.GetViewport());
                        if (session.Phase == SeasonsOpeningPhase.TempleSinking && screen.WindowY > 85 && session.Signal(3) == 0) await CaptureSeasonsOpeningScreen("temple-sinking",root.GetViewport());
                        if (session.Phase == SeasonsOpeningPhase.Aftermath && session.Dialogue.IsPageComplete) await CaptureSeasonsOpeningScreen("impa",root.GetViewport());
                    }
                }
                // Clean US $0:$b6: the two $96 turns start their six-update
                // waits on frames 8944 and 9000 of the same controller replay.
                FailIf(leftTurnUpdate < 0 || upTurnUpdate - leftTurnUpdate != 56,
                    $"Impa's post-dialogue turns must preserve the native 56-update interval; observed {leftTurnUpdate} and {upTurnUpdate}.");
                FailIf(danceUpdates is < 360 or > 363, $"Din's $0258 close-up must reject A until its counter is below $00f0; observed {danceUpdates} active updates.");
                FailIf(!checkedExplosionPhases, "Temple opening never verified the native explosion animation phase offset.");
                FailIf(checkedExplosionFlicker != 0x3ff, "All five temple explosions must verify both native flicker states.");
                FailIf(!checkedTornadoInitialization, "The opening did not exercise the native tornado state-zero handoff.");
                FailIf(checkedTroupeShakes != 0x1f || checkedTroupeFlee != 0x1f, "All five fleeing troupe actors must execute their native shaking-origin handoff.");
                FailIf(checkedTempleFallPalettes.Count != 2, "Both temple fall graphics palettes must execute the original initializer.");
                FailIf(!checkedDinPartner, "Original dance partner allocation must be compared.");
                FailIf(!checkedDinMotion || !checkedDinMove, "Dancing Din must execute her original movement register handoff and moving visit.");
                FailIf(checkedMainBeads != 0x0f, "The original opening must dispatch all four main imprisonment beads.");
                FailIf(checkedBeadArcs != 0x0f || checkedBeadParticles != 0xff || checkedOscillator != 3,
                    "Imprisonment must verify all four native arcs, eight hidden particle allocations and oscillator writes/holds.");
                FailIf(checkedCastleLightningRows != (1 << session.OpeningData.CastleLightning.Length) - 1,
                    "The opening must exercise each native castle lightning row.");
                FailIf(restoredLightningBits != 0x0f, "The opening must verify all four lightning destruction lists through actual PART updates.");
                FailIf(!session.Complete || session.RoomId != 0xb6 || !session.Save.HasGlobalFlag(0x0a) || session.Save.HasGlobalFlag(0x30) ||
                    !session.Save.HasRoomFlag(0,0x98,0xc0) || !session.Save.HasRoomFlag(0,0xb6,0x40) || session.DisabledObjects != 0 || session.Link.CutsceneControlled,
                    $"Seasons opening failed to release Link after Impa: phase={session.Phase}, signal=${session.Signal(0):x2}.");
                FailIf(session.Save.GetRoomFlags(0, 0xa7) != 0x50 || session.Save.GetRoomFlags(0, 0x97) != 0x10 ||
                    session.Save.GetRoomFlags(0, 0x98) != 0xd0 || session.Save.GetRoomFlags(0, 0xb6) != 0x50 ||
                    session.Save.GetRoomFlags(0, 0xb8) != 0 || session.Save.GetRoomFlags(0, 0xc6) != 0 || session.Save.GetRoomFlags(0, 0xc8) != 0,
                    "Normal entries must mark visited rooms; forceLoadRoom's season-montage pictures must not.");
                FailIf(session.Opening is not null || !ReferenceEquals(session.Engine, root._gameplaySession),
                    "Impa must retire the opening event while keeping the selected gameplay session.");
                if (baseline is null) { baseline = session.Save.Serialize(); baselineRng = session.Random.Calls; baselineTrace = trace.ToArray(); }
                else FailIf(!baseline.SequenceEqual(session.Save.Serialize()) || baselineRng != session.Random.Calls || !baselineTrace!.SequenceEqual(trace),
                    "Seasons cutscene timing, flags, playtime or shared RNG changed when four original updates shared one host frame.");
                if (!batched) await CaptureSeasonsOpeningScreen("complete",root.GetViewport());
                Vector2 after = session.Link.PrecisePosition;
                FailIf(!batched && !checkedReturnInitialization,
                    "The opening did not exercise the ordinary Link initialization visit.");
                application.Step(3, Vector2.Right, batched: batched);
                FailIf(session.Link.PrecisePosition.X <= after.X || root.FileSlotExists(0, OracleGame.Ages), "After the intro, normal input must move Link without writing an Ages slot.");
                FailIf(session.Entities.FrameCounter != session.Memory.ReadWramByte(0xcc00) ||
                    !ReferenceEquals(session.Rooms.CurrentRoom, session.Entities.ActiveRoom) ||
                    session.Actors.Any(actor => actor.Slot is < 2 or > 15) ||
                    session.Actors.Count(actor => actor.Id == 0x9d) != 1,
                    "The ordinary Seasons aftermath room must use the shared room identity and native $d2-$df interaction pool; unlinked Impa $9d:$04 deletes after allocation.");
                TalkSeasons(application, session, 1, 0x9d);
                FailIf(session.Dialogue.SourceTextId != 0x2503 || session.DisabledObjects != 0 || !session.Complete,
                    "Impa must remain reachable and use TX_2503 after releasing control.");
                session.LoadRoom(0xb6, 0);
                application.Step(2, Vector2.Zero, batched: batched);
                var impa = session.Actors.Single(actor => actor.Id == 0x9d);
                FailIf(impa.Subid != 1 || impa.Node.Position != new Vector2(0x18, 0x28) ||
                    !ReferenceEquals(session.Rooms.CurrentRoom, session.Entities.ActiveRoom),
                    "impa.s:$9d:$00 must re-enter through the shared room lifecycle at $28,$18 as subid $01 after room flag $40.");
                TalkSeasons(application, session, 1, 0x9d);
                FailIf(session.Dialogue.SourceTextId != 0x2503 || session.DisabledObjects != 0,
                    "Impa's ordinary conversation must remain reachable after shared room reload and completion.");
                WalkSeasons(application, session, point => point.X == 0x48 && point.Y == 120);
                application.Step(2, Vector2.Down);
                FailIf(!session.Scrolling,
                    "The completed opening must allow leaving aftermath room $b6 through its actual south exit.");
                application.Step(70, Vector2.Zero, batched: batched);
                FailIf(session.Scrolling || session.Link.CutsceneControlled || session.RoomId != 0xc6,
                    "The aftermath fade must finish in room $c6 and release normal input.");
                application.Step(20, Vector2.Up, batched: batched);
                application.Step(32, Vector2.Zero, batched: batched);
                // bank1.func_5c18 returns to cutscene00, whose updateAllObjects
                // runs throughout fade-in. Link's own palette gate is separate.
                FailIf(session.RoomId != 0xb6 || !session.Scrolling || !session.Actors.Any(actor => actor.Initialized),
                    "Room-pack fade-in must dispatch destination state zero after the full-load update.");
                application.Step(16, Vector2.Zero, batched: batched);
                FailIf(!session.Actors.Any(actor => actor.Initialized),
                    "Destination actors must retain their native initialization during room-pack fade-in.");
                application.Step(22, Vector2.Zero, batched: batched);
                FailIf(session.RoomId != 0xb6 || session.Scrolling,
                    "The aftermath exit must support returning to room $b6.");
                session.LoadRoom(0xb6, 0); session.Link.WarpTo(new(0x58, 0x48));
                application.Step(2, Vector2.Zero);
                WalkSeasons(application, session, point => point.X == 0x70 && point.Y == 6);
                session.Memory.SetField("wDisableScreenTransitions", 1);
                session.Memory.SetField("wScreenTransitionDelay", 3);
                application.Step(2, Vector2.Up);
                FailIf(session.Scrolling || session.RoomId != 0xb6 || session.Memory.ReadField("wScreenTransitionDelay") != 3,
                    "The native transition-disable byte must gate an open edge before decrementing its shared delay.");
                session.Memory.SetField("wDisableScreenTransitions", 0);
                int previousDelay = 3;
                void ObserveBoundaryDelay()
                {
                    int remaining = session.Memory.ReadField("wScreenTransitionDelay");
                    FailIf(session.Scrolling || remaining > previousDelay || remaining < previousDelay - 1,
                        "Seasons must sample the shared delay once per crossed boundary and wait on its zero update.");
                    previousDelay = remaining;
                }
                application.Step(3, Vector2.Up, batched: batched, afterUpdate: ObserveBoundaryDelay);
                // retained fractions and slow movement can leave an update at
                // YH=$06. Only a subsequent YH<=$05 probe decrements the byte.
                for (int update = 0; update < 8 && previousDelay != 0; update++)
                    application.Step(1, Vector2.Up, afterUpdate: ObserveBoundaryDelay);
                FailIf(previousDelay != 0, "The live north-edge approach did not exhaust its native delay.");
                for (int update = 0; update < 4 && !session.Scrolling; update++) application.Step(1, Vector2.Up);
                FailIf(!session.Scrolling || session.RoomId != 0xa6,
                    "Same-pack north exits must use ordinary vertical scrolling after the opening.");
                application.StepLogicalUpdates(1, Vector2.Zero);
                int scrollingRng = session.Random.Calls;
                bool scrollFinished = false;
                application.StepLogicalUpdates(39, Vector2.Zero, batched: batched, afterUpdate: () =>
                {
                    if (scrollFinished) return;
                    FailIf(session.Random.Calls != scrollingRng, "Enemies in $0:a6 must stay frozen through scroll cleanup.");
                    scrollFinished = !session.Scrolling;
                });
                FailIf(!scrollFinished || session.Link.CutsceneControlled,
                    "The vertical scroll into $0:a6 must finish and release Link.");
                application.StepLogicalUpdates(20, Vector2.Down, batched: batched);
                application.StepLogicalUpdates(39, Vector2.Zero, batched: batched);
                FailIf(session.RoomId != 0xb6 || session.Scrolling,
                    "Same-pack scrolling must allow returning through the original exit.");
                session.LoadRoom(0xa7, 0);
                application.Step(3, Vector2.Zero);
                FailIf(session.Actors.Any(actor => actor.Id == 0xa5) || session.Phase != SeasonsOpeningPhase.Complete,
                    "Revisiting forest $a7 after flag $40 must not replay Din's discovery cutscene.");
                session.LoadRoom(0x98, 0);
                application.Step(3, Vector2.Zero);
                FailIf(session.Actors.Any(actor => actor.Id == 0x4e) || session.Phase != SeasonsOpeningPhase.Complete,
                    "Revisiting the destroyed camp must not respawn the troupe or replay its opening.");
                session.LoadRoom(0xb6, 0); session.Link.WarpTo(new(0x58, 0x48));
                application.Step(2, Vector2.Zero);
                var helpers = new List<IRoomEntity>();
                ValidateSeasonsSharedMenus(root, application, session, batched);
                int allocationRng = session.Random.Calls;
                while (session.Entities.TryCreateExclamation(new Vector2(80,64),0xff) is { } helper) helpers.Add(helper);
                FailIf(helpers.Count != 13 || session.Random.Calls != allocationRng ||
                    helpers.Select(session.Entities.InteractionSlots.RequireIndex).Distinct().Count() != 13,
                    "The shared allocator must admit exactly fourteen dynamic interactions including Impa, without construction RNG or unchecked over-allocation.");
                var script=session.OpeningData.Scripts.Values.First(script=>script.OfType<CutsceneNativeCommand>()
                    .Any(command=>command.Handler.Contains("din_createExclamationMark",StringComparison.Ordinal)));
                var command=script.OfType<CutsceneNativeCommand>()
                    .First(command=>command.Handler.Contains("din_createExclamationMark",StringComparison.Ordinal));
                var helperSounds=root._sound.AttachPlayRequestAudit();
                var runner=new CutsceneCommandRunner(new SeasonsOpeningScriptHost(session,session.Actors.Single(actor=>actor.Id==0x9d)));
                runner.Start(script,command.Source.CommandIndex);runner.AdvanceFrame();
                FailIf(helperSounds.Requests.Count!=0 || session.Random.Calls!=allocationRng,
                    "Din's actual imported native helper command must reject a full interaction pool before its SND_CLINK or RNG.");
                int releasedSlot = session.Entities.InteractionSlots.RequireIndex(helpers[0]);
                session.Entities.RetireEntity(helpers[0]);
                var replacement = session.Entities.TryCreateExclamation(new Vector2(80,64),0xff);
                FailIf(replacement is null || session.Entities.InteractionSlots.RequireIndex(replacement) != releasedSlot,
                    "interactionDelete must release its native slot for the next checked shared allocation.");
            }
            finally { root.Free(); captureViewport?.Free(); ResetValidationInput(); }
        }
    }

    private readonly HashSet<string> _seasonsCapturedScreens = [];
    private async Task CaptureSeasonsOpeningScreen(string name,Viewport viewport)
    {
        string directory = OS.GetEnvironment("OOA_SEASONS_SCREENSHOT_OUTPUT");
        if (string.IsNullOrEmpty(directory) || DisplayServer.GetName() == "headless" || !_seasonsCapturedScreens.Add(name)) return;
        System.IO.Directory.CreateDirectory(directory);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using Image image = viewport.GetTexture().GetImage();
        image.SavePng(System.IO.Path.Combine(directory, name + ".png"));
    }

    private void TalkSeasons(ApplicationValidationFixture application, SeasonsGameplaySession session, int subid, int id = 0x4e)
    {
        var actor = session.Actors.Single(value => value is not null && value.Id == id && value.Subid == subid)!;
        Vector2I[] facings = [Vector2I.Up,Vector2I.Right,Vector2I.Down,Vector2I.Left];
        bool InRange(Vector2I point, Vector2I facing)
        {
            Vector2 probe = (Vector2)point + (Vector2)facing * 10;
            Vector2 radii = actor.Node.ObjectCollisionBounds.Size / 2;
            return Math.Abs(actor.Node.Position.X - probe.X) < radii.X && Math.Abs(actor.Node.Position.Y - probe.Y) < radii.Y;
        }
        WalkSeasons(application, session, point => facings.Any(facing => InRange(point, facing)));
        Vector2I facing = facings.First(value => InRange((Vector2I)session.Link.Position, value));
        application.Step(1, facing);
        application.Step(1, Vector2.Zero, ["attack"], ["attack"]);
        FailIf(session.Memory.ReadField("wDisableRingTransformations") != 8,
            "Native A-sensitive selection must publish its eight-call ring suppression before the actor's script runs.");
        if (id == 0x4e && subid == 1)
        {
            // $ba freezes objects and yields; $90/$8f select the pose and
            // yield again; $9d shows the loaded text on the following update.
            FailIf(session.DisabledObjects != 0x11 || session.Dialogue.IsOpen,
                "Troupe script 2 must freeze the actor categories on the A press.");
            application.Step(1, Vector2.Zero);
            FailIf(session.Dialogue.IsOpen, "Troupe script 2 opened text on its animation update.");
            application.Step(1, Vector2.Zero);
            FailIf(!session.Dialogue.IsOpen || session.Dialogue.SourceTextId != 0x0c01,
                "Troupe script 2 must open TX_0c01 two updates after A.");
        }
        for (int update = 0; update < 16 && !session.Dialogue.IsOpen; update++) application.Step(1, Vector2.Zero);
        FailIf(!session.Dialogue.IsOpen, $"Seasons actor ${id:x2}:${subid:x2} is unreachable through ordinary A input at {session.Link.Position}.");
        for (int update = 0; update < 1800 && session.Dialogue.IsOpen; update++)
            application.Step(1, Vector2.Zero, ["attack"], update % 4 == 0 ? ["attack"] : []);
        FailIf(session.Dialogue.IsOpen, $"Troupe actor $4e:${subid:x2} dialogue did not finish.");
        application.Step(8, Vector2.Zero);
    }

    private void WalkSeasons(ApplicationValidationFixture application, SeasonsGameplaySession session, Func<Vector2I,bool> goal)
    {
        Vector2I start = (Vector2I)session.Link.Position;
        var queue = new Queue<Vector2I>(); queue.Enqueue(start);
        var previous = new Dictionary<Vector2I,Vector2I> { [start] = start };
        Vector2I[] directions = [Vector2I.Up,Vector2I.Right,Vector2I.Down,Vector2I.Left];
        Vector2[] footprint=[new(-6,-6),new(6,-6),new(-6,6),new(6,6)];
        // the route planner avoids bodies that separate Link in their later
        // object pass, even though they are not terrain movement blockers.
        var troupe = session.Actors.Where(actor => actor.Id == 0x4e && actor.Subid <= 6 && actor.State < 3)
            .Select(actor => actor.Node).ToArray();
        Vector2I? destination = null;
        byte[] scratch = Enumerable.Range(0,4).Select(index => session.Memory.ReadWramByte(0xcec0 + index)).ToArray();
        try
        {
            while (queue.TryDequeue(out var current))
            {
                if (goal(current)) { destination = current; break; }
                for (int index = 0; index < directions.Length; index++)
                {
                    Vector2I next = current + directions[index];
                    if (next.X < 6 || next.X > session.Room.Width-6 || next.Y < 6 || next.Y > session.Room.Height-8 ||
                        previous.ContainsKey(next) || session.Collision.Collides(next) || troupe.Any(npc => npc.BlocksLinkCenter(next))) continue;
                    if(footprint.Any(offset=>
                        session.Room.GetTerrainInfo((Vector2)next+offset).Type is TerrainType.Hole or TerrainType.WarpHole or TerrainType.Water or TerrainType.Lava))continue;
                    Vector2 delta = session.Collision.ResolveNativeMovement(current, 0x28, index * 8, true);
                    if (delta != (Vector2)directions[index]) continue;
                    previous.Add(next, current); queue.Enqueue(next);
                }
            }
        }
        finally { for (int index = 0; index < 4; index++) session.Memory.SetWramByte(0xcec0 + index, scratch[index]); }
        FailIf(destination is null, $"No collision-valid Seasons path from {start} in room ${session.Rooms.ActiveGroup:x1}:${session.RoomId:x2}; reachable{previous.Count}, bounds{previous.Keys.Min(p=>p.X)},{previous.Keys.Min(p=>p.Y)}..{previous.Keys.Max(p=>p.X)},{previous.Keys.Max(p=>p.Y)}.");
        var path = new Stack<Vector2I>();
        for (Vector2I point = destination!.Value; point != start; point = previous[point]) path.Push(point);
        while (path.TryPop(out var point))
        {
            Vector2 delta = point - (Vector2I)session.Link.Position;
            for (int update = 0; update < 8 && (Vector2I)session.Link.Position != point; update++) application.Step(1, delta);
            FailIf((Vector2I)session.Link.Position != point, $"Seasons movement failed at {session.Link.Position}, expected {point} through actual room geometry; physics={session.Link.IsPhysicsProcessing()}, disabled=${session.DisabledObjects:x2}, cutscene={session.Link.CutsceneControlled}, fade={session.Fading}.");
        }
    }
}
