namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateDungeonSpinyBeetleRom()
    {
        WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
        {
            foreach (int room in new[] { 0xb7, 0xb8, 0xb9, 0xc4, 0xcb })
                CheckDungeonBushes(root, OracleGame.Seasons, batched, 5, room, room == 0xcb ? 2 : 1);
            CheckDungeonBushes(root, OracleGame.Seasons, batched, 4, 0xe3, 2);
        });
        WithGameplayCheckpoint(OracleGame.Ages, (root, batched) =>
        {
            CheckDungeonBushes(root, OracleGame.Ages, batched, 5, 0xb5, 1);
            CheckDungeonBushes(root, OracleGame.Ages, batched, 4, 0x5c, 4);
        });
    }

    private static void CheckDungeonBushes(FrontendValidationRoot root, OracleGame game, bool batched,
        int group, int roomId, int count)
    {
        const int first = 0xd080, stride = 0x100, bush = 0x20;
        bool ages = game == OracleGame.Ages;
        bool lift = group == 4;
        bool cut = roomId is 0xb5 or 0xb8;
        string context = $"{game} ${group:x}:${roomId:x2} ENEMY $1b:$01, batch={batched}";
        var session = root._gameplaySession!;
        var rooms = session.Rooms;
        var entities = session.Entities;
        var link = root._scene.Player;
        var app = new ApplicationValidationFixture(root);
        entities.ClearRecentEnemyDefeats();
        if (ages) root.LoadDebugRoom(group, roomId);
        else root._seasonsGameplay!.LoadRoom(roomId, season: 0, spawn: false, group: group);
        var room = rooms.CurrentRoom;
        if (lift)
        {
            // approach one of several bushes on open floor with the Bracelet equipped.
            link.Inventory.GiveTreasure(TreasureId.Bracelet, 1);
            link.Inventory.EquipA(TreasureId.Bracelet);
            link.Inventory.EquipB(0);
            link.WarpTo(ages ? new(184, 120) : new(136, 120));
            link.Face(ages ? Vector2I.Right : Vector2I.Left);
            FailIf(link.World.Collides(link.Position), $"{context}: blocked approach at {link.Position}.");
        }
        else link.WarpTo(new(72, 72));
        var seed = entities.Random.CaptureState() with { Rng1 = 0x37, Rng2 = 0x0d };
        entities.Random.RestoreState(seed);
        entities.LoadRoom(group, room, EnemyPlacementContext.FromWarpDestination(0xf0));
        var rom = SharedNativeEnemyReference(rooms, link, 0x1b);
        var mappings = SomariaPrivate<byte[]>(room, "_mappings");
        rom.LoadTileMappings(mappings);
        var clean = ValidationRom.LoadCleanUs(game);
        int graphics = ages ? 0xfdd4b : 0xfdd71;
        int sheet = 2;
        foreach (int id in new[] { 0x32, 0x34, 0x4f })
            rom.SetResidentObjectGraphics(sheet++, clean.Span[graphics + id * 4]);
        rom[0xff94] = seed.Rng1;
        rom[0xff95] = seed.Rng2;
        if (ages) rom[0xcc05] = 2;
        rom[0xcc2e] = 1;
        rom[0xcc4a] = 0xf0;
        rom[0xcd00] = 0;
        rom.GeneratePlacementBuffer();
        rom.ParseObjectAddress(NativeObjectStreamDatabase.For(rooms.AssetRoot).Root(group, roomId));
        rom[0xcd00] = 1;
        if (lift)
        {
            rom[0xd008] = (byte)(ages ? 1 : 3);
            rom[0xd009] = (byte)(rom[0xd008] * 8);
            rom[0xcbca] = 0;
            rom.InitializeWalkingAnimation();
        }
        var parents = entities.Entities<SpinyBeetleCharacter>().ToArray();
        var sounds = cut ? root._sound.AttachPlayRequestAudit() : null;
        int initialCuts = sounds?.RequestsFor(SoundId.SndCutGrass) ?? 0;
        int tick = 0;
        using var image = room.BuildMimickedMetatileTexture(bush).GetImage();
        ulong pixels = OracleGraphicsCache.PixelHash(image);
        FailIf(parents.Length != count || entities.Entities<SpinyBeetleCoverCharacter>().Count != 0,
            $"{context}: expected {count} parents before state 0, got {parents.Length}.");
        void Compare()
        {
            string at = $"{context} update {tick}";
            var rng = entities.Random.CaptureState();
            // $5:$c4 also has a Moldorm that increases the count on its first update.
            FailIf(entities.RoomEnemyCount != rom[0xcdd1] ||
                rng.Calls - seed.Calls != rom.RandomCalls || rng.Rng1 != rom[0xff94] || rng.Rng2 != rom[0xff95],
                $"{at}: count {entities.RoomEnemyCount}/{rom[0xcdd1]}, draws {rng.Calls - seed.Calls}/{rom.RandomCalls}.");
            int covers = 0;
            for (int slot = 0; slot < EnemySlotPool.Capacity; slot++)
            {
                int address = first + stride * slot;
                if (rom[address] == 0 || rom[address + 1] != 0x58) continue;
                FailIf(!entities.EnemySlots.NativeEnabledKnown(slot) || rooms.RuntimeState.ReadWramByte(address) != rom[address],
                    $"{at}: cover slot {slot} enabled byte differs.");
                covers++;
                int owner = rom[address + 0x17] - (first >> 8);
                var cover = entities.EnemySlots.At(slot)?.PresentationNode as SpinyBeetleCoverCharacter;
                if (cover is { NativeAttached: true, Visible: true } && rom[address + 4] == 8)
                    FailIf((0x80 | ObjectDrawPriority.ToVisibleBucket(cover.ZIndex)) != rom[address + 0x1a],
                        $"{at}: attached bush actual priority differs during hit/normal return.");
                FailIf(cover == null || owner < 0 || owner >= count || cover.Parent != parents[owner] ||
                    rom[address + 2] != 1 || cover.InitializationPending || !cover.Visible ||
                    cover.NativeCoverOamFlags != rom[address+0x1c] ||
                    rom[address + 0x1d] != mappings[bush * 8] || cover.Parent.CoverTextureHash != pixels ||
                    cover.RockCollision || cover.Settings.Mode != rom[address + 0x25] || cover.Health != rom[address + 0x29] ||
                    cover.NativeHitPending != ((rom[address + 0x2a] & ObjectCollisionFlags.JustHit) != 0) ||
                    cover.InvincibilityCounter != unchecked((sbyte)rom[address + 0x2b]) ||
                    cover.KnockbackAngle != rom[address + 0x2c] || cover.KnockbackCounter != rom[address + 0x2d] ||
                    cover.Held != (rom[address + 4] == 2) ||
                    cover.Position.Floor() != new Vector2(rom[address + 13], rom[address + 11]) ||
                    cover.ZHigh != unchecked((sbyte)rom[address + 15]),
                    $"{at} slot {slot}: $58:$01 parent {owner}, state {rom[address + 4]}, held {cover?.Held}, " +
                    $"XY {cover?.Position}/{rom[address + 13]},{rom[address + 11]}, " +
                    $"Z {cover?.ZHigh}/{unchecked((sbyte)rom[address + 15])}, mode {rom[address + 0x25]:x2}, " +
                    $"hit={cover?.NativeHitPending}/${rom[address + 0x2a]:x2}, angle={cover?.KnockbackAngle}/{rom[address + 0x2c]}, " +
                    $"recoil={cover?.KnockbackCounter}/{rom[address + 0x2d]}, inv={cover?.InvincibilityCounter}/{(sbyte)rom[address + 0x2b]}, OAM={cover?.NativeCoverOamFlags:x2}/{rom[address+0x1c]:x2}.");
            }
            // the declared edge hit follows update 2, then JUST_HIT precedes destruction.
            bool destroyed = cut && tick >= 4;
            FailIf(covers != (tick == 0 || destroyed ? 0 : count) ||
                entities.Entities<SpinyBeetleCoverCharacter>().Count != covers,
                $"{at}: independent bush count differs, ROM has {covers}.");
            if (cut)
            {
                var debris = entities.Entities<GrassDebrisEffect>().SingleOrDefault();
                int cues = sounds!.RequestsFor(SoundId.SndCutGrass) - initialCuts;
                int nativeCues = rom.Sounds.Count(sound => sound == SoundId.SndCutGrass);
                FailIf((debris != null) != destroyed || (rom[0xd240] != 0) != destroyed ||
                    debris != null && (rom[0xd241] != 0 || debris.Position != new Vector2(rom[0xd24d], rom[0xd24b])) ||
                    cues != nativeCues || cues != (destroyed ? 1 : 0),
                    $"{at}: grass debris {debris?.Position}/{rom[0xd24d]},{rom[0xd24b]}, cut cues {cues}/{nativeCues}.");
            }
            for (int i = 0; i < count; i++)
            {
                int address = first + stride * i;
                var parent = parents[i];
                var position = new Vector2(rom.Word(address + 12) / 256f, rom.Word(address + 10) / 256f);
                FailIf(entities.EnemySlots.At(i)?.PresentationNode != parent || rom[address + 1] != 0x1b ||
                    rom[address + 2] != 1 || parent.Record.SubId != 1 || parent.Position != position ||
                    (int)parent.State != rom[address + 4] || parent.Counter1 != rom[address + 6] ||
                    parent.Health != rom[address + 0x29] && tick > 0 ||
                    parent.Animation.RemainingUpdates != rom[address + 0x20] ||
                    parent.AnimationParameter != rom[address + 0x21] ||
                    parent.ParentVisible != ((rom[address + 0x1a] & 128) != 0) ||
                    tick > 0 && parent.NativeParentVisibleFlags != rom[address + 0x1a] ||
                    tick > 0 && parent.CoverProtects != (rom[address + 0x19] != 0),
                    $"{at} slot {i}: state {parent.State}/{rom[address + 4]}, counter {parent.Counter1}/{rom[address + 6]}, " +
                    $"XY {parent.Position}/{position}, covered {parent.CoverProtects}/{rom[address + 0x19]:x2}.");
            }
        }
        void Step(int frames, bool press = false) => app.Step(frames, Vector2.Zero, press ? ["attack"] : [],
            press ? ["attack"] : [], batched, () =>
            {
                tick++;
                if (lift) rom.UpdateCombatFrame(entities.FrameCounter, press ? 1 : 0);
                else rom.AdvanceEnemies(entities.FrameCounter);
                if (cut) rom.AdvanceInteractions(entities.FrameCounter);
                Compare();
            });
        Compare();
        Step(2);
        if (cut)
        {
            // hit only the bush's six-pixel radius, outside the beetle's three-pixel radius.
            Vector2 point = ages ? new(226, 152) : new(178, 24);
            rom.CheckDeclaredItemCollision(ItemCollisionType.L1Sword, 2, point, -2);
            entities.ApplySwordHit(new Rect2(point - new Vector2(6, 6), new Vector2(12, 12)), point);
            entities.ResolvePostObjectCollisions(link);
            Compare(); // the original $0c profile publishes its angle before either actor advances.
            Step(4);
            FailIf(parents[0].State != SpinyBeetleState.ExposedWaiting || parents[0].Health != 2,
                $"{context}: the sword must cut only the bush and leave the parent alive.");
            // A second sword collision is admitted by the same native
            // post-object dispatcher, not by the earlier Link update.
            var exposed = parents[0];
            Vector2 origin = exposed.Position.Floor() + Vector2.Right * 4;
            var swordBounds = new Rect2(origin - new Vector2(6, 6), new Vector2(12, 12));
            entities.ApplySwordHit(swordBounds, origin, 2, EnemyKnockbackStrength.Low,
                itemCollisionType: ItemCollisionType.L1Sword);
            FailIf(exposed.NativeHitPending || exposed.Health != 2,
                $"{context}: a sword must not publish the exposed beetle's hit before the object pass.");
            rom.CheckDeclaredItemCollision(ItemCollisionType.L1Sword, 4, origin, -2);
            entities.ResolvePostObjectCollisions(link);
            FailIf(!exposed.NativeHitPending || (rom[first + 0x2a] & ObjectCollisionFlags.JustHit) == 0 ||
                exposed.Health != rom[first + 0x29] || exposed.Health != 0 ||
                exposed.KnockbackCounter != rom[first + 0x2d] || exposed.KnockbackAngle != rom[first + 0x2c],
                $"{context}: initial lethal sword publication must match the native pending-hit and recoil bytes.");
            int recoilVisits = rom[first + 0x2d];
            int deathVisits = 0;
            while (rom[first] != 0 && deathVisits < recoilVisits + 3)
                app.Step(1, Vector2.Zero, batched: batched, afterUpdate: () =>
                {
                    deathVisits++;
                    rom.AdvanceEnemies(entities.FrameCounter);
                    rom.AdvanceParts();
                    bool alive = entities.EnemySlots.At(0)?.PresentationNode == exposed;
                    FailIf(alive != (rom[first] != 0), $"{context}: death visit {deathVisits} retired the enemy on the wrong update.");
                    if (alive)
                        FailIf(exposed.NativeHitPending != ((rom[first + 0x2a] & ObjectCollisionFlags.JustHit) != 0) ||
                            exposed.KnockbackCounter != rom[first + 0x2d] || (int)exposed.State != rom[first + 4],
                            $"{context}: death visit {deathVisits} state/hit/recoil={exposed.State}/{exposed.NativeHitPending}/{exposed.KnockbackCounter}, native={rom[first + 4]}/{rom[first + 0x2a]:x2}/{rom[first + 0x2d]}.");
                });
            int[] puffs = Enumerable.Range(0, 16).Where(slot =>
            {
                int address = 0xd0c0 + slot * 0x100;
                return rom[address] != 0 && rom[address + 1] == 2 && rom[address + 2] == EnemyId.SpinyBeetle;
            }).ToArray();
            FailIf(rom[first] != 0 || recoilVisits == 0 || deathVisits != recoilVisits + 2 || puffs.Length != 1 ||
                entities.PartSlots.At(puffs.SingleOrDefault())?.PresentationNode is not EnemyDeathPuffEffect puff ||
                puff.EnemyId != EnemyId.SpinyBeetle,
                $"{context}: JUST_HIT, native recoil and normal death must create the shared puff on the same visit and slot. visits={deathVisits}, recoil={recoilVisits}, native alive={rom[first]}, native puffs=[{string.Join(',', puffs)}], clone puffs={entities.Entities<EnemyDeathPuffEffect>().Count}.");
        }
        if (!lift) return;
        Step(1, press: true);
        Step(15);
        int target = ages ? 0 : 1;
        FailIf(!link.IsCarryingObject || parents[target].State != SpinyBeetleState.ExposedWaiting ||
            entities.Entities<SpinyBeetleCoverCharacter>().Count(c => c.Held) != 1,
            $"{context}: expected one lifted bush and one exposed parent.");
        var held = entities.Entities<SpinyBeetleCoverCharacter>().Single(c => c.Held);
        var heldSlot = entities.EnemySlots.OccupiedSlots().Single(slot => ReferenceEquals(slot.Entity.PresentationNode, held));
        int heldAddress = first + stride * heldSlot.Index;
        FailIf(rom[heldAddress] != 3 || rooms.RuntimeState.ReadWramByte(heldAddress) != 3,
            $"{context}: pickup must set retained enabled bit1 in both engines.");
        app.Step(1, Vector2.Zero, held:["attack"], pressed:["attack"], batched:batched, afterUpdate: () =>
        {
            rom.UpdateCombatFrame(entities.FrameCounter, 1);
            FailIf(rom[heldAddress] != rooms.RuntimeState.ReadWramByte(heldAddress) ||
                (rom[heldAddress] & 2) != 0 || held.Held,
                $"{context}: the admitted thrown child visit must clear enabled bit1.");
        });
    }
}
