namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsHoronPortalBridgeRom()
    {
        const int group = 3, room = 0xab, switches = 0xcc32, flags = 0xc8ab;
        const byte solved = 0x40;
        byte[] positions = [0x47, 0x37, 0x27, 0x17, 0x14, 0x15, 0x16];
        foreach (bool batched in new[] { false, true })
        {
            var root = StartSeasonsAfterImpa(batched);
            try
            {
                var s = root._seasonsGameplay!;
                var app = new ApplicationValidationFixture(root);
                s.Inventory.GiveTreasure(TreasureId.Sword, 1);
                s.Inventory.EquipA(TreasureId.Sword);
                s.Inventory.EquipB(0);
                var slots = s.Entities.PartSlots;

                BraceletRom Enter()
                {
                    s.Save.SetRoomFlag(group, room, solved, false);
                    s.Memory.SetField("wSwitchState", 0x80);
                    s.LoadRoom(room, 0, group: group);
                    s.Link.WarpTo(PackedPosition(0x42));
                    s.Link.Face(Vector2I.Down);
                    var native = new BraceletRom(s.Room, s.Link.Position, ObjectDirection.Down,
                        s.Inventory.ActiveRing, game: OracleGame.Seasons);
                    native.LoadSave(s.Save);
                    native.InitializeWalkingAnimation();
                    native.SetNativeByte(0xcc49, group);
                    native.SetNativeByte(0xcc4c, room);
                    native.SetNativeByte(switches, 0x80);
                    native[0xcd00] = 1;
                    native.ParseObjectAddress(NativeObjectStreamDatabase.For(s.Rooms.AssetRoot).Root(group, room));
                    FailIf(s.Collision.Collides(s.Link.Position) || s.Memory.ReadField("wSwitchState") != 0x80 ||
                        slots.Resolve(0) is not DungeonSwitchRoomEntity { PackedPosition: 0x52, SwitchMask: 1 } ||
                        s.Entities.InteractionSlots.Resolve(3) is not SeasonsHoronPortalBridge ||
                        native[0xd341] != 0x6b || native[0xd342] != 0x17 || native[0xd0c1] != 5,
                        "Seasons $3:$ab expected walkable $42, PART $05:$01 at $52 and pending $6b:$17 after the portal.");
                    native.AdvanceParts();
                    native.AdvanceInteractions(s.FrameCounter);
                    app.Step(1, Vector2.Zero);
                    FailIf(s.Memory.ReadField("wSwitchState") != 0 || native.ReadNativeByte(switches) != 0 ||
                        native[0xd344] != 1 || s.Save.HasRoomFlag(group, room, solved),
                        "Seasons $6b:$17 must discard stale switch bits without spawning a bridge.");
                    return native;
                }

                var rom = Enter();
                var sounds = s.Sound.AttachPlayRequestAudit();
                rom.ClearSounds();
                int update = 0;
                static bool BridgeCue(int id) => id is 0x7e or 0x4d or 0x70;
                void Step(int count, bool attack = false) => app.Step(count, Vector2.Zero,
                    held: attack ? ["attack"] : [], pressed: attack ? ["attack"] : [], batched: batched, afterUpdate: () =>
                    {
                        rom.UpdateLinkItems(s.FrameCounter, attack ? 1 : 0, interactions: true, parts: true);
                        rom.AdvanceChangedTiles();
                        string at = $"Seasons $3:$ab $6b:$17 batch={batched} update {++update}";
                        FailIf(s.Memory.ReadField("wSwitchState") != rom.ReadNativeByte(switches) ||
                            s.Save.GetRoomFlags(group, room) != rom.ReadNativeByte(flags) ||
                            (s.Entities.InteractionSlots.Resolve(3) != null) != (rom[0xd340] != 0) ||
                            !sounds.Requests.Where(BridgeCue).SequenceEqual(rom.Sounds.Where(BridgeCue)),
                            $"{at}: switch {s.Memory.ReadField("wSwitchState")}/{rom.ReadNativeByte(switches)}, " +
                            $"flags ${s.Save.GetRoomFlags(group, room):x2}/${rom.ReadNativeByte(flags):x2}, cues [{string.Join(',',sounds.Requests)}]/[{string.Join(',',rom.Sounds)}].");
                        for (int slot = 1; slot <= 2; slot++)
                        {
                            int part = 0xd0c0 + slot * 256;
                            var bridge = slots.Resolve(slot) as BridgeSpawnerRoomEntity;
                            FailIf((bridge != null) != (rom[part] != 0 && rom[part + 1] == 0x0c) ||
                                bridge != null && (SomariaPrivate<int>(bridge, "_counter") != rom[part + 6] ||
                                    SomariaPrivate<int>(bridge, "_remaining") != rom[part + 7] ||
                                    SomariaPrivate<int>(bridge, "_position") != rom[part + 11]),
                                $"{at}: PART $0c slot {slot} differs from ROM at ${rom[part + 11]:x2}, remaining {rom[part + 7]}, wait {rom[part + 6]}.");
                        }
                        foreach (byte p in positions.Append((byte)0x52))
                        {
                            var point = PackedPosition(p);
                            FailIf(s.Room.GetMetatile(point) != rom[0xcf00 + p] ||
                                s.Room.GetTerrainInfo(point).Collision != rom[0xce00 + p] ||
                                s.Room.GetUnderlyingMetatile(point) != rom.Underlying(p),
                                $"{at}: ${p:x2} tile ${s.Room.GetMetatile(point):x2}/${rom[0xcf00+p]:x2}, collision {s.Room.GetTerrainInfo(point).Collision}/{rom[0xce00+p]}, underlying ${s.Room.GetUnderlyingMetatile(point):x2}/${rom.Underlying(p):x2}.");
                        }
                    });
                Step(2);
                Step(1, true);
                Step(80);
                FailIf(!s.Save.HasRoomFlag(group, room, solved) || sounds.Requests.Count(id => id == 0x70) != 14 ||
                    sounds.Requests.Count(id => id == 0x4d) != 1, "Seasons $6b:$17 sword contact must build all seven tiles once.");

                foreach (int free in new[] { 1, 0 })
                {
                    rom = Enter();
                    // Stage contention only for the interaction pass. A high bit
                    // also tests the whole-byte predicate independently of PART $05.
                    var reservations = new List<EnemyAiSlotReservation>();
                    try
                    {
                        for (int i = free + 1; i < ObjectSlotPool.Capacity; i++)
                        {
                            var reserved = new EnemyAiSlotReservation();
                            reservations.Add(reserved);
                            slots.Bind(reserved, i);
                            rom[0xd0c0 + i * 256] = 1;
                        }
                        rom.SetNativeByte(switches, 0x80);
                        s.Memory.SetField("wSwitchState", 0x80);
                        rom.ClearSounds();
                        s.Sound.ClearPlayRequestAudit();
                        rom.AdvanceInteractions(s.FrameCounter);
                        app.Step(1, Vector2.Zero);
                        FailIf(!s.Save.HasRoomFlag(group, room, solved) || (rom.ReadNativeByte(flags) & solved) == 0 ||
                            s.Entities.Entities<BridgeSpawnerRoomEntity>().Count != free || rom[0xd340] != 0 ||
                            s.Entities.InteractionSlots.Resolve(3) != null || !rom.Sounds.Contains(0x4d) ||
                            s.Sound.PlayRequestsFor(0x4d) != 1 || free == 1 && (rom[0xd1cb] != 0x47 ||
                                SomariaPrivate<int>(slots.Resolve(1)!, "_position") != 0x47),
                            $"Seasons $6b:$17 must commit before both PART attempts with {free} free slots.");
                    }
                    finally
                    {
                        foreach (var reserved in reservations) { slots.Release(reserved); reserved.Node.Free(); }
                    }
                    app.Step(1, Vector2.Zero);
                    FailIf(s.Entities.Entities<BridgeSpawnerRoomEntity>().Count != free, "$6b:$17 retried a lost bridge.");
                    s.LoadRoom(room, 0, group: group);
                    app.Step(1, Vector2.Zero);
                    FailIf(s.Memory.ReadField("wSwitchState") != 0 || s.Entities.InteractionSlots.Resolve(3) != null ||
                        s.Entities.Entities<BridgeSpawnerRoomEntity>().Count != 0 ||
                        positions.Any(p => s.Room.GetMetatile(PackedPosition(p)) != (p < 0x17 ? 0x6d : 0x6a)),
                        "Seasons $3:$ab re-entry must restore both solved paths and retire $6b:$17.");
                }
            }
            finally { root.Free(); }
        }
    }
}
