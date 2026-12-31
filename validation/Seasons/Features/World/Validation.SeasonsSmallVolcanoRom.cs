namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsSmallVolcanoRom()
    {
        var graphics = new LinkCollisionRom(game: OracleGame.Seasons);
        graphics.Call(0x0602, bank: 0, accumulator: 0x83);
        graphics.Call(0x04e7, bank: 0, accumulator: 0x0f);
        WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
        {
            var s = root._seasonsGameplay!;
            var entities = s.Entities;
            var app = new ApplicationValidationFixture(root);
            bool firstVisit = true;
            foreach (var (room, stream) in new[] { (0x42, 0x6f46), (0x07, 0x6e97), (0x10, 0x6eac),
                (0x30, 0x6f17), (0x31, 0x6f1d), (0x34, 0x6f27), (0x57, 0x6faf), (0x6a, 0x6fe8), (0x42, 0x6f46) })
            {
                string context = $"Seasons $1:${room:x2} INTERAC $51 batch={batched}";
                s.DebugTravel(1, room);
                var volcano = entities.EntityAdapters<VolcanoEruptionRoomEntity>().Single();
                var rom = new BraceletRom(s.Room, s.Link.Position, 2, s.Inventory.ActiveRing, game: OracleGame.Seasons);
                rom.LoadSave(s.Save);
                rom.SetNativeByte(0xcc49, 1);
                rom.SetNativeByte(0xcc4a, 1);
                rom.ParseObjectAddress(stream);
                int at = 0xd040 + entities.InteractionSlot(volcano.Node) * 256;
                FailIf(rom[at + 1] != 0x51 || rom[at + 2] != (int)volcano.Kind ||
                    volcano.Node.Position != new Vector2(rom[at + 13], rom[at + 11]) ||
                    volcano.State != 0 || entities.ScreenIsShaking || entities.Entities<VolcanoRock>().Count != 0,
                    $"{context} expected fresh native placement in ${at:x4}.");
                if (room == 0x42 && firstVisit)
                {
                    // keep the Subrosian and both $6b actors present through the first launch.
                    firstVisit = false;
                    app.Step(2, Vector2.Right, batched: batched);
                    FailIf(entities.HorizontalScreenShakeCounter != 14, $"{context} first shake did not start on update 2.");
                    app.Step(55, Vector2.Zero, batched: batched);
                    FailIf(!entities.Entities<VolcanoRock>().Any(rock => rock.Kind == VolcanoRockKind.Bouncing),
                        $"{context} missing PART $11:$00 with the full room active.");
                    continue;
                }
                if (room is not (0x42 or 0x34 or 0x30)) continue;

                // isolate the eruption after both room streams have allocated their physical slots.
                foreach (var other in entities.EntityAdapters<IRoomEntity>().Where(e => e != volcano).ToArray())
                    entities.RetireEntity(other);
                for (int slot = 2; slot < 16; slot++)
                {
                    int address = 0xd040 + slot * 256;
                    if (address != at) rom[address] = 0;
                }
                s.Link.BeginCutsceneControl();
                entities.DisableLinkCollisionsAndMenu();
                var seed = entities.Random.CaptureState();
                rom[0xff94] = seed.Rng1;
                rom[0xff95] = seed.Rng2;
                bool full = room == 0x30;
                if (full)
                    for (int i = 0; i < 16; i++)
                    {
                        entities.AddEntity(new NativeCategoryProbe(NativeObjectPool.Part));
                        rom[0xd0c0 + i * 256] = 1;
                    }
                int frame = s.Save.ReadField("wPlaytimeCounter"), tick = 0, launches = 0;
                var cues = new List<int>();
                entities.SoundRequested += cues.Add;
                int deletion = room == 0x34 ? 467 : 452;
                void Compare()
                {
                    tick++;
                    rom[0xcc00] = (byte)(frame + tick);
                    if (!full) rom.AdvanceParts();
                    rom.AdvanceInteractions(frame + tick);
                    rom.AdvanceScreenShake();
                    string label = $"{context} update {tick} frame {entities.FrameCounter}/{rom[0xcc00]}";
                    bool done = rom[at] == 0;
                    if (!done)
                    {
                        var eruption = TasObjectSlots.Capture(root._gameplaySession!, s.Link, true).Slots["interaction"][(at >> 8) & 15];
                        foreach (var (field, offset) in new (string, int)[] { ("enabled",0), ("id",1), ("subid",2), ("state",4), ("counter1",6) })
                            FailIf(!eruption.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != rom[at + offset],
                                $"{label}: actual volcano controller {field} differs.");
                    }
                    FailIf(done != (tick >= deletion) || done != volcano.Finished ||
                        !done && (volcano.State != rom[at + 4] || volcano.Counter != rom[at + 6]) ||
                        entities.ScreenShakeCounter != rom[0xcd18] || entities.HorizontalScreenShakeCounter != rom[0xcd19],
                        $"{label} finished {volcano.Finished}/{done}, counter {volcano.Counter}/{rom[at + 6]}, shake " +
                        $"{entities.ScreenShakeCounter},{entities.HorizontalScreenShakeCounter}/{rom[0xcd18]},{rom[0xcd19]}.");
                    var rng = entities.Random.CaptureState();
                    FailIf(rng.Rng1 != rom[0xff94] || rng.Rng2 != rom[0xff95] || rng.Calls - seed.Calls != rom.RandomCalls ||
                        !cues.Where(id => id == 0xb3).SequenceEqual(rom.Sounds.Where(id => id == 0xb3)),
                        $"{label} RNG {rng.Calls - seed.Calls}/{rom.RandomCalls}, cues {string.Join(',', cues)}/{string.Join(',', rom.Sounds)}.");
                    var rocks = entities.Entities<VolcanoRock>();
                    FailIf(rocks.Count != Enumerable.Range(0, 16).Count(i => rom[0xd0c1 + i * 256] == 0x11),
                        $"{label} PART $11 count {rocks.Count} differs.");
                    foreach (var rock in rocks)
                    {
                        int part = 0xd0c0 + rock.PartSlot * 256;
                        var slot = TasObjectSlots.Capture(root._gameplaySession!, s.Link, true).Slots["part"][rock.PartSlot];
                        foreach (var (field, offset) in new (string, int)[] { ("enabled",0), ("id",1), ("subid",2), ("state",4) })
                            FailIf(!slot.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != rom[part + offset],
                                $"{label}: actual allocated volcano rock {field} differs.");
                        if (rock.State != 0)
                            FailIf(Convert.ToInt32(slot.fields["z_fixed"]) != (short)rom.Word(part + 0x0e) ||
                                Convert.ToInt32(slot.fields["speed_z"]) != (short)rom.Word(part + 0x14),
                                $"{label}: actual volcano rock fixed motion differs.");
                        if (rock.State != 0 && rock.Visible)
                            foreach (var (field,offset) in new (string,int)[] { ("visible_flags",0x1a),("oam_flags",0x1c) })
                                FailIf(!slot.fields.TryGetValue(field,out var draw) || Convert.ToInt32(draw)!=rom[part+offset],
                                    $"{label}: actual rock {field} {draw}/{rom[part+offset]}.");
                        var xy = new Vector2(rom.Word(part + 12) / 256f, rom.Word(part + 10) / 256f);
                        FailIf(rom[part + 1] != 0x11 || rom[part + 2] != (int)rock.Kind || rock.State != rom[part + 4] ||
                            rock.Position != xy || rock.Angle != rom[part + 9] || rock.Speed != rom[part + 16] ||
                            rock.Z != (sbyte)rom[part + 15] || rock.SpeedZ != (short)rom.Word(part + 20) ||
                            rock.Visible != ((rom[part + 26] & 0x80) != 0),
                            $"{label} PART ${part:x4} state {rock.State}/{rom[part + 4]}, XY {rock.Position}/{xy}, " +
                            $"Z {rock.Z}/{(sbyte)rom[part + 15]}, speed {rock.Speed}/{rom[part + 16]}, angle {rock.Angle}/{rom[part + 9]}.");
                        if (rock.State == 0) launches++;
                        else FailIf(rock.CollisionBounds.Size != new Vector2(rom[part + 0x27] * 2, rom[part + 0x26] * 2) ||
                            rock.DamageQuarters * -2 != (sbyte)rom[part + 0x28],
                            $"{label} PART ${part:x4} collision size {rock.CollisionBounds.Size}, damage {rock.DamageQuarters} quarters.");
                        if (rock.State == 1 && launches == 1 && rock.Z == 0)
                            CompareSeasonsInteractionPixels(rom, graphics, rock.CurrentTexture, new(-16, -16), part, label);
                    }
                }
                try { app.Step(deletion + 1, Vector2.Zero, batched: batched, afterUpdate: Compare); }
                finally { entities.SoundRequested -= cues.Add; entities.EnableLinkCollisionsAndMenu(); s.Link.EndCutsceneControl(); }
                FailIf((launches == 0) != full || entities.EntityAdapters<VolcanoEruptionRoomEntity>().Any() ||
                    entities.Entities<VolcanoRock>().Count != 0, $"{context} expected launches and cleanup after $ff.");
            }
        });
    }
}
