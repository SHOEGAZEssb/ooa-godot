namespace Oracles;

public sealed partial class ValidationRoot
{
    private void ValidateMoonlitCrystalEventAdmissionRom()
    {
        WithGameplayCheckpoint(OracleGame.Ages, (root, _) =>
        {
            var session = root._gameplaySession!;
            var rooms = session.Rooms;
            var world = session.Entities;
            var link = root._scene.Player;
            var memory = rooms.RuntimeState;
            var data = new DungeonMechanicDatabase();
            const int group = 4, room = 0x5f;
            foreach (var (global, local) in new[] { (false, false), (true, false), (false, true) })
            {
                rooms.SaveData.SetGlobalFlag(data.MoonlitGlobalFlag, global);
                rooms.SaveData.SetRoomFlag(group, room, (byte)data.MoonlitRoomFlag, local);
                root.LoadDebugRoom(group, room);
                world.DisableLinkCollisionsAndMenu();
                memory.SetField("wDisabledObjects", 0);
                memory.SetWramByte(AgesGameContent.SwitchStateAddress, 0x50);

                var actor = world.Entities<MoonlitGrottoCrystalEventRoomEntity>().Single();
                int slot = world.InteractionSlot(actor);
                int address = 0xd040 + slot * 0x100;
                FailIf(actor.NativeState != 0 || actor.Finished || slot < 2,
                    "Crystal event must reserve its physical slot before its flag check.");

                var native = SharedNativeEnemyReference(rooms, link, EnemyId.Armos);
                native.SetNativeByte(memory.FieldAddress("wActiveGroup"), group);
                native.SetNativeByte(memory.FieldAddress("wDisabledObjects"), 0);
                native.SetNativeByte(AgesGameContent.SwitchStateAddress, 0x50);
                native[address] = 1;
                native[address + 1] = AgesInteractionId.DungeonEvents;
                native[address + 2] = 0x0d;
                native.AdvanceInteractions(world.FrameCounter);

                using var pass = world.RunObjectPass(FixedUpdateClock.UpdateDelta, link);
                while (pass.MoveNext()) { }
                bool live = world.Entities<MoonlitGrottoCrystalEventRoomEntity>().Count != 0;
                FailIf(live != (native[address] != 0) || live != !(global || local),
                    $"Crystal event must retire on its first native visit: global={global}, local={local}.");
                if (live)
                    FailIf(actor.NativeState != native[address + 4] ||
                        actor.NativeCounter2 != native[address + 7] || actor.NativeCounter2 != 0x50,
                        "Crystal event state zero must snapshot wSwitchState into its native counter2.");
            }
        });
    }
}
