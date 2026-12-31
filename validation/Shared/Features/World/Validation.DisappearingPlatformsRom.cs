namespace Oracles;

public sealed partial class ValidationRoot
{
    private static (LinkCollisionRom Graphics, int TileBase) LoadInteractionGraphics(OracleGame game, int id, int subId = 0)
    {
        // normalize the interactionData sheet to VRAM tile zero.
        bool ages = game == OracleGame.Ages;
        const int recordSize = 3;
        int graphicsTable = ages ? 0xfe426 : 0xfe424, gfxHeaders = ages ? 0xfda8a : 0xfdafb;
        int properties = graphicsTable + recordSize * id;
        int paletteLoader = ages ? 0x050b : 0x04e7, decompress = ages ? 0x0672 : 0x064e;
        const int npcPalettes = 0x0f, tileCount = 32, vramPage = 0x80;
        var bytes = ValidationRom.LoadCleanUs(game).Span;
        const int pointerMarker = 0x80, bankSize = 0x4000;
        if (bytes[properties + 1] == pointerMarker)
        {
            int pointer = bytes[properties] | bytes[properties + 2] << 8;
            properties = graphicsTable / bankSize * bankSize + pointer % bankSize + subId * recordSize;
        }
        int gfx = gfxHeaders + recordSize * bytes[properties];
        var graphics = new LinkCollisionRom(game: game);
        graphics.Call(paletteLoader, bank: 0, accumulator: npcPalettes);
        graphics.Call(decompress, speed: tileCount - 1, angle: bytes[gfx], bank: 0, objectPage: vramPage,
            objectOffset: 0, dataAddress: ((bytes[gfx + 1] & 0x7f) << 8) | bytes[gfx + 2], restoresBank: false);
        return (graphics, bytes[properties + 1] & ~pointerMarker);
    }

    // Independent staged object-pass fixture: retail handlers in both
    // ROMs use only the WRAM page byte, even when the occupants differ.
    [Godot.IgnoreMember]
    private void ValidateSharedRiderPageAliasRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                bool seasons = game == OracleGame.Seasons;
                if (seasons) root._seasonsGameplay!.DebugTravel(6, 0x3c);
                else root.LoadDebugRoom(6, 0x68);
                var session = root._gameplaySession!;
                var world = session.Entities;
                var player = root._scene.Player;
                var rooms = session.Rooms;
                int subId = seasons ? 9 : 0x0b;
                var factory = SomariaPrivate<IRoomEntityFactory>(world, "_factory");

