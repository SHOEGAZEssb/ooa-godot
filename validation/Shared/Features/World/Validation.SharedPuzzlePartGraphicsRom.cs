namespace Oracles;

public sealed partial class ValidationRoot
{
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
            });
    }
}
