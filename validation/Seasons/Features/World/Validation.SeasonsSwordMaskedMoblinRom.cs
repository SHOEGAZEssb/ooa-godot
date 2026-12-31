namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsSwordMaskedMoblinRom()
    {
        const int moblin = 0x4a, sword = 0x1d, fixedRoom = 0xcc, randomRoom = 0x1c;
        const int body = 0xd080, part = 0xd0c0, stride = 0x100, weapon = 0xd600, link = 0xd000;
        const int rng1 = 0xff94, rng2 = 0xff95, count = 0xcc30, control = 0xcbca, scroll = 0xcd00;
        const int contact = 0x2a, recoil = 0x2d, active = 0x80, setup = 2, swingEnd = 18;
        const int frontDistance = 25, rearDistance = 16, winter = 3, spawn = 0x58;
        const int arrow = 0x1a, freezeParts = 8, disabledObjects = 0xcc8a, warpPosition = 0xf0;
        var graphics = new LinkCollisionRom(game: OracleGame.Seasons);
        graphics.Call(0x04e7, bank: 0, accumulator: 0x0f);
        // objectGfxHeaderTable[$75] loads spr_moblin_ghini. Normalize its tile base to zero.
        graphics.Call(0x064e, speed: 31, angle: 0xea, bank: 0, objectPage: 0x80,
            objectOffset: 0, dataAddress: 0x4b60, restoresBank: false);

        foreach (bool batched in BothRomHostSchedules)
        foreach (var (block, full) in new[] { (true, false), (false, false), (true, true) })
        {
            var root = StartSeasonsAfterImpa(batched);
            try
            {
                var s = root._seasonsGameplay!;
                var entities = s.Entities;
                var app = new ApplicationValidationFixture(root);
                s.Inventory.GiveTreasure(TreasureId.Sword, 1);
                s.Inventory.GiveTreasure(TreasureId.RodOfSeasons, 7);
                s.Inventory.EquipB(0);
                s.Sound.AttachPlayRequestAudit();

                // winter excludes the separate $24 group in $1c. Return to $cc with fresh slots.
                foreach (var (room, rod) in new[] { (fixedRoom, false), (randomRoom, false), (fixedRoom, true) })
                {
                    if (full && !rod) continue;
                    s.Inventory.EquipA(rod ? TreasureId.RodOfSeasons : TreasureId.Sword);
                    bool random = room == randomRoom;
                    int subId = random ? 0 : 1, season = random ? winter : 0;
                    s.LoadRoom(room, season, spawn: false);
                    s.Link.WarpTo(random ? new(72, 24) : new(spawn - (block ? frontDistance : rearDistance), spawn));
                    s.Link.Face(Vector2I.Right);
                    FailIf(s.Collision.Collides(s.Link.Position), $"$0:${room:x2} approach {s.Link.Position} is blocked.");
                    var seed = entities.Random.CaptureState() with { Rng1 = 0x37, Rng2 = 0x0d };
                    entities.Random.RestoreState(seed);
                    entities.LoadRoom(0, s.Room, EnemyPlacementContext.FromWarpDestination(warpPosition));
                    var rom = SharedNativeEnemyReference(s.Rooms, s.Link, moblin);
                    rom[rng1] = seed.Rng1;
                    rom[rng2] = seed.Rng2;
                    rom[0xcc32] = (byte)season;
                    rom[0xcc4a] = warpPosition;
                    rom.GeneratePlacementBuffer();
                    rom.ParseObjectAddress(NativeObjectStreamDatabase.For(s.Rooms.AssetRoot).Root(0, room));
                    string context = $"Seasons $0:${room:x2} $4a:${subId:x2} rod={rod} block={block} full={full} batch={batched}";
                    Vector2 Position(int at) => new(rom.Word(at + 12) / 256f, rom.Word(at + 10) / 256f);
                    var actor = entities.EnemySlots.Resolve(0)?.Node as SwordEnemyCharacter ??
                        throw new System.InvalidOperationException($"{context} expected a sword Masked Moblin in slot zero.");
                    FailIf(actor.Record.Id != moblin || actor.Record.SubId != subId ||
                        actor.Position != Position(body) || !random && actor.Position != new Vector2(spawn, spawn) ||
                        !actor.InitializationPending || entities.PartSlots.Resolve(0) != null ||
                        entities.RoomEnemyCount != 1 || rom.ReadNativeByte(count) != 1 ||
                        rom[body + 1] != moblin || rom[body + 2] != subId || rom[body + stride] != 0 ||
                        entities.Random.CaptureState().Calls - seed.Calls != rom.RandomCalls,
                        $"{context} expected pending Moblin at {Position(body)} with no sword, " +
                        $"got {actor.Position}, count {entities.RoomEnemyCount}/{rom.ReadNativeByte(count)}.");

                    // select the first wandering route, facing Link for a block or away for damage.
                    seed = entities.Random.CaptureState() with { Rng1 = (byte)(block ? 0x01 : 0x11), Rng2 = 0x12 };
                    entities.Random.RestoreState(seed);
                    rom[rng1] = seed.Rng1;
                    rom[rng2] = seed.Rng2;
                    rom[control] = 0;
                    rom[scroll] = 1;
                    rom[link + 8] = 1;
                    rom[link + 9] = 8;
                    rom.InitializeWalkingAnimation();
                    int calls = rom.RandomCalls, update = -setup, hit = 0;
                    if (random && block)
                    {
                        // state zero still initializes arrows under DISABLE_8. Release the full slots before retrying.
                        const int partSize = 0x40, arrowGraphics = 0x73;
                        rom.SetResidentObjectGraphics(3, arrowGraphics);
                        s.Memory.SetField("wDisabledObjects", freezeParts);
                        rom[disabledObjects] = freezeParts;
                        for (int slot = 0; slot < ObjectSlotPool.Capacity; slot++)
                        {
                            entities.Spawn<EnemyArrowProjectile>(new EnemyArrowSpawn(new(32, 96), 8));
                            int address = part + slot * stride;
                            rom[address] = 1;
                            rom[address + 1] = arrow;
                            rom[address + 9] = 8;
                            rom[address + 11] = 96;
                            rom[address + 13] = 32;
                        }
                        app.Step(1, Vector2.Zero, batched: batched);
                        rom.UpdateCombatFrame(entities.FrameCounter, 0);
                        FailIf(!actor.InitializationPending || actor.Visible || rom[body + 4] != 0 ||
                            entities.PartSlotAvailable || rom.RandomCalls - calls != 1 ||
                            entities.Random.CaptureState().Calls - seed.Calls != 1,
                            $"{context} full PART pool must leave state zero pending after one common RNG draw.");
                        foreach (var slot in entities.PartSlots.OccupiedSlots().ToArray())
                        {
                            entities.RetireEntity(slot.Entity);
                            for (int offset = 0; offset < partSize; offset++)
                                rom[part + slot.Index * stride + offset] = 0;
                        }
                        s.Memory.SetField("wDisabledObjects", 0);
                        rom[disabledObjects] = 0;
                    }

                    s.Sound.ClearPlayRequestAudit();
                    rom.ClearSounds();
                    void Compare()
                    {
                        update++;
                        rom.UpdateCombatFrame(entities.FrameCounter, update > 0 ? 1 : 0, interactions: rod);
                        string at = $"{context} A+{update}";
                        var rng = entities.Random.CaptureState();
                        var blade = entities.PartSlots.Resolve(0) as EnemySwordRoomEntity;
                        FailIf(rom[part] == 0 || rom[part + 1] != sword || blade == null ||
                            blade.Node.Position != Position(part) || blade.CollisionEnabled != ((rom[part + 0x24] & active) != 0) ||
                            blade.KnockbackCounter != rom[part + recoil],
                            $"{at} PART $1d position {blade?.Node.Position}/{Position(part)} or collision/recoil differs.");
                        CompareEnemySwordPayload(rom, entities, blade!, part, at);
                        CompareSwordEnemyPhysicalFields(s.Engine!, s.Link, 0, actor, address => rom[address], body);
                        FailIf((int)actor.State != rom[body + 4] || actor.Counter1 != rom[body + 6] ||
                            actor.Counter2 != rom[body + 7] || actor.Angle != rom[body + 9] ||
                            actor.Position != Position(body) || actor.Health != rom[body + 0x29] ||
                            actor.CollisionMode != rom[body + 0x25] || actor.SwordBlocking != (rom[body + 0x30] == 0) ||
                            actor.NativeHitPending != ((rom[body + contact] & active) != 0) ||
                            actor.KnockbackCounter != rom[body + recoil] || rng.Rng1 != rom[rng1] || rng.Rng2 != rom[rng2] ||
                            rng.Calls - seed.Calls != rom.RandomCalls - calls,
                            $"{at} state {actor.State}/{rom[body + 4]} XY {actor.Position}/{Position(body)} " +
                            $"mode {actor.CollisionMode:x2}/{rom[body + 0x25]:x2} HP {actor.Health}/{rom[body + 0x29]} " +
                            $"RNG draws {rng.Calls - seed.Calls}/{rom.RandomCalls - calls}.");
                        if (update <= 0)
                            CompareSeasonsInteractionPixels(rom, graphics, actor.CurrentAnimationTexture,
                                actor.Animation.CurrentOffset, body, at, tileBase: 0);
                        if (rod)
                        {
                            for (int offset = contact; offset <= recoil; offset++)
                                FailIf(s.Memory.ReadWramByte(weapon + offset) != rom[weapon + offset],
                                    $"{at} Rod byte ${offset:x2} {s.Memory.ReadWramByte(weapon + offset)}/{rom[weapon + offset]}.");
                            foreach (int cue in new[] { SoundId.SndBombLand, SoundId.SndClink })
                                FailIf(s.Sound.PlayRequestsFor(cue) != rom.Sounds.Count(id => id == cue),
                                    $"{at} sound ${cue:x2} {s.Sound.PlayRequestsFor(cue)}/{rom.Sounds.Count(id => id == cue)}.");
                        }
                        FailIf(!rod && (byte)s.Link.PendingSwordContact != rom[weapon + contact] ||
                            s.Link.KnockbackFrames != rom[link + recoil] || s.Link.PrecisePosition != Position(link) ||
                            (rod ? s.Link.IsUsingRodOfSeasons : s.Link.IsAttacking) != (rom[weapon] != 0),
                            $"{at} weapon contact, recoil {s.Link.KnockbackFrames}/{rom[link + recoil]}, " +
                            $"Link {s.Link.PrecisePosition}/{Position(link)} or swing lifetime differs.");
                        if (hit == 0 && rom[weapon + contact] != 0)
                        {
                            hit = update;
                            FailIf(rom[weapon + contact] != (block ? 4 : 1) ||
                                (rom[(block ? part : body) + contact] & active) == 0,
                                $"{at} unexpected sword contact ${rom[weapon + contact]:x2}.");
                        }
                        if (rod && block && update > 0)
                        {
                            const int rodRecoil = 11, bladeRecoil = 8;
                            CheckBlockedClink(entities, rom, full, update, hit, at);
                            if (update == hit)
                                FailIf(rom[weapon + recoil] != rodRecoil || rom[part + recoil] != bladeRecoil ||
                                    s.Link.KnockbackFrames != 0 || s.Sound.PlayRequestsFor(SoundId.SndBombLand) != 1,
                                    $"{at} missing Rod and blade bump on contact.");
                            if (hit > 0 && update == hit + 1)
                                FailIf(rom[weapon + recoil] != 0 || s.Link.KnockbackFrames != rodRecoil ||
                                    actor.KnockbackCounter != bladeRecoil || s.Sound.PlayRequestsFor(SoundId.SndClink) != (full ? 0 : 1),
                                    $"{at} incorrect recoil transfer or clink cue.");
                        }
                    }

                    app.Step(setup, Vector2.Zero, batched: batched, afterUpdate: Compare);
                    if (random) continue;
                    FailIf(actor.SwordBlocking != block, $"{context} failed to select the intended guard.");
                    if (full) FillClinkSlots(entities, address => rom[address], (address, value) => rom[address] = value);
                    app.Step(swingEnd + 1, Vector2.Zero, ["attack"], ["attack"], batched, Compare);
                    FailIf(full && (!entities.InteractionSlotAvailable || s.Sound.PlayRequestsFor(SoundId.SndClink) != 0),
                        $"{context} expected released interaction slots and no delayed clink.");
                    FailIf(hit <= 0 || actor.Health != (block || rod ? 3 : 1) ||
                        s.Link.IsAttacking || s.Link.IsUsingRodOfSeasons,
                        $"{context} contact update {hit}, HP {actor.Health} or swing lifetime differs.");
                }
            }
            finally { root.Free(); }
        }
    }
}
