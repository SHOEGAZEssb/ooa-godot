namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateDekuScrubEnemyRom()
    {
        foreach (var game in new[] { OracleGame.Seasons, OracleGame.Ages })
            WithGameplayCheckpoint(game, (root, batched) => CheckScrubEnemy(root, game, batched));
        WithGameplayCheckpoint(OracleGame.Seasons, CheckScrubRetreat);
    }

    private static void CheckScrubRetreat(FrontendValidationRoot root, bool batched)
    {
        var session = root._seasonsGameplay!;
        var app = new ApplicationValidationFixture(root);
        var link = root._scene.Player;
        foreach (var (group, roomId, x, y, sub, text) in new[]
        {
            (0, 0x2b, 0x58, 0x28, 0, 4), (1, 0xb7, 0x38, 0x18, 1, 0), (0, 0x2c, 0x48, 0x28, 0, 3)
        })
        {
            session.LoadRoom(roomId, 0, group: group);
            var scrub = session.Entities.Entities<DekuScrubEnemy>().Single();
            string at = $"Seasons ${group}:${roomId:x2} ENEMY $27:${sub:x2} batch={batched}";
            var room = session.Rooms.CurrentRoom;
            link.WarpTo(new(x, y + 44));
            link.Face(Vector2I.Up);
            var rom = SharedNativeEnemyReference(session.Rooms, link, 0x27);
            rom.LoadTileMappings(SomariaPrivate<byte[]>(room, "_mappings"));
            rom.ParseObjectAddress(NativeObjectStreamDatabase.For(session.Rooms.AssetRoot).Root(group, roomId));
            rom[0xcd00] = 1;
            rom[0xd008] = rom[0xd009] = 0;
            rom.InitializeWalkingAnimation();
            const int parent = 0xd080;
            void Step(int count, bool move = false) => app.Step(count, move ? Vector2.Up : Vector2.Zero, batched: batched,
                afterUpdate: () =>
                {
                    rom.UpdateCombatFrame(session.Entities.FrameCounter, move ? 0x40 : 0);
                    FailIf((int)scrub.State != rom[parent + 4] || scrub.Counter != rom[parent + 6] ||
                        scrub.Visible != ((rom[parent + 0x1a] & 0x80) != 0) || scrub.AnimationParameter != rom[parent + 0x21],
                        $"{at}: retreat state {scrub.State}/{rom[parent+4]}, timer {scrub.Counter}/{rom[parent+6]}, Y {link.Position.Y}/{rom[0xd00b]}.");
                });
            Step(2);
            FailIf(scrub.State != DekuScrubState.Emerging || scrub.Record.SubId != sub || scrub.TextId != 0x4500 + text ||
                rom[parent + 0x33] != text || rom[0xd182] != sub || scrub.CoverData.Tile != (sub == 0 ? 0xc4 : 0x20),
                $"{at}: wrong cover, message or $2c distance boundary.");
            Step(3, move: true);
            Step(21);
            FailIf(scrub.Visible || scrub.Counter != 120 || scrub.State != DekuScrubState.Waiting,
                $"{at}: approach from Y {y + 44} to {link.Position.Y} did not hold the hidden cooldown.");
        }
    }

    private static void CheckScrubEnemy(FrontendValidationRoot root, OracleGame game, bool batched)
    {
        const int parent = 0xd080, bush = 0xd180, id = 0x27, x = 0x48, y = 0x28;
        bool ages = game == OracleGame.Ages;
        string context = $"{game} ENEMY $27:$00 {(ages ? "fixture" : "$0:$2c @ $4662")}, batch={batched}";
        var session = root._gameplaySession!;
        var rooms = session.Rooms;
        var entities = session.Entities;
        var link = root._scene.Player;
        var app = new ApplicationValidationFixture(root);
        if (ages)
        {
            root.LoadDebugRoom(0, 0x43);
            entities.Clear();
            for (int row = y; row <= y + 48; row += 16)
                rooms.CurrentRoom.SetPositionTileAndCollision(new(x, row), 0x3a, 0, 0);
        }
        else root._seasonsGameplay!.LoadRoom(0x2c, season: 0);
        var room = rooms.CurrentRoom;
        link.Inventory.GiveTreasure(TreasureId.Shield, 1);
        link.Inventory.EquipA(TreasureId.Shield);
        link.Inventory.EquipB(0);
        link.WarpTo(new(x, y + 48));
        link.Face(Vector2I.Up);
        FailIf(link.World.Collides(link.Position), $"{context}: blocked shield approach at {link.Position}.");
        var rom = SharedNativeEnemyReference(rooms, link, id);
        var mappings = SomariaPrivate<byte[]>(room, "_mappings");
        rom.LoadTileMappings(mappings);
        if (ages)
        {
            // Ages has enemyCode27 but no placement. Declare op $09 independently to both loaders.
            var source = new RoomObjectRecord(0, room.Id, 0, RoomObjectKind.ParameterEnemy, id, 0, 0, 1,
                y, x, 0x24, 0xff) { Var03 = 3, SourceOverride = context };
            var handler = new EnemyHandlerDescriptor(rooms.AssetRoot, id, 0, 0x80,
                EnemyHandlerClassification.OrderedImplemented, EnemyHandlerKind.DekuScrub, "ENEMY_DEKU_SCRUB", context);
            var factory = new CommonRoomEntityFactory(entities);
            var placement = EnemyPlacementContext.Unrestricted;
            EnemyPlacementReservations.BeginRoomParse(rooms.RuntimeState);
            var binding = new NativePlacementBinding(0, (point, index) =>
                [factory.TryCreateEnemy(handler, source, room, point, 0, index, placement)!]);
            foreach (var actor in entities.PlaceRoomObject(source, room, placement, binding: binding))
                entities.AddEntity(actor);
            rom.ParseObjectStream([0xf9, 1, id, 0, 3, y, x, 0xff]);
        }
        else rom.ParseObjectAddress(NativeObjectStreamDatabase.For(rooms.AssetRoot).Root(0, 0x2c));
        rom[0xcd00] = 1;
        rom[0xcbca] = 0;
        rom[0xd008] = rom[0xd009] = 0;
        rom.InitializeWalkingAnimation();
        var graphics = new LinkCollisionRom(game: game);
        graphics.Call(ages ? 0x050b : 0x04e7, bank: 0, accumulator: 0x0f);
        graphics.Call(ages ? 0x0672 : 0x064e, speed: 31, angle: ages ? 0xeb : 0xea,
            bank: 0, objectPage: 0x80, objectOffset: 0, dataAddress: ages ? 0x7faa : 0x65d0, restoresBank: false);
        var poses = new HashSet<(int Pointer, int Flags)>();
        var scrub = entities.Entities<DekuScrubEnemy>().SingleOrDefault();
        FailIf(scrub is null || scrub.Position != new Vector2(x, y) || scrub.TextId != 0x4503 ||
            !scrub.InitializationPending || entities.RoomEnemyCount != 0 || rom[parent + 1] != id || rom[parent + 3] != 3,
            $"{context}: expected uncounted op $09 with var03 $03, ROM {rom[parent+1]:x2}:{rom[parent+3]:x2}.");
        int update = 0, shots = 0, cuts = 0;
        var grabs = SomariaPrivate<List<INativeBraceletRoomEntity>>(entities, "_grabbableObjects");
        var sounds = new List<int>();
        entities.SoundRequested += sounds.Add;
        void Compare()
        {
            update++;
            rom.ClearSounds();
            rom.UpdateCombatFrame(entities.FrameCounter, 1, interactions: true);
            string at = $"{context} update {update}";
            FailIf((int)scrub!.State != rom[parent + 4] || scrub.Counter != rom[parent + 6] ||
                scrub.HitsLeft != rom[parent + 0x30] || scrub.Visible != ((rom[parent + 0x1a] & 0x80) != 0) ||
                scrub.CollisionEnabled != ((rom[parent + 0x24] & 0x80) != 0) ||
                scrub.InvincibilityCounter != unchecked((sbyte)rom[parent + 0x2b]) ||
                scrub.NativeHitPending != ((rom[parent + 0x2a] & 0x80) != 0),
                $"{at}: state {scrub.State}/{rom[parent+4]}, count {scrub.Counter}/{rom[parent+6]}, hits left {scrub.HitsLeft}/{rom[parent+0x30]}, visible {scrub.Visible}/{rom[parent+0x1a]:x2}, collision {scrub.CollisionEnabled}/{rom[parent+0x24]:x2}, hit {scrub.NativeHitPending}/{rom[parent+0x2a]:x2}.");
            var cover = entities.Entities<SpinyBeetleCoverCharacter>().SingleOrDefault();
            FailIf(scrub.Visible && (scrub.Animation.RemainingUpdates != rom[parent + 0x20] ||
                scrub.AnimationParameter != rom[parent + 0x21]),
                $"{at}: animation timer {scrub.Animation.RemainingUpdates}/{rom[parent + 0x20]}, parameter {scrub.AnimationParameter}/{rom[parent + 0x21]}.");
            // The true native main-thread phase can expose a newly visited
            // pose during damage palette flashing. Compare the drawn texture
            // and include the actual OAM palette flags in the sampled pose.
            if (scrub.Visible && poses.Add((rom.Word(parent + 0x1e), rom[parent + 0x1c])))
                CompareObjectPixels(game, rom, graphics, scrub.CurrentDrawTexture, scrub.Animation.CurrentOffset, parent, at, 0);
            FailIf((cover is null) != (rom[bush] == 0) || cover is not null &&
                (rom[bush + 1] != 0x58 || cover.ZHigh != (sbyte)rom[bush + 15] ||
                 !cover.RockCollision || cover.Settings.Mode != rom[bush + 0x25] || rom[bush + 0x25] != (ages ? 0x52 : 0x4f) ||
                 cover.Grabbable || (rom[parent + 3] & 0x80) != 0),
                $"{at}: bush Z {cover?.ZHigh}/{(sbyte)rom[bush+15]}, mode {cover?.Settings.Mode}/{rom[bush+0x25]}, grab {cover?.Grabbable}.");
            FailIf(grabs.OfType<SpinyBeetleCoverRoomEntity>().Any() || rom.ReadNativeByte(ages ? 0xcc75 : 0xcc8f) == 0xd1,
                $"{at}: $58 entered the Bracelet buffer.");
            // the collision override must leave the bush's INTERAC_GRASSDEBRIS selection intact.
            var debris = entities.Entities<GrassDebrisEffect>().SingleOrDefault();
            bool nativeGrass = rom[0xd240] != 0 && rom[0xd241] == 0;
            if (sounds.Contains(0x6d)) cuts++;
            FailIf((debris != null) != nativeGrass || debris != null &&
                (debris.InteractionId != 0 || debris.Position != new Vector2(rom[0xd24d], rom[0xd24b])) ||
                sounds.Contains(0x6d) != rom.Sounds.Contains(0x6d),
                $"{at}: grass debris {debris?.Position}, ROM $d240=${rom[0xd240]:x2}:${rom[0xd241]:x2}, cut cues {cuts}.");
            var native = Enumerable.Range(0, 16).Select(i => 0xd0c0 + i * 256)
                .Where(p => rom[p] != 0 && rom[p + 1] == 0x1e).ToArray();
            var parts = entities.Entities<DekuScrubProjectile>();
            FailIf(parts.Count != native.Length, $"{at}: PART $1e count {parts.Count}/{native.Length}.");
            foreach (int p in native)
            {
                if (poses.Add((rom.Word(p + 0x1e), rom[p + 0x1c])))
                    CompareObjectPixels(game, rom, graphics, scrub.Data.Projectile, new(-16, -16), p, at, 24);
                var shot = entities.PartSlots.At((p - 0xd0c0) >> 8)?.PresentationNode as DekuScrubProjectile;
                FailIf(shot is null || (int)shot.State != rom[p + 4] || shot.Angle != rom[p + 9] ||
                    shot.Counter != rom[p + 6] || shot.Position.Floor() != new Vector2(rom[p + 13], rom[p + 11]),
                    $"{at}: PART {p:x4} state {shot?.State}/{rom[p+4]}, angle {shot?.Angle}/{rom[p+9]}, counter {shot?.Counter}/{rom[p+6]}, position {shot?.Position}/{rom[p+13]},{rom[p+11]}.");
            }
            if (rom.Sounds.Contains(0xa6)) shots++;
            FailIf(sounds.Contains(0xa6) != rom.Sounds.Contains(0xa6), $"{at}: SND_STRIKE mismatch.");
            sounds.Clear();
        }
        if (batched)
        {
            // occupied stubs leave no space for $58. State zero must retry without touching the tile.
            var original = room.GetTerrainInfo(new(x, y));
            for (int i = 1; i < 16; i++)
            {
                entities.EnemySlots.Bind(null, i);
                int slot = parent + i * 256;
                rom[slot] = rom[slot + 4] = rom[slot + 0x29] = 1;
                rom[slot + 1] = id;
            }
            app.Step(2, Vector2.Zero, batched: true, afterUpdate: () => rom.UpdateCombatFrame(entities.FrameCounter, 0));
            FailIf(!scrub!.InitializationPending || rom[parent + 4] != 0 || room.GetTerrainInfo(new(x, y)) != original ||
                rom[0xcf24] != original.Tile || rom[0xce24] != original.Collision,
                $"{context}: full ENEMY pool state {scrub.State}/{rom[parent+4]}, tile {room.GetMetatile(new(x, y))}/{rom[0xcf24]}, collision {room.GetTerrainInfo(new(x,y)).Collision}/{rom[0xce24]}.");
            for (int i = 1; i < 16; i++)
            {
                entities.EnemySlots.Release(i);
                int slot = parent + i * 256;
                rom[slot] = rom[slot + 1] = rom[slot + 4] = rom[slot + 0x29] = 0;
            }
        }
        app.Step(1, Vector2.Zero, ["attack"], ["attack"], batched, Compare);
        byte bushTile = ages ? (byte)0xc5 : (byte)0xc4;
        using var tile = room.BuildMimickedMetatileTexture(bushTile).GetImage();
        FailIf(rom[bush + 0x1d] != mappings[bushTile * 8] || scrub!.CoverTextureHash != OracleGraphicsCache.PixelHash(tile),
            $"{context}: ENEMY $58 did not mimic bush ${bushTile:x2}.");
        FailIf(room.GetTerrainInfo(new(x, y)) is not { Tile: 0, Collision: 15 } ||
            rom[0xcf24] != 0 || rom[0xce24] != 15 || rom[parent + 0x33] != 3 || entities.RoomEnemyCount != 0,
            $"{context}: state zero must make the tile solid, preserve text and leave both enemies uncounted.");
        app.Step(220, Vector2.Zero, ["attack"], [], batched, Compare);
        entities.SoundRequested -= sounds.Add;
        FailIf(shots != 2 || cuts != 1 || scrub!.State != DekuScrubState.Talking,
            $"{context}: expected surrender after two reflections, saw {shots} shots, {cuts} grass cuts, {scrub!.State} with {scrub.HitsLeft} remaining.");
        void Approach(int frames, int keys)
        {
            string[] press = keys == 1 ? ["attack"] : [];
            app.Step(frames, keys == 0x40 ? Vector2.Up : Vector2.Zero, press, press, batched,
                () => rom.UpdateCombatFrame(entities.FrameCounter, keys));
        }
        Approach(1, 0);
        Approach(40, 0x40);
        Approach(1, 0);
        Approach(1, 1);
        var text = root._scene.Dialogue;
        FailIf(!text.IsOpen || text.SourceTextId != 0x4503 || rom[0xcba0] == 0 || rom.Word(0xcba2) != 0x4903,
            $"{context}: A at {link.Position}/{rom[0xd00d]},{rom[0xd00b]} did not open TX_4503 after surrender, port {text.SourceTextId:x4}, ROM {rom[0xcba0]:x2}.");
        // exercise the gameplay textbox through a complete close, release and new A edge.
        for (int tick = 0; text.IsOpen && tick < 600; tick++)
        {
            string[] press = tick % 4 == 3 ? ["attack"] : [];
            app.Step(1, Vector2.Zero, press, press);
        }
        FailIf(text.IsOpen, $"{context}: TX_4503 did not release control.");
        app.Step(3, Vector2.Zero, batched: batched);
        app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
        FailIf(!text.IsOpen || text.SourceTextId != 0x4503, $"{context}: repeat A did not reopen TX_4503.");
    }
}
