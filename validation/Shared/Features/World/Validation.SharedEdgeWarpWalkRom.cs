namespace Oracles;

public sealed partial class ValidationRoot
{
    private void ValidateSharedEdgeWarpWalkRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                bool ages = game == OracleGame.Ages;
                if (ages) root.LoadDebugRoom(4, 0xbb);
                else root._seasonsGameplay!.DebugTravel(0, 0xd9);
                var session = root._gameplaySession!;
                var room = session.Rooms.CurrentRoom;
                var player = root._scene.Player;
                var memory = session.Rooms.RuntimeState;
                var transitions = session.Transitions;
                session.Entities.Clear();
                player.ClearNativeItemParents();
                player.Inventory.EquipA(0);
                player.Inventory.EquipB(0);
                player.Inventory.SetScriptedActiveRing(0xff);
                var direction = ages ? Vector2I.Down : Vector2I.Up;
                int nativeDirection = ages ? ObjectDirection.Down : ObjectDirection.Up;
                Vector2 lip = ages
                    ? new Vector2(120 + 0x94 / 256f, ScreenBoundaryController.Bottom(room) + 0x88 / 256f)
                    : new Vector2(67 + 0x94 / 256f, 6 + 0x88 / 256f);
                FailIf(!WarpDatabase.For(session.Rooms.AssetRoot).TryGetEdgeWarp(session.Rooms.ActiveGroup,
                    room.Id, direction, lip, out var warp) || warp.SourceTransition != WarpSourceTransition.LeaveScreen,
                    $"{game}: test must use an imported walking edge.");
                player.WarpTo(lip);
                player.Face(direction);
                var rom = new BraceletRom(room, lip, nativeDirection, 0xff, game: game);
                rom.LoadSave(session.Rooms.SaveData);
                rom.InitializeWalkingAnimation();
                rom.SetNativeByte(memory.FieldAddress("wActiveRoom"), (byte)room.Id);
                rom.SetNativeByte(memory.FieldAddress("wActiveGroup"), (byte)session.Rooms.ActiveGroup);
                rom[0xcd00] = 1;
                rom[0xcd04] = 2;
                rom[0xcd0c] = (byte)(room.Width - 6);
                rom[0xcd0d] = (byte)(room.Height - 7);
                rom.SetNativeByte(memory.FieldAddress("wEnteredWarpPosition"), 0xff);
                memory.SetField("wScrollMode", 1);

                void Check(int visit)
                {
                    int x = (int)(player.PrecisePosition.X * 256) & 0xffff;
                    int y = (int)(player.PrecisePosition.Y * 256) & 0xffff;
                    FailIf(x != rom.Word(0xd00c) || y != rom.Word(0xd00a) ||
                        player.LinkAnimationCounter != rom[0xd020] ||
                        player.NativeNormalStateForInteraction != (rom[0xd004] == 1) ||
                        memory.ReadWramByte(0xd031) != rom[0xd031],
                        $"{game}/batch{batched}/edge visit{visit}: Link {x:x4}/{y:x4} cursor " +
                        $"{memory.ReadWramByte(0xd031):x2}/{player.LinkAnimationCounter}; ROM " +
                        $"{rom.Word(0xd00c):x4}/{rom.Word(0xd00a):x4} {rom[0xd031]:x2}/{rom[0xd020]}.");
                    foreach (string field in new[] { "wScrollMode", "wLinkForceState", "wDisabledObjects" })
                        FailIf(memory.ReadField(field) != rom.ReadNativeByte(memory.FieldAddress(field)),
                            $"{game}/batch{batched}/edge visit{visit}: {field} differs.");
                }

                // At a legal edge warp coordinate but not yet beyond the
                // threshold, neither selector may treat the room as exited.
                transitions.CommitRoomExit(player);
                rom.SelectScreenEdgeWarp();
                FailIf(transitions.IsTransitioning || rom.ReadNativeByte(memory.FieldAddress("wLinkForceState")) != 0,
                    $"{game}: a clamped position alone must not select an edge warp.");

                var app = new ApplicationValidationFixture(root);
                bool selected = false;
                for (int visit = 0; visit <= 16; visit++)
                {
                    int phase = visit;
                    app.Step(1, visit == 0 ? (Vector2)direction : Vector2.Zero, batched: batched, afterUpdate: () =>
                    {
                        rom.UpdateLinkItems(session.Entities.FrameCounter, phase == 0 ? ages ? 0x80 : 0x40 : 0);
                        if (phase == 0)
                        {
                            rom.AdvanceScreenBoundary();
                            rom.SelectScreenEdgeWarp();
                            selected = rom.ReadNativeByte(memory.FieldAddress("wLinkForceState")) == Player.WarpingState;
                            FailIf(!selected || !transitions.IsTransitioning,
                                $"{game}: outward approach must select the imported warp on this object tail.");
                        }
                        Check(phase);
                    });
                }
                FailIf(!selected || !transitions.IsTransitioning || session.Rooms.CurrentRoom.Id != room.Id,
                    $"{game}: source walk must remain in the old room for all fifteen moves.");
            });
    }
}
