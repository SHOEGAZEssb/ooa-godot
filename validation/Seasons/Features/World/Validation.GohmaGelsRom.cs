namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsGohmaGelsRom()
    {
        const int boss = 0x7b, gel = 0x46, enemies = 0xd080, stride = 0x100;
        WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            var entities = s.Entities;
            // a gel in a slot before the eye waits for the next enemy pass to initialize.
            foreach (var (parentSlot, full, obstacle) in new[] {
                (0, false, 0), (15, false, 0), (0, true, 0), (15, false, 0x0f), (15, false, 0x10) })
            {
                int eye = enemies + parentSlot * stride;
                s.DebugTravel(4, 0x5f);
                s.Link.WarpTo(new(parentSlot == 15 ? 184 : 120, 136));
                entities.Clear();
                // stage the eye just after the claw dies, before state $0d selects an attack.
                const string fixture = "Gohma phase two";
                var source = new EnemyHandlerRegistry(s.Rooms.AssetRoot).ResolveHandler(boss, 0, fixture)
                    .CombatSource(0, 0, fixture) with { SubId = GohmaCharacter.Eye };
                Vector2 eyePosition = parentSlot == 15 && obstacle == 0 ? new(120.5f, 64.25f) : new(120, 64);
                var actor = new GohmaCharacter(eyePosition, entities, s.Room, new DancingDragonData(s.Rooms.AssetRoot));
                actor.OnClawDestroyed();
                var parent = new GohmaRoomEntity(actor, source, entities);
                entities.EnemySlots.Bind(parent, parentSlot);
                entities.AddEntity(parent);
                var rom = SharedNativeEnemyReference(s.Rooms, s.Link, boss);
                rom.LoadDungeon(4);
                rom.SetResidentObjectGraphics(2, ValidationRom.LoadCleanUs(OracleGame.Seasons).Span[0xfdd71 + gel * 4]);
                rom[eye] = 0x11;
                rom[eye + 1] = boss;
                rom[eye + 2] = 1;
                rom[eye + 4] = 0x0d;
                rom.Word(eye + 10, (int)(eyePosition.Y * 256));
                rom.Word(eye + 12, (int)(eyePosition.X * 256));
                rom[eye + 0x29] = 10;
                rom[eye + 0x31] = 2;
                if (full)
                {
                    for (int slot = 0; slot < 16; slot++)
                    {
                        if (slot == parentSlot) continue;
                        var held = new EnemyAiSlotReservation();
                        entities.EnemySlots.Bind(held, slot);
                        entities.AddEntity(held);
                        int at = enemies + slot * stride;
                        rom[at] = 1;
                        rom[at + 1] = 0x70;
                        rom[at + 4] = rom[at + 0x29] = 1;
                    }
                }
                // the second seed draws all four variants with a hopping gel first.
                var seed = entities.Random.CaptureState() with { Rng1 = 1, Rng2 = 1 };
                if (parentSlot == 15) seed = seed with { Rng1 = 2, Rng2 = 10 };
                entities.Random.RestoreState(seed);
                rom[0xff94] = seed.Rng1;
                rom[0xff95] = seed.Rng2;
                var sound = s.Sound.AttachPlayRequestAudit();
                int startFrame = s.Save.ReadField("wPlaytimeCounter");
                var shadowSlots = new HashSet<int>();
                var shadowVariants = new HashSet<int>();
                bool landed = false, rested = false, resumed = false;
                int tick = 0, first = 0, hold = 0;
                void CompareGel(int slot, string label)
                {
                    int at = enemies + slot * stride;
                    var child = entities.EnemySlots.At(slot)?.PresentationNode as GohmaGelCharacter;
                    Vector2 position = new(rom.Word(at + 12) / 256f, rom.Word(at + 10) / 256f);
                    int state = rom[at + 4], visible = rom[at + 0x1a];
                    FailIf(rom[at + 1] != gel || child?.Variant != rom[at + 2] ||
                        child.InitializationPending != (state == 0) || child.ZHigh != (sbyte)rom[at + 15] ||
                        child.Health != rom[at + 0x29] || child.Visible != ((visible & 0x80) != 0) ||
                        child.Position != position || child.NativeState != state || child.NativeCounter1 != rom[at + 6],
                        $"{label} gel {slot} XY {child?.Position}/{position}, Z {child?.ZHigh}/{(sbyte)rom[at+15]}.");
                    bool queued = rom.QueuesTerrainShadow(at);
                    bool enabled = ((ITerrainShadowSource)child!).TerrainShadowZHigh.HasValue;
                    FailIf(enabled != ((visible & 0x40) != 0) || child.TerrainShadowDrawn != queued ||
                        state != 0 && child.ZIndex != ObjectDrawPriority.FromVisible(visible),
                        $"{label} gel {slot} variant {child.Variant} shadow {child.TerrainShadowDrawn}/{queued}, visible ${visible:x2}.");
                    landed |= state == 0x0a;
                    rested |= slot == 0 && state == 0x0c;
                    if (!queued) return;
                    resumed |= slot == 0 && rested;
                    shadowSlots.Add(slot);
                    shadowVariants.Add(child.Variant);
                    var shadow = child.GetChildren().OfType<ObjectTerrainShadow>().Single();
                    Vector2 ground = (child.Position + shadow.Position).Floor();
                    FailIf(shadow.ZAsRelative || shadow.ZIndex >= child.ZIndex ||
                        ground != new Vector2(rom[0xc4c1], rom[0xc4c0] - 16),
                        $"{label} gel {slot} shadow at {ground} must stay below its sprite at {position.Floor()}.");
                }

                void Compare()
                {
                    tick++;
                    int parameter = rom[eye + 0x21];
                    rom.AdvanceEnemies(startFrame + tick);
                    int children = rom[eye + 0x32];
                    if (children > 0 && first == 0) first = tick;
                    if (parameter == 1) hold++;
                    string label = $"Gohma slot {parentSlot} full={full} batch={batched} update {tick}";
                    FailIf(entities.FrameCounter != rom[0xcc00] || rom[eye + 5] != 2 || actor.AnimationParameter != rom[eye + 0x21] ||
                        actor.Animation.RemainingUpdates != rom[eye + 0x20] ||
                        actor.Counter != rom[eye + 6] || actor.Children != children,
                        $"{label} frame {entities.FrameCounter}/{rom[0xcc00]}, substate {rom[eye+5]}, parameter ${actor.AnimationParameter:x2}/${rom[eye+0x21]:x2}, " +
                        $"counter {actor.Counter}/{rom[eye+6]}, children {actor.Children}/{children}.");
                    for (int index = 0; index < children; index++)
                        CompareGel(index < parentSlot ? index : index + 1, label);
                    var rng = entities.Random.CaptureState();
                    FailIf(rng.Calls - seed.Calls != rom.RandomCalls || rng.Rng1 != rom[0xff94] || rng.Rng2 != rom[0xff95],
                        $"{label} RNG draws {rng.Calls-seed.Calls}/{rom.RandomCalls}.");
                    const int cue = SoundId.SndGohmaSpawnGel;
                    FailIf(sound.RequestsFor(cue) != rom.Sounds.Count(value => value == cue), $"{label} spawn cue differs.");
                }
                app.Step(90, Vector2.Zero, batched: batched, afterUpdate: Compare);
                FailIf(shadowSlots.Count != actor.Children || !full && !landed,
                    $"Gohma full={full} saw shadows for {shadowSlots.Count}/{actor.Children} gels, landing={landed}.");
                FailIf(hold != 45 || first != (full ? 0 : 44) || actor.Children != (full ? 0 : 5),
                    $"Gohma full={full} first gel {first}, hold {hold}, children {actor.Children}.");
                if (parentSlot != 15) continue;
                FailIf(shadowVariants.Count != 4, "Expected airborne shadows for all four Gohma gel variants.");
                if (obstacle != 0)
                {
                    // stage a wall to the right or a hole below the first gel's diagonal hop.
                    bool wall = obstacle == 0x0f;
                    byte tile = wall ? (byte)0x58 : (byte)0x67;
                    s.Room.SetPackedTileCollision(tile, (byte)obstacle);
                    rom[0xce00 + tile] = (byte)obstacle;
                    int bounce = 0;
                    app.Step(40, Vector2.Zero, batched: batched, afterUpdate: () =>
                    {
                        tick++;
                        int x = rom.Word(enemies + 12), y = rom.Word(enemies + 10);
                        int angle = rom[enemies + 9];
                        rom.AdvanceEnemies(startFrame + tick);
                        string label = $"Gohma hop collision ${obstacle:x2} batch={batched} update {tick}";
                        CompareGel(0, label);
                        if (rom[enemies + 9] == angle) return;
                        int dx = rom.Word(enemies + 12) - x, dy = rom.Word(enemies + 10) - y;
                        FailIf(bounce != 0 || (wall ? dx >= 0 || dy <= 0 : dx <= 0 || dy >= 0),
                            $"{label} expected one single-axis bounce, got delta ({dx}, {dy}).");
                        bounce = tick;
                    });
                    FailIf(bounce == 0 || bounce == tick, $"Gohma collision ${obstacle:x2} must cover a bounce and its next update.");
                    s.Room.SetPackedTileCollision(tile, null);
                    continue;
                }
                // follow the first hopper through its landing, rest and next takeoff.
                app.Step(110, Vector2.Zero, batched: batched, afterUpdate: () =>
                {
                    tick++;
                    rom.AdvanceEnemies(startFrame + tick);
                    CompareGel(0, $"Gohma hop batch={batched} update {tick}");
                });
                FailIf(!resumed, "Gohma's first gel must cast a shadow again after resting.");
            }
        });
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsGohmaGelHitRom()
    {
        WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
        {
            var s = root._seasonsGameplay!; var world = s.Entities;
            const int slot = 0xd080, item = 0xd600, part = 0xd0c0;
            foreach (int variant in new[] { 0, 1, 2, 3 })
            {
                s.DebugTravel(4, 0x5f);
                world.Clear(); s.Link.WarpTo(new(120, 144));
                // A clean child slot in the actual Gohma arena is enough to
                // exercise the native item collision and following dispatches.
                var parent = new GohmaCharacter(new(120.5f, 64.25f), world, s.Room,
                    new DancingDragonData(s.Rooms.AssetRoot));
                parent.OnClawDestroyed(); parent.Children = 1;
                var child = new GohmaGelCharacter(parent, world, s.Room, variant);
                var adapter = new GohmaGelRoomEntity(child, variant, world);
                world.EnemySlots.Bind(adapter, 0); world.AddEntity(adapter);
                var native = SharedNativeEnemyReference(s.Rooms, s.Link, SeasonsEnemyId.GohmaGel);
                native.LoadDungeon(4); native[0xcd00] = 1;
                native[slot] = 1; native[slot + 1] = SeasonsEnemyId.GohmaGel; native[slot + 2] = (byte)variant;
                native.Word(slot + 10, 64 * 256); native.Word(slot + 12, 120 * 256);
                native.Word(slot + 0x16, 0xd580); native[0xd5b2] = 1;
                var rng = world.Random.CaptureState(); native[0xff94] = rng.Rng1; native[0xff95] = rng.Rng2;
                var app = new ApplicationValidationFixture(root);
                app.Step(1, Vector2.Zero, batched: batched); native.AdvanceEnemies(world.FrameCounter);
                var center = child.Position;
                native[item] = 3; native[item + 1] = ItemId.Sword;
                native[item + 0x24] = 0x80 | ItemCollisionType.L1Sword;
                native[item + 0x26] = native[item + 0x27] = 6; native[item + 0x28] = 0xfe;
                native.Word(item + 10, (int)(center.Y * 256)); native.Word(item + 12, (int)(center.X * 256));
                native.CheckEnemyAndPartCollisions();
                SwordContactFlags contact = SwordContactFlags.None;
                world.ApplySwordHit(new Rect2(center - Vector2.One * 6, Vector2.One * 12), center, 2,
                    EnemyKnockbackStrength.Low, itemZ: 0, deferredContact: flags => contact |= flags);
                FailIf(child.Health != 2 || child.NativeHitPending || contact != SwordContactFlags.None,
                    $"Gohma Gel ${variant:x2}: a sword request must not execute before the post-object collision pass.");
                world.ResolvePostObjectCollisions(s.Link);
                FailIf(child.Health != native[slot + 0x29] || child.Health != 0 || !child.NativeHitPending ||
                    (native[slot + 0x2a] & 0x80) == 0 || child.InvincibilityCounter != native[slot + 0x2b] ||
                    child.KnockbackCounter != native[slot + 0x2d] || (byte)contact != native[item + 0x2a] ||
                    world.Entities<EnemyDeathPuffEffect>().Count != 0,
                    $"Gohma Gel ${variant:x2}: collision must publish zero HP, JUST_HIT and no immediate retirement.");
                native[item] = native[item + 0x24] = 0;
                app.Step(1, Vector2.Zero, batched: batched); native.AdvanceEnemies(world.FrameCounter); native.AdvanceParts();
                FailIf(world.EnemySlots.At(0)?.Node != child || native[slot] == 0 || child.NativeHitPending ||
                    child.Position != new Vector2(native.Word(slot + 12), native.Word(slot + 10)) / 256 ||
                    child.ZFixed != unchecked((short)native.Word(slot + 14)),
                    $"Gohma Gel ${variant:x2}: lethal JUST_HIT must still execute the native airborne visit.");
                app.Step(1, Vector2.Zero, batched: batched); native.AdvanceEnemies(world.FrameCounter); native.AdvanceParts();
                FailIf(world.EnemySlots.IsReserved(0) || native[slot] != 0 || parent.Children != native[0xd5b2] ||
                    world.PartSlots.Resolve(0)?.Node is not EnemyDeathPuffEffect puff || native[part + 1] != 2 ||
                    puff.Position != new Vector2(native[part + 13], native[part + 11]) || puff.ZHigh != (sbyte)native[part + 15],
                    $"Gohma Gel ${variant:x2}: death must retire and allocate the source death puff on the following visit.");
                parent.Free();
            }
        });
    }

}
