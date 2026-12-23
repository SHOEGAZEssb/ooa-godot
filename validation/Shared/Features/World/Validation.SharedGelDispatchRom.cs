namespace Oracles;

public sealed partial class ValidationRoot
{
    private void ValidateSharedGelDispatchRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, _) =>
            {
                var session = root._gameplaySession!;
                var room = session.Rooms.CurrentRoom;
                var definition = EnemyDefinitionDatabase.For(room.AssetRoot).Get(EnemyId.Gel);
                var ages = game == OracleGame.Ages;
                var seed = new OracleRandom().CaptureState() with { Rng1 = 0xca, Rng2 = 0x42 };
                var random = new OracleRandom();
                random.RestoreState(seed);
                var native = new LinkCollisionRom(game: game);
                var properties = ages ? 0xfdd4b : 0xfdd71;
                var graphics = ages ? 0xcc08 : 0xcc07;
                native[graphics] = ValidationRom.LoadCleanUs(game).Span[properties + EnemyId.Gel * 4];
                native[graphics + 1] = 1;
                native[0xff94] = seed.Rng1;
                native[0xff95] = seed.Rng2;
                native[0xcd00] = 0x08; // only state-zero enemies are eligible during this scroll.
                var target = new Vector2(32, 56);
                var targetAddress = ages ? 0xffb0 : 0xffae;
                native[targetAddress] = (byte)target.Y;
                native[targetAddress + 1] = (byte)target.X;

                var gels = new GelCharacter[3];
                for (var i = 0; i < gels.Length; i++)
                {
                    var position = new Vector2(72 + 16 * i, 56);
                    var slot = 0xd080 + i * 0x100;
                    native[slot] = 1;
                    native[slot + 1] = EnemyId.Gel;
                    native.Word(slot + 10, (int)position.Y * 256);
                    native.Word(slot + 12, (int)position.X * 256);
                    var gel = gels[i] = new GelCharacter();
                    root.AddChild(gel);
                    gel.Initialize(definition, room, position, random);
                    FailIf(!gel.InitializationPending || gel.Visible || gel.CollisionEnabled || gel.Health != native[slot + 0x29] || random.Calls != seed.Calls,
                        $"{game}: allocating $43 must not initialize it before object dispatch.");
                }
                try
                {
                    for (var tick = 0; tick <= 17; tick++)
                    {
                        if (tick == 2) native[0xcd00] = 0;
                        native.Call(ages ? 0x2ea5 : 0x2e86, bank: 0, restoresBank: false);
                        foreach (var gel in gels)
                        {
                            if (tick < 2) gel.InitializeStateZero();
                            else gel.UpdateFrame(new(120, 56), 0x08, false, target);
                        }
                        var result = random.CaptureState();
                        FailIf(result.Rng1 != native[0xff94] || result.Rng2 != native[0xff95] ||
                            result.Calls - seed.Calls != native.RandomUpdates,
                            $"{game}: $43 ordered common and state-$08 random draws differ at update {tick}.");
                        for (var i = 0; i < gels.Length; i++)
                        {
                            var slot = 0xd080 + i * 0x100;
                            var gel = gels[i];
                            FailIf((int)gel.State != native[slot + 4] || gel.Health != native[slot + 0x29] ||
                                gel.NativeStandardRandom != native[slot + 0x3d] || gel.Counter1 != native[slot + 6] ||
                                gel.Angle != native[slot + 9] || !gel.Visible ||
                                gel.CollisionEnabled != ((native[slot + 0x24] & 0x80) != 0),
                                $"{game}: $43 slot {i} state/counter/angle differs at update {tick}.");
                        }
                    }

                    // Stage immediately after the latch initializer. The enemy
                    // follows Link's high bytes, not his fractional position.
                    const int first = 0xd080;
                    var heldGel = gels[0];
                    heldGel.Position = new(72 + 13f / 256, 56 + 73f / 256);
                    native.Word(first + 10, (56 << 8) | 73);
                    native.Word(first + 12, (72 << 8) | 13);
                    heldGel.QueueLinkContact();
                    heldGel.UpdateFrame(new(120, 56), 0x08, false);
                    native[first + 4] = (byte)GelState.Attached;
                    native[first + 7] = 120;
                    native[first + 0x24] &= 0x7f;
                    native[0xd00b] = 56;
                    native[0xd00d] = 120;
                    native[0xcc00] = 1;
                    native.Call(ages ? 0x2ea5 : 0x2e86, bank: 0, restoresBank: false);
                    heldGel.UpdateFrame(new(120, 56), 0x08, false);
                    FailIf(heldGel.Counter2 != native[first + 7] ||
                        (int)(heldGel.Position.X * 256) != native.Word(first + 12) ||
                        (int)(heldGel.Position.Y * 256) != native.Word(first + 10) ||
                        native[ages ? 0xcc61 : 0xcc7c] != 0x20,
                        $"{game}: attachment must retain the Gel's fractional bytes and publish only the native translation lock.");

                    foreach (var linkAngle in new[] { 0x06, 0xff })
                    {
                        heldGel.SetStateForValidation(GelState.Attached, counter2: 1);
                        native[first + 4] = (byte)GelState.Attached;
                        native[first + 7] = 1;
                        native[0xd009] = (byte)linkAngle;
                        var rng = random.CaptureState();
                        native[0xff94] = rng.Rng1;
                        native[0xff95] = rng.Rng2;
                        // No other actor may consume RNG in this release probe.
                        native[first + 0x100] = native[first + 0x200] = 0;
                        native.Call(ages ? 0x2ea5 : 0x2e86, bank: 0, restoresBank: false);
                        heldGel.UpdateFrame(new(120, 56), linkAngle, false);
                        var after = random.CaptureState();
                        FailIf((int)heldGel.State != native[first + 4] || heldGel.Angle != native[first + 9] ||
                            after.Rng1 != native[0xff94] || after.Rng2 != native[0xff95],
                            $"{game}: a Gel must hop away from Link's exact movement angle {linkAngle:x2}, or draw RNG when idle.");
                    }
                }
                finally
                {
                    foreach (var gel in gels) gel.Free();
                }
            });
    }
}
