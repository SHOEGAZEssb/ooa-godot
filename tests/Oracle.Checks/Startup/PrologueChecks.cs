using Oracle.Core;

internal static class PrologueChecks
{
    internal static void Verify(string directory)
    {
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
                var sequence = new PrologueSequence(lengths);
                for (var i = 0; i < lengths[0] + 30; i++)
                    sequence.Tick(FrontendInput.A);
                Check(sequence.Waiting && sequence.Segment == 0 && !sequence.Complete, "a held A does not skip the dialogue");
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
        if (wagon.InactiveAfterStoryFlag != 0x0a ||
            !screen.AsSpan(40 * 3, 40 * 3).ContainsAnyExcept((byte)0) ||
            !screen.AsSpan((80 * 160 + 80) * 3, 32 * 3).ContainsAnyExcept((byte)0))
            throw new InvalidDataException("Missing the native conditional pre-intro wagon graphics.");
    }
}
