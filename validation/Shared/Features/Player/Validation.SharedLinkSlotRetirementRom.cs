namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedLinkSlotRetirementRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var player = root._scene.Player;
                var rooms = session.Rooms;
                var native = new LinkCollisionRom(bankedStack: true, game: game);
                native[0xd000] = 3;
                FailIf(!player.NativeObjectSlotAllocated, $"{game}: a playable Link must own its reserved slot.");
                player.ApplyInteractionInvincibility(0x80);
                player.PublishNativeHarmlessContact(player.Position - Vector2.Right * 8);
                native[0xd029] = 1;
                native[0xd02a] = 1;
                native[0xd02b] = 0x80;
                native[0xd02c] = 8;
                native.Call(game == OracleGame.Ages ? 0x35ba : 0x353c, bank: 0);
                player.ClearLinkObjectForCutscene();
                FailIf(player.NativeObjectSlotAllocated != (native[0xd000] != 0) || player.NativeLinkEnabled != native[0xd000] || player.Visible,
                    $"{game}: clearLinkObject must retire the reserved slot, not just its node visibility.");

                FailIf(player.NativeDamageAccumulator != native[0xd029] ||
                    player.NativeContactSignal != (native[0xd02a] != 0) ||
                    unchecked((byte)(int)player.InvincibilityFrames) != native[0xd02b] ||
                    player.NativeKnockbackAngle != native[0xd02c] ||
                    player.KnockbackFrames != native[0xd02d],
                    $"{game}: clearLinkObject must clear managed damage and recoil registers.");
                var memory = rooms.RuntimeState;
                FailIf(player.NativeLinkCollisionRadiiPublished || memory.ReadWramByte(0xd026) != native[0xd026] ||
                    memory.ReadWramByte(0xd027) != native[0xd027], $"{game}: retiring Link clears its collision geometry.");
                native[memory.FieldAddress("wLinkObjectIndex")] = 0xd0;
                native[memory.FieldAddress("wScrollMode")] = 1;
                native[memory.FieldAddress("wScreenTransitionBoundaryX")] = (byte)(rooms.CurrentRoom.Width - 6);
                native[memory.FieldAddress("wScreenTransitionBoundaryY")] = (byte)(rooms.CurrentRoom.Height - 6);
                native.Call(0x4105, bank: 1); // screenTransitionState2, both games
                ScreenBoundaryController.ClampRetiredLink(player, rooms.CurrentRoom);
                FailIf(player.NativeObjectSlotAllocated || player.PrecisePosition !=
                    new Vector2(native[0xd00d], native[0xd00b]),
                    $"{game}: a full object pass must clamp retired Link without allocating him.");

                var destination = new WarpDestinationRom(game);
                destination.Apply(rooms.ActiveGroup, rooms.CurrentDungeonIndex,
                    0x80 | rooms.ActiveGroup, rooms.CurrentRoom.Id, 0x44);
                player.WarpTo(destination.Position);
                FailIf(player.NativeObjectSlotAllocated != destination.LinkAllocated ||
                    !player.NativeObjectSlotAllocated || player.NativeLinkEnabled != destination.LinkEnabled || player.PrecisePosition != destination.Position ||
                    player.Visible != destination.LinkVisible,
                    $"{game}: destination allocation must retain the native hidden state until Link's first object visit.");

                native[0xd000] = 3;
                native[0xd00b] = (byte)destination.Position.Y;
                native[0xd00d] = (byte)destination.Position.X;
                native.Call(game == OracleGame.Ages ? 0x49e4 : 0x499d, bank: 5);
                var app = new ApplicationValidationFixture(root);
                app.Step(1, Vector2.Zero, batched: batched);
                FailIf(player.Visible != ((native[0xd01a] & 0x80) != 0) || !player.Visible || player.NativeLinkEnabled != native[0xd000],
                    $"{game}: Link's initial object visit must publish visibility.");
                FailIf(player.NativeDamageAccumulator != native[0xd029],
                    $"{game}: Link state00 must initialize fractional damage.");
                var captured = TasObjectSlots.Capture(session, player, true).Slots["special"][0];
                FailIf(!player.NativeLinkCollisionRadiiPublished ||
                    captured.fields["collision_radius_y"] is not int radiusY || radiusY != native[0xd026] ||
                    captured.fields["collision_radius_x"] is not int radiusX || radiusX != native[0xd027],
                    $"{game}: Link state00 must publish the actual collision radii used in the object collision pass.");
                FailIf(!player.NativeLinkCollisionTypePublished || captured.fields["collision_type"] is not int collisionType ||
                    collisionType != native[0xd024], $"{game}: Link state00 must publish the actual collision type byte.");
                FailIf(!player.NativeLinkOamPublished || captured.fields["oam_flags_backup"] is not int backup || backup != native[0xd01b] ||
                    captured.fields["oam_flags"] is not int flags || flags != native[0xd01c] ||
                    captured.fields["oam_tile_base"] is not int tileBase || tileBase != native[0xd01d],
                    $"{game}: state00 must initialize the actual imported Link OAM attributes.");
                FailIf(captured.fields["var35"] is not int stroke || stroke != native[0xd035],
                    $"{game}: actual state-zero initializer must publish its retained flipper-state register.");
                FailIf(!player.NativeLinkVisibilityPublished || memory.ReadWramByte(0xd01a) != native[0xd01a],
                    $"{game}: Link state00 must publish the actual full visibility byte.");
                // Stage identical positive and negative counters, then run
                // the normal application's post-Link update and the actual
                // original helper. Cover active flash, terminal restore and
                // zero-counter retention on each imported game.
                session.Entities.Clear();
                foreach (int duration in new[] { 10, -10 })
                {
                    if (duration < 0) player.ApplyInteractionInvincibility(-duration);
                    else
                    {
                        player.SetNativeContactRecoilCounters(duration);
                        player.ClearInteractionKnockback();
                    }
                    native[0xd02b] = unchecked((byte)duration);
                    bool flashed = false;
                    for (int visit = 0; visit < 12; visit++)
                    {
                        app.Step(1, Vector2.Zero, batched: batched);
                        native[0xcc00] = unchecked((byte)session.Entities.FrameCounter);
                        native.Call(game == OracleGame.Ages ? LinkCollisionRom.Invincibility : 0x4237, bank: 5);
                        var physical = TasObjectSlots.Capture(session, player, true).Slots["special"][0];
                        FailIf(unchecked((byte)(int)player.InvincibilityFrames) != native[0xd02b] ||
                            physical.fields["oam_flags_backup"] is not int liveBackup || liveBackup != native[0xd01b] ||
                            physical.fields["oam_flags"] is not int liveFlags || liveFlags != native[0xd01c] ||
                            physical.fields["oam_tile_base"] is not int liveTileBase || liveTileBase != native[0xd01d],
                            $"{game}: actual Link palette/tiles and invincibility duration {duration}, visit {visit} differ.");
                        FailIf(physical.fields["var35"] is not int retainedStroke || retainedStroke != native[0xd035],
                            $"{game}: normal motion and invincibility must retain the actual initialized flipper-state register.");
                        flashed |= native[0xd01c] == 0x0d;
                    }
                    FailIf(flashed != (duration > 0) || native[0xd01c] != native[0xd01b],
                        $"{game}: positive invincibility flashes and both countdowns restore the native backup.");
                }
            });
    }
}
