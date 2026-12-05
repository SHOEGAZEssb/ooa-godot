using Oracle.Core;
using System.Security.Cryptography;

internal static class PrologueChecks
{
    internal static void Verify(string directory)
    {
        var gateFrames = new[] { 528, 481, 458, 435, 412 };
        foreach (var game in Enum.GetValues<Game>())
        {
            var name = game.ToString().ToLowerInvariant();
            var firstSegment = new[] { 559, 512, 489, 466, 443 };
            for (byte speed = 0; speed < 5; speed++)
            {
                var prefix = Path.Combine(directory, $"{name}-prologue-{speed}");
                var presentation = ProloguePresentation.Read(File.OpenRead(prefix + ".orpr"), game, speed);
                var ages = game == Game.Ages;
                Check(presentation.SegmentCount == 2, "one native dialogue gate");
                Check(presentation.Landing == new PrologueLanding(new(0, ages ? (byte)0x8a : (byte)0x97),
                    new(0x4800, ages ? (ushort)0x3800 : (ushort)0x4800), 2, 0), "initial room and Link pose");
                Check(presentation.Hud.Length == 5120 && presentation.Hud.Any(value => value != 0), "native new-game HUD");
                var lengths = new int[presentation.SegmentCount];
                for (byte part = 0; part < lengths.Length; part++)
                {
                    using var clip = new StartupClip(File.OpenRead(prefix + $"-{part}.orsv"), game, part);
                    Check(clip.Length == (part == 0 ? firstSegment[speed] : ages ? 339 : 876), "original scene timing");
                    lengths[part] = clip.Length;
                    while (clip.Position < clip.Length)
                        clip.Advance();
                }
                using (var audioBytes = File.OpenRead(prefix + ".orpa"))
                {
                    var track = PrologueAudio.Read(audioBytes, game, speed, presentation.SegmentCount);
                    track.ValidateLengths(lengths);
                    var state = new RoomAudio();
                    var letters = 0;
                    for (var frame = 1; frame <= lengths[0]; frame++)
                    {
                        track.Apply(state, 0, frame);
                        Check(state.Music == (frame < 4 ? 0 : 0x0d), "original rolling prologue score");
                        letters += state.Effects.Count(command => command == 0x66);
                        if (frame > gateFrames[speed])
                            Check(state.Effects.Count == 0, "the native wait does not replay textbox effects");
                    }
                    Check(state.MusicRevision == 1 && letters == (speed <= 2 ? 20 : 11), "one score start and all native letter blips");
                    var soundUpdates = new List<(int, byte)>();
                    for (var frame = 1; frame <= lengths[1]; frame++)
                    {
                        track.Apply(state, 1, frame);
                        Check(frame >= 125 || state.Music == 0x0d && state.MusicRevision == 1,
                            "confirmation does not restart the score");
                        soundUpdates.AddRange(state.Effects.Select(command => (frame, command)));
                        if (frame == 125)
                            Check(state.Music == 0 && state.MusicRevision == 2, "native prologue score stop");
                    }
                    Check(soundUpdates.SequenceEqual(ages
                        ? new[] { (3, (byte)0x91), (142, (byte)0x95), (325, (byte)0x87) }
                        : new[] { (3, (byte)0x91), (140, (byte)0x95), (532, (byte)0x50), (575, (byte)0x53) }),
                        "native post-confirmation sound timing");
                    Check(ages ? state.Music == 0 : state is { Music: 8, MusicVolume: 1, MusicRevision: 3 },
                        "native soundtrack state entering the first room");
                    foreach (var command in track.SoundAssets)
                    {
                        using var sound = File.OpenRead(Path.Combine(directory, $"{name}-sound-{command:x2}.orau"));
                        _ = NativeSoundClip.Read(sound, game, command);
                    }
                }
                var firstPress = new PrologueSequence(lengths);
                var gateFrame = gateFrames[speed];
                for (var i = 0; i < gateFrame - 1; i++)
                    firstPress.Tick(FrontendInput.None);
                Check(!firstPress.Waiting, "the native textbox does not accept a button one update early");
                firstPress.Tick(FrontendInput.None);
                Check(firstPress.Waiting && firstPress.Frame == gateFrame, "A/B enabled before the captured cursor tail");
                firstPress.Tick(FrontendInput.A);
                Check(firstPress.Segment == 1 && firstPress.Frame == 1, "A accepted on the first native input update");

                var sequence = new PrologueSequence(lengths);
                for (var i = 0; i < lengths[0] + 30; i++)
                    sequence.Tick(FrontendInput.A);
                Check(sequence.Waiting && sequence.Segment == 0 && sequence.Frame == lengths[0] && !sequence.Complete, "a held A does not skip the dialogue");
                sequence.Tick(FrontendInput.None);
                sequence.Tick(FrontendInput.Start | FrontendInput.Right);
                Check(sequence.Waiting, "non-dialogue controls do not dismiss the story");
                sequence.Tick(FrontendInput.B);
                Check(sequence.Segment == 1 && sequence.Frame == 1, "fresh A or B advances");
                for (var i = 1; i < lengths[1]; i++)
                    sequence.Tick(FrontendInput.None);
                Check(!sequence.Complete, "draw the last scene frame");
                sequence.Tick(FrontendInput.None);
                Check(sequence.Complete, "handoff after final fade");

                void Check(bool success, string field)
                {
                    if (!success)
                        throw new InvalidDataException($"Native {game} opening at speed {speed + 1} differs: {field}.");
                }
            }
        }
        var wagon = RoomVramPatch.Read(File.OpenRead(Path.Combine(directory, "seasons-room-vram-0097-0.orvp")),
            Game.Seasons, new(0, 0x97), 0);
        var screen = new byte[160 * 128 * 3];
        wagon.ApplyRgb(screen, 160, 128);
        var background = Convert.ToHexStringLower(SHA256.HashData(screen));
        if (wagon.InactiveAfterStoryFlag != 0x0a ||
            background != "2b6eb24c2019269a7a6e1088ef7a511e1bfe28a0f2e9d2e9e362dd0122900d0d")
            throw new InvalidDataException("The wagon patch must match native background tiles without transient sprites.");
        var collisions = wagon.ApplyCollision(RoomCollision.FromTiles(new byte[192]));
        foreach (var cell in new[] { 0x55, 0x56, 0x65, 0x66 })
            if (collisions.Tiles[cell] != 15)
                throw new InvalidDataException("The wagon must keep its original four solid cells.");
    }
}
