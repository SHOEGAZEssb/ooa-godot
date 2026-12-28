namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedButterflyRom()
    {
        foreach (var game in new[] { OracleGame.Seasons, OracleGame.Ages })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                if (game == OracleGame.Ages)
                    CheckButterflies(root, game, batched, 1);
                else
                {
                    foreach (byte season in new byte[] { 0, 1, 2, 3 })
                        CheckButterflies(root, game, batched, season);
                }
            });
        foreach (byte season in new byte[] { 0, 1 })
            WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
                CheckButterflies(root, OracleGame.Seasons, batched, season, scroll: true));
    }

    private static void CheckButterflies(FrontendValidationRoot root, OracleGame game, bool batched, byte modifier,
        bool scroll = false)
    {
        const int id = 0x37, destination = 0x78, first = 0xd080, stride = 0x100;
        bool ages = game == OracleGame.Ages;
        int count = ages ? 1 : 2;
        bool active = ages || modifier == 0;
        int firstSlot = scroll ? 4 : 0;
        var session = root._gameplaySession!;
        var rooms = session.Rooms;
        var entities = session.Entities;
        var link = root._scene.Player;
        var app = new ApplicationValidationFixture(root);
        if (ages)
        {
            root.LoadDebugRoom(0, 0x43);
            entities.Clear();
            rooms.RuntimeState.SetField("wRoomStateModifier", modifier);
        }
        else if (scroll)
        {
            root._seasonsGameplay!.LoadRoom(0x68, modifier);
            link.WarpTo(new(24, 121));
            link.Face(Vector2I.Down);
            app.Step(1, Vector2.Zero);
            FailIf(link.World.Collides(link.Position) || entities.EnemySlots.ReservedCount != firstSlot ||
                entities.EnemySlots.Resolve(3) is not SpinyBeetleCoverRoomEntity ||
                entities.Entities<PeahatCharacter>().Count != 2, "Seasons $0:$68 requires an open south exit and four outgoing slots.");
        }
        else root._seasonsGameplay!.LoadRoom(destination, modifier, spawn: false);
        var room = rooms.CurrentRoom;
        string context = $"{game} $0:${(ages ? room.Id : destination):x2} ENEMY $37:$00 modifier ${modifier:x2}, scroll={scroll}, batch={batched}";
        var seed = entities.Random.CaptureState() with { Rng1 = 0x37, Rng2 = 0x0d };
        entities.Random.RestoreState(seed);
        var rom = SharedNativeEnemyReference(rooms, link, id);
        rom[0xff94] = seed.Rng1;
        rom[0xff95] = seed.Rng2;
        rom[0xcc32] = modifier;
        rom[0xcd00] = 1;
        ScrollRom? transition = null;
        if (ages)
        {
            // Ages has enemyCode37 but no placement. Supply one fixed corner fixture
            // to both allocators with a nonzero room modifier and an outward angle.
            const byte x = 4, y = 124;
            var handler = new EnemyHandlerDescriptor(rooms.AssetRoot, id, 0, 0,
                EnemyHandlerClassification.OrderedImplemented, EnemyHandlerKind.Butterfly, "ENEMY_BUTTERFLY", context);
            var source = new RoomObjectRecord(0, room.Id, 0, RoomObjectKind.FixedEnemy, id, 0, 0, 1, y, x,
                room.GetPackedPosition(new(x, y)), 0xff) { SourceOverride = context };
            var factory = new CommonRoomEntityFactory(entities);
            var placement = EnemyPlacementContext.Unrestricted;
            EnemyPlacementReservations.BeginRoomParse(rooms.RuntimeState);
            var binding = new NativePlacementBinding(0, (point, index) =>
                [factory.TryCreateEnemy(handler, source, room, point, 0, index, placement)!]);
            foreach (var actor in entities.PlaceRoomObject(source, room, placement, binding: binding))
                entities.AddEntity(actor);
            rom.ParseObjectStream([0xf7, 0, id, 0, y, x, 0xff]);
        }
        else if (scroll)
        {
            // stage only the occupied outgoing slots at setObjectsEnabledTo2.
            // the beetle allocates its cover after both Peahats on the first update.
            for (int slot = 0; slot < firstSlot; slot++)
            {
                int address = first + stride * slot;
                rom[address] = 1;
                rom[address + 1] = (byte)(slot switch { 0 => 0x1b, 3 => 0x58, _ => 0x3e });
                rom[address + 4] = 8;
            }
            for (int step = 0; step < 8 && !session.Transitions.ScrollActive; step++)
                app.Step(1, Vector2.Down);
            FailIf(!session.Transitions.ScrollActive || rooms.CurrentRoom.Id != destination,
                $"{context}: south exit from $68 failed at {link.PrecisePosition}, room ${rooms.CurrentRoom.Id:x2}, " +
                $"terrain {room.GetTerrainInfo(link.Position)}, delay {rooms.RuntimeState.ReadField("wScreenTransitionDelay")}, " +
                $"mask {rooms.RuntimeState.ReadField("wDisabledObjects")}, disabled {rooms.RuntimeState.ReadField("wDisableScreenTransitions")}, " +
                $"moving {link.IsMovingTowardScreenEdge(Vector2I.Down)}, blocked {link.RejectsOrdinaryScreenTransition}, " +
                $"scroll mode {rooms.RuntimeState.ReadField("wScrollMode")}, transitioning {session.Transitions.IsTransitioning}.");
            var headers = new ScreenTransitionGraphicsDatabase(rooms.AssetRoot);
            int Unique(OracleRoomData data) => headers.ForTileset(data.TilesetId, data.TilesetStateModifier).Unique |
                (data.LoadsUniqueGraphicsAfterScroll ? 0x80 : 0);
            transition = new ScrollRom(false, 2, 24 << 8, 121 << 8, Unique(rooms.CurrentRoom), Unique(room), game);
            rom.BeginScroll();
            rom.CopyRoom(rooms.CurrentRoom);
            rom[0xcc30] = destination;
            rom[0xcd02] = rom[0xd008] = 2;
            rom.GeneratePlacementBuffer();
            rom.ParseObjectAddress(NativeObjectStreamDatabase.For(rooms.AssetRoot).Root(0, destination));
        }
        else
        {
            entities.LoadRoom(0, room, EnemyPlacementContext.FromWarpDestination(0xf0));
            rom[0xcd00] = 0;
            rom[0xcc4a] = 0xf0;
            rom.GeneratePlacementBuffer();
            rom.ParseObjectAddress(NativeObjectStreamDatabase.For(rooms.AssetRoot).Root(0, destination));
            rom[0xcd00] = 1;
        }

        // decompress each game's objectGfxHeaderTable entry into a sheet starting at tile zero.
        var graphics = new LinkCollisionRom(game: game);
        graphics.Call(ages ? 0x050b : 0x04e7, bank: 0, accumulator: 0x0f);
        graphics.Call(ages ? 0x0672 : 0x064e, speed: 31, angle: ages ? 0x6a : 0x69,
            bank: 0, objectPage: 0x80, objectOffset: 0, dataAddress: ages ? 0x5e86 : 0x5605, restoresBank: false);
        int tick = 0, startFrame = entities.FrameCounter;
        var poses = new HashSet<int>();
        void Compare()
        {
            string at = $"{context} update {tick}";
            if (tick > 0)
            {
                int headers = ages ? 0xcc08 : 0xcc07;
                byte header = EnemyDefinitionDatabase.For(rooms.AssetRoot).GraphicsHeader(EnemyId.Butterfly);
                FailIf(!Enumerable.Range(0, 8).Any(slot => rooms.RuntimeState.ReadWramByte(headers + slot * 2) == header) ||
                    !Enumerable.Range(0, 8).Any(slot => rom.ReadNativeByte(headers + slot * 2) == header),
                    $"{at}: native enemyStandardUpdate graphics header was not retained.");
            }
            var rng = entities.Random.CaptureState();
            FailIf(entities.RoomEnemyCount != count || rom[0xcdd1] != count ||
                rng.Calls - seed.Calls != rom.RandomCalls || rng.Rng1 != rom[0xff94] || rng.Rng2 != rom[0xff95],
                $"{at}: count {entities.RoomEnemyCount}/{rom[0xcdd1]}, RNG draws {rng.Calls - seed.Calls}/{rom.RandomCalls}.");
            for (int slot = 0; slot < firstSlot; slot++)
                FailIf(entities.EnemySlots.IsReserved(slot) != (rom[first + stride * slot] != 0),
                    $"{at}: outgoing slot {slot} retired at the wrong time.");
            for (int slot = firstSlot; slot < firstSlot + count; slot++)
            {
                int address = first + stride * slot;
                var actor = entities.EnemySlots.At(slot)?.PresentationNode as ButterflyCharacter;
                bool occupied = tick == 0 || active;
                FailIf(entities.EnemySlots.IsReserved(slot) != occupied || (actor != null) != occupied ||
                    (rom[address] != 0) != occupied, $"{at} slot {slot}: expected occupied={occupied}.");
                if (actor == null) continue;
                var position = new Vector2(rom.Word(address + 12) / 256f, rom.Word(address + 10) / 256f);
                FailIf(rom[address + 1] != id || actor.Position != position || actor.Angle != rom[address + 9] ||
                    actor.InitializationPending != (rom[address + 4] == 0) || actor.Visible != (tick > 0) || actor.CollisionEnabled ||
                    actor.Health != rom[address + 0x29],
                    $"{at} slot {slot}: XY {actor.Position}/{position}, angle {actor.Angle}/{rom[address+9]}, state {rom[address+4]}.");
                if (tick == 0) continue;
                // enemyCode37 uses visible81 and leaves Z at ground level in both games.
                if (transition == null)
                {
                    bool shadow = rom.QueuesTerrainShadow(address);
                    FailIf(rom.Word(address + 0x0e) != 0 || shadow || actor.TerrainShadowDrawn != shadow,
                        $"{at} slot {slot}: Z ${rom.Word(address + 0x0e):x4}, shadow {actor.TerrainShadowDrawn}/{shadow}.");
                }
                int pointer = (ages ? 0x746e : 0x73db) + (actor.AnimationFrame + 1) * 3;
                FailIf(rom[address + 0x1a] != 0x81 || actor.ZIndex != ObjectDrawPriority.InFrontOfLinkZIndex ||
                    rom[address + 0x24] != id || actor.Animation.RemainingUpdates != rom[address + 0x20] ||
                    pointer != rom.Word(address + 0x22),
                    $"{at} slot {slot}: priority, collision or animation ${pointer:x4}/${rom.Word(address+0x22):x4} differs.");
                if (poses.Add(actor.AnimationFrame))
                    CompareObjectPixels(game, rom, graphics, actor.CurrentDrawTexture, actor.Animation.CurrentOffset,
                        address, at, tileBase: 8);
            }
        }
        void Step(int updates) => app.Step(updates, Vector2.Zero, batched: batched, afterUpdate: () =>
        {
            rom.AdvanceEnemies(startFrame + ++tick);
            if (transition != null && transition[0xcd04] != 2)
            {
                transition.Update();
                FailIf(session.Transitions.ScrollActive != (transition[0xcd04] != 2), $"{context}: scroll phase on update {tick}.");
                if (transition[0xcd04] == 2)
                {
                    rom.FinishScroll();
                    rom[0xcd00] = transition[0xcd00];
                }
            }
            Compare();
        });

        Compare();
        if (scroll)
        {
            Step(session.Transitions.ScrollTotalFrames);
            FailIf(session.Transitions.ScrollActive, $"{context}: scroll did not finish.");
            Step(17);
        }
        else
        {
            link.BeginCutsceneControl();
            rooms.RuntimeState.SetField("wDisabledObjects", rom[0xcc8a] = 0x06);
            Step(3); // state zero is eligible while flight is frozen.
            rooms.RuntimeState.SetField("wDisabledObjects", rom[0xcc8a] = 0);
            Step(active ? 256 : 1);
            link.EndCutsceneControl();
        }
        FailIf(poses.Count != (active ? 2 : 0), $"{context}: unexpected wing poses {poses.Count}.");
    }
}
