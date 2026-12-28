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
                        memory, () => world.FrameCounter, world.OnSoundRequested);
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
                    for (int offset = 0; offset < 16; offset++)
                        FailIf(memory.ReadWramByte(headers + offset) != native.ReadNativeByte(headers + offset),
                            $"{game}: orb graphics residency byte {offset} differs after creation {i + 1}.");
                }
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
                    FailIf(!moving.Visible || moving.PendingGraphicsHeader != null ||
                        native[at+4] != moving.State || moving.State == 0 ||
                        transfers.Count(value => value == movingHeader) != (warm ? 0 : 1),
                        $"{game}: cold/warm={warm} moving-orb state-zero graphics differ.");
                    for (int offset = 0; offset < 16; offset++)
                        FailIf(memory.ReadWramByte(headers+offset) != native.ReadNativeByte(headers+offset),
                            $"{game}: moving-orb graphics residency byte {offset} differs.");
                    // Only the shared graphics initialization is tested here;
                    // Seasons has no imported standalone moving-orb movement script.
                    world.RetireEntity(moving);
                    // The native allocator clears the reused object's live
                    // bytes; retain the unrelated graphics residency table.
                    for (int offset = 0; offset < 0x40; offset++) native[at+offset] = 0;
                }
            });
    }
}
