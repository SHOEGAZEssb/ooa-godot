namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsBananaTreeRom()
    {
        WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
        {
            const int room = 0x0f, parent = 0xd240, fruit = 0xd340, part = 0xd0c0;
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            var world = s.Entities;
            s.Inventory.GiveTreasure(TreasureId.Sword, 1);
            s.Inventory.EquipA(TreasureId.Sword);
            s.Inventory.EquipB(0);

            BraceletRom Enter(int season)
            {
                s.LoadRoom(room, season, group: 0);
                s.Link.WarpTo(new(112, 54));
                s.Link.Face(Vector2I.Up);
                var native = new BraceletRom(s.Room, new(112, 54), ObjectDirection.Up, 0xff, game: OracleGame.Seasons);
                native.LoadSave(s.Save);
                native.InitializeWalkingAnimation();
                native.SetResidentObjectGraphics(1, 0x65);
                native.SetNativeByte(0xcc49, 0);
                native.SetNativeByte(0xcc4c, room);
                native.SetNativeByte(0xcc4e, (byte)season);
                native[0xcd00] = 1;
                native.ParseObjectAddress(0x6947);
                FailIf(world.InteractionSlots.Resolve(2) is not SeasonsStaticTreasureRoomEntity ||
                    native[parent + 1] != 0x6b || native[parent + 2] != 0x21 ||
                    native[parent + 11] != 0x1c || native[parent + 13] != 0x70,
                    "Seasons $0:0f must allocate $6b:$21 at ($70,$1c) in slot $d2.");
                return native;
            }

            foreach (int season in new[] { 1, 2, 3 })
            {
                var other = Enter(season);
                app.Step(3, Vector2.Zero, batched: batched, afterUpdate: () =>
                {
                    other.AdvanceParts();
                    other.AdvanceInteractions(s.FrameCounter);
                    FailIf(other[parent] != 0 || other[fruit] != 0 || other[part] != 0 ||
                        world.EntityAdapters<SeasonsStaticTreasureRoomEntity>().Any() ||
                        world.EntityAdapters<GashaTreePart>().Any() || world.Entities<GroundTreasurePickup>().Any(),
                        $"Seasons $0:0f season {season} must retire $6b:$21 without either child.");
                });
            }

            foreach (bool fullInteractions in new[] { true, false })
            {
                var native = Enter(0);
                var fillers = new List<IRoomEntity>();
                while (fullInteractions ? world.InteractionSlotAvailable : world.PartSlotAvailable)
                {
                    var filler = new NativeCategoryProbe(fullInteractions ? NativeObjectPool.Interaction : NativeObjectPool.Part);
                    fillers.Add(world.AddEntity(filler));
                    int slot = fullInteractions ? world.InteractionSlots.RequireIndex(filler) : world.PartSlots.RequireIndex(filler);
                    int address = (fullInteractions ? 0xd040 : 0xd0c0) + slot * 256;
                    native[address] = 1;
                    native[address + 4] = 1;
                }
                // freeze the staged reservations and release them after the producer's only visit.
                s.Memory.SetField("wDisabledObjects", 0x0a);
                native.SetNativeByte(0xcca4, 0x0a);
                var writes = new List<(int, byte)>();
                void RecordWrite(int address, byte value) => writes.Add((address, value));
                world.NativeSoundAllocationAliasWritten += RecordWrite;
                app.Step(1, Vector2.Zero);
                world.NativeSoundAllocationAliasWritten -= RecordWrite;
                native.AdvanceParts();
                native.AdvanceInteractions(1);
                FailIf(native[parent] != 0 || world.InteractionSlots.Resolve(2) != null ||
                    fullInteractions && (!writes.SequenceEqual(new (int, byte)[] { (0xc040, 6), (0xc041, 6) }) ||
                        native[0xc040] != 6 || native[0xc041] != 6 || native.Word(part + 0x16) != 0xe040) ||
                    !fullInteractions && (writes.Count != 0 || native[fruit + 1] != 0x60 || native.Word(fruit + 0x10) != 0x0606 ||
                        s.Memory.ReadWramByte(fruit + 0x10) != 6 || s.Memory.ReadWramByte(fruit + 0x11) != 6),
                    $"$6b:$21 full interactions={fullInteractions} failed to preserve the two HL writes and parent retirement.");
                foreach (var filler in fillers)
                {
                    int slot = fullInteractions ? world.InteractionSlots.RequireIndex(filler) : world.PartSlots.RequireIndex(filler);
                    native[(fullInteractions ? 0xd040 : 0xd0c0) + slot * 256] = 0;
                    world.RetireEntity(filler);
                }
                s.Memory.SetField("wDisabledObjects", 0);
                native.SetNativeByte(0xcca4, 0);
                app.Step(2, Vector2.Zero, batched: batched, afterUpdate: () =>
                {
                    native.AdvanceParts();
                    native.AdvanceInteractions(s.FrameCounter);
                    FailIf((native[part] != 0) != fullInteractions || (native[fruit] != 0) == fullInteractions ||
                        world.Entities<GroundTreasurePickup>().Any() == fullInteractions ||
                        world.EntityAdapters<GashaTreePart>().SingleOrDefault()?.State != (fullInteractions ? native[part + 4] : null),
                        $"$6b:$21 full interactions={fullInteractions} retried a failed allocation or lost its other child.");
                });
            }

            var rom = Enter(0);
            FailIf(s.Collision.Collides(s.Link.Position), "Spring $0:0f needs a walkable sword approach south of the tree.");
            var sounds = s.Sound.AttachPlayRequestAudit();
            int tick = 0;
            void Step(int count, bool attack = false) => app.Step(count, Vector2.Zero,
                attack ? ["attack"] : [], attack ? ["attack"] : [], batched, () =>
                {
                    rom.UpdateLinkItems(++tick, attack ? 1 : 0, interactions: true, parts: true);
                    string at = $"$0:0f $6b:$21 batch={batched} update {tick}";
                    var pickup = world.Entities<GroundTreasurePickup>().SingleOrDefault();
                    var tree = world.PartSlots.Resolve(0) as GashaTreePart;
                    FailIf((byte)s.Link.PendingSwordContact != rom[0xd62a],
                        $"{at} sword contact ${(byte)s.Link.PendingSwordContact:x2}/${rom[0xd62a]:x2}.");
                    FailIf(rom[parent] != 0 || world.InteractionSlots.Resolve(2) is SeasonsStaticTreasureRoomEntity ||
                        (pickup != null) != (rom[fruit] != 0) || (tree != null) != (rom[part] != 0) ||
                        tree != null && (rom[part + 1] != 0x17 || rom.Word(part + 0x16) != fruit ||
                            tree.State != rom[part + 4] || tree.Substate != rom[part + 5]),
                        $"{at} child {pickup?.State}/{rom[fruit]}, PART $17 {tree?.State}.{tree?.Substate}/{rom[part + 4]}.{rom[part + 5]}, hit ${rom[part + 0x2a]:x2}.");
                    if (pickup != null)
                    {
                        FailIf(world.InteractionSlot(pickup) != 3 || rom[fruit + 1] != 0x60 || rom[fruit + 0x30] != 0x47 ||
                            pickup.Record.TreasureObject != "TREASURE_OBJECT_SPRING_BANANA_00" ||
                            pickup.Position != new Vector2(rom[fruit + 13], rom[fruit + 11]) ||
                            pickup.ZFixed >> 8 != (sbyte)rom[fruit + 15] || (int)pickup.State != rom[fruit + 4] ||
                            pickup.Visible != ((rom[fruit + 0x1a] & 0x80) != 0),
                            $"{at} banana {pickup.State} at {pickup.Position} Z{pickup.ZFixed >> 8}, ROM {rom[fruit + 4]} at ({rom[fruit + 13]}, {rom[fruit + 11]}) Z{(sbyte)rom[fruit + 15]}.");
                        if (tick == 1)
                        {
                            var (graphics, tileBase) = LoadSeasonsNpcGraphics(0x60, 0x54);
                            CompareSeasonsInteractionPixels(rom, graphics, SomariaPrivate<Texture2D>(pickup, "_texture"),
                                SomariaPrivate<Vector2>(pickup, "_textureOffset"), fruit, at, tileBase);
                        }
                    }
                    FailIf(s.Save.GetRoomFlags(0, room) != rom[0xc70f] ||
                        s.Save.HasTreasure(0x47) != ((rom.ReadNativeByte(0xc69a) & 0x80) != 0) ||
                        s.Dialogue.IsOpen != (rom[0xcba0] != 0) || s.DisabledObjects != rom.ReadNativeByte(0xcca4) ||
                        sounds.RequestsFor(SoundId.SndGetItem) != rom.Sounds.Count(id => id == SoundId.SndGetItem),
                        $"{at} flags {s.Save.GetRoomFlags(0, room)}/{rom[0xc70f]}, banana {s.Save.HasTreasure(0x47)}/{rom.ReadNativeByte(0xc69a)}, text {s.Dialogue.IsOpen}/{rom[0xcba0]}, disabled {s.DisabledObjects}/{rom.ReadNativeByte(0xcca4)}, cues [{string.Join(',',sounds.Requests)}]/[{string.Join(',',rom.Sounds)}].");
                });
            Step(3);
            Step(1, attack: true);
            Step(40);
            FailIf(!s.Save.HasTreasure(0x47) || !s.Save.HasRoomFlag(0, room, 0x20) ||
                !s.Link.IsHoldingItemTwoHands || s.Dialogue.SourceTextId != 0x66 || rom.Word(0xcba2) != 0x466,
                $"$0:0f did not grant the Spring Banana with TX_0066. Native part {rom[part + 4]}, Y {rom[fruit + 11]}, Link {s.Link.Position}.");
            s.Dialogue.Close();
            rom[0xcba0] = 0;
            Step(5);
            FailIf(s.Link.IsHoldingItemTwoHands || s.DisabledObjects != 0, "$0:0f did not release Link.");
            rom = Enter(0);
            sounds.Clear();
            Step(3);
            FailIf(world.Entities<GroundTreasurePickup>().Any(), "Collected $6b:$21 respawned on re-entry.");

            // retain the actual outgoing soil and rooster while crossing the mountain's north edge.
            s.Save.SetRoomFlag(0, room, 0x20, false);
            s.LoadRoom(0x1f, 0);
            s.Link.WarpTo(new(120, 6));
            s.Link.Face(Vector2I.Up);
            var scroll = new BraceletRom(s.Room, new(120, 6), 0, 0xff, game: OracleGame.Seasons);
            scroll.LoadSave(s.Save);
            scroll.SetResidentObjectGraphics(1, 0x4d);
            scroll.SetResidentObjectGraphics(2, 0x65);
            scroll.SetNativeByte(0xcc49, 0);
            scroll.SetNativeByte(0xcc4c, 0x1f);
            scroll.SetNativeByte(0xcc4e, 0);
            scroll[0xcd00] = 1;
            scroll.ParseObjectAddress(0x69e8);
            app.Step(2, Vector2.Zero, batched: batched, afterUpdate: () => scroll.AdvanceInteractions(s.FrameCounter));
            app.Step(1, Vector2.Up);
            scroll.AdvanceInteractions(s.FrameCounter);
            scroll.BeginScroll();
            scroll.CopyRoom(s.Room);
            scroll.SetNativeByte(0xcc4c, room);
            scroll.ParseObjectAddress(0x6947);
            FailIf(!s.Scrolling || s.RoomId != room || world.InteractionSlots.Resolve(4) is not SeasonsStaticTreasureRoomEntity ||
                scroll[0xd441] != 0x6b || world.Entities<GroundTreasurePickup>().Any(),
                "Seasons $1f -> $0f must reserve $d4 after the outgoing actors and defer $6b:$21.");
            int update = 0, last = s.Transitions.ScrollTotalFrames;
            app.StepLogicalUpdates(last + 1, Vector2.Zero, batched: batched, afterUpdate: () =>
            {
                scroll.AdvanceParts();
                scroll.AdvanceInteractions(++update);
                if (update == last) { scroll.FinishScroll(); scroll[0xcd00] = 1; }
                var pickup = world.Entities<GroundTreasurePickup>().Single();
                var tree = world.EntityAdapters<GashaTreePart>().Single();
                FailIf(world.InteractionSlot(pickup) != 5 || scroll[0xd541] != 0x60 ||
                    (int)pickup.State != scroll[0xd544] || !pickup.Visible || tree.State != scroll[part + 4] ||
                    scroll.Word(part + 0x16) != 0xd540 || (world.InteractionSlots.Resolve(3) != null) != (scroll[0xd340] != 0),
                    $"$1f -> $0f scroll {update}/{last} banana {pickup.State}/{scroll[0xd544]}, part {tree.State}/{scroll[part + 4]}.");
            });
            FailIf(s.Scrolling || scroll[0xd544] != 2, "Spring Banana must wait for collection on the first normal visit.");
        });
    }
}
