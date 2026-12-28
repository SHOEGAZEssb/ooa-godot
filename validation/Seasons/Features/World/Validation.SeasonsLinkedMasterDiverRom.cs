namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsLinkedMasterDiverRom()
    {
        foreach (bool batched in BothRomHostSchedules) ReplayLinkedMasterDiver(batched);
    }

    private void ReplayLinkedMasterDiver(bool batched)
    {
        const int group = 3, room = 0xb6, diver = 0xcd, slot = 4, page = 0xd400, enabled = 0x40;
        const int first = 2, objects = 0xd000, pageSize = 256, id = 0x41, subId = 0x42, state = 0x44;
        const int activeGroup = 0xcc49, activeRoom = 0xcc4c, scrollMode = 0xcd00, signals = 0xcfd0;
        const int flags = 0xc6ca, finished = 0x28, began = 0x53, done = 0x5d, succeeded = 0x2e;
        const int cave = 5, goal = 0xea, goalFlags = 0xcaea, returned = 0x40, preserved = 0x08;
        const int disabled = 0xcca4, menu = 0xcc02, force = 0xcc6a, linkY = 0xd00b, linkX = 0xd00d;
        const int active = 0xcba0, textIndex = 0xcba2, option = 0xcba5, textOffset = 0x400;
        const int secret = 0x23, inputType = 0xcca2, inputResult = 0xcca3, rings = 0xc5c0, swimmers = 0x55;
        const int stairs = 0x58, downstairs = 0x45, layout = 0xcf00, collisions = 0xce00;
        const int settle = 6, approach = 18, timeout = 240, up = 0x40, attack = 1, yes = 0, no = 1;
        var root = StartSeasonsAfterImpa(batched);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            var sounds = s.Sound.AttachPlayRequestAudit();
            var slots = s.Entities.InteractionSlots;
            int tileRefreshes = 0;
            s.Entities.RoomTileChanged += () => tileRefreshes++;
            var (graphics, tileBase) = LoadSeasonsNpcGraphics(diver);
            var codes = new LinkedGameNpcDatabase(SeasonsGameContent.AssetRoot);
            // Fix the file ID before generating a secret on a separate save.
            s.Save.WriteField("wGameID", 0x34);
            s.Save.WriteField("wGameID", 0x12, 1);
            var reference = s.Save.Copy();
            int update = 0, soundStart = 0, ring = s.Inventory.UnappraisedRingCount;
            BraceletRom rom = null!;

            void StageFlag(int flag, bool value = true)
            {
                s.Save.SetGlobalFlag(flag, value);
                reference.SetGlobalFlag(flag, value);
            }

            void Enter(bool returning = false)
            {
                // Sunken City enters group 3, which shares the group 1 object stream.
                foreach (var save in new[] { s.Save, reference })
                {
                    save.SetRoomFlag(cave, goal, preserved);
                    save.SetRoomFlag(cave, goal, returned, returning);
                }
                s.LoadRoom(room, 0, group: group);
                var start = new Vector2(0x50, 0x54);
                s.Link.WarpTo(start);
                s.Link.Face(Vector2I.Up);
                rom = new BraceletRom(s.Room, start, ObjectDirection.Up, s.Inventory.ActiveRing, game: OracleGame.Seasons);
                rom.LoadSave(reference);
                rom.InitializeWalkingAnimation();
                rom.SetNativeByte(activeGroup, group);
                rom.SetNativeByte(activeRoom, room);
                rom.SetNativeByte(scrollMode, 1);
                rom.ParseObjectAddress(NativeObjectStreamDatabase.For(s.Rooms.AssetRoot).Root(group, room));
                FailIf(rom[page + id] != diver || rom[page + subId] != 0 ||
                    slots.Resolve(slot) is not NativeNpcRoomEntity { Npc.Record.Id: diver, Npc.Record.SubId: 0 },
                    "Seasons $3:b6 must place $cd:$00 after both $8b slots.");
                for (int i = 0; i < 3; i++)
                {
                    s.Signal(i, i + 1);
                    rom.SetNativeByte(signals + i, (byte)(i + 1));
                }
                update = 0;
                tileRefreshes = 0;
                soundStart = sounds.Requests.Count;
                rom.ClearSounds();
                Step(settle);
                if (!reference.HasGlobalFlag(finished)) return;
                var npc = ((NativeNpcRoomEntity)slots.Resolve(slot)!).Npc;
                var pose = SomariaPrivate<List<NpcCharacterAnimationFrame>>(npc, "_scriptAnimation")[npc.CurrentAnimationFrame];
                CompareSeasonsInteractionPixels(rom, graphics, pose.Texture, pose.Offset, page + enabled, "Seasons $cd:$00", tileBase);
                if (returning && !reference.HasGlobalFlag(done)) return;
                Step(approach, up);
                FailIf(s.Link.Position.Y >= start.Y, "Seasons $3:b6 could not approach $cd:$00 from below.");
            }

            void Step(int count = 1, int keys = 0)
            {
                string[] buttons = keys == attack ? ["attack"] : [];
                app.Step(count, keys == up ? Vector2.Up : Vector2.Zero, buttons, buttons, batched, () =>
                {
                    rom.UpdateLinkItems(s.FrameCounter, keys, interactions: true);
                    rom.AdvanceChangedTiles();
                    string at = $"$3:b6 $cd:$00 update {++update} batched={batched}";
                    void Compare(string field, int actual, int expected) =>
                        FailIf(actual != expected, $"{at} {field} ${actual:x}/ROM ${expected:x}.");
                    var actor = slots.Resolve(slot) as NativeNpcRoomEntity;
                    Compare("live", actor is { Finished: false } ? 1 : 0, rom[page + enabled] != 0 ? 1 : 0);
                    for (int i = 0; i < 3; i++) Compare($"signal {i}", s.Signal(i), rom.ReadNativeByte(signals + i));
                    Compare("$5:ea", s.Save.GetRoomFlags(cave, goal), rom.ReadNativeByte(goalFlags));
                    if (actor is not { Finished: false }) return;
                    foreach (int offset in new[] { 0x44, 0x46, 0x4b, 0x4d, 0x70, 0x73 })
                        Compare($"interaction ${offset:x2}", actor.ReadByte(offset), rom[page + offset]);
                    Compare("visible", actor.Npc.Visible ? 1 : 0, rom[page + 0x5a] >> 7);
                    Compare("objects", s.DisabledObjects, rom.ReadNativeByte(disabled));
                    Compare("menu", s.Memory.ReadField("wMenuDisabled"), rom.ReadNativeByte(menu));
                    Compare("force", s.Memory.ReadField("wLinkForceState"), rom.ReadNativeByte(force));
                    Compare("Link Y", (int)s.Link.Position.Y, rom[linkY]);
                    Compare("Link X", (int)s.Link.Position.X, rom[linkX]);
                    Compare("text", s.Dialogue.IsOpen ? s.Dialogue.SourceTextId ?? -1 : 0,
                        rom.ReadNativeByte(active) != 0 ? rom.Word(textIndex) - textOffset : 0);
                    foreach (int flag in new[] { began, done })
                        Compare($"flag ${flag:x2}", s.Save.HasGlobalFlag(flag) ? 1 : 0,
                            (rom.ReadNativeByte(flags + flag / 8) >> (flag % 8)) & 1);
                    Compare("ring", s.Inventory.UnappraisedRingAt(ring), rom.ReadNativeByte(rings + ring));
                    for (int i = first; i < ObjectSlotPool.Capacity; i++)
                    {
                        int address = objects + i * pageSize;
                        var child = slots.Resolve(i);
                        int nativeId = rom[address + enabled] != 0 ? rom[address + id] : 0;
                        Compare($"puff slot {i}", child is StationaryDebrisRoomEntity ? 1 : 0, nativeId == 0x05 ? 1 : 0);
                        Compare($"ring slot {i}", child is GroundTreasureRoomEntity ? 1 : 0, nativeId == 0x60 ? 1 : 0);
                        if (child is StationaryDebrisRoomEntity puff)
                        {
                            Compare("puff X", (int)puff.Node.Position.X, rom[address + 0x4d]);
                            Compare("puff Y", (int)puff.Node.Position.Y, rom[address + 0x4b]);
                        }
                    }
                    Compare("stairs", s.Room.GetMetatile(PackedPosition(stairs)), rom[layout + stairs]);
                    Compare("stair refresh", tileRefreshes, rom[layout + stairs] == downstairs ? 1 : 0);
                    Compare("collision", s.Room.GetTerrainInfo(PackedPosition(stairs)).Collision, rom[collisions + stairs]);
                    foreach (int cue in new[] { 0x98, 0x4c })
                        Compare($"sound ${cue:x2}", sounds.Requests.Skip(soundStart).Count(c => c == cue), rom.Sounds.Count(c => c == cue));
                });
            }

            void WithFullPool(Action advance)
            {
                // Occupy free pages with initialized off-path trade displays for the spawn attempt.
                const int display = 0x5d, recordSize = 0x40;
                var held = new List<EnemyAiSlotReservation>();
                try
                {
                    while (s.Entities.InteractionSlotAvailable)
                    {
                        int free = slots.FindFree(), address = objects + free * pageSize;
                        var reservation = new EnemyAiSlotReservation();
                        slots.Bind(reservation, free);
                        held.Add(reservation);
                        rom[address + enabled] = 1;
                        rom[address + id] = display;
                        rom[address + subId] = 1;
                        rom[address + state] = 1;
                    }
                    advance();
                }
                finally
                {
                    foreach (var reservation in held)
                    {
                        int address = objects + slots.Release(reservation) * pageSize;
                        for (int i = 0; i < recordSize; i++) rom[address + enabled + i] = 0;
                        reservation.Node.Free();
                    }
                }
            }

            // Dismiss native text and supply the same choice at the textbox boundary.
            void Text(int id, int? choice = null)
            {
                for (int i = 0; i < timeout && !s.Dialogue.IsOpen; i++) Step();
                FailIf(!s.Dialogue.IsOpen || s.Dialogue.SourceTextId != id,
                    $"$cd:$00 expected TX_{id:x4}, got {s.Dialogue.IsOpen} TX_{s.Dialogue.SourceTextId:x4}.");
                if (choice.HasValue)
                {
                    s.Dialogue.SubmitChoiceForValidation(choice.Value);
                    rom.SetNativeByte(option, (byte)choice.Value);
                }
                else s.Dialogue.Close();
                rom.SetNativeByte(active, 0);
            }

            void Secret(bool submit)
            {
                Step(keys: attack);
                Text(0x4c2e, yes);
                for (int i = 0; i < timeout && !s.SecretEntry.IsActive; i++) Step();
                FailIf(!s.SecretEntry.IsActive || s.Memory.ReadField("wSecretInputType") != 0xa3 ||
                    rom.ReadNativeByte(inputType) != 0xa3 || rom.ReadNativeByte(inputResult) != 1,
                    "Expected the Diver secret $23 with a pending result.");
                var lifecycle = s.Menus!.Lifecycle;
                for (int i = 0; i < timeout && !lifecycle.IsOpenFor(s.SecretEntry); i++) app.Step(1, Vector2.Zero);
                if (submit) s.SecretEntry.Submit(codes.GenerateSecretValues(secret, s.Save.Copy()));
                else lifecycle.BeginClosing(s.SecretEntry);
                for (int i = 0; i < timeout && s.SecretEntry.IsActive; i++) app.Step(1, Vector2.Zero);
                byte result = (byte)(submit ? 0 : 1);
                FailIf(s.SecretEntry.IsActive || s.Memory.ReadField("wTextInputResult") != result, "Diver secret result differs.");
                rom.SetNativeByte(inputResult, result);
            }

            Enter(returning: true);
            StageFlag(finished);
            Enter();
            Step(keys: attack);
            Text(0x4c2e, no);
            Text(0x4c2f);
            Step(settle);
            Secret(false);
            Text(0x4c30);
            Step(settle);
            FailIf(s.Save.HasGlobalFlag(began) || s.DisabledObjects != 0, "Cancellation started the Diver secret or kept control.");
            Enter();
            Secret(true);
            Text(0x4c31, yes);
            Text(0x4c33);
            Text(0x4c34, yes);
            WithFullPool(() => Step());
            Text(0x4c35);
            Step(settle);
            FailIf(!s.Save.HasGlobalFlag(began) || s.DisabledObjects != 0 || s.Room.GetPackedStorageMetatile(stairs) != downstairs ||
                rom.Sounds.Contains(0x98), "A failed puff must still open the stairs and release Link.");
            reference.SetGlobalFlag(began);
            Enter();
            Step(keys: attack);
            Text(0x4c3c, no);
            Text(0x4c32);
            Step(settle);
            Step(keys: attack);
            Text(0x4c3c, yes);
            Text(0x4c33);
            Text(0x4c34, no);
            Text(0x4c34, yes);
            Text(0x4c35);
            Step(settle);
            FailIf(s.Room.GetPackedStorageMetatile(stairs) != downstairs || s.DisabledObjects != 0 ||
                !rom.Sounds.Contains(0x98), "Diver did not open the stairs at $58 with a puff.");
            Step(keys: attack);
            Text(0x4c35);
            Step(settle);

            // Stage the cave's return marker and result independently of the house script.
            Enter(returning: true);
            Text(0x4c30);
            Step(settle);
            StageFlag(succeeded);
            Enter(returning: true);
            Text(0x4c39);
            WithFullPool(() => Step());
            Text(0x4c3a);
            Step(settle);
            FailIf(!s.Save.HasGlobalFlag(done) || s.Inventory.UnappraisedRingCount != ring,
                "The full pool must suppress the ring without preventing completion.");
            StageFlag(done, false);
            Enter(returning: true);
            Text(0x4c39);
            Text(0x0054);
            Text(0x4c3a);
            Step(settle);
            FailIf(!s.Save.HasGlobalFlag(done) || s.Inventory.UnappraisedRingAt(ring) != swimmers ||
                s.Save.GetRoomFlags(cave, goal) != preserved || s.DisabledObjects != 0, "Diver reward or return marker differs.");
            reference.SetGlobalFlag(done);
            reference.WriteField("wUnappraisedRings", swimmers, ring);
            Enter(returning: true);
            Step(keys: attack);
            Text(0x4c3a);
            Step(settle);
            FailIf(s.Inventory.UnappraisedRingCount != ring + 1 || !s.Save.HasRoomFlag(cave, goal, returned),
                "The done script must take precedence over a stale return without a second ring.");
        }
        finally { root.Free(); }
    }
}
