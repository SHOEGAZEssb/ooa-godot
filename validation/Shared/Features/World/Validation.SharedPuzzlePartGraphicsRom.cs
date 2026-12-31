namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedPuzzlePartGraphicsRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, _) =>
            {
                var session = root._gameplaySession!;
                var world = session.Entities;
                var rooms = session.Rooms;
                var player = root._scene.Player;
                var memory = rooms.RuntimeState;
                world.Clear();
                world.DisableLinkCollisionsAndMenu();
                world.ObjectGraphics.ClearResidentHeaders();
                int headers = memory.FieldAddress("wLoadedObjectGfx");
                memory.SetWramByte(headers - 2, 0);
                var native = SharedNativeEnemyReference(rooms, player, EnemyId.Armos);
                native.SetNativeByte(headers - 2, 0);
                for (int i = 0; i < 16; i++) native.SetNativeByte(headers + i, 0);
                var data = PartOrbDatabase.For(rooms.AssetRoot);
                byte header = PartGraphicsHeaders.For(rooms.AssetRoot).Get(PartId.Orb);

                // Two physical orb slots share one actual header. The cold
                // visit yields once; the second must reuse that allocation.
                for (int i = 0; i < 2; i++)
                {
                    int packed = 0x44 + i;
                    var orb = new DungeonOrbRoomEntity(rooms.ActiveGroup, rooms.CurrentRoom.Id,
                        packed, 1 << i, SoundId.SndSwitch, data.Visual, rooms.CurrentRoom,
                        memory, () => world.FrameCounter, world.OnSoundRequested, nativeSubId: i);
                    world.AddEntity(orb);
                    int at = 0xd0c0 + world.PartSlots.RequireIndex(orb) * 0x100;
                    native[at] = 1; native[at + 1] = PartId.Orb; native[at + 2] = (byte)i;
                    native[at + 11] = (byte)orb.Position.Y;
                    native[at + 13] = (byte)orb.Position.X;

                    var transfers = new List<byte>();
                    using var pass = world.RunObjectPass(FixedUpdateClock.UpdateDelta, player);
                    while (pass.MoveNext()) transfers.Add(pass.Current);
                    native.AdvanceParts();
                    FailIf(!orb.Visible || orb.PendingGraphicsHeader != null ||
                        native[at + 4] != 1 || transfers.Count(value => value == header) != (i == 0 ? 1 : 0),
                        $"{game}: orb state-zero dispatch must request only its missing native PART graphics.");
                    var slot = TasObjectSlots.Capture(session, player, true).Slots["part"][world.PartSlots.RequireIndex(orb)];
                    foreach (var (field, expected) in new (string, int)[]
                    {
                        ("enabled", native[at]), ("id", native[at + 1]), ("subid", native[at + 2]),
                        ("state", native[at + 4]), ("var03", native[at + 3]),
                        ("x_fixed", native.Word(at + 12)), ("y_fixed", native.Word(at + 10)),
                        ("visible_flags", native[at + 0x1a]), ("oam_flags_backup", native[at + 0x1b]),
                        ("oam_flags", native[at + 0x1c])
                    })
                        FailIf(!slot.fields.TryGetValue(field, out object? observed) || observed is null ||
                            Convert.ToInt32(observed) != expected, $"{game}: actual orb publication {field} differs.");
                    for (int offset = 0; offset < 16; offset++)
                        FailIf(memory.ReadWramByte(headers + offset) != native.ReadNativeByte(headers + offset),
                            $"{game}: orb graphics residency byte {offset} differs after creation {i + 1}.");
                }
                // Culling an outgoing part clears all of the native visible
                // byte, not only bit 7. Retain the same actual physical page.
                var outgoingOrb = world.EntityAdapters<DungeonOrbRoomEntity>().First();
                int outgoingIndex = world.PartSlots.RequireIndex(outgoingOrb);
                int outgoingAddress = 0xd0c0 + outgoingIndex * 0x100;
                byte previousFlags = native[outgoingAddress + 0x1a];
                var destination = rooms.Load(4, game == OracleGame.Ages ? 0x61 : 0x27);
                world.BeginScreenTransition(4, destination, Vector2.Right * destination.Width, player);
                try
                {
                    world.SetScreenTransitionOffsets(new(-512, 0), Vector2.Zero);
                    byte expectedFlags = NativeScrollDrawFlags(game, 2, previousFlags,
                        new Vector2(native[outgoingAddress + 0x0d], native[outgoingAddress + 0x0b]),
                        -world.ToScreen(outgoingOrb.TransitionDrawOffset), outgoingAddress);
                    world.ApplyNativeScrollDrawBoundary();
                    var slot = TasObjectSlots.Capture(session, player, true).Slots["part"][outgoingIndex];
                    FailIf(expectedFlags != 0 || !ReferenceEquals(world.PartSlots.Resolve(outgoingIndex), outgoingOrb) ||
                        slot.fields["visible_flags"] is not int actual || actual != expectedFlags || outgoingOrb.Visible,
                        $"{game}: outgoing orb must clear the full native draw byte without retiring its physical slot.");
                }
                finally { world.FinishScreenTransition(); }
                // Moving PART $0b shares the same graphics loader. Both
                // originals dispatch its state zero on cold and warm pages.
                foreach (bool warm in new[] { false, true })
                {
                    if (!warm)
                    {
                        world.Clear();
                        world.ObjectGraphics.ClearResidentHeaders();
                        memory.SetWramByte(headers - 2, 0);
                        native = SharedNativeEnemyReference(rooms, player, EnemyId.Armos);
                        native.SetNativeByte(headers - 2, 0);
                        for (int i = 0; i < 16; i++) native.SetNativeByte(headers+i, 0);
                    }
                    var record = new DungeonObjectRecord(rooms.ActiveGroup, rooms.CurrentRoom.Id, 0,
                        DungeonObjectKind.MovingOrb, PartId.MovingOrb, 0, 72, 120,
                        DungeonObjectCondition.Always, "native moving-orb graphics fixture", 2);
                    var moving = new MovingOrbRoomEntity(record, data.Visual, memory,
                        world.OnSoundRequested, SoundId.SndSwitch);
                    world.AddEntity(moving);
                    int at = 0xd0c0 + world.PartSlots.RequireIndex(moving)*0x100;
                    native[at] = 1; native[at+1] = PartId.MovingOrb;
                    native[at+3] = 2;
                    native[at+11] = (byte)moving.Position.Y;
                    native[at+13] = (byte)moving.Position.X;
                    var transfers = new List<byte>();
                    using (var pass = world.RunObjectPass(FixedUpdateClock.UpdateDelta, player))
                        while (pass.MoveNext()) transfers.Add(pass.Current);
                    native.AdvanceParts();
                    byte movingHeader = PartGraphicsHeaders.For(rooms.AssetRoot).Get(PartId.MovingOrb);
                    var capturedMoving = TasObjectSlots.Capture(session, player, true).Slots["part"][world.PartSlots.RequireIndex(moving)];
                    foreach (var (field, offset) in new (string, int)[] { ("enabled",0), ("id",1), ("subid",2), ("var03",3), ("state",4), ("oam_flags",0x1c), ("visible_flags",0x1a) })
                        FailIf(!capturedMoving.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != native[at + offset],
                            $"{game}: shared moving orb initialized {field} differs.");
                    FailIf(!moving.Visible || moving.PendingGraphicsHeader != null ||
                        native[at+4] != moving.State || moving.State == 0 ||
                        transfers.Count(value => value == movingHeader) != (warm ? 0 : 1),
                        $"{game}: cold/warm={warm} moving-orb state-zero graphics differ.");
                    for (int offset = 0; offset < 16; offset++)
                        FailIf(memory.ReadWramByte(headers+offset) != native.ReadNativeByte(headers+offset),
                            $"{game}: moving-orb graphics residency byte {offset} differs.");
                    // Only the shared graphics initialization is tested here;
                    // Seasons has no imported standalone moving-orb movement script.
                    if (warm)
                    {
                        int index = world.PartSlots.RequireIndex(moving);
                        world.BeginScreenTransition(4, destination, Vector2.Right * destination.Width, player);
                        try
                        {
                            world.SetScreenTransitionOffsets(new(-512, 0), Vector2.Zero);
                            byte expectedFlags = NativeScrollDrawFlags(game, 2, native[at + 0x1a],
                                new Vector2(native[at + 0x0d], native[at + 0x0b]),
                                -world.ToScreen(moving.TransitionDrawOffset), at);
                            world.ApplyNativeScrollDrawBoundary();
                            var slot = TasObjectSlots.Capture(session, player, true).Slots["part"][index];
                            FailIf(expectedFlags != 0 || !ReferenceEquals(world.PartSlots.Resolve(index), moving) ||
                                slot.fields["visible_flags"] is not int flags || flags != expectedFlags || moving.Visible,
                                $"{game}: moving orb's outgoing draw rejection must clear the actual physical visible byte.");
                        }
                        finally { world.FinishScreenTransition(); }
                    }
                    else world.RetireEntity(moving);
                    // The native allocator clears the reused object's live
                    // bytes; retain the unrelated graphics residency table.
                    for (int offset = 0; offset < 0x40; offset++) native[at+offset] = 0;
                }
            });
    }
}
