namespace Oracles;

public partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSmogDoorAlias()
    {
        var data = new DungeonMechanicDatabase();
        foreach (bool batch in new[] { false, true })
        foreach (int subid in new[] { 8, 11 })
        foreach (bool opening in new[] { false, true })
        {
            LoadValidationRoom(4, 0xbf); _entities.Clear(); _player.WarpTo(new(120,120));
            bool text = false;
            int enemies = 1;
            var door = new DungeonDoorRoomEntity(_runtimeState, data.GetRoomRecords(4,0xbf).Single(r => r.SubId == subid),
                _currentRoom, data, () => enemies, _ => false, p => p, () => 0, _ => { }, default, true,_rooms.TrySetTile,
                textActive: () => text);
            _entities.AddEntity(door);
            void Step(int n = 1) => StepGameplayUpdates(n, Vector2.Zero, batched: batch);
            void Write(int value) => _entities.InteractionSlots.WriteCounter2(_entities.InteractionSlot(door.Node), value);
            int entry = data.ShutterEntry(subid);
            int angleCursor = data.ShutterCursor(entry + 1);
            int branchCursor = data.ShutterCursor(entry + 2);
            int enemyGate = data.ShutterCommands.Single(command => command is CutsceneGateCommand { Gate: "NoEnemies" }).Source.CommandIndex;
            int gateCursor = data.ShutterCursor(enemyGate);
            // The common command table now also contains minecart and
            // door-opener programs. Select the actual enemy-door branch.
            int openingCursor = data.ShutterCursor(data.ShutterCommands.Single(command =>
                command is CutsceneNativeYieldCommand { Handler: "State:ff" } &&
                command.Source.Script == "doorController_shutUntilEnemiesDead").Source.CommandIndex);
            _currentRoom.SetPositionTileAndCollision(door.Position,
                (byte)(opening ? data.ClosedTile(subid) : data.OpenTile), null, 0);
            Write(60); Step();
            FailIf(door.Counter2Alias != 0 || door.NativeScriptCursor != angleCursor,
                "Door state0 must clear inherited counter2 through interactionSetScript.");
            Write(3); text = true; Step(2);
            FailIf(door.Counter2Alias != 3 || door.NativeScriptCursor != angleCursor,
                "Paused door scripts must not decrement counter2.");
            text = false; Step(3);
            FailIf(door.Counter2Alias != 0 || door.NativeScriptCursor != angleCursor,
                "Door scripts must still return on counter2's 1->0 update.");
            Step();
            FailIf(door.NativeScriptCursor != branchCursor,
                "The saved door command must resume on the update after counter2 reaches zero.");

            for (int guard = 0; door.NativeState != 3 && guard < 40; guard++) Step();
            FailIf(door.NativeState != 3 || door.NativeSubstate != 0, "The live enemy shutter script must select closing.");
            if (!opening)
            {
                Write(60); Step(); Step(5);
                FailIf(door.Counter2Alias != 60 || door.NativeState != 3 || door.NativeSubstate != 1,
                    "Native closing animation must bypass script counter2.");
                Step();
                FailIf(door.Counter2Alias != 59 || !_currentRoom.IsSolid(door.Position) || door.Finished,
                    "Closing completion must resume the script and decrement counter2 in the same update.");
                Step(59);
                FailIf(door.Counter2Alias != 0 || door.NativeScriptCursor != gateCursor || door.Finished,
                    "The resumed enemy-count gate must wait for counter2's terminal update.");
            }
            else Step(); // Already closed: native state3 resumes the script without animation.
            FailIf(door.NativeScriptCursor != gateCursor, "The actual script must wait for the real room count.");
            enemies = 0;
            for (int guard = 0; door.NativeCounter != 8 && guard < 8; guard++) Step();
            FailIf(door.NativeCounter != 8 || door.NativeScriptCursor != openingCursor,
                "The actual solve delay must publish its next source command.");
            Step(6); Write(3);
            Step();
            FailIf(door.NativeCounter != 1 || door.Counter2Alias != 3,
                "Door counter1 must take precedence over counter2.");
            Step();
            FailIf(door.NativeCounter != 0 || door.Counter2Alias != 2,
                "Counter2 must decrement on the same update counter1 reaches zero.");
            Step(2);
            FailIf(door.NativeScriptCursor != openingCursor || door.Counter2Alias != 0,
                "Counter2's terminal update must not execute the door setstate command.");
            Step();
            FailIf(door.NativeState != 2 || door.NativeSubstate != 0,
                "The door's setstate command must run after both waits finish.");
            Write(60); Step(); Step(5);
            FailIf(door.Counter2Alias != 60 || door.NativeState != 2 || door.NativeSubstate != 1,
                "Native opening animation must bypass script counter2.");
            Step();
            FailIf(door.Counter2Alias != 59 || _currentRoom.IsSolid(door.Position) || door.Finished,
                "Opening completion must resume the script and decrement counter2 in the same update.");
            Step(59);
            FailIf(door.Counter2Alias != 0 || door.Finished, "Door scriptend must await the update after counter2 expires.");
            Step();
            FailIf(!door.Finished, "The resumed enemy-door command must delete after opening.");
        }
        LoadValidationRoom(0,0x60);
    }
}
