namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedStatueGraphicsRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var world = session.Entities;
                var rooms = session.Rooms;
                var memory = rooms.RuntimeState;
                var player = root._scene.Player;
                world.Clear();
                player.WarpTo(new(72, 72));
                var native = new BraceletRom(rooms.CurrentRoom, player.PrecisePosition, 0, 0xff, game: game);
                native.LoadSave(rooms.SaveData);
                int headers = memory.FieldAddress("wLoadedObjectGfx"), cursor = headers - 2;
                memory.SetWramByte(cursor, 0);
                native.SetNativeByte(cursor, 0);
                for (int i = 0; i < 16; i++)
                {
                    memory.SetWramByte(headers+i, 0);
                    native.SetNativeByte(headers+i, 0);
                }
                // The native eye's state zero and the later beetle use one
                // physical header, so residency must survive between visits.
                FailIf(!world.TryCreateStatueEyeball(new(104, 56)), $"{game}: pupil allocation failed.");
                var eye = world.EntityAdapters<StatueEyeballRoomEntity>().Single();
                int slot = 0xd040 + world.InteractionSlots.RequireIndex(eye) * 256;
                native[slot] = 1; native[slot+1] = InteractionId.StatueEyeball; native[slot+2] = 2;
                native[slot+0x0b] = 56; native[slot+0x0d] = 104;
                native.AdvanceInteractions(world.FrameCounter);
                byte header = native.ReadNativeByte(headers);
                FailIf(header == 0 || header != InteractionGraphicsHeaders.For(rooms.AssetRoot).Get(InteractionId.StatueEyeball, 2) ||
                    header != EnemyDefinitionDatabase.For(rooms.AssetRoot).GraphicsHeader(EnemyId.SpikedBeetle),
                    $"{game}: original eye and beetle must share the same actual graphics header.");
                var fixture = new ApplicationValidationFixture(root);
                fixture.StepHostUpdates(1, Vector2.Zero, batched: batched);
                FailIf(!session.ObjectPassSuspended || eye.Node.Visible || memory.ReadWramByte(headers) != header,
                    $"{game}: cold pupil must wait before presenting graphics.");
                byte time = rooms.SaveData.ReadField("wPlaytimeCounter");
                fixture.StepHostUpdates(1, Vector2.Zero, batched: batched);
                FailIf(session.ObjectPassSuspended || !eye.Node.Visible || rooms.SaveData.ReadField("wPlaytimeCounter") != time,
                    $"{game}: cold pupil must resume without consuming a second input.");
                world.RetireEntity(eye);
                world.RefreshRoomObjectGraphicsOwners();
                native[slot] = 0; native.RefreshObjectGraphics();
                FailIf(memory.ReadWramByte(headers) != native.ReadNativeByte(headers),
                    $"{game}: retiring the eye must retain the loaded header.");
                FailIf(!world.TrySpawnEnemy(EnemyId.SpikedBeetle, 0, new(104, 56), "Shared eye graphics residency", out var error), error);
                var beetle = (SpikedBeetleCharacter)world.EnemySlots.Resolve(0)!.Node;
                fixture.StepHostUpdates(1, Vector2.Zero, batched: batched);
                FailIf(session.ObjectPassSuspended || beetle.InitializationPending || memory.ReadWramByte(headers) != header,
                    $"{game}: resident shared beetle graphics must not suspend the next object pass.");
            });
    }
}
