namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedKeeseFlightRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, _) =>
            {
                var room = root._gameplaySession!.Rooms.CurrentRoom;
                var database = KeeseDatabase.For(room.AssetRoot);
                FailIf(!database.TryGetDefinition(default(RoomObjectRecord) with { Id = EnemyId.Keese }, out var definition),
                    $"{game}: missing native Keese subid $00.");
                foreach ((byte high, byte frame) in new (byte, byte)[] { (0x2a, 0), (0x2b, 0), (0x2a, 1) })
                {
                    var random = new OracleRandom();
                    var keese = new KeeseCharacter();
                    root.AddChild(keese);
                    try
                    {
                        var start = new Vector2(72, 48);
                        keese.Initialize(definition, room, start, random);
                        keese.InitializeStateZero();
                        for (int i = 0; i < database.KeeseState.InitialRestFrames; i++)
                            keese.UpdateFrame(start, 0);
                        FailIf(keese.State != KeeseState.Moving || keese.Angle == 0x19,
                            "The staged Keese must be moving with a different angle before the draw.");

                        // $2ab3 is the RNG state for d0 on Seasons update 10801.
                        // A neighboring high byte and an odd playtime are controls.
                        var snapshot = random.CaptureState() with { Rng1 = 0xb3, Rng2 = high };
                        random.RestoreState(snapshot);
                        var rom = new LinkCollisionRom(game: game);
                        rom[game == OracleGame.Ages ? 0xffae : 0xffac] = 0x80; // hActiveObjectType
                        rom[0xff94] = snapshot.Rng1;
                        rom[0xff95] = snapshot.Rng2;
                        rom[0xcc00] = frame;
                        rom[0xd084] = (byte)KeeseState.Moving;
                        rom[0xd086] = (byte)keese.Counter1;
                        rom[0xd089] = (byte)keese.Angle;
                        rom.Word(0xd08a, (int)start.Y * 256);
                        rom.Word(0xd08c, (int)start.X * 256);
                        rom[0xd090] = (byte)keese.Speed;
                        rom[0xd0a0] = 2; // native animation remains on the current cell.
                        rom.Call(game == OracleGame.Ages ? 0x477a : 0x4799,
                            bank: game == OracleGame.Ages ? 0x0e : 0x0d);

                        keese.UpdateFrame(start, frame);
                        var result = random.CaptureState();
                        FailIf(keese.Angle != rom[0xd089] || (high == 0x2a && frame == 0 && rom[0xd089] != 0x19) ||
                            keese.Counter1 != rom[0xd086] || result.Rng1 != rom[0xff94] || result.Rng2 != rom[0xff95] ||
                            (int)(keese.Position.X * 256) != rom.Word(0xd08c) ||
                            (int)(keese.Position.Y * 256) != rom.Word(0xd08a),
                            $"{game}: Keese draw at playtime {frame}, seed ${high:x2}b3, returned angle ${keese.Angle:x2} vs ROM ${rom[0xd089]:x2}.");
                    }
                    finally { keese.Free(); }
                }
            });
    }
}
