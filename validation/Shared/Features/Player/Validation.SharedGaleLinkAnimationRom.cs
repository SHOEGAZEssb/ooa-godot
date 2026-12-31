namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedGaleLinkAnimationRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                if (game == OracleGame.Ages) root.LoadDebugRoom(0, 0x33);
                else root._seasonsGameplay!.DebugTravel(0, 0x97);
                var session = root._gameplaySession!;
                var world = session.Entities;
                var player = root._scene.Player;
                var memory = session.Rooms.RuntimeState;
                world.Clear(); root._scene.Dialogue.Close();
                var point = new Vector2(80, 72);
                session.Rooms.CurrentRoom.SetPositionTileAndCollision(point, 0xa0, 0, 0);
                player.WarpTo(point); player.Face(Vector2I.Down);
                player.Inventory.EquipA(0); player.Inventory.EquipB(0);
                var native = new BraceletRom(session.Rooms.CurrentRoom, point, ObjectDirection.Down, 0xff, game:game);
                native.LoadSave(session.Rooms.SaveData);
                native.InitializeWalkingAnimation();
                native[0xcd00] = 1;
                var app = new ApplicationValidationFixture(root);
                // Execute real state00 on both sides so the source palette
                // and visibility being retained are independently known.
                player.ClearNativeLinkRegistersForRoomLoad();
                player.RequestNativeLinkInitialization();
                native[0xd004] = 0;
                app.StepLogicalUpdates(1, Vector2.Zero, batched:batched,
                    afterUpdate:() => native.UpdateLinkItems(world.FrameCounter, 0));
                FailIf(!player.NativeLinkOamPublished || !player.NativeLinkVisibilityPublished ||
                    memory.ReadWramByte(0xd01a) != native[0xd01a] ||
                    memory.ReadWramByte(0xd01b) != native[0xd01b] || memory.ReadWramByte(0xd01c) != native[0xd01c],
                    $"{game}: actual state00 visibility and palette must match before Gale capture.");
                // Run actual ordinary movement first; the source Gale
                // initializer must cancel nonzero planar speed and angle.
                app.StepLogicalUpdates(1, Vector2.Down, batched:batched,
                    afterUpdate:() => native.UpdateLinkItems(world.FrameCounter, 0x80));
                FailIf(native[0xd010] == 0 || native[0xd009] != 16 ||
                    player.NativeDispatchSpeed(1) != native[0xd010] || player.NativeDispatchAngle(1) != native[0xd009],
                    $"{game}: Gale fixture must begin with actual native down movement.");
                // The Gale child's capture publication requests state7 for the next Link visit.
                native[memory.FieldAddress("wLinkForceState")] = 7;
                memory.SetWramByte(0xd033, 0xa5);
                native[0xd033] = 0xa5;
                player.BeginGale();
                for (int visit = 1; visit <= 70; visit++)
                {
                    app.StepLogicalUpdates(1, Vector2.Zero, batched:batched, afterUpdate:() => native.UpdateLinkItems(world.FrameCounter, 0));
                    if (visit == 1)
                    {
                        FailIf(native[0xd004] != 7 || native[0xd005] != 0 || player.NativeDispatchState != native[0xd004] || player.NativeDispatchSubstate(7) != native[0xd005], $"{game}: native Gale capture must select state7 before its initializer.");
                        continue;
                    }
                    var physical = TasObjectSlots.Capture(session, player, true).Slots["special"][0];
                    FailIf(!player.NativeGaleRegistersRetained ||
                        Convert.ToInt32(physical.fields["collision_type"]) != native[0xd024] ||
                        Convert.ToInt32(physical.fields["var33"]) != native[0xd033] ||
                        Convert.ToInt32(physical.fields["angle"]) != native[0xd009] ||
                        Convert.ToInt32(physical.fields["speed"]) != native[0xd010],
                        $"{game}: Gale state7 actual collision, adjacent walls or movement at visit {visit} differ.");
                    foreach (var (field,address) in new (string,int)[]
                    {
                        ("visible_flags",0xd01a),("oam_flags_backup",0xd01b),("oam_flags",0xd01c)
                    })
                        FailIf(!physical.fields.TryGetValue(field,out var value) || Convert.ToInt32(value)!=native[address],
                            $"{game}: Gale spin must retain actual Link {field}, separately from flickering seed.");
                    if (visit == 2) FailIf(!player.NativeLinkCollisionTypePublished,
                        $"{game}: native state7 initialization must publish collisionType.");
                    FailIf(native[0xd004] != 7 || native[0xd005] != 1 || player.NativeDispatchState != native[0xd004] || player.NativeDispatchSubstate(7) != native[0xd005] || native[0xd030] != 3 ||
                           memory.ReadWramByte(0xd030) != native[0xd030] ||
                           memory.ReadWramByte(0xd031) != native[0xd031] ||
                           player.LinkAnimationCounter != native[0xd020] ||
                           memory.ReadWramByte(0xd022) != native[0xd022] || memory.ReadWramByte(0xd023) != native[0xd023],
                        $"{game} visit {visit}: Gale native spin state {native[0xd004]}/{native[0xd005]}, graphics {memory.ReadWramByte(0xd031):x2}/{native[0xd031]:x2}, counter {player.LinkAnimationCounter}/{native[0xd020]}.");
                }
            });
    }
}
