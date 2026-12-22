namespace Oracles;

public sealed partial class ValidationRoot
{
    private void ValidateSeasonsGohmaGelsRom()
    {
        const int boss = 0x7b, gel = 0x46, enemies = 0xd080, stride = 0x100;
        WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            var entities = s.Entities;
            // a gel in a slot before the eye waits for the next enemy pass to initialize.
            foreach (var (parentSlot, full) in new[] { (0, false), (15, false), (0, true) })
            {
                int eye = enemies + parentSlot * stride;
                s.DebugTravel(4, 0x5f);
                s.Link.WarpTo(new(120, 136));
                entities.Clear();
                // stage the eye just after the claw dies, before state $0d selects an attack.
                const string fixture = "Gohma phase two";
                var source = new EnemyHandlerRegistry(s.Rooms.AssetRoot).ResolveHandler(boss, 0, fixture)
                    .CombatSource(0, 0, fixture) with { SubId = GohmaCharacter.Eye };
                var actor = new GohmaCharacter(new(120, 64), entities, s.Room, new DancingDragonData(s.Rooms.AssetRoot));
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
                rom[eye + 11] = 64;
                rom[eye + 13] = 120;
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
                var seed = entities.Random.CaptureState() with { Rng1 = 1, Rng2 = 1 };
                entities.Random.RestoreState(seed);
                rom[0xff94] = seed.Rng1;
                rom[0xff95] = seed.Rng2;
                var sound = s.Sound.AttachPlayRequestAudit();
                int tick = 0, first = 0, hold = 0;
                void Compare()
                {
                    tick++;
                    int parameter = rom[eye + 0x21];
                    rom.AdvanceEnemies(tick);
                    int children = rom[eye + 0x32];
                    if (children > 0 && first == 0) first = tick;
                    if (parameter == 1) hold++;
                    string label = $"Gohma slot {parentSlot} full={full} batch={batched} update {tick}";
                    FailIf(rom[eye + 5] != 2 || actor.AnimationParameter != rom[eye + 0x21] ||
                        actor.Animation.RemainingUpdates != rom[eye + 0x20] ||
                        actor.Counter != rom[eye + 6] || actor.Children != children,
                        $"{label} substate {rom[eye+5]}, parameter ${actor.AnimationParameter:x2}/${rom[eye+0x21]:x2}, " +
                        $"counter {actor.Counter}/{rom[eye+6]}, children {actor.Children}/{children}.");
                    for (int index = 0; index < children; index++)
                    {
                        int slot = index < parentSlot ? index : index + 1;
                        int at = enemies + slot * stride;
                        var child = entities.EnemySlots.At(slot)?.PresentationNode as GohmaGelCharacter;
                        Vector2 position = new(rom.Word(at + 12) / 256f, rom.Word(at + 10) / 256f);
                        FailIf(rom[at + 1] != gel || child?.Variant != rom[at + 2] ||
                            child.InitializationPending != (rom[at + 4] == 0) ||
                            rom[at + 4] <= 9 && (child.Position != position || child.ZHigh != (sbyte)rom[at + 15]),
                            $"{label} gel {slot} XY {child?.Position}/{position}, Z {child?.ZHigh}/{(sbyte)rom[at+15]}.");
                    }
                    var rng = entities.Random.CaptureState();
                    FailIf(rng.Calls - seed.Calls != rom.RandomCalls || rng.Rng1 != rom[0xff94] || rng.Rng2 != rom[0xff95],
                        $"{label} RNG draws {rng.Calls-seed.Calls}/{rom.RandomCalls}.");
                    const int cue = SoundId.SndGohmaSpawnGel;
                    FailIf(sound.RequestsFor(cue) != rom.Sounds.Count(value => value == cue), $"{label} spawn cue differs.");
                }
                app.Step(90, Vector2.Zero, batched: batched, afterUpdate: Compare);
                FailIf(hold != 45 || first != (full ? 0 : 44) || actor.Children != (full ? 0 : 5),
                    $"Gohma full={full} first gel {first}, hold {hold}, children {actor.Children}.");
            }
        });
    }
}
