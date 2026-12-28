namespace Oracles;

public sealed partial class ValidationRoot
{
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
                    player.FinishCompanionMount(player.PrecisePosition, Vector2.Zero, ObjectDirection.Down, 0,
                        frames.Textures[graphic], frames.DamageTextures[graphic], frames.Offsets[graphic], parameter);
                    FailIf(!player.CompanionRideActive ||
                        player.NativeNormalStateForInteraction != (native[0xd004] == 1),
                        $"{game}: mounted Link must retain the original normal-state interaction gate.");
                    foreach (int address in new[] { 0xd020, 0xd030, 0xd031 })
                        FailIf(memory.ReadWramByte(address) != native[address],
                            $"{game}: native mounted Link byte ${address:x4} {memory.ReadWramByte(address):x2}/{native[address]:x2}.");
                }
            });
    }
}
