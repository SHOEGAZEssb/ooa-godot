namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsGreenJoyRingRom()
    {
        WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
        {
            const int group = 5, cave = 0xbb, parent = 0xd340, ring = 0xd440, button = 0xd0c0;
            var s = root._seasonsGameplay!;
            var world = s.Entities;
            var app = new ApplicationValidationFixture(root);
            s.Inventory.EquipA(0);
            s.Inventory.EquipB(0);
            BraceletRom Enter(int room, Vector2 start)
            {
                s.LoadRoom(room, 0, group: group);
                s.Link.WarpTo(start);
                s.Link.Face(Vector2I.Up);
                s.Transitions.ResetCamera();
                var native = new BraceletRom(s.Room, start, ObjectDirection.Up, 0xff, game: OracleGame.Seasons);
                native.LoadSave(s.Save);
                native.InitializeWalkingAnimation();
                native[0xcc2d] = group;
                native[0xcd00] = 1;
                native[0xcd0a] = 15;
                native[0xcd0b] = 11;
                native.SetResidentObjectGraphics(1, 0x57);
                native.SetResidentObjectGraphics(2, 0x5d);
                native.GeneratePlacementBuffer();
                native.ParseObjectAddress(room == cave ? 0x6d3e : 0x6cf5);
                // isolate the puzzle after both room streams have allocated the random Keese.
                foreach (var slot in world.EnemySlots.OccupiedSlots().ToArray())
                {
                    FailIf(slot.Entity.PresentationNode is not KeeseCharacter, "Unexpected cave enemy.");
                    world.RetireEntity(slot.Entity);
                }
                for (int slot = 0; slot < 16; slot++) native[0xd080 + slot * 256] = 0;
                return native;
            }

            var rom = Enter(0x0e, new(40, 72));
            int tick = 0;
            void CheckPlatform(int slot, int script)
            {
                int address = 0xd040 + slot * 256;
                var actor = (MovingPlatformRoomEntity)world.InteractionSlots.Resolve(slot)!;
                Vector2 xy = new(rom.Word(address + 12) / 256f, rom.Word(address + 10) / 256f);
                var captured = TasObjectSlots.Capture(s.Engine!, s.Link, true).Slots["interaction"][slot];
                FailIf(!captured.fields.TryGetValue("related_obj2", out object? cursor) ||
                    Convert.ToInt32(cursor) != rom.Word(address + 0x18), "Actual Seasons platform script cursor differs.");
                FailIf(rom[address + 1] != 0x79 || actor.PrecisePosition != xy || actor.Counter != rom[address + 6] ||
                    actor.Angle != rom[address + 9] || actor.Moving != (rom[address + 5] != 0) ||
                    actor.CollisionRadii != new Vector2(rom[address + 0x27], rom[address + 0x26]) ||
                    script + actor.Command * 2 != rom.Word(address + 0x18) ||
                    actor.LinkRiding != (rom.ReadNativeByte(0xccb0) == 0xd0 + slot),
                    $"$5:${s.RoomId:x2} platform {slot} update {tick} at {actor.PrecisePosition}/{xy}, " +
                    $"counter {actor.Counter}/{rom[address + 6]}, PC ${rom.Word(address + 0x18):x4}, rider {actor.LinkRiding}/{rom.ReadNativeByte(0xccb0)}, mask {s.DisabledObjects}.");
            }
            app.Step(150, Vector2.Zero, batched: batched, afterUpdate: () =>
            {
                rom.UpdateLinkItems(++tick, 0, interactions: true);
                CheckPlatform(2, 0x48ed);
                CheckPlatform(3, 0x48f7);
                CheckPlatform(4, 0x48ed);
            });

            var sounds = s.Sound.AttachPlayRequestAudit();
            void Reset(Vector2 start)
            {
                rom = Enter(cave, start);
                sounds.Clear();
                tick = 0;
                FailIf(world.PartSlots.Resolve(0) is not GroundButtonRoomEntity || rom[button + 1] != 9 ||
                    !world.PartSlots.NativeEnabledKnown(0) || s.Memory.ReadWramByte(button) != rom[button] ||
                    world.InteractionSlots.Resolve(3) is not SeasonsTriggeredRingRoomEntity || rom[parent + 1] != 0x6b,
                    "$5:bb did not allocate the button and ring producer in source order.");
            }
            const int up = 0x40, left = 0x20, right = 0x10;
            void Step(int count, int keys = 0) => app.Step(count,
                keys switch { up => Vector2.Up, left => Vector2.Left, right => Vector2.Right, _ => Vector2.Zero },
                batched: batched, afterUpdate: () =>
                {
                    rom.UpdateLinkItems(++tick, keys, interactions: true, parts: true, beforeInteractions: () =>
                    {
                        rom[0xffa8] = (byte)Math.Clamp(rom[0xd00b] - 64, 0, 48);
                        rom[0xffaa] = (byte)Math.Clamp(rom[0xd00d] - 80, 0, 80);
                    });
                    CheckPlatform(2, 0x48d3);
                    string at = $"$5:bb batch={batched} update {tick}";
                    var link = new Vector2(rom.Word(0xd00c) / 256f, rom.Word(0xd00a) / 256f);
                    FailIf(s.Link.PrecisePosition != link || (world.PartSlots.Resolve(0) != null) != (rom[button] != 0) ||
                        world.PartSlots.NativeEnabledKnown(0) != (rom[button] != 0) ||
                        s.Memory.ReadWramByte(button) != rom[button] ||
                        (world.InteractionSlots.Resolve(3) is SeasonsTriggeredRingRoomEntity) != (rom[parent] != 0) ||
                        s.Room.GetUnderlyingMetatile(new(104, 72)) != rom.Underlying(0x46) ||
                        s.Room.GetPackedStorageMetatile(0x46) != rom[0xcf46] || world.ActiveTriggers != rom.ReadNativeByte(0xccba),
                        $"{at} Link {s.Link.PrecisePosition}/{link}, button {rom[button]}, tile {s.Room.GetPackedStorageMetatile(0x46)}/{rom[0xcf46]}, " +
                        $"triggers {world.ActiveTriggers}/{rom.ReadNativeByte(0xccba)}, producer {rom[parent]}.");
                    var pickup = world.Entities<GroundTreasurePickup>().SingleOrDefault();
                    FailIf((pickup != null) != (rom[ring] != 0 && rom[ring + 1] == 0x60) ||
                        pickup != null && (world.InteractionSlot(pickup) != 4 || pickup.Record.InventoryParameter != 0x27 ||
                            rom[ring + 0x30] != 0x2d || rom[ring + 0x34] != 0x67 || s.Memory.ReadWramByte(ring + 0x38) != rom[ring + 0x38] ||
                            pickup.State == PickupState.Spawning && (pickup.SpawnSubstate != rom[ring + 5] ||
                                pickup.SpeedZ != (short)rom.Word(ring + 0x14) ||
                                pickup.SpawnSubstate == 1 && pickup.SpawnCounter != rom[ring + 6]) ||
                            (int)pickup.State != rom[ring + 4] || pickup.Visible != ((rom[ring + 0x1a] & 128) != 0) ||
                            pickup.Visible && pickup.ZIndex != ObjectDrawPriority.FromVisible(rom[ring + 0x1a]) ||
                            pickup.Position != new Vector2(rom[ring + 13], rom[ring + 11]) ||
                            pickup.ZFixed != (short)rom.Word(ring + 14)),
                        $"{at} ring {pickup?.State}/{rom[ring + 4]} at {pickup?.Position}/({rom[ring + 13]},{rom[ring + 11]}), " +
                        $"Z {pickup?.ZFixed}/{(short)rom.Word(ring + 14)}, parameter ${rom[ring + 0x34]:x2}.");
                    static bool Cue(int id) => id is SoundId.SndSplash or SoundId.SndSolvePuzzle or SoundId.SndGetItem or SoundId.SndDropEssence;
                    FailIf(s.Save.GetRoomFlags(group, cave) != rom[0xcabb] || s.Dialogue.IsOpen != (rom[0xcba0] != 0) ||
                        s.Inventory.UnappraisedRingAt(0) != rom[0xc5c0] ||
                        s.DisabledObjects != rom[0xcc8a] || !sounds.Requests.Where(Cue).SequenceEqual(rom.Sounds.Where(Cue)),
                        $"{at} flags {s.Save.GetRoomFlags(group, cave)}/{rom[0xcabb]}, text {s.Dialogue.IsOpen}/{rom[0xcba0]}, " +
                        $"mask {s.DisabledObjects}/{rom[0xcc8a]}, cues [{string.Join(',',sounds.Requests)}]/[{string.Join(',',rom.Sounds)}].");
                });

            // reserve all remaining interactions while Link presses the one-shot button.
            Reset(new(104, 88));
            var fillers = new List<IRoomEntity>();
            for (int slot = 4; slot < 16; slot++)
            {
                fillers.Add(world.AddEntity(new NativeCategoryProbe(NativeObjectPool.Interaction)));
                rom[0xd040 + slot * 256] = rom[0xd044 + slot * 256] = 1;
            }
            s.Memory.SetField("wDisabledObjects", 2);
            rom[0xcc8a] = 2;
            Step(16, up);
            Step(3);
            FailIf(world.ActiveTriggers != 1 || rom[parent] == 0 || world.Entities<GroundTreasurePickup>().Any(),
                "$6b:$0d must wait for a free child slot after PART $09 retires.");
            for (int i = 0; i < fillers.Count; i++)
            {
                world.RetireEntity(fillers[i]);
                rom[ring + i * 256] = rom[ring + 4 + i * 256] = 0;
            }
            s.Memory.SetField("wDisabledObjects", 0);
            rom[0xcc8a] = 0;
            Step(1);
            FailIf(rom[parent] != 0 || rom[ring + 4] != 1, "The released slot must initialize the ring on the retry update.");

            // board from the entrance, then step off during the northbound leg.
            Reset(new(120, 148));
            Step(20, up);
            Step(90);
            FailIf(!world.PlayerRidingObject || s.Link.Position.X >= 120, $"$5:bb did not carry Link west at {s.Link.Position}.");
            var platform = (MovingPlatformRoomEntity)world.InteractionSlots.Resolve(2)!;
            var sheet = LoadSeasonsNpcGraphics(0x79, 5);
            CompareSeasonsInteractionPixels(rom, sheet.Graphics, platform.CurrentTexture, platform.CurrentDrawOffset,
                0xd240, "$5:bb moving platform", sheet.TileBase);
            Step(40, right);
            Step(14, up);
            FailIf(world.ActiveTriggers != 1, $"$5:bb missed button at {s.Link.Position}, platform {platform.Position}.");
            Step(323);
            var reward = world.Entities<GroundTreasurePickup>().Single();
            FailIf(reward.State != PickupState.Waiting || world.ActiveTriggers != 1, "The ring must land on the east ledge.");
            var (graphics, tileBase) = LoadSeasonsNpcGraphics(0x60, 0x0e);
            CompareSeasonsInteractionPixels(rom, graphics, SomariaPrivate<Texture2D>(reward, "_texture"),
                SomariaPrivate<Vector2>(reward, "_textureOffset"), ring, "$5:bb Green Joy Ring", tileBase);
            // reboard on the next circuit and leave on the southbound leg.
            Step(40, left);
            FailIf(!world.PlayerRidingObject, $"$5:bb missed return ride at {s.Link.Position}, platform {platform.Position}.");
            Step(110);
            Step(32, left);
            Step(3);
            FailIf(!s.Save.HasRoomFlag(group, cave, 0x20) || !s.Link.IsHoldingItemOneHand ||
                s.Inventory.UnappraisedRingAt(0) != 0x67 || rom[0xc5c0] != 0x67 ||
                s.Dialogue.SourceTextId != 0x54 || rom.Word(0xcba2) != 0x454,
                $"$5:bb Link {s.Link.Position}, platform {platform.Position}, Green Joy Ring ${s.Inventory.UnappraisedRingAt(0):x2}/${rom[0xc5c0]:x2}, text ${s.Dialogue.SourceTextId:x4}/${rom.Word(0xcba2):x4}.");
            s.Dialogue.Close();
            rom[0xcba0] = 0;
            Step(5);
            FailIf(s.Link.IsHoldingItemOneHand || s.DisabledObjects != 0 || world.Entities<GroundTreasurePickup>().Any(),
                "$5:bb did not release Link and retire the ring.");
            Reset(new(104, 88));
            Step(16, up);
            Step(2);
            FailIf(world.ActiveTriggers != 1 || world.Entities<GroundTreasurePickup>().Any() || rom[parent] != 0,
                "The button must still work without another ring after re-entry.");
        });
    }
}