                foreach (bool alias in new[] { false, true })
                {
                    world.Clear();
                    Vector2 platformStart = new(120, 112);
                    Vector2 enemyStart = new(56, 65);
                    var row = new NativeObjectInstruction(1, 5, 2, true, 0, 0xa1, subId,
                        (int)platformStart.Y, (int)platformStart.X, 0, 0, 0, 0xff, "Shared rider-page fixture");
                    var platform = (MovingSideScrollPlatformRoomEntity)factory.CreateStreamInteraction(
                        row, rooms.CurrentRoom, EnemyPlacementContext.Unrestricted)!;
                    world.AddEntity(platform);
                    int platformIndex = world.InteractionSlot(platform);
                    int enemyIndex = alias ? platformIndex : platformIndex + 1;
                    var thwompRecord = EnemyDefinitionDatabase.For(rooms.AssetRoot).Get(EnemyId.Thwomp, 0);
                    var thwompActor = new ThwompCharacter(thwompRecord, rooms.CurrentRoom, world, enemyStart);
                    var source = new EnemyCombatSourceDescriptor(rooms.AssetRoot, EnemyId.Thwomp, 0,
                        0xa7, 0, 0, "thwomp.s:enemyCode2f");
                    var thwomp = new ThwompRoomEntity(thwompActor, source, world.OnSoundRequested, world.PlatformRiding);
                    world.EnemySlots.Bind(thwomp, enemyIndex);
                    world.AddEntity(thwomp);
                    Vector2 start = new(69.625f, enemyStart.Y - thwompRecord.RadiusY - 6 - 3 + 0.078125f);
                    player.WarpTo(start);
                    var rom = SharedNativeEnemyReference(rooms, player, EnemyId.Thwomp);
                    int riderAddress = rooms.RuntimeState.FieldAddress("wLinkRidingObject");
                    int ea = 0xd080 + enemyIndex * 256, pa = 0xd040 + platformIndex * 256;
                    rom[ea] = 0x11; rom[ea + 1] = EnemyId.Thwomp;
                    rom.Word(ea + 10, (int)enemyStart.Y * 256);
                    rom.Word(ea + 12, (int)enemyStart.X * 256);
                    rom.SetResidentObjectGraphics(2, seasons ? 0x5a : 0x72);
                    rom.ParseObjectStream([0xf2, 0xa1, (byte)subId, 112, 120, 0xff]);
                    for (int visit = 0; visit < 2; visit++)
                    {
                        player.WarpTo(start);
                        rom.Word(0xd00c, (int)(start.X * 256));
                        rom.Word(0xd00a, (int)(start.Y * 256));
                        rom[0xd026] = rom[0xd027] = 6;
                        rom.SetNativeByte(riderAddress, 0);
                        world.PlatformRiding.BeginUpdate(0);
                        var frame = new RoomEntityFrame(player, visit, false);
                        thwomp.UpdateFrame(frame, []);
                        rom.AdvanceEnemies(visit);
                        FailIf(rooms.RuntimeState.ReadField("wLinkRidingObject") != rom.ReadNativeByte(riderAddress) ||
                            rom.ReadNativeByte(riderAddress) != 0xd0 + enemyIndex,
                            $"{game} Thwomp must publish its real page before the interaction phase.");
                        Vector2 before = player.PrecisePosition;
                        platform.UpdateFrame(frame, []);
                        rom.AdvanceInteractions(visit);
                        var captured = TasObjectSlots.Capture(session, player, true).Slots["interaction"][platformIndex];
                        foreach (var (field, offset) in new (string, int)[]
                        {
                            ("enabled",0), ("id",1), ("subid",2), ("state",4), ("direction",8),
                            ("speed",0x10), ("collision_radius_y",0x26), ("collision_radius_x",0x27), ("var34",0x34)
                        })
                            FailIf(!captured.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != rom[pa + offset],
                                $"{game}: shared side-platform actual {field} {value}/{rom[pa + offset]} differs.");
                        if (platform.NativeState == 12)
                            FailIf(Convert.ToInt32(captured.fields["counter1"]) != rom[pa + 6], "Side platform waiting countdown differs.");
                        else
                            FailIf(Convert.ToInt32(captured.fields["angle"]) != rom[pa + 9] ||
                                Convert.ToInt32(captured.fields[platform.NativeState is 8 or 10 ? "var32" : "var33"]) !=
                                    rom[pa + (platform.NativeState is 8 or 10 ? 0x32 : 0x33)],
                                "Side platform current movement angle or endpoint differs.");
                        Vector2 expected = new(rom.Word(0xd00c) / 256f, rom.Word(0xd00a) / 256f);
                        FailIf(player.PrecisePosition != expected ||
                            rooms.RuntimeState.ReadField("wLinkRidingObject") != rom.ReadNativeByte(riderAddress) ||
                            platform.LinkRiding || rom[pa + 0x34] != 0,
                            $"{game} page alias={alias} visit={visit}: clone Link {player.PrecisePosition}, native {expected}.");
                        if (visit == 1) FailIf((player.PrecisePosition != before) != alias,
                            $"{game} distant platform must move Link only when its page aliases the rider byte.");
                    }
                    // Full object dispatch, not a direct actor callback: a
                    // native category freeze must skip this initialized $a1.
                    var memory = rooms.RuntimeState;
                    byte previousMask = memory.ReadField("wDisabledObjects");
                    int maskAddress = memory.FieldAddress("wDisabledObjects");
                    try
                    {
                        memory.SetField("wDisabledObjects", 0x1e);
                        rom.SetNativeByte(maskAddress, 0x1e);
                        Vector2 beforeFreeze = platform.PrecisePosition;
                        rom.AdvanceInteractions(2);
                        world.UpdateObjects(FixedUpdateClock.UpdateDelta, player);
                        FailIf(platform.PrecisePosition != beforeFreeze ||
                            platform.PrecisePosition != new Vector2(rom.Word(pa + 12) / 256f, rom.Word(pa + 10) / 256f),
                            $"{game}: initialized $a1 must retain the actual fixed position during a disabled interaction pass.");
                    }
                    finally { memory.SetField("wDisabledObjects", previousMask); }
                }
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedDisappearingPlatformsRom()
    {
        const int id = 0xa3, firstSlot = 2, rowBytes = 4;
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        {
            bool ages = game == OracleGame.Ages;
            var (graphics, tileBase) = LoadInteractionGraphics(game, id);
            // Ages has no retail placement. Use one of each starting phase in $6:$68.
            // Seasons uses the twelve consecutive $02 rows at $11:741a in $6:$5d.
            byte[] stream = ages ? [0xf2, id, 0, 72, 152, id, 1, 72, 184, id, 2, 72, 72, 0xff]
                : ValidationRom.LoadCleanUs(game).Span.Slice(0x4741a, 2 + 12 * rowBytes).ToArray();
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var app = new ApplicationValidationFixture(root);
                var rooms = root._gameplaySession!.Rooms;
                var entities = root._gameplaySession.Entities;
                var player = root._scene.Player;
                foreach (bool ride in new[] { false, true })
                {
                    if (ages)
                    {
                        root.LoadDebugRoom(6, 0x68);
                        entities.Clear();
                        var factory = SomariaPrivate<IRoomEntityFactory>(entities, "_factory");
                        for (int i = 1; i < stream.Length - 1; i += rowBytes)
                        {
                            var row = new NativeObjectInstruction(i, i + rowBytes, 2, i == 1, 0, id, stream[i + 1],
                                stream[i + 2], stream[i + 3], 0, 0, 0, 0xff, "Ages $a3 fixture");
                            entities.AddEntity(factory.CreateStreamInteraction(row, rooms.CurrentRoom, EnemyPlacementContext.Unrestricted)!);
                        }
                    }
                    else root._seasonsGameplay!.DebugTravel(6, 0x5d);
                    var actors = entities.Entities<DisappearingPlatformRoomEntity>().OrderBy(entities.InteractionSlot).ToArray();
                    string context = $"{game} $a3 rider={ride} batch={batched}";
                    FailIf(actors.Length != (stream.Length - 2) / rowBytes, $"{context} got {actors.Length} platforms.");
                    Vector2 start = ride ? new(72, 57) : ages ? new(56, 41) : new(184, 89);
                    player.WarpTo(start);
                    var rom = new BraceletRom(rooms.CurrentRoom, start, 2, player.Inventory.ActiveRing, game: game);
                    rom.LoadSave(rooms.SaveData);
                    rom.InitializeWalkingAnimation();
                    rom.SetNativeByte(ages ? 0xcc2d : 0xcc49, 6);
                    rom.SetNativeByte(ages ? 0xcc2e : 0xcc4a, 1);
                    rom.SetResidentObjectGraphics(1, ages ? 0x72 : 0x57);
                    rom.ParseObjectStream(stream);
                    var sounds = root._sound.AttachPlayRequestAudit();
                    int tick = 0, release = 0;
                    bool supported = false;
                    void Compare()
                    {
                        tick++;
                        if (ride) rom.UpdateLinkItems(tick, tick <= 2 ? 0x10 : 0, interactions: true);
                        else rom.AdvanceInteractions(tick);
                        for (int i = 0; i < actors.Length; i++)
                        {
                            var actor = actors[i];
                            int slot = firstSlot + i, at = 0xd040 + slot * 0x100;
                            string label = $"{context} slot {slot} update {tick}";
                            FailIf(entities.InteractionSlot(actor) != slot || rom[at + 1] != id ||
                                actor.Position != new Vector2(rom[at + 13], rom[at + 11]) ||
                                actor.Phase != rom[at + 4] || actor.WaitCounter != rom[at + 6] ||
                                actor.Visible != ((rom[at + 0x1a] & 0x80) != 0) || actor.LinkRiding != (rom[at + 0x34] != 0),
                                $"{label} phase {actor.Phase}/{rom[at+4]}, wait {actor.WaitCounter}/{rom[at+6]}, " +
                                $"visible {actor.Visible}/${rom[at+0x1a]:x2}, riding {actor.LinkRiding}/{rom[at+0x34]}.");
                            if (tick == 1) CompareObjectPixels(game, rom, graphics, actor.CurrentTexture,
                                actor.CurrentDrawOffset, at, label, tileBase);
                        }
                        const int cue = SoundId.SndMysterySeed;
                        FailIf(sounds.RequestsFor(cue) != rom.Sounds.Count(value => value == cue),
                            $"{context} update {tick} appearance sound differs.");
                        if (!ride) return;
                        bool riding = rom.ReadNativeByte(ages ? 0xcc96 : 0xccb0) != 0;
                        Vector2 link = new(rom.Word(0xd00c) / 256f, rom.Word(0xd00a) / 256f);
                        FailIf(player.PrecisePosition != link || entities.PlayerRidingObject != riding,
                            $"{context} update {tick} Link {player.PrecisePosition}/{link}, riding {entities.PlayerRidingObject}/{riding}.");
                        if (supported && !riding) release = tick;
                        supported = riding;
                    }
                    if (ride) app.Step(2, Vector2.Right, batched: batched, afterUpdate: Compare);
                    app.Step(ride ? 94 : 362, Vector2.Zero, batched: batched, afterUpdate: Compare);
                    FailIf(ride && release != 92, $"{context} expected release after the hidden edge, got {release}.");
                }
            });
        }
    }
}
