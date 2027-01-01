namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsTrampolineInitializationRom()
    {
        WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
        {
            var session = root._gameplaySession!;
            var rooms = session.Rooms;
            var world = session.Entities;
            var player = root._scene.Player;
            var memory = rooms.RuntimeState;
            var app = new ApplicationValidationFixture(root);
            root._seasonsGameplay!.DebugTravel(6, 0x3d);
            player.Inventory.EquipA(0); player.Inventory.EquipB(0);
            player.WarpTo(new(208, 6)); player.Face(Vector2I.Up);
            FailIf(!WarpDatabase.For(rooms.AssetRoot).TryGetEdgeWarp(6, 0x3d,
                Vector2I.Up, player.PrecisePosition, out var warp) ||
                warp.SourceTransition != WarpSourceTransition.LeaveScreen,
                "Trampoline initialization requires the imported ladder exit.");
            session.Transitions.ApplyWarp(player, warp);
            for (int tick = 0; tick < 100 && rooms.ActiveGroup == 6; tick++)
                app.StepHostUpdates(1, Vector2.Zero, batched: batched);
            FailIf(rooms.ActiveGroup != 4 || rooms.CurrentRoom.Id != 0x3f || session.ObjectPassSuspended,
                "Ladder exit must load the trampoline room before its first object pass.");
            var room = rooms.CurrentRoom;
            var trampoline = world.Entities<TrampolineRoomEntity>().Single();
            byte header = InteractionGraphicsHeaders.For(rooms.AssetRoot).Get(0x7c, 0);
            FailIf(header == 0 || trampoline.PendingGraphicsHeader != header || trampoline.Visible,
                "Allocated trampoline must await the imported state-zero graphics header.");
            // Use the clean ROM's interaction dispatcher, with the exact
            // imported room and the same isolated trampoline slot.
            var native = new BraceletRom(room, player.PrecisePosition,
                OracleObjectMath.StrictCardinalDirectionIndex(player.FacingVector), 0xff, game: OracleGame.Seasons);
            native.LoadSave(rooms.SaveData);
            const int slot = 0xd040, headers = 0xcc07;
            native[slot] = 1; native[slot + 1] = 0x7c;
            native[slot + 0x0b] = (byte)trampoline.Position.Y;
            native[slot + 0x0d] = (byte)trampoline.Position.X;
            native.SetNativeByte(0xcc05, 0);
            for (int i = 0; i < 16; i++) native.SetNativeByte(headers + i, 0);
            native[0xcd00] = memory.ReadField("wScrollMode");
            native.AdvanceInteractions(world.FrameCounter);
            FailIf(native[slot + 4] != 1 || native.ReadNativeByte(headers) != header,
                "Original trampoline state zero must load the native graphics header and advance to state one.");
            // Cold cloned arrival: one real VBlank transfer, no repeated Link visit.
            world.ObjectGraphics.ClearResidentHeaders();
            app.StepHostUpdates(1, Vector2.Zero, batched: batched);
            FailIf(!session.ObjectPassSuspended || !trampoline.InitializationPending || trampoline.Visible,
                "Cold trampoline graphics must suspend the current object visit before initialization.");
            var before = player.PrecisePosition;
            byte counter = rooms.SaveData.ReadField("wPlaytimeCounter");
            app.StepHostUpdates(1, Vector2.Zero, batched: batched);
            FailIf(session.ObjectPassSuspended || trampoline.InitializationPending || !trampoline.Visible || trampoline.Parked ||
                player.PrecisePosition != before || rooms.SaveData.ReadField("wPlaytimeCounter") != counter,
                "Trampoline graphics continuation must finish the same original state-zero visit.");
            byte packed = (byte)room.GetPackedPosition(trampoline.Position);
            var frame = new RoomEntityFrame(player, world.FrameCounter, false, null);
            foreach (byte mode in new byte[] { 0, 0, 1 })
            {
                memory.SetField("wScrollMode", mode); native[0xcd00] = mode;
                trampoline.UpdateFrame(frame, new List<RoomEntitySpawn>());
                native.AdvanceInteractions(world.FrameCounter);
                FailIf(trampoline.NativeState != native[slot + 4] || trampoline.NativeCounter1 != native[slot + 6] || trampoline.Parked != (native[slot + 4] == 2) ||
                    room.GetPackedStorageMetatile(packed) != native[0xcf00 + packed],
                    $"Trampoline state one must install the original tile only when scroll mode allows it ({mode}).");
            }
        });
    }
}
