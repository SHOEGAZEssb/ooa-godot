namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedSpinyBeetleRom()
    {
        foreach (var game in new[] { OracleGame.Seasons, OracleGame.Ages })
            WithGameplayCheckpoint(game, (root, batched) => CheckSpinyArrival(root, game, batched));
    }

    [Godot.IgnoreMember]
    private void ValidateSpinyRockRevealRom()
    {
        foreach (var game in new[] { OracleGame.Seasons, OracleGame.Ages })
        foreach (var (frozen, destroy) in new[] { (0, false), (2, false), (0, true) })
            WithGameplayCheckpoint(game, (root, batched) => CheckRockReveal(root, game, batched, frozen, destroy));
    }

    private static void CheckRockReveal(FrontendValidationRoot root, OracleGame game, bool batched, int frozen, bool destroy)
    {
        const int parent = 0xd080, rock = 0xd180, type = 0x24, radius = 0x26, health = 0x29, hit = 0x2a;
        const byte disableEnemies = 0x04;
        bool ages = game == OracleGame.Ages;
        int roomId = ages ? 0x2c : 0x62;
        Vector2 point = ages ? new(88, 72) : new(40, 56);
        string context = $"{game} $0:${roomId:x2} ENEMY $1b:$03, frozen={frozen}, destroy={destroy}, batch={batched}";
        var session = root._gameplaySession!;
        var rooms = session.Rooms;
        var entities = session.Entities;
        var link = root._scene.Player;
        var app = new ApplicationValidationFixture(root);
        if (ages) root.LoadDebugRoom(0, roomId);
        else root._seasonsGameplay!.LoadRoom(roomId, season: 0);
        link.Inventory.GiveTreasure(TreasureId.Bracelet, 1);
        link.Inventory.EquipA(TreasureId.Bracelet);
        link.Inventory.EquipB(0);
        link.WarpTo(point + (ages ? Vector2.Right : Vector2.Left) * 16);
        link.Face(ages ? Vector2I.Left : Vector2I.Right);
        FailIf(link.World.Collides(link.Position), $"{context}: blocked approach at {link.Position}.");
        var rom = SharedNativeEnemyReference(rooms, link, EnemyId.SpinyBeetle);
        rom.LoadTileMappings(SomariaPrivate<byte[]>(rooms.CurrentRoom, "_mappings"));
        if (ages) rom[0xcc05] = 2;
        rom.ParseObjectAddress(NativeObjectStreamDatabase.For(rooms.AssetRoot).Root(0, roomId));
        rom[0xcd00] = 1;
        rom[0xcbca] = 0;
        rom[0xd008] = (byte)(ages ? 3 : 1);
        rom[0xd009] = (byte)(rom[0xd008] * 8);
        rom.InitializeWalkingAnimation();
        var beetle = entities.Entities<SpinyBeetleCharacter>().Single();
        var adapter = entities.EntityAdapters<SpinyBeetleRoomEntity>().Single();
        void Step(int frames, bool lift = false, bool pressed = true) => app.Step(frames, Vector2.Zero, lift ? ["attack"] : [],
            lift && pressed ? ["attack"] : [], batched, () => rom.UpdateCombatFrame(entities.FrameCounter, lift ? 1 : 0));

        // The rock spawns and publishes after Link. Hold Bracelet from before
        // its publication, then keep holding through the following Link visit.
        bool heldBeforePublication = !destroy && frozen == 0;
        Step(2, lift: heldBeforePublication);
        if (heldBeforePublication)
            FailIf(((PlayerWorld)link.World).Bracelet.State != BraceletState.SeekingWall || rom[0xd204] != 0 || rom[0xd201] != ItemId.Bracelet,
                $"{context}: the existing held parent must keep state zero before its rock publication.");
        FailIf(entities.EnemySlots.At(0) != adapter || entities.EnemySlots.At(1)?.PresentationNode is not SpinyBeetleCoverCharacter ||
            !entities.EnemySlots.NativeEnabledKnown(1) || rooms.RuntimeState.ReadWramByte(rock) != rom[rock] ||
            rom[parent + 1] != 0x1b || rom[rock + 1] != 0x58 || rom[parent + 0x19] != rock >> 8 ||
            adapter.DimitriCollisionType != EnemyId.Beamos || rom[parent + type] != (ObjectCollisionFlags.Enabled | EnemyId.Beamos),
            $"{context}: expected the protected parent before its rock.");
        if (destroy)
        {
            // stage ENEMYSTATUS_NO_HEALTH on the attached rock to isolate $58's debris dispatch.
            var cover = entities.Entities<SpinyBeetleCoverCharacter>().Single();
            cover.Health = rom[rock + health] = 0;
            // Ages 0:2c already occupies $d240 with the $b6:$01 Gasha spot.
            int slot = ages ? 3 : 2;
            int effect = 0xd040 + (slot << 8);
            var sounds = root._sound.AttachPlayRequestAudit();
            rom.ClearSounds();
            app.Step(2, Vector2.Zero, batched: batched, afterUpdate: () =>
            {
                rom.UpdateCombatFrame(entities.FrameCounter, 0, interactions: true);
                var debris = entities.InteractionSlots.At(slot)?.PresentationNode as RockDebrisEffect;
                FailIf(rom[rock] != 0 || !cover.IsDead || beetle.CoverProtects || rom[parent + 0x19] != 0 ||
                    debris == null || rom[effect] == 0 || rom[effect + 1] != 0x06 ||
                    debris.Position != new Vector2(rom[effect + 13], rom[effect + 11]) ||
                    sounds.RequestsFor(0xa5) != 1 || rom.Sounds.Count(id => id == 0xa5) != 1,
                    $"{context}: expected $06 debris and one $a5 cue, got {debris?.Position}, ROM ${effect:x4}=${rom[effect]:x2}:${rom[effect + 1]:x2}.");
            });
            return;
        }
        Step(1, lift: true, pressed: !heldBeforePublication);
        FailIf(!link.IsCarryingObject || !beetle.ParentVisible || beetle.CoverProtects ||
            rooms.RuntimeState.ReadWramByte(rock) != rom[rock] || rom[rock] != 3 ||
            rom[rock + 4] != 2 || rom[parent + 0x19] != 0 || (rom[parent + 0x1a] & 0x80) == 0,
            $"{context}: the later rock slot must detach and show the parent on pickup.");

        void CheckCollision(bool exposed)
        {
            // declare a nonlethal sword overlap after the object visits in both engines.
            rom.CheckDeclaredItemCollision(ItemCollisionType.L1Sword, 1, point, -2);
            entities.ApplySwordHit(new Rect2(point - new Vector2(6, 6), new Vector2(12, 12)), point, 1,
                EnemyKnockbackStrength.Low, itemCollisionType: ItemCollisionType.L1Sword, deferAll: true);
            entities.ResolvePostObjectCollisions(link);
            int expected = exposed ? EnemyId.SpinyBeetle : EnemyId.Beamos;
            FailIf(adapter.DimitriCollisionType != expected || rom[parent + type] != (ObjectCollisionFlags.Enabled | expected) ||
                (int)beetle.State != rom[parent + 4] || beetle.CollisionBounds.Size != Vector2.One * (2 * rom[parent + radius]) ||
                beetle.Health != rom[parent + health] || beetle.Health != (exposed ? 1 : 2) ||
                beetle.NativeHitPending != exposed || beetle.NativeHitPending != ((rom[parent + hit] & ObjectCollisionFlags.JustHit) != 0),
                $"{context}: exposed={exposed}, state {beetle.State}/{rom[parent + 4]}, type ${adapter.DimitriCollisionType:x2}/${rom[parent + type]:x2}, " +
                $"HP {beetle.Health}/{rom[parent + health]}, pending {beetle.NativeHitPending}/${rom[parent + hit]:x2}.");
        }
        CheckCollision(false);
        if (frozen > 0)
        {
            rooms.RuntimeState.SetField("wDisabledObjects", rom[0xcc8a] = disableEnemies);
            Step(frozen);
            CheckCollision(false);
            rooms.RuntimeState.SetField("wDisabledObjects", rom[0xcc8a] = 0);
        }
        Step(1);
        CheckCollision(true);
        Step(1);
        FailIf(beetle.State != SpinyBeetleState.ExposedWaiting || beetle.Counter1 != rom[parent + 6] ||
            beetle.NativeHitPending || (rom[parent + hit] & ObjectCollisionFlags.JustHit) != 0,
            $"{context}: the following parent update must consume JUST_HIT.");
    }

    private static void CheckSpinyArrival(FrontendValidationRoot root, OracleGame game, bool batched)
    {
        bool ages = game == OracleGame.Ages;
        byte destination = ages ? (byte)0x2c : (byte)0x68;
        int outgoing = ages ? 0 : 2;
        int counted = ages ? 1 : 3;
        const int first = 0xd080, stride = 0x100;
        int parent = first + outgoing * stride, child = parent + counted * stride;
        string context = $"{game} $0:${destination:x2} ENEMY $1b/$58, batch={batched}";
        var session = root._gameplaySession!;
        var rooms = session.Rooms;
        var entities = session.Entities;
        var link = root._scene.Player;
        var app = new ApplicationValidationFixture(root);
        if (ages) root.LoadDebugRoom(0, 0x2d);
        else root._seasonsGameplay!.LoadRoom(0x78, season: 0);
        var source = rooms.CurrentRoom;
        var edge = ages ? new Vector2(6, 56) : new Vector2(24, 6);
        var direction = ages ? Vector2I.Left : Vector2I.Up;
        byte facing = (byte)(ages ? 3 : 0);
        link.WarpTo(edge);
        link.Face(direction);
        app.Step(1, Vector2.Zero);
        FailIf(entities.EnemySlots.ReservedCount != outgoing || entities.Entities<ButterflyCharacter>().Count != outgoing,
            $"{context}: unexpected outgoing slots at {edge}.");
        var seed = entities.Random.CaptureState() with { Rng1 = 0x37, Rng2 = 0x0d };
        entities.Random.RestoreState(seed);
        var rom = SharedNativeEnemyReference(rooms, link, 0x1b);
        rom[0xff94] = seed.Rng1;
        rom[0xff95] = seed.Rng2;
        if (!ages) rom.SetResidentObjectGraphics(2, ValidationRom.LoadCleanUs(game).Span[0xfdd71 + 0x3e * 4]);
        // the two spring butterflies take one final flight update before setObjectsEnabledTo2.
        for (int slot = 0; slot < outgoing; slot++)
        {
            int at = first + slot * stride;
            rom[at] = 1;
            rom[at + 1] = 0x37;
            rom[at + 4] = 1;
            rom[at + 0x20] = 2;
        }
        rom[0xcd00] = 1;
        rom.AdvanceEnemies(entities.FrameCounter + 1);
        app.Step(1, direction);
        var room = rooms.CurrentRoom;
        FailIf(!session.Transitions.ScrollActive || room.Id != destination,
            $"{context}: exit from {edge} failed at {link.Position}.");
        var headers = new ScreenTransitionGraphicsDatabase(rooms.AssetRoot);
        int Unique(OracleRoomData data) => headers.ForTileset(data.TilesetId, data.TilesetStateModifier).Unique |
            (data.LoadsUniqueGraphicsAfterScroll ? 0x80 : 0);
        var scroll = new ScrollRom(false, facing, (int)edge.X << 8, (int)edge.Y << 8, Unique(room), Unique(source), game);
        rom.BeginScroll();
        rom.CopyRoom(room);
        var mappings = SomariaPrivate<byte[]>(room, "_mappings");
        rom.LoadTileMappings(mappings);
        rom[0xcc30] = destination;
        if (ages) rom[0xcc05] = 2;
        rom[0xcd02] = rom[0xd008] = facing;
        rom[0xcc32] = (byte)(ages ? 1 : 0);
        rom.GeneratePlacementBuffer();
        rom.ParseObjectAddress(NativeObjectStreamDatabase.For(rooms.AssetRoot).Root(0, destination));
        var beetle = entities.Entities<SpinyBeetleCharacter>().Single();
        int tick = 0;
        bool charged = false, stopped = false;
        Vector2 Position(int at) => new(rom.Word(at + 12) / 256f, rom.Word(at + 10) / 256f);
        void Compare()
        {
            string at = $"{context} update {tick}";
            var rng = entities.Random.CaptureState();
            FailIf(entities.RoomEnemyCount != counted || rom[0xcdd1] != counted ||
                rng.Calls - seed.Calls != rom.RandomCalls || rng.Rng1 != rom[0xff94] || rng.Rng2 != rom[0xff95],
                $"{at}: count {entities.RoomEnemyCount}/{rom[0xcdd1]}, RNG draws {rng.Calls - seed.Calls}/{rom.RandomCalls}.");
            FailIf(entities.EnemySlots.At(outgoing)?.PresentationNode != beetle || rom[parent + 1] != 0x1b ||
                beetle.Record.SubId != rom[parent + 2] || (int)beetle.State != rom[parent + 4] ||
                beetle.Counter1 != rom[parent + 6] || beetle.Angle != rom[parent + 9] ||
                beetle.Position != Position(parent) || beetle.Health != rom[parent + 0x29] ||
                beetle.Animation.RemainingUpdates != rom[parent + 0x20] ||
                beetle.AnimationParameter != rom[parent + 0x21] ||
                (beetle.Visible && beetle.ParentVisible) != ((rom[parent + 0x1a] & 128) != 0),
                $"{at}: parent state {beetle.State}/{rom[parent + 4]}, angle {beetle.Angle}/{rom[parent + 9]}, " +
                $"counter {beetle.Counter1}/{rom[parent + 6]}, XY {beetle.Position}/{Position(parent)}.");
            if (beetle.Visible && beetle.ParentVisible && beetle.State != SpinyBeetleState.CoveredWaiting)
                FailIf((0xc0 | ObjectDrawPriority.ToVisibleBucket(beetle.ZIndex)) != rom[parent+0x1a],
                    $"{at}: physical Spiny Beetle parent draw flags differ from {rom[parent+0x1a]}.");
            var cover = entities.EnemySlots.At(outgoing + counted)?.PresentationNode as SpinyBeetleCoverCharacter;
            FailIf((cover != null) != (rom[child] != 0) || (cover != null) != (tick > 0),
                $"{at}: cover slot ${child:x4} allocation differs.");
            if (cover == null) return;
            if (cover.NativeAttached && cover.Visible)
                FailIf(cover.NativeCoverOamFlags != rom[child+0x1c] ||
                    (0x80 | ObjectDrawPriority.ToVisibleBucket(cover.ZIndex)) != rom[child+0x1a],
                    $"{at}: actual attached cover draw priority/palette differs.");
            FailIf(!entities.EnemySlots.NativeEnabledKnown(outgoing + counted) ||
                rooms.RuntimeState.ReadWramByte(child) != rom[child],
                $"{at}: actual cover enabled lifecycle differs.");
            FailIf(cover.Parent != beetle || rom[child + 1] != 0x58 || rom[child + 2] != beetle.Record.SubId ||
                rom[child + 0x17] != parent >> 8 || rom[parent + 0x19] != child >> 8 ||
                cover.InitializationPending || rom[child + 4] != 8 || cover.Visible != ((rom[child + 0x1a] & 128) != 0) ||
                cover.Position != Position(child) || cover.ZHigh != unchecked((sbyte)rom[child + 15]) ||
                cover.Health != rom[child + 0x29] || cover.Settings.Mode != rom[child + 0x25] ||
                cover.Grabbable != ((rom[parent + 3] & 0x80) != 0) || cover.RockCollision != ages ||
                cover.Settings.Debris != (ages ? 0x06 : 0x00),
                $"{at}: cover state {rom[child + 4]}, XY {cover.Position}/{Position(child)}, " +
                $"Z {cover.ZHigh}/{unchecked((sbyte)rom[child + 15])}, mode {cover.Settings.Mode:x2}/{rom[child + 0x25]:x2}, " +
                $"grab {cover.Grabbable}, debris ${cover.Settings.Debris:x2}.");
            if (tick == 1)
            {
                byte tile = ages ? (byte)0xc0 : (byte)0xc4;
                using var image = room.BuildMimickedMetatileTexture(tile).GetImage();
                FailIf(rom[child + 0x1d] != mappings[tile * 8] || beetle.CoverTextureHash != OracleGraphicsCache.PixelHash(image),
                    $"{at}: incorrect mimicked tile ${tile:x2}.");
            }
            charged |= beetle.State == SpinyBeetleState.CoveredCharging;
            stopped |= charged && beetle.State == SpinyBeetleState.CoveredWaiting;
            for (int slot = outgoing + 1; slot < outgoing + counted; slot++)
            {
                var peahat = (PeahatCharacter)entities.EnemySlots.At(slot)!.PresentationNode!;
                int address = first + stride * slot;
                FailIf((int)peahat.State != rom[address + 4] || peahat.Counter != rom[address + 6],
                    $"{at}: Peahat slot {slot} state {peahat.State}/{rom[address + 4]}, timer {peahat.Counter}/{rom[address + 6]}.");
            }
        }
        void Step(int frames) => app.Step(frames, Vector2.Zero, batched: batched, afterUpdate: () =>
        {
            tick++;
            rom.AdvanceEnemies(entities.FrameCounter);
            if (scroll[0xcd04] != 2)
            {
                scroll.Update();
                FailIf(session.Transitions.ScrollActive != (scroll[0xcd04] != 2), $"{context}: scroll phase on update {tick}.");
                if (scroll[0xcd04] == 2)
                {
                    rom.FinishScroll();
                    rom[0xcd00] = scroll[0xcd00];
                }
            }
            Compare();
        });
        Compare();
        Step(session.Transitions.ScrollTotalFrames);
        FailIf(session.Transitions.ScrollActive || charged, $"{context}: expected a hidden parent throughout the scroll.");
        // stage the same horizontal target for the first normal enemy pass.
        var target = ages ? new Vector2(120, 72) : new Vector2(24, 88);
        link.WarpTo(target);
        link.BeginCutsceneControl();
        entities.DisableLinkCollisionsAndMenu();
        int address = ages ? 0xffb0 : 0xffae;
        rom[0xd00b] = rom[address] = rom[address + 2] = (byte)target.Y;
        rom[0xd00d] = rom[address + 1] = rom[address + 3] = (byte)target.X;
        Step(58);
        FailIf(!stopped,
            $"{context}: expected a charge and return to hiding.");
    }
}
