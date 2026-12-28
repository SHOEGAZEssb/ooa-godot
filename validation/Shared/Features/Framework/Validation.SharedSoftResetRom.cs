namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedSoftResetRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        {
            var native = new FrontendRom(game);
            foreach (byte value in new byte[] { 0x00, 0x0e, 0x0f, 0x1f, 0x2f, 0xff })
            {
                FailIf(native.ResetFromPhysicalPoll(value, 1) != (value == 0x0f),
                    $"{game}: native exact physical reset chord mismatch.");
                FailIf(native.ResetFromPhysicalPoll(value, 0) || native.ResetFromPhysicalPoll(value, 0x80),
                    $"{game}: reset must be suppressed before the native intro enables inputs.");
            }
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var app = new ApplicationValidationFixture(root);
                var session = root._gameplaySession!;
                var initial = root.FileSlotSnapshot(0, game);
                root._saveData.SetRoomFlag(4, 0x14, 0x20);
                var random = root._random.CaptureState();
                int writes = root._saveWriteRequests;
                string[] chord = ["attack", "item", "map", "inventory"];
                app.Step(1, Vector2.Zero, held: chord, pressed: chord, batched: batched);
                FailIf(root._gameplaySession is not null || root._frontendIntro?.Stage != FrontendIntroStage.Capcom ||
                    root._frontendIntro.State != 1 || root._frontendIntro.InputsEnabled,
                    $"{game}: physical reset must dispatch the new intro on the same update.");
                var after = root._random.CaptureState();
                FailIf(root._saveWriteRequests != writes || !root.FileSlotSnapshot(0, game).SequenceEqual(initial) ||
                    after.Rng1 != random.Rng1 || after.Rng2 != random.Rng2 || after.Calls != random.Calls,
                    $"{game}: soft reset must preserve committed file bytes and the native RNG stream.");
                var intro = root._frontendIntro;
                app.Step(1, Vector2.Zero, held: chord, batched: batched);
                FailIf(!ReferenceEquals(root._frontendIntro, intro) || root._frontendIntro!.InputsEnabled,
                    $"{game}: holding reset during the boot logo must not restart it.");
            });
        }
    }
}
