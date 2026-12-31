namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedChestDuringSwordRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var player = root._scene.Player;
                var memory = rooms.RuntimeState;
                bool ages = game == OracleGame.Ages;
                if (ages) root.LoadDebugRoom(4, 0x65);
                else root._seasonsGameplay!.DebugTravel(4, 0x19);
                session.Entities.Clear();
                player.ClearNativeItemParents();
                player.Inventory.GiveTreasure(TreasureId.Sword, 1);
                player.Inventory.EquipA(TreasureId.None);
                player.Inventory.EquipB(TreasureId.Sword);
                byte position = ages ? (byte)0x58 : (byte)0x57;
                var room = rooms.CurrentRoom;
                // use each game's real dungeon map chest after its subscribed reveal.
                FailIf(!rooms.TrySetTile(position, ChestDatabase.ClosedTile), $"{game}: no tile queue entry for the fixture chest.");
                var start = new Vector2((position & 0x0f) * 16 + 8.25f, (position >> 4) * 16 + 18.25f);
                player.WarpTo(start);
                player.Face(Vector2I.Up);

                var native = new BraceletRom(room, start, ObjectDirection.Up, player.Inventory.ActiveRing, game: game);
                native.LoadSave(rooms.SaveData);
                native.InitializeWalkingAnimation();
                native[0xcd00] = 1;
                native.SetNativeByte(ages ? 0xcc1b : 0xcc1a, 0x1a); // resident sword graphics
                native.SetNativeByte(memory.FieldAddress("wActiveGroup"), 4);
                native.SetNativeByte(memory.FieldAddress("wActiveRoom"), (byte)room.Id);
                native.SetNativeByte(memory.FieldAddress("wDungeonIndex"), (byte)rooms.CurrentDungeonIndex);

                var visibilityWrites = new List<string>();
                native.ObserveNativeWrite = (address, value, bank, pc) =>
                {
                    if (address == 0xd05a) visibilityWrites.Add($"${bank:x2}:${pc:x4}=${value:x2}@{session.Entities.FrameCounter}");
                };
                var app = new ApplicationValidationFixture(root);
                void Step(int keys, params string[] actions)
                {
                    app.StepLogicalUpdates(1, Vector2.Zero, held: actions, pressed: actions, batched: batched);
                    native.UpdateLinkItems(session.Entities.FrameCounter, keys);
                }
                Step(0);
                FailIf(!player.FacesTileWallForInteraction || (native[0xd033] & 0xc0) != 0xc0,
                    $"{game}: the fixture must face both collision probes of the actual chest.");
                Step(2, "item");
                FailIf(!player.IsAttacking || native[0xd200] == 0 || room.Layout[position] != ChestDatabase.ClosedTile,
                    $"{game}: the active B sword must precede the new A press.");
                session.Entities.ObjectGraphics.ClearResidentHeaders();
                int headers = memory.FieldAddress("wLoadedObjectGfx");
                for (int i = 0; i < 16; i++) native.SetNativeByte(headers + i, 0);
                byte beforeWall = native[0xd033], beforeVisibility = native[0xd01a];
                byte beforeAngle = native[0xd009], beforeSpeed = native[0xd010], beforeCollision = native[0xd024];
                var beforeMotion = TasObjectSlots.Capture(session,player,true).Slots["special"][0];
                FailIf(!beforeMotion.fields.TryGetValue("angle",out var a) || Convert.ToInt32(a)!=beforeAngle ||
                    !beforeMotion.fields.TryGetValue("speed",out var speed) || Convert.ToInt32(speed)!=beforeSpeed,
                    $"{game}: chest fixture must begin with a real matching prior motion publication.");
                Step(1, "attack");
                var afterMotion = TasObjectSlots.Capture(session,player,true).Slots["special"][0];
                FailIf(native[0xd009]!=beforeAngle || native[0xd010]!=beforeSpeed || native[0xd024]!=beforeCollision ||
                    !afterMotion.fields.TryGetValue("angle",out var angle) || Convert.ToInt32(angle)!=native[0xd009] ||
                    !afterMotion.fields.TryGetValue("speed",out var speedAfter) || Convert.ToInt32(speedAfter)!=native[0xd010] ||
                    !afterMotion.fields.TryGetValue("collision_type",out var collision) || Convert.ToInt32(collision)!=native[0xd024],
                    $"{game}: chest carry return must retain actual preceding motion and collision registers.");
                FailIf(native[0xd01a] != beforeVisibility || !player.NativeLinkVisibilityPublished ||
                    memory.ReadWramByte(0xd01a) != native[0xd01a],
                    $"{game}: chest carry return must retain the actual preceding visibility byte.");
                FailIf(native[0xd033] != beforeWall || !player.NativeWallProbeComparable ||
                    memory.ReadWramByte(0xd033) != native[0xd033],
                    $"{game}: chest carry return must retain the actual preceding wall register.");

                FailIf(native[0xcf00 + position] != ChestDatabase.OpenedTile || native[0xd041] != 0x60 ||
                    native[0xd042] != 0x33 || native[0xd043] != 2,
                    $"{game}: native tile dispatch must allocate INTERAC_TREASURE for the real dungeon map.");
                FailIf(room.Layout[position] != ChestDatabase.OpenedTile ||
                    !rooms.SaveData.HasRoomFlag(4, room.Id, OracleSaveData.RoomFlagItem) ||
                    memory.ReadField("wcca2") != native.ReadNativeByte(memory.FieldAddress("wcca2")) ||
                    memory.ReadField("wDisabledObjects") != native.ReadNativeByte(memory.FieldAddress("wDisabledObjects")),
                    $"{game}: A must open the chest before the active sword parent updates.");
                native.AdvanceInteractions(session.Entities.FrameCounter);
                byte graphic = native[0xd042];
                byte header = InteractionGraphicsHeaders.For(rooms.AssetRoot).Get(InteractionId.Treasure, graphic);
                FailIf(native[0xd044] != 1 || memory.ReadWramByte(0xd041) != InteractionId.Treasure ||
                    memory.ReadWramByte(0xd042) != graphic || memory.ReadWramByte(0xd044) != 1 ||
                    !Enumerable.Range(0, 8).Any(slot => memory.ReadWramByte(headers + slot * 2) == header) ||
                    !Enumerable.Range(0, 8).Any(slot => native.ReadNativeByte(headers + slot * 2) == header),
                    $"{game}: reserved chest state zero must load the same native treasure graphics header.");
                void CheckChestSlot()
                {
                    var slot = TasObjectSlots.Capture(session, player, true).Slots["interaction"][0];
                    foreach (var (field, offset) in new (string, int)[]
                    {
                        ("enabled",0), ("id",1), ("subid",2), ("state",4),
                        ("substate",5), ("visible_flags",0x1a),
                        ("var30",0x30), ("var31",0x31), ("var32",0x32), ("var33",0x33), ("var34",0x34), ("var35",0x35)
                    })
                        FailIf(!slot.fields.TryGetValue(field,out var value) || Convert.ToInt32(value) != native[0xd040 + offset],
                            $"{game}: reserved chest actual {field} {value}/ROM${native[0xd040 + offset]:x2}, physical port${memory.ReadWramByte(0xd040 + offset):x2} at substate {native[0xd045]}, counter {native[0xd046]}, frame {session.Entities.FrameCounter}; native visibility writers [{string.Join(", ", visibilityWrites)}].");
                    FailIf(memory.ReadWramByte(0xd043) != native[0xd043],
                        $"{game}: native treasure loading must retain its source subtype byte.");
                    if (native[0xd045] == 1)
                    {
                        FailIf(!slot.fields.TryGetValue("counter1",out var counter) || Convert.ToInt32(counter) != native[0xd046],
                            $"{game}: chest source countdown differs.");
                        if (native[0xd071] != TreasureSpawnMode.FromChestB)
                            foreach (var (field, offset) in new (string, int)[] { ("angle",9), ("speed",0x10) })
                                FailIf(!slot.fields.TryGetValue(field,out var value) || Convert.ToInt32(value) != native[0xd040 + offset],
                                    $"{game}: chest source rise {field} differs.");
                    }
                    FailIf(Convert.ToInt32(slot.fields["x_fixed"]) != (native[0xd04c] | native[0xd04d] << 8) ||
                        Convert.ToInt32(slot.fields["y_fixed"]) != (native[0xd04a] | native[0xd04b] << 8),
                        $"{game}: reserved chest source fractional rise differs.");
                }
                CheckChestSlot();
                FailIf(native[0xd071] != TreasureSpawnMode.FromChestB || native[0xd045] != 0 || native[0xd05a] != 0,
                    $"{game}: the actual map chest selects mode06, not the mode03 rise.");
                for (int visit = 0; visit < 32; visit++)
                {
                    app.StepLogicalUpdates(1, Vector2.Zero, batched: batched);
                    // Subsequent visits follow the actual order: interactions
                    // between item and post-item dispatch, not after it.
                    native.UpdateLinkItems(session.Entities.FrameCounter, 0, interactions: true);
                    CheckChestSlot();
                    if (visit < 14)
                        FailIf(native[0xd05a] != 0 || native[0xd046] != 14 - visit || root._scene.Dialogue.IsOpen,
                            $"{game}: the delayed map must stay invisible until the source countdown expires.");
                    if (visit == 14)
                        FailIf(native[0xd045] != 2 || native[0xd05a] != 0x80 || !root._scene.Dialogue.IsOpen ||
                            !player.Inventory.HasDungeonMap(rooms.CurrentDungeonIndex) || memory.ReadField("wLinkForceState") != 4 ||
                            memory.ReadField("wcc50") != 0x81,
                            $"{game}: source mode06 must grant the map and request the two-handed item-get pose on visit15.");
                }
            });
    }
}
