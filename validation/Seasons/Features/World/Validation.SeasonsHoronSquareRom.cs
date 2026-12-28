using static Oracles.SeasonsInteractionId;

namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsHoronSquareRom()
    {
        foreach (bool batched in BothRomHostSchedules) ReplayHoronSquare(batched);
    }

    private void ReplayHoronSquare(bool batched)
    {
        const int group = 0, room = 0xe9, activeGroup = 0xcc49, activeRoom = 0xcc4c, linkedGame = 0xcc01;
        const int flags = 0xc700 + room, layout = 0xcf00, scrollMode = 0xcd00;
        const byte upper = 0x48, lower = 0x58, upperFlag = 1, lowerFlag = 2, cleared = 4;
        const int first = 2, objects = 0xd000, pageSize = 0x100, enabled = 0x40, id = 0x41, subId = 0x42;
        const int original = 0x43, state = 0x44, y = 0x4b, x = 0x4d, visible = 0x5a, visibleBit = 0x80;
        const int loadedText = 0x72, resting = 0x7b, textActive = 0xcba0, textIndex = 0xcba2, textOffset = 0x400;
        const int settle = 8, talkDistance = 11, scrolling = 8, linkX = 0xd00c, linkY = 0xd00a;
        const int direction = 0xd008, angle = 0xd009, sokraSpoken = 0x40, burnTimeout = 120;
        var root = StartSeasonsAfterImpa(batched);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            var slots = s.Entities.InteractionSlots;
            BraceletRom rom = null!;
            int update = 0;
            string scenario = "";
            s.Save.SetRoomFlag(group, room, upperFlag | lowerFlag, false);
            s.Save.SetRoomFlag(group, room, sokraSpoken);
            s.Inventory.GiveTreasure(TreasureId.SeedSatchel, 1);
            s.Inventory.GiveTreasure(TreasureId.EmberSeeds, 8);
            s.Inventory.SelectSatchelSeeds(0);
            s.Inventory.EquipA(TreasureId.SeedSatchel);
            s.Inventory.EquipB(0);
            void Enter(bool linked = false, bool seen = false, bool seed = false, bool kidnapped = false,
                bool finished = false, bool walkIn = false, bool isolated = false)
            {
                scenario = $"Seasons $0:$e9 linked={linked} seen={seen} seed={seed} kidnapped={kidnapped} finished={finished} batched={batched}";
                update = 0;
                s.Memory.SetField("wIsLinkedGame", (byte)(linked ? 1 : 0));
                s.Save.SetGlobalFlag(SeasonsGlobalFlag.ZeldaVillagersSeen, seen);
                s.Save.SetGlobalFlag(SeasonsGlobalFlag.GotMakuSeed, seed);
                s.Save.SetGlobalFlag(SeasonsGlobalFlag.ZeldaKidnappedSeen, kidnapped);
                s.Save.SetGlobalFlag(SeasonsGlobalFlag.FinishedGame, finished);
                if (walkIn)
                {
                    s.LoadRoom(room - 1, 0, spawn: false);
                    var edge = Enumerable.Range(1, 6).Select(row => new Vector2(154, row * 16 + 8))
                        .First(point => !s.Link.World.Collides(point) && s.Link.World.GetActiveTerrain(point).Terrain.Hazard == HazardType.None);
                    s.Link.WarpTo(edge);
                    s.Link.Face(Vector2I.Right);
                    app.Step(1, Vector2.Right);
                    FailIf(!s.Transitions.ScrollActive || s.Room.Id != room, $"Expected $0:$e8 -> $0:$e9 from {edge}.");
                }
                else
                {
                    s.LoadRoom(room, 0, group: group, spawn: !isolated);
                    s.Link.WarpTo(PackedPosition(0x66));
                    s.Link.Face(Vector2I.Up);
                }
                rom = new BraceletRom(s.Room, s.Link.Position, ObjectDirection.Up, s.Inventory.ActiveRing, game: OracleGame.Seasons);
                rom.LoadSave(s.Save);
                rom.InitializeWalkingAnimation();
                rom.SetNativeByte(activeGroup, group);
                rom.SetNativeByte(activeRoom, room);
                rom.SetNativeByte(linkedGame, s.Memory.ReadField("wIsLinkedGame"));
                rom.SetNativeByte(scrollMode, 1);
                var stream = NativeObjectStreamDatabase.For(s.Rooms.AssetRoot);
                if (isolated)
                {
                    var parent = stream.PlacementInstruction(group, room, null, ZeldaVillagersRoom, 0);
                    rom.ParseObjectAddress(parent.Address);
                    s.Entities.TryAllocateInteraction(() => new SeasonsZeldaVillagersRoom(s, new(), s.Room, parent));
                    return;
                }
                rom.ParseObjectAddress(stream.Root(group, room));
                FailIf(!s.Entities.EntityAdapters<SeasonsZeldaVillagersRoom>().Any() ||
                    s.Entities.EntityAdapters<SeasonsRemovableObject>().Count() != 2, $"{scenario} missing room objects.");
            }

            void Step(int count = 1, bool pressA = false, bool frozen = false)
            {
                string[] buttons = pressA ? ["attack"] : [];
                app.StepLogicalUpdates(count, Vector2.Zero, buttons, buttons, batched, () =>
                {
                    if (frozen)
                    {
                        rom.SetNativeByte(scrollMode, scrolling);
                        rom.AdvanceInteractions(s.FrameCounter);
                    }
                    else
                    {
                        rom.UpdateLinkItems(s.FrameCounter, pressA ? 1 : 0, interactions: true, parts: true);
                        rom.AdvanceChangedTiles();
                    }
                    string at = $"{scenario} update {++update}";
                    void Compare(string field, int actual, int expected) =>
                        FailIf(actual != expected, $"{at} {field} ${actual:x2}/ROM ${expected:x2}.");
                    Compare("flags", s.Save.GetRoomFlags(group, room), rom.ReadNativeByte(flags));
                    Compare("upper tile", s.Room.ReadNativeLayoutByte(upper, s.Memory), rom[layout + upper]);
                    Compare("lower tile", s.Room.ReadNativeLayoutByte(lower, s.Memory), rom[layout + lower]);
                    Compare("dialogue", s.Dialogue.IsOpen ? s.Dialogue.SourceTextId ?? -1 : 0,
                        rom.ReadNativeByte(textActive) != 0 ? rom.Word(textIndex) - textOffset : 0);
                    for (int slot = first; slot < ObjectSlotPool.Capacity; slot++)
                    {
                        int page = objects + pageSize * slot;
                        var entity = slots.Resolve(slot);
                        int nativeId = rom[page + enabled] != 0 ? rom[page + id] : 0;
                        bool watcher = nativeId == Miscellaneous1 && rom[page + subId] == SeasonsRemovableObject.SubId;
                        Compare($"slot {slot} watcher", entity is SeasonsRemovableObject ? 1 : 0, watcher ? 1 : 0);
                        if (watcher)
                        {
                            Compare("snapshot", s.Memory.ReadWramByte(page + original), rom[page + original]);
                            Compare("state", s.Memory.ReadWramByte(page + state), rom[page + state]);
                        }
                        FailIf(entity is SeasonsZeldaVillagersRoom || nativeId == ZeldaVillagersRoom, $"{at} retained $c4.");
                        var child = entity as SeasonsZeldaVillager;
                        Compare($"slot {slot} villager", child?.Npc.Record.Id ?? 0,
                            nativeId is Zelda or Impa or ZeldaVillagerBc or ZeldaVillagerBd or ZeldaVillagerBe ? nativeId : 0);
                        if (child == null) continue;
                        foreach (int offset in new[] { subId, state, y, x, resting })
                            Compare($"slot {slot} +${offset:x2}", child.ReadByte(offset), rom[page + offset]);
                        Compare($"slot {slot} visibility", child.Npc.Visible ? visibleBit : 0, rom[page + visible] & visibleBit);
                        Compare($"slot {slot} loaded text", child.Npc.TextId, rom.Word(page + loadedText));
                    }
                });
            }

            Enter(seen: true);
            Step(settle);
            byte upperTile = rom[layout + upper], lowerTile = rom[layout + lower];
            foreach (byte position in new[] { lower, upper })
            {
                var east = PackedPosition(position + 1);
                s.Link.WarpTo(east);
                s.Link.Face(Vector2I.Left);
                rom.Word(linkX, (int)east.X << 8);
                rom.Word(linkY, (int)east.Y << 8);
                rom[direction] = ObjectDirection.Left;
                rom[angle] = ObjectAngle.Left;
                Step(settle);
                Step(pressA: true);
                for (int i = 0; i < burnTimeout && rom[layout + position] != cleared; i++) Step();
                Step();
                FailIf(rom[layout + position] != cleared || !s.Save.HasRoomFlag(group, room, position == lower ? lowerFlag : upperFlag),
                    $"Seasons $0:$e9 Ember Seed at ${position:x2} left tile ${rom[layout + position]:x2}, flags ${rom[flags]:x2}.");
                Enter();
                rom[layout + upper] = upperTile;
                rom[layout + lower] = lowerTile;
                rom.ApplySeasonsSingleTileChanges();
                foreach (byte tile in new[] { upper, lower })
                    FailIf(s.Room.ReadNativeLayoutByte(tile, s.Memory) != rom[layout + tile],
                        $"$0:$e9 did not restore tile ${tile:x2} from room flags.");
                Step();
            }

            // Both watchers delete before $c4. Their slots can be reused by its children.
            Enter(linked: true, seen: true, seed: true);
            Step(settle);
            s.Save.SetRoomFlag(group, room, upperFlag | lowerFlag, false);
            Enter(linked: true);
            Step(settle);
            Enter(linked: true, seen: true, seed: true, kidnapped: true);
            Step(settle);
            Enter(linked: true, seen: true, finished: true);
            Step(settle);
            Enter(linked: true, seen: true, walkIn: true);
            Step(settle, frozen: true);
            FailIf(!s.Transitions.ScrollActive || s.Entities.EntityAdapters<SeasonsRemovableObject>().Any(o => !o.NativeInitializationPending),
                "Seasons $0:$e9 must defer the tile snapshots until arrival.");
            while (s.Transitions.ScrollActive && update < 160) Step(frozen: true);
            FailIf(s.Transitions.ScrollActive, "Seasons $0:$e9 scroll did not finish.");
            rom.SetNativeByte(scrollMode, 1);
            Step();

            // Run $c4 alone so no earlier story deletion can open an extra slot.
            foreach (int vacancies in new[] { 0, 2 })
            {
                Enter(linked: true, seen: true, isolated: true);
                var reserved = new List<EnemyAiSlotReservation>();
                try
                {
                    for (int slot = first + 1 + vacancies; slot < ObjectSlotPool.Capacity; slot++)
                    {
                        var occupant = new EnemyAiSlotReservation();
                        reserved.Add(occupant);
                        slots.Bind(occupant, slot);
                        int page = objects + pageSize * slot;
                        rom[page + enabled] = rom[page + state] = 1;
                    }
                    Step(frozen: true);
                }
                finally
                {
                    foreach (var occupant in reserved)
                    {
                        int page = objects + pageSize * slots.RequireIndex(occupant);
                        rom[page + enabled] = rom[page + state] = 0;
                        slots.Release(occupant);
                        occupant.Node.Free();
                    }
                }
                rom.SetNativeByte(scrollMode, 1);
                Step();
                FailIf(s.Entities.EntityAdapters<SeasonsZeldaVillager>().Count() != vacancies,
                    $"Seasons $c4 must stop after filling {vacancies} free slots.");
            }

            foreach (bool seed in new[] { false, true })
            {
                Enter(linked: true, seen: !seed, seed: seed);
                Step(settle);
                var villagers = s.Entities.EntityAdapters<SeasonsZeldaVillager>().ToArray();
                FailIf(villagers.Length != (seed ? 3 : 5), $"{scenario} unexpected group size {villagers.Length}.");
                foreach (var actor in villagers)
                {
                    int slot = objects + pageSize * slots.RequireIndex(actor) + enabled;
                    var (graphics, tileBase) = LoadSeasonsNpcGraphics(actor.Npc.Record.Id, actor.Npc.Record.SubId);
                    void ComparePose()
                    {
                        var frames = SomariaPrivate<List<NpcCharacterAnimationFrame>>(actor.Npc, "_scriptAnimation");
                        var pose = frames[actor.Npc.CurrentAnimationFrame];
                        CompareSeasonsInteractionPixels(rom, graphics, pose.Texture, pose.Offset, slot,
                            $"{scenario} ${actor.Npc.Record.Id:x2} update {update}", tileBase);
                    }
                    ComparePose();
                    var position = actor.Npc.Position + Vector2.Down * talkDistance;
                    s.Link.WarpTo(position);
                    s.Link.Face(Vector2I.Up);
                    rom.Word(linkX, (int)position.X << 8);
                    rom.Word(linkY, (int)position.Y << 8);
                    Step(settle);
                    Step(pressA: true);
                    for (int i = 0; i < settle && !s.Dialogue.IsOpen; i++) Step();
                    FailIf(!s.Dialogue.IsOpen, $"{scenario} ${actor.Npc.Record.Id:x2} did not answer.");
                    ComparePose();
                    s.Dialogue.Close();
                    rom.SetNativeByte(textActive, 0);
                    Step(24);
                    ComparePose();
                }
            }
        }
        finally { root.Free(); }
    }
}
