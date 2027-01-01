
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedRockDebrisScrollRom()
    {
        foreach(OracleGame game in new[]{OracleGame.Ages,OracleGame.Seasons})
            WithGameplayCheckpoint(game,(root,batched)=>
            {
                var app=new ApplicationValidationFixture(root);
                var session=root._gameplaySession!;
                var entities=session.Entities;
                var rooms=session.Rooms;
                var player=root._scene.Player;
                foreach(int id in new[]{InteractionId.RockDebris,InteractionId.RockDebris2})
                {
                    entities.Clear();
                    var effect=entities.Spawn<RockDebrisEffect>(new RockDebrisSpawn(new(72,64),id));
                    int at=0xd040+entities.InteractionSlot(effect)*256;
                    var native=new BraceletRom(rooms.CurrentRoom,player.PrecisePosition,0,player.Inventory.ActiveRing,game:game);
                    native.LoadSave(rooms.SaveData);
                    native[at]=1;native[at+1]=(byte)id;native[at+0xb]=64;native[at+0xd]=72;
                    FailIf(effect.Visible || effect.Initialized,"rock debris allocation must not publish OAM before state zero.");
                    app.Step(1,Vector2.Zero,batched:batched);
                    native.AdvanceInteractions(entities.FrameCounter);
                    FailIf(!effect.Initialized || !effect.Visible || (native[at]&0x80)==0,
                        $"{game}: native rock debris state zero must set always-update and visible.");
                    entities.BeginScreenTransition(rooms.ActiveGroup,rooms.CurrentRoom,Vector2.Right*rooms.CurrentRoom.Width,player);
                    rooms.RuntimeState.SetField("wScrollMode",8);
                    native[0xcd00]=8;native[at]=0x82;
                    for(int visit=1;visit<=17;visit++)
                    {
                        entities.DispatchScrollingObjects(player);
                        native.AdvanceInteractions(entities.FrameCounter);
                        FailIf(effect.Finished!=(native[at]==0) ||
                            !effect.Finished && (effect.CurrentParameter!=native[at+0x21] ||
                                effect.Visible!=((native[at+0x1a]&128)!=0)),
                            $"{game} INTERAC ${id:x2} outgoing visit {visit}: finish {effect.Finished}/{native[at]==0}, parameter {effect.CurrentParameter:x2}/{native[at+0x21]:x2}.");
                    }
                    FailIf(!effect.Finished || native[at]!=0,"rock debris must retire during scroll, not wait for arrival.");
                    entities.FinishScreenTransition();
                    rooms.RuntimeState.SetField("wScrollMode",1);
                }
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedClinkAllocationRom()
    {
        foreach (OracleGame game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var app = new ApplicationValidationFixture(root);
                var session = root._gameplaySession!;
                var entities = session.Entities;
                var rooms = session.Rooms;
                var player = root._scene.Player;
                foreach (int sub in new[] { 0, 1, 0x80, 0x81 })
                {
                    entities.Clear();
                    // Source producers call getFreeInteractionSlot followed by
                    // the identity/subtype and coordinate writes specific to
                    // that producer. Let the original allocator select the page.
                    var native = new BraceletRom(rooms.CurrentRoom, player.PrecisePosition, 0, player.Inventory.ActiveRing, game: game);
                    native.LoadSave(rooms.SaveData);
                    native[0xcd00] = 1;
                    int at = native.AllocateInteraction();
                    native[at + 1] = 7; native[at + 2] = (byte)sub;
                    native[at + 11] = native[at + 13] = 64;
                    var effect = sub switch
                    {
                        0 => entities.Spawn<ClinkEffect>(new EnemyClinkSpawn(new(64,64), InitializeOnUpdate: true)),
                        1 => entities.Spawn<ClinkEffect>(new SwordWallClinkSpawn(new(64,64), Flickers: true, PlaySound: true)),
                        0x80 => entities.Spawn<ClinkEffect>(new SwordWallClinkSpawn(new(64,64), Flickers: false)),
                        _ => entities.Spawn<ClinkEffect>(new SwordBeamClinkSpawn(new(64,64)))
                    };
                    FailIf(effect.Flickers != ((sub & 1) != 0) || effect.NativeSubId != sub,
                        "The actual clink subtype must own its flicker selection.");
                    int slot = entities.InteractionSlot(effect);
                    FailIf(at != 0xd040 + slot * 256, "Original clink allocator must select the same physical page.");
                    void Compare()
                    {
                        var physical = TasObjectSlots.CaptureSlot(session, player, true, "interaction", slot);
                        foreach (var (field, offset) in new (string, int)[] { ("enabled",0), ("id",1), ("subid",2), ("state",4), ("visible_flags",0x1a) })
                            FailIf(!physical.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != native[at + offset],
                                $"{game} clink subid ${sub:x2} actual {field} differs: {value}/{native[at + offset]}.");
                        if (native[at+4] != 0 && (native[at+0x1a] & 0x80) != 0)
                            FailIf(!physical.fields.TryGetValue("oam_flags", out var flags) || Convert.ToInt32(flags) != native[at+0x1c],
                                $"{game} clink subid ${sub:x2} actual renderer flags {flags}/{native[at+0x1c]}.");

                    }
                    Compare();
                    for (int visit = 1; visit <= 12 && !effect.Finished; visit++)
                    {
                        byte mask = visit < 5 ? (byte)0x82 : (byte)0;
                        rooms.RuntimeState.SetField("wDisabledObjects", mask);
                        native.SetNativeByte(rooms.RuntimeState.FieldAddress("wDisabledObjects"), mask);
                        app.StepLogicalUpdates(1, Vector2.Zero, batched: batched);
                        native.AdvanceInteractions(entities.FrameCounter);
                        FailIf(effect.Finished != (native[at] == 0), $"{game}: clink actual deletion boundary differs.");
                        if (!effect.Finished) Compare();
                    }
                    rooms.RuntimeState.SetField("wDisabledObjects", 0);
                    FailIf(!effect.Finished || native[at] != 0, "Clink must retire at original terminal animation.");
                }
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedGrassDebrisFreezeRom()
    {
        foreach (OracleGame game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var app = new ApplicationValidationFixture(root);
                var session = root._gameplaySession!;
                var entities = session.Entities;
                var rooms = session.Rooms;
                var player = root._scene.Player;
                var memory = rooms.RuntimeState;
                if (game == OracleGame.Seasons) root._seasonsGameplay!.DebugTravel(0, 0xb0);
                var terrain = new LinkCollisionRom(game: game);
                int modifier = memory.FieldAddress("wGrassAnimationModifier");
                foreach (int id in new[] { InteractionId.GrassDebris, InteractionId.RedGrassDebris })
                foreach (int sub in Enumerable.Range(0, 4))
                {
                    entities.Clear();
                    byte pack = id == InteractionId.GrassDebris ? (byte)0 : byte.MaxValue;
                    memory.SetField("wRoomStateModifier", (byte)sub);
                    memory.SetField("wLoadingRoomPack", pack);
                    rooms.FinishRoomVisit();
                    terrain[modifier] = byte.MaxValue;
                    if (game == OracleGame.Seasons)
                    {
                        terrain[0xcc49] = 0;
                        terrain[0xcc4e] = (byte)sub;
                        terrain[0xcc61] = pack;
                    }
                    terrain.Call(game == OracleGame.Ages ? 0x5e9e : 0x5cec, bank: 1);
                    FailIf(memory.ReadField("wGrassAnimationModifier") != terrain[modifier],
                        $"{game} grass modifier differs for season {sub}, loading pack ${pack:x2}.");
                    var grass = entities.Spawn<GrassDebrisEffect>(new GrassDebrisSpawn(new(64, 64), id,
                        Flickers: (sub & 1) != 0, Underwater: (sub & 2) != 0));
                    int at = 0xd040 + entities.InteractionSlot(grass) * 256;
                    var native = new BraceletRom(rooms.CurrentRoom, player.PrecisePosition, 0, player.Inventory.ActiveRing, game: game);
                    native.LoadSave(rooms.SaveData);
                    native[at] = 1; native[at + 1] = (byte)id; native[at + 2] = (byte)sub;
                    native[at + 0xb] = native[at + 0xd] = 64;
                    // The host's explicit underwater effect selects the same
                    // source tileset flag during the actual state-zero visit.
                    int tileset = rooms.CurrentRoom.TilesetFlags & ~0x40;
                    if (game == OracleGame.Ages && id == InteractionId.GrassDebris && (sub & 2) != 0)
                        tileset |= 0x40;
                    native[0xcc34] = (byte)tileset;
                    native.SetNativeByte(modifier, terrain[modifier]);
                    FailIf(grass.Visible || grass.Initialized, "Grass must not draw before state zero.");
                    for (int visit = 1; visit <= 50 && !grass.Finished; visit++)
                    {
                        byte mask = visit < 9 ? (byte)0x82 : (byte)0;
                        memory.SetField("wDisabledObjects", mask);
                        native.SetNativeByte(memory.FieldAddress("wDisabledObjects"), mask);
                        app.StepLogicalUpdates(1, Vector2.Zero, batched: batched);
                        native.AdvanceInteractions(entities.FrameCounter);
                        if (!grass.Finished)
                        {
                            var slot = TasObjectSlots.CaptureSlot(session, player, true, "interaction", (at - 0xd040) / 256);
                            foreach(var (field,offset) in new (string,int)[]{("enabled",0),("id",1),("subid",2),("state",4),
                                ("visible_flags",0x1a),("anim_counter",0x20),("anim_parameter",0x21)})
                                FailIf(!slot.fields.TryGetValue(field,out var value)||value is not int observed||observed!=native[at+offset],
                                    $"{game} grass ${id:x2}:${sub:x2} {field} {value}/{native[at+offset]}.");
                            if (grass.Initialized && grass.Visible)
                                FailIf(!slot.fields.TryGetValue("oam_flags",out var palette) || Convert.ToInt32(palette) != native[at+0x1c],
                                    $"{game} grass ${id:x2}:${sub:x2} actual palette differs.");
                        }
                        FailIf(grass.Finished != (native[at] == 0) || !grass.Finished &&
                            (grass.Initialized != (native[at + 4] != 0) ||
                                grass.NativeAnimationCounter != native[at + 0x20] ||
                                grass.CurrentParameter != native[at + 0x21] ||
                                grass.Visible != ((native[at + 0x1a] & 128) != 0)),
                            $"{game}: grass ${id:x2}:${sub:x2} visit {visit}, state {grass.Initialized}/{native[at + 4]}, counter {grass.NativeAnimationCounter}/{native[at + 0x20]}, finish {grass.Finished}/{native[at] == 0}.");
                    }
                    FailIf(!grass.Finished || native[at] != 0, "Grass must retire under the source always-update gate.");
                    memory.SetField("wDisabledObjects", 0);
                }
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedTerminalSparkleRom()
    {
        foreach (OracleGame game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var app = new ApplicationValidationFixture(root);
                var session = root._gameplaySession!;
                var entities = session.Entities;
                var rooms = session.Rooms;
                var player = root._scene.Player;
                var memory = rooms.RuntimeState;
                InteractionSparkleVisual visual;
                if (game == OracleGame.Ages)
                {
                    var data = new TimeWarpEffectDatabase(); // native timewarp.s creates $84:$01
                    visual = new(rooms.AssetRoot, data.SparkleSprite, data.SparkleTileBase, data.SparklePalette, data.SparkleAnimation);
                }
                else visual = new SeasonsTalkNpcDatabase().TerminalSparkleVisual(1);
                foreach (int subid in new[] { 1, 2 })
                foreach (int variable in new[] { 0, 1 })
                {
                    entities.Clear();
                    InteractionSparkleVisual selected = visual;
                    if (subid == 2)
                    {
                        if (game == OracleGame.Ages) selected = new MakuConfettiDatabase().Sparkle;
                        else
                        {
                            var leaf = new SeasonsDungeonEssenceDatabase().Visual("leaf-sparkle");
                            selected = new(leaf.AssetRoot, leaf.Sprites.Single(), leaf.TileBase, leaf.Palette,
                                leaf.Animations.Single(), leaf.SourceGrayscaleInverted);
                        }
                    }
                    int speedX = subid == 2 && variable == 1 ? -0x120 : 0;
                    int speedY = subid == 2 && variable == 1 ? 0x40 : 0;
                    var sparkle = entities.Spawn<InteractionSparkleEffect>(new InteractionSparkleSpawn(new(64, 64), variable, selected, Subid: subid, ZHigh: -2,
                        SpeedX: speedX, SpeedY: speedY));
                    int slot = entities.InteractionSlot(sparkle), at = 0xd040 + slot * 256;
                    var native = new BraceletRom(rooms.CurrentRoom, player.PrecisePosition, 0, player.Inventory.ActiveRing, game: game);
                    native.LoadSave(rooms.SaveData);
                    // Both source graphics allocators begin this isolated
                    // terminal effect with an empty residency set.
                    int headers = memory.FieldAddress("wLoadedObjectGfx");
                    entities.ObjectGraphics.ClearResidentHeaders();
                    memory.SetWramByte(headers - 2, 0);
                    native.SetNativeByte(headers - 2, 0);
                    for (int i = 0; i < 16; i++) native.SetNativeByte(headers + i, 0);
                    native[at] = 1; native[at + 1] = InteractionId.Sparkle; native[at + 2] = (byte)subid; native[at + 3] = (byte)variable;
                    native[at + 0xb] = native[at + 0xd] = 64; native[at + 0xf] = 0xfe;
                    native.Word(at + 0x10, unchecked((ushort)speedY));
                    native.Word(at + 0x12, unchecked((ushort)speedX));
                    FailIf(sparkle.Visible, "Native terminal sparkle must wait for state zero to draw.");
                    for (int visit = 1; visit <= 50 && !sparkle.Finished; visit++)
                    {
                        memory.SetField("wDisabledObjects", 0x82);
                        native.SetNativeByte(memory.FieldAddress("wDisabledObjects"), 0x82);
                        app.StepLogicalUpdates(1, Vector2.Zero, batched: batched);
                        native.AdvanceInteractions(entities.FrameCounter);
                        var actual = TasObjectSlots.CaptureSlot(session, player, true, "interaction", slot);
                        FailIf(actual.occupied != (native[at] != 0), $"{game}: sparkle $84:${subid:x2} native retirement differs at visit {visit}.");
                        if (actual.occupied is not true) continue;
                        foreach (var (key, offset) in new (string, int)[] { ("enabled", 0), ("id", 1), ("subid", 2), ("var03", 3), ("state", 4), ("substate", 5), ("counter1", 6), ("counter2", 7), ("direction", 8), ("angle", 9), ("speed", 0x10), ("anim_counter", 0x20), ("anim_parameter", 0x21), ("visible_flags", 0x1a), ("oam_flags", 0x1c) })
                            FailIf(Convert.ToInt32(actual.fields[key]) != native[at + offset], $"{game}: sparkle $84:${subid:x2} {key} {actual.fields[key]}/{native[at + offset]} at visit {visit}.");
                        FailIf(actual.fields["sprite_tile_offset"] is not int tileOffset || tileOffset != (native[at + 0x1d] & 31),
                            $"{game}: source-relative sparkle tile selection differs at visit {visit}.");
                        FailIf(!actual.fields.TryGetValue("animation_pointer", out var cursor) ||
                            cursor is not int pointer || pointer != native.Word(at + 0x22),
                            $"{game}: sparkle $84:{subid:x2} native animation cursor differs at visit {visit}.");
                        if (subid == 2)
                            FailIf(actual.fields["speed_tmp"] is not int speedHigh ||
                                speedHigh != native[at + 0x11] ||
                                sparkle.NativeSpeedY != unchecked((short)native.Word(at + 0x10)) ||
                                Convert.ToInt32(actual.fields["var12"]) != native[at + 0x12] ||
                                Convert.ToInt32(actual.fields["var13"]) != native[at + 0x13] ||
                                sparkle.NativeSpeedX != unchecked((short)native.Word(at + 0x12)),
                                $"{game}: sparkle $84:02 live component speed differs at visit {visit}.");
                        FailIf(Convert.ToInt32(actual.fields["z_fixed"]) != unchecked((short)native.Word(at + 0x0e)) ||
                            Convert.ToInt32(actual.fields["x_fixed"]) != native.Word(at + 0x0c) ||
                            Convert.ToInt32(actual.fields["y_fixed"]) != native.Word(at + 0x0a), "Native high-byte position and Z must remain exact.");
                    }
                    FailIf(!sparkle.Finished || native[at] != 0, "Terminal sparkle must retire while ordinary interactions are frozen.");
                    memory.SetField("wDisabledObjects", 0);
                }
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedCommonEffects()
    {
        foreach (OracleGame game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, CheckCommonEffects);
    }

    private static void CheckCommonEffects(FrontendValidationRoot root, bool batched)
    {
        var app = new ApplicationValidationFixture(root);
        var engine = root._gameplaySession!;
        var rooms = engine.Rooms;
        var entities = engine.Entities;
        var player = root._scene.Player;
        var sound = root._sound;
        entities.Clear();
        var memory = rooms.RuntimeState;
        string context = $"{memory.Game}, batched={batched}";
        var audit = sound.AttachPlayRequestAudit();
        int modifier = memory.ReadField("wGrassAnimationModifier");
        var even = entities.Spawn<GrassDebrisEffect>(new GrassDebrisSpawn(new(64, 64), Flickers: true));
        var odd = entities.Spawn<GrassDebrisEffect>(new GrassDebrisSpawn(new(80, 64), Flickers: true));
        var rock = entities.Spawn<RockDebrisEffect>(new RockDebrisSpawn(new(64, 64)));
        var rock2 = entities.Spawn<RockDebrisEffect>(new RockDebrisSpawn(new(80, 64), InteractionId.RockDebris2));
        player.World.SpawnDrowningSplash(new(64, 64), HazardType.Water);
        player.World.SpawnDrowningSplash(new(80, 64), HazardType.Lava);
        var water = entities.Entities<SplashEffect>().Single(effect => !effect.IsLava);
        var lava = entities.Entities<SplashEffect>().Single(effect => effect.IsLava);
        FailIf(audit.Requests.Count != 0 || water.Initialized || lava.Initialized,
            $"{context}: allocation must defer native debris/splash cues to state0.");
        memory.SetField("wGrassAnimationModifier", 0x22);
        Step(1);
        FailIf(even.PaletteIndex != 2 || odd.PaletteIndex != 2 ||
            audit.RequestsFor(SoundId.SndCutGrass) != 2 || audit.RequestsFor(SoundId.SndBreakRock) != 2 ||
            audit.RequestsFor(SoundId.SndSplash) != 2 || !water.Initialized || !lava.Initialized,
            $"{context}: both actual factories must read live grass palette bits and route each state0 cue once.");
        Step(1);
        FailIf(even.Visible != ((memory.FrameCounter & 1) == 0) || even.Visible == odd.Visible,
            $"{context}: grass flicker must XOR physical interaction-page parity with the global frame.");
        Step(11);
        FailIf(water.Finished || water.CurrentParameter != 0xff, $"{context}: water must retain its terminal frame at update13.");
        Step(1);
        FailIf(!water.Finished, $"{context}: water must delete at update14.");
        Step(3);
        FailIf(rock.Finished || rock2.Finished || rock.CurrentParameter != 0xff || rock2.CurrentParameter != 0xff,
            $"{context}: both rock IDs must retain their terminal frame at update17.");
        Step(1);
        FailIf(!rock.Finished || !rock2.Finished, $"{context}: rock debris must delete at update18.");
        Step(3);
        FailIf(lava.Finished || lava.CurrentParameter != 0xff, $"{context}: lava must retain its terminal frame at update21.");
        Step(1);
        FailIf(!lava.Finished, $"{context}: lava must delete at update22.");
        Step(11);
        FailIf(even.Finished || odd.Finished || even.CurrentParameter != 0xff,
            $"{context}: grass must retain its terminal frame at update33.");
        Step(1);
        FailIf(!even.Finished || !odd.Finished || audit.RequestsFor(SoundId.SndCutGrass) != 2 ||
            audit.RequestsFor(SoundId.SndSplash) != 2 || audit.RequestsFor(SoundId.SndBreakRock) != 2,
            $"{context}: effects must retire at native boundaries without repeated cues.");
        memory.SetField("wGrassAnimationModifier", (byte)modifier);
        entities.Clear();
        audit.Clear();
        for (int slot = 0; slot < 14; slot++)
            entities.Spawn<GrassDebrisEffect>(new GrassDebrisSpawn(new(64, 64)));
        player.World.SpawnDrowningSplash(new(64, 64), HazardType.Water);
        FailIf(entities.InteractionSlotAvailable || entities.Entities<SplashEffect>().Count != 0 || audit.Requests.Count != 0,
            $"{context}: exhausted INTERACTION pages must reject a splash without a cue.");
        entities.Clear();

        // approach an existing blocking tile through its actual geometry.
        var passability = ItemCliffDatabase.For(rooms.AssetRoot);
        Vector2? start = null;
        for (int y = 16; y < 112 && start is null; y++)
        for (int x = 16; x < 141; x++)
        {
            Vector2 point = new(x, y), next = point + Vector2.Right * 3;
            byte tile = rooms.CurrentRoom.GetMetatile(next);
            if (!rooms.CurrentRoom.IsSolid(point) && rooms.CurrentRoom.IsSolid(next) &&
                !passability.CanPassWithoutElevation(rooms.CurrentRoom.ActiveCollisions, tile) &&
                !passability.TryGetDelta(rooms.CurrentRoom.ActiveCollisions, tile, 2, out _))
            { start = point; break; }
        }
        FailIf(start is null, $"{context}: fixture needs an existing blocking tile beside open floor.");
        FailIf(!entities.TrySpawnSwordBeam(start!.Value - Vector2.Right * 12, 1) ||
            entities.TrySpawnSwordBeam(start.Value - Vector2.Right * 12, 1), $"{context}: native beam cap changed.");
        var beam = entities.Entities<SwordBeamEffect>().Single();
        FailIf(audit.RequestsFor(SoundId.SndSwordBeam) != 0, $"{context}: beam cue ran during allocation.");
        Step(1);
        FailIf(!beam.Initialized || beam.Position != start.Value || audit.RequestsFor(SoundId.SndSwordBeam) != 1,
            $"{context}: beam state0 must show without moving and request one native cue.");
        Step(1);
        FailIf(!beam.Finished || entities.Entities<ClinkEffect>().Count != 1,
            $"{context}: native solid-tile collision must delete the beam and allocate INTERAC_CLINK:$81.");
        Step(10);
        FailIf(entities.Entities<ClinkEffect>().Count != 0 || audit.RequestsFor(SoundId.SndClink) != 0,
            $"{context}: beam clink must retire without the enemy-clink cue.");
        entities.Clear();
        CheckSharedItemDrops(app, player, rooms, entities, sound, batched);
        void Step(int count) => app.Step(count, Vector2.Zero, batched: batched);
    }
}
