namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedRickyHopPunchRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        foreach (int cliffTile in new[] { -2, -1, 0, 0xd9, 0xda })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                bool holeAhead = cliffTile == 0, airborneCliff = cliffTile > 0;
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var world = session.Entities;
                var player = root._scene.Player;
                var memory = rooms.RuntimeState;
                var room = rooms.CurrentRoom;
                world.Clear();
                player.Inventory.EquipA(0);
                player.Inventory.EquipB(0);
                byte floor = (byte)Enumerable.Range(0, 256).First(tile => room.GetCollision((byte)tile) == 0 &&
                    TilePropertyDatabase.For(rooms.AssetRoot).Type(room.ActiveCollisions, (byte)tile) == TerrainType.Normal &&
                    TilePropertyDatabase.For(rooms.AssetRoot).Hazard(room.ActiveCollisions, (byte)tile) == HazardType.None);
                for (int y = 2; y <= 6; y++)
                for (int x = 2; x <= 6; x++)
                    room.SetPositionTileAndCollision(new(x * 16 + 8, y * 16 + 8), floor, 0, 0);
                var start = new Vector2(airborneCliff ? 74.25f : 72.25f, holeAhead || airborneCliff ? 72.125f : 64.125f);
                const int direction = ObjectDirection.Down;
                player.WarpTo(start);
                var ricky = world.Spawn<RickyCompanionRoomEntity>(new RickyCompanionSpawn(start, direction, room.Group, room.Id, Riding: true));
                CompanionRuntimeState.BeginAnimalRide(memory, rooms.SaveData, SpecialObjectId.Ricky, start, direction);
                var profile = new RickyDatabase(rooms.AssetRoot).Behavior;
                if (holeAhead)
                {
                    var hole = (byte)profile.HoleTiles[0];
                    // The running hop is already airborne when it encounters a hole ahead.
                    room.SetPositionTileAndCollision(start + profile.HoleOffsets[direction], hole, room.GetCollision(hole), 0);
                }
                if (airborneCliff)
                    room.SetPositionTileAndCollision(start + new Vector2(6, -3), (byte)cliffTile, 0x0f, 0);
                // The native hop setup has published a negative speedZ but has not moved Z yet.
                memory.SetWramByte(0xd104, 5);
                memory.SetWramByte(0xd105, 1);
                memory.SetWramByte(0xd109, 16);
                memory.SetWramByte(0xd110, (byte)profile.HopSpeed);
                memory.SetWramByte(0xd114, unchecked((byte)profile.HopSpeedZ));
                memory.SetWramByte(0xd115, unchecked((byte)(profile.HopSpeedZ >> 8)));
                memory.SetWramByte(0xd130, (byte)(profile.HopAnimation + direction));
                ricky.ContinueNativePresentation(player, frame: 0, counter: 1, mounting: false);
                ricky.UpdatePlayerForcedMovement(player);

                var rom = new BraceletRom(room, player.PrecisePosition, direction, 0xff, game: game);
                rom.LoadSave(rooms.SaveData);
                rom.InitializeWalkingAnimation();
                rom[0xcc2d] = (byte)room.Group;
                rom[0xcd00] = 1;
                rom[0xd001] = 9;
                rom.SetNativeByte(game == OracleGame.Ages ? 0xcc2c : 0xcc48, 0xd1);
                for (int offset = 0; offset < 64; offset++) rom[0xd100 + offset] = memory.ReadWramByte(0xd100 + offset);
                if (cliffTile == -2)
                {
                    // Stage D0's native recoil counter and angle before the
                    // first mounted Link update, independently of D1 motion.
                    F1Set(player, "_enemyKnockbackFrames", 3f);
                    F1Set(player, "_enemyKnockbackAngle", 8);
                    rom[0xd02d] = 3; rom[0xd02c] = 8;
                }
                int ticks = 0;
                var app = new ApplicationValidationFixture(root);
                void Step(bool attack, bool moving = true, bool diagonal = false) => app.Step(1,
                    moving ? (diagonal ? new Vector2(1, 1) : Vector2.Down) : Vector2.Zero,
                    held: attack ? ["attack"] : [], pressed: attack ? ["attack"] : [], batched: batched, afterUpdate: () =>
                    {
                        rom.UpdateLinkItems(world.FrameCounter, (moving ? (diagonal ? 0x90 : 0x80) : 0) | (attack ? 1 : 0), interactions: true, parts: true);
                        ticks++;
                        var pos = new Vector2(rom.Word(0xd10c), rom.Word(0xd10a)) / 256;
                        FailIf(ricky.PrecisePosition != pos || ricky.ZFixed != (short)rom.Word(0xd10e) ||
                            memory.ReadWramByte(0xd104) != rom[0xd104] || memory.ReadWramByte(0xd105) != rom[0xd105],
                            $"{game}: Ricky hop tile={cliffTile:x2}, update {ticks}: XY {ricky.PrecisePosition}/{pos}, Z {ricky.ZFixed}/{(short)rom.Word(0xd10e)}.");
                        var slot = TasObjectSlots.Capture(session, player, true).Slots["item"][0];
                        FailIf(slot.occupied != (rom[0xd600] != 0),
                            $"{game}: Ricky reserved weapon lifetime on update {ticks} differs.");
                        if (slot.occupied == true)
                        {
                            foreach (var (field, offset) in new (string, int)[] { ("id", 1), ("enabled", 0), ("state", 4), ("counter1", 6) })
                                FailIf(Convert.ToInt32(slot.fields[field]) != rom[0xd600 + offset],
                                    $"{game}: Ricky punch {field} differs on {ticks}.");
                            FailIf(Convert.ToInt32(slot.fields["x_fixed"]) != rom.Word(0xd60c) ||
                                Convert.ToInt32(slot.fields["y_fixed"]) != rom.Word(0xd60a) ||
                                Convert.ToInt32(slot.fields["z_fixed"]) != (short)rom.Word(0xd60e),
                                $"{game}: Ricky weapon must use Link's native pre-copy pose on update {ticks}.");
                        }
                    });
                if (airborneCliff)
                {
                    Step(false, diagonal: true);
                    FailIf((ricky.PrecisePosition.X > start.X) != (game == OracleGame.Seasons) || ricky.ZFixed >= 0,
                        $"{game}: airborne Ricky must use native half-cliff tile ${cliffTile:x2} passability.");
                    for (int i = 0; i < 3; i++) Step(false, diagonal: true);
                }
                else if (holeAhead)
                {
                    Step(false);
                    var heldPosition = ricky.PrecisePosition;
                    FailIf(heldPosition != start || ricky.ZFixed >= 0,
                        $"{game}: the native hole probe must stop planar movement while down is held.");
                    Step(false, moving: false);
                    FailIf(ricky.PrecisePosition.Y <= heldPosition.Y,
                        $"{game}: neutral Link angle $ff must bypass the hole probe without cancelling the existing hop angle.");
                    for (int i = 0; i < 2; i++) Step(false, moving: false);
                    Step(false);
                }
                else
                {
                    Step(true);
                    Step(false);
                    FailIf(ricky.ZFixed >= 0, $"{game}: punching during the zero-height rising hop must not cancel speedZ.");
                    for (int i = 0; i < 10; i++) Step(false);
                }
            });
    }
}
