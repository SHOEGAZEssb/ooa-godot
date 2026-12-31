namespace Oracles;

public sealed partial class ValidationRoot
{
    private static void CompareNormalVehicleRiderGeometry(GameplaySession session, Player link, Func<int, byte> read, string scenario)
    {
        var memory = session.Rooms.RuntimeState;
        FailIf(!link.NativeMountedLinkRetainsNormalObject,
            $"{scenario}: native vehicle must retain initialized D0 owner (ID {link.NativeDispatchId}, state {link.NativeDispatchState}, " +
            $"index {memory.ReadField("wLinkObjectIndex"):x2}, D1 ID {memory.ReadWramByte(0xd101):x2}, palette {link.NativeLinkOamPublished}, radii {link.NativeLinkCollisionRadiiPublished}).");
        var slot = TasObjectSlots.Capture(session, link, true).Slots["special"][0];
        foreach (var (field, offset) in new (string, int)[]
        {
            ("oam_flags", 0x1c), ("oam_flags_backup", 0x1b), ("oam_tile_base", 0x1d),
            ("collision_radius_y", 0x26), ("collision_radius_x", 0x27)
        })
            FailIf(!slot.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != read(0xd000 + offset),
                $"{scenario}: mounted normal Link {field} {value}/{read(0xd000 + offset):x2} differs.");
        // The known movement register used by item children survives the
        // vehicle's normal direction path and physical post-copy.
        if (link.NativePlanarMotionPublished)
            foreach (var (field, offset) in new (string, int)[] { ("angle", 9), ("speed", 0x10) })
                FailIf(!slot.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != read(0xd000 + offset),
                    $"{scenario}: retained native rider {field} {value}/{read(0xd000 + offset):x2} differs.");
    }

    [Godot.IgnoreMember]
    private void ValidateSharedMountedLinkPoseRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, _) =>
            {
                var session = root._gameplaySession!;
                var player = root._scene.Player;
                var memory = session.Rooms.RuntimeState;
                var visual = new CompanionVisualDatabase(session.Rooms.AssetRoot, SpecialObjectId.Ricky);
                var frames = CompanionLinkFrames.Load(visual.AssetRoot, visual.LinkSprite, visual.LinkPalette,
                    visual.LinkFrames, visual.LinkSourceOffsets);
                foreach (byte parameter in new byte[] { 0x02, 0x85 })
                {
                    var native = new LinkCollisionRom(bankedStack: true, game: game);
                    // Stage the exact shared companionFinalizeMounting boundary:
                    // Link's finished jump cursor survives setLinkID/state0.
                    player.BeginCompanionMount(player.PrecisePosition);
                    LinkNativeAnimationDatabase.For(session.Rooms.AssetRoot).Set(memory, 0x18);
                    native.Call(game == OracleGame.Ages ? 0x2b0a : 0x2a51, bank: 0, accumulator: 0x18);
                    memory.SetWramByte(0xd020, 0x7c); native[0xd020] = 0x7c;
                    memory.SetWramByte(0xd031, 0x80); native[0xd031] = 0x80;
                    native[0xd000] = 3; native[0xd001] = 9; native[0xd004] = 0;
                    native[0xd100] = 3; native[0xd101] = SpecialObjectId.Ricky; native[0xd121] = parameter;
                    native.Call(game == OracleGame.Ages ? 0x6313 : 0x628b, bank: 5);
                    int graphic = parameter & 0x3f;
                    // setLinkID was already staged on the native side; the
                    // managed prior owner's payload must retire at mount.
                    foreach (int offset in new[] {2, 3, 5})
                        memory.SetWramByte(0xd000 + offset, (byte)(0x40 + offset));
                    player.FinishCompanionMount(player.PrecisePosition, Vector2.Zero, ObjectDirection.Down, 0,
                        frames.Textures[graphic], frames.DamageTextures[graphic], frames.Offsets[graphic], parameter);
                    var slot = TasObjectSlots.Capture(session, player, true).Slots["special"][0];
                    FailIf(!player.CompanionRideActive || player.NativeDispatchId != native[0xd001] ||
                        !slot.fields.TryGetValue("id", out var id) || Convert.ToInt32(id) != native[0xd001] ||
                        !slot.fields.TryGetValue("state", out var state) || Convert.ToInt32(state) != native[0xd004] ||
                        player.NativeNormalStateForInteraction != (native[0xd004] == 1),
                        $"{game}: mounted Link must retain the original normal-state interaction gate.");
                    foreach (int address in new[] { 0xd002, 0xd003, 0xd005, 0xd020, 0xd030, 0xd031 })
                        FailIf(memory.ReadWramByte(address) != native[address],
                            $"{game}: native mounted Link byte ${address:x4} {memory.ReadWramByte(address):x2}/{native[address]:x2}.");
                }
            });
    }
}
