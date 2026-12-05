using System.Security.Cryptography;
using System.Buffers.Binary;
using Oracle.Core;

internal static class GameplayAudioChecks
{
    internal static void Verify(string directory)
    {
        VerifyEffectResampling();
        foreach (var game in new[] { Game.Ages, Game.Seasons })
        {
            var name = game.ToString().ToLowerInvariant();
            var bytes = File.ReadAllBytes(Path.Combine(directory, name + "-room-music.ormu"));
            var expected = game == Game.Ages
                ? "92e54115bb72aa21616e5576e173147adc9575dffcd9ecf2bf6a3847f2012eae"
                : "dbf29d64fff1976ce9369364695b621b285fb75017a0adbde65498aae68a5df0";
            Check(Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant() == expected, "native assignment bytes");
            var catalog = RoomMusicCatalog.Read(new MemoryStream(bytes), game);
            var (outside, same, cave) = game == Game.Ages
                ? (new LayoutAddress(0, 0x37), new LayoutAddress(0, 0x52), new LayoutAddress(5, 0xb8))
                : (new LayoutAddress(0, 0x2e), new LayoutAddress(0, 0x38), new LayoutAddress(5, 0xbc));
            Check(catalog.ForRoom(outside) == 3 && catalog.ForRoom(same) == 3 && catalog.ForRoom(cave) == 0x36, "native room examples");
            var soundtrack = new RoomAudio();
            soundtrack.Enable(catalog, outside);
            Check(soundtrack is { Music: 3, MusicRevision: 1 }, "outdoor music");
            soundtrack.EnterRoom(same);
            Check(soundtrack is { Music: 3, MusicRevision: 1 }, "matching track keeps playing across rooms");
            soundtrack.EnterRoom(cave);
            Check(soundtrack is { Music: 0x36, MusicRevision: 2 }, "cave music change");
            soundtrack.Submit(0x4d);
            soundtrack.Submit(0x4d);
            soundtrack.Submit(0x6c);
            Check(soundtrack.Effects.SequenceEqual(new byte[] { 0x4d, 0x6c }), "native command order and one hit per clip");
            soundtrack.Submit(RoomAudio.StopEffectsCommand);
            soundtrack.Submit(0x4d);
            Check(soundtrack.Effects.SequenceEqual(new byte[] { 0x4d, 0x6c, RoomAudio.StopEffectsCommand, 0x4d })
                && soundtrack.Music == 0x36 && soundtrack.MusicRevision == 2,
                "stop-effects preserves music and the order of the next sound command");
            soundtrack.Submit(3);
            soundtrack.BeginUpdate();
            soundtrack.EnterRoom(cave);
            Check(soundtrack is { Music: 3, MusicRevision: 3, Effects.Count: 0 }, "scripted music persists inside this room");
            soundtrack.EnterRoom(outside);
            Check(soundtrack is { Music: 3, MusicRevision: 3 }, "matching destination does not restart a scripted track");

            // The two pinned drivers publish the same NR50 steps under $fa.
            const byte approachTrack = 8;
            var sceneTrack = game == Game.Ages ? (byte)0x2f : (byte)0x21;
            soundtrack.Submit(approachTrack);
            var priorRevision = soundtrack.MusicRevision;
            soundtrack.Submit(0xfa);
            for (var age = 0; age <= 62; age++)
            {
                if (age != 0)
                    soundtrack.BeginUpdate();
                var level = Math.Max(0, 7 - (age + 1) / 8);
                Check(soundtrack.MasterLevel == level &&
                    soundtrack.Music == (age < 62 ? approachTrack : 0) &&
                    soundtrack.MusicRevision == (age < 62 ? priorRevision : priorRevision + 1),
                    $"native fast fade level and score ownership at {age}");
            }
            Check(soundtrack.Effects.SequenceEqual([RoomAudio.StopEffectsCommand]), "completed fade releases effects");
            var medium = new RoomAudio();
            medium.Submit(0x1f);
            medium.Submit(0xfb);
            for (var age = 0; age <= 126; age++)
            {
                if (age != 0)
                    medium.BeginUpdate();
                Check(medium.MasterLevel == Math.Max(0, 7 - (age + 1) / 16) &&
                      medium.Music == (age < 126 ? 0x1f : 0),
                    $"native medium fade level and score ownership at {age}");
            }
            soundtrack.Submit(sceneTrack);
            Check(soundtrack.MasterLevel == 7 && soundtrack.Music == sceneTrack, "new score restores native master level");
            soundtrack.BeginUpdate();
            soundtrack.Submit(0x53);
            soundtrack.Submit(RoomAudio.StopMusicCommand);
            Check(soundtrack.Effects.SequenceEqual(new byte[] { 0x53 }) && soundtrack.Music == 0,
                "stop score is independent of queued effects");

            foreach (var immediate in new[] { false, true })
            {
                var fade = new RoomAudio();
                fade.Submit(approachTrack);
                var revision = fade.MusicRevision;
                fade.Submit(0xfa);
                for (var age = 0; age < 31; age++)
                    fade.BeginUpdate();
                Check(fade.MasterLevel == 3, "the native master gain is reduced at the interruption point");
                if (immediate)
                    Check(fade.ApplyCommand(0x66) == 0x66 && fade.Effects.Count == 0, "play the textbox cue exactly once");
                else
                {
                    fade.Submit(0x53);
                    Check(fade.Effects.SequenceEqual(new byte[] { 0x53 }), "queue the normal gameplay sound");
                }
                for (var age = 0; age < 37; age++)
                {
                    Check(fade.MasterLevel == 7 && fade.Music == approachTrack && fade.MusicRevision == revision,
                        "native effects cancel the fade without restarting or stopping the score");
                    fade.BeginUpdate();
                }
            }
            var stopEffects = new RoomAudio();
            stopEffects.Submit(approachTrack);
            stopEffects.Submit(0xfa);
            for (var age = 0; age < 31; age++)
                stopEffects.BeginUpdate();
            stopEffects.Submit(RoomAudio.StopEffectsCommand);
            Check(stopEffects.MasterLevel == 3, "native stop-effects does not restore master gain");
            for (var age = 31; age < 62; age++)
                stopEffects.BeginUpdate();
            Check(stopEffects.Music == 0, "native stop-effects does not cancel the fade");

            using var objects = File.OpenRead(Path.Combine(directory, name + ".orob"));
            var placements = RoomObjectCatalog.Read(objects, game);
            var (landing, source, next) = game == Game.Ages
                ? (new LayoutAddress(0, 0x8a), new LayoutAddress(0, 0x49), new LayoutAddress(0, 0x39))
                : (new LayoutAddress(0, 0xa7), new LayoutAddress(0, 0x97), new LayoutAddress(0, 0x98));
            var opening = new RoomAudio();
            byte completedScene = 0;
            opening.Enable(catalog, landing, new OpeningMusic(placements, 0, _ => completedScene));
            opening.AdvanceOpening(0x48, complete: false);
            Check(opening.Music == 0, "fresh file starts without the ordinary map track");
            if (game == Game.Ages)
            {
                opening.EnterRoom(new(0, 0x6a));
                opening.AdvanceOpening(0x48, complete: false);
                Check(opening is { Music: 0x0f, MusicVolume: 3 }, "Ages Impa encounter starts Fairy Fountain");
                opening.EnterRoom(new(0, 0x59));
                opening.AdvanceOpening(0x48, complete: false);
                Check(opening is { Music: 0x0f, MusicVolume: 3 }, "Ages rescue music continues across rooms");
            }
            opening.EnterRoom(source);
            opening.AdvanceOpening(0x6f, complete: false);
            Check(opening.Music == 8 && opening.MusicVolume == (game == Game.Ages ? 2 : 1), "native approach emitter starts music");
            var playingRevision = opening.MusicRevision;
            opening.AdvanceOpening(0x70, complete: false);
            Check(opening is { Music: 8, MusicVolume: 2 } && opening.MusicRevision == playingRevision,
                "approach volume changes without restarting the song");
            opening.ApplyOpeningScrollMusic(new(5, 3));
            opening.AdvanceOpening(0x70, complete: false);
            Check(opening is { Music: 8, MusicVolume: 3 } && opening.MusicRevision == playingRevision,
                "scroll restores full volume before room arrival without restarting the song");
            opening.EnterRoom(next);
            opening.AdvanceOpening(0x48, complete: false);
            Check(opening is { Music: 8, MusicVolume: 3 } && opening.MusicRevision == playingRevision,
                "next room keeps the playing score and restores native full volume");
            opening.AdvanceOpening(0x48, complete: true);
            Check(opening.Music == catalog.ForRoom(next), "ordinary map music resumes on story handoff");

            if (game == Game.Seasons)
            {
                var handoff = new RoomAudio();
                handoff.Submit(8);
                handoff.SetMusicVolume(1);
                handoff.Submit(0xfa);
                for (var update = 0; update < 7; update++)
                    handoff.BeginUpdate();
                handoff.Enable(catalog, source, new OpeningMusic(placements, 0, _ => 0));
                handoff.AdvanceOpening(0x48, complete: false);
                Check(handoff is { Music: 8, MusicVolume: 1, MusicRevision: 1, MasterLevel: 6 },
                    "an existing prologue score transfers without a second command or gain reset");

                // Completed dance flag prevents the music object from starting under a scripted return.
                completedScene = 0x40;
                opening.Enable(catalog, source, new OpeningMusic(placements, 0, _ => completedScene));
                var before = opening.MusicRevision;
                opening.AdvanceOpening(0x78, complete: false);
                Check(opening.MusicRevision == before, "completed scene suppresses the emitter");
            }

            NativeSoundClip.Voice Voice(byte command, NativeSoundClip.Voice expectedVoice)
            {
                using var sound = File.OpenRead(Path.Combine(directory, $"{name}-sound-{command:x2}.orau"));
                var voice = NativeSoundClip.Read(sound, game, command).EffectVoice;
                Check(voice == expectedVoice, $"native voice and occupancy for ${command:x2}");
                return voice!.Value;
            }

            var text = Voice(0x66, new(2, 1, 4));
            using (var textClip = File.OpenRead(Path.Combine(directory, name + "-sound-66.orau")))
            {
                var clip = NativeSoundClip.Read(textClip, game, 0x66);
                var attack = 0;
                for (var index = 0; index < 128; index += 2)
                    attack = Math.Max(attack, Math.Abs((int)BinaryPrimitives.ReadInt16LittleEndian(clip.Pcm.AsSpan(index, 2))));
                Check(attack < 1000, "textbox attack has no artificial resampler transient");
                var releaseSample = text.HeldUpdates * NativeSoundClip.SampleRate / 60;
                var decay = Math.Abs((int)BinaryPrimitives.ReadInt16LittleEndian(clip.Pcm.AsSpan(releaseSample * 4, 2)));
                Check(decay > 400, "the native textbox recording still carries an audible decay after hardware release");
            }
            var page = Voice(0x89, new(2, 5, 18));
            var sword = Voice(0x74, new(7, 1, 10));
            var explosion = Voice(0x6f, new(7, 11, 56));
            var voices = new EffectVoices();
            Check(voices.CanStart(text, 0, out var previous) && previous == -1, "idle voice accepts text");
            voices.Start(text, 0, 100);
            Check(voices.IsHeld(text.Channel, 3) && !voices.IsHeld(text.Channel, 4) &&
                  voices.CanStart(text, 4, out previous) && previous == 100,
                "a repeated textbox cue can distinguish a released tail from an active voice");
            Check(voices.CanStart(page, 1, out previous) && previous == 100, "page interrupts text");
            voices.Start(page, 1, 101);
            Check(!voices.CanStart(text, 18, out _), "page blocks weaker text, including release update");
            Check(voices.CanStart(text, 19, out previous) && previous == 101, "text claims a released voice");
            Check(voices.CanStart(sword, 2, out previous) && previous == -1, "square and noise can coexist");
            voices.Start(sword, 2, 102);
            Check(voices.CanStart(sword, 2, out previous) && previous == 102, "equal priority restarts a voice");
            Check(voices.CanStart(explosion, 3, out previous) && previous == 102, "explosion interrupts sword");
            voices.Start(explosion, 3, 103);
            Check(!voices.CanStart(sword, 4, out _), "explosion blocks weaker sword");

            var fanfare = VerifyEffectMix(0x4c, [new(2, 8, 81), new(3, 8, 81), new(5, 8, 81), new(7, 8, 81)]);
            var confirmation = VerifyEffectMix(0x55, [new(2, 1, 10), new(3, 1, 10)]);
            var overlapping = new EffectVoices();
            overlapping.Start(explosion, 0, 100);
            Check(fanfare.Where(voice => overlapping.CanStart(voice, 1, out _)).Select(voice => voice.Channel)
                .SequenceEqual(new byte[] { 2, 3, 5 }), "louder noise suppresses only the fanfare noise");
            overlapping.Start(page, 0, 101);
            Check(confirmation.Where(voice => overlapping.CanStart(voice, 1, out _)).Select(voice => voice.Channel)
                .SequenceEqual(new byte[] { 3 }), "page blip suppresses only the confirmation's first square");

            var scrape = VerifyEffectMix(0xb2, [new(2, 1, 141), new(7, 1, 195)]);
            var solved = VerifyEffectMix(0x5b, [new(2, 12, 79), new(3, 12, 101)]);
            var stop = new EffectVoices();
            foreach (var voice in scrape)
                stop.Start(voice, 0, voice.Channel);
            var streams = new List<long>();
            stop.Reset(streams.Add);
            Check(streams.SequenceEqual(new long[] { 2, 7 }) && !stop.IsHeld(2, 64) && !stop.IsHeld(7, 64)
                && solved.All(voice => stop.CanStart(voice, 64, out var previous) && previous == -1),
                "native stop-effects frees the playing channels before the next cue takes over");

            VerifyMusicVoices(8);
            VerifyMusicVoices(sceneTrack, peakTolerance: game == Game.Ages ? 4 : 128);
            if (game == Game.Ages)
                VerifyMusicVoices(0x0f);

            foreach (var id in bytes.AsSpan(6).ToArray().Where(command => command != 0).Distinct()
                .Append((byte)8).Concat(new byte[] { 0x4c, 0x4d, 0x4f, 0x53, 0x6b, 0x6c, 0x71, 0x74, 0x87, 0xa3 }))
            {
                using var sound = File.OpenRead(Path.Combine(directory, $"{name}-sound-{id:x2}.orau"));
                var clip = NativeSoundClip.Read(sound, game, id);
                Check(clip.Loops == (id < NativeSoundClip.FirstEffect) && clip.Samples > 0 &&
                    clip.Pcm.AsSpan().ContainsAnyExcept((byte)0), $"native PCM ${id:x2}");
                if (id == 3)
                    Check(clip.LoopStart == 210672 && clip.Samples == 1474704, "overworld loop");
                if (id == 0x36)
                    Check(clip.LoopStart == 549 && clip.Samples == 553563, "cave loop");
            }

            void Check(bool success, string detail)
            {
                if (!success)
                    throw new InvalidDataException($"Native {game} gameplay audio mismatch: {detail}.");
            }

            NativeSoundClip.Voice[] VerifyEffectMix(byte command, NativeSoundClip.Voice[] expectedVoices)
            {
                using var mixed = File.OpenRead(Path.Combine(directory, $"{name}-sound-{command:x2}.orau"));
                using var individual = File.OpenRead(Path.Combine(directory, $"{name}-effect-{command:x2}.orfx"));
                var original = NativeSoundClip.Read(mixed, game, command);
                var tracks = NativeEffectMix.Read(individual, game, command).OrderBy(clip => clip.EffectVoice!.Value.Channel).ToArray();
                var actual = tracks.Select(clip => clip.EffectVoice!.Value).ToArray();
                Check(actual.SequenceEqual(expectedVoices), $"native compound priorities for ${command:x2}");
                Check(tracks.All(clip => clip.Samples == original.Samples), $"native compound length for ${command:x2}");
                var peak = 0;
                for (var index = 0; index < original.Pcm.Length; index += 2)
                {
                    var sum = tracks.Sum(clip => BinaryPrimitives.ReadInt16LittleEndian(clip.Pcm.AsSpan(index, 2)));
                    var reference = BinaryPrimitives.ReadInt16LittleEndian(original.Pcm.AsSpan(index, 2));
                    peak = Math.Max(peak, Math.Abs(sum - reference));
                }
                Check(peak <= 2, $"native compound PCM reconstruction for ${command:x2}");
                return actual;
            }

            void VerifyMusicVoices(byte command, int peakTolerance = 4)
            {
                using var score = File.OpenRead(Path.Combine(directory, $"{name}-music-{command:x2}.orav"));
                var stems = NativeMusicVoices.Read(score, game, command);
                using var mixed = File.OpenRead(Path.Combine(directory, $"{name}-sound-{command:x2}.orau"));
                var clip = NativeSoundClip.Read(mixed, game, command);
                Check(stems.Samples == clip.Samples && stems.LoopStart == clip.LoopStart, "stems share the original music loop");

                var peakError = 0;
                double squaredError = 0;
                for (var index = 0; index < clip.Pcm.Length; index += 2)
                {
                    var sum = 0;
                    foreach (var track in stems.Tracks)
                        sum += BinaryPrimitives.ReadInt16LittleEndian(track.Clip.Pcm.AsSpan(index, 2));
                    var expectedSample = BinaryPrimitives.ReadInt16LittleEndian(clip.Pcm.AsSpan(index, 2));
                    var error = sum - expectedSample;
                    peakError = Math.Max(peakError, Math.Abs(error));
                    squaredError += (double)error * error;
                }
                var rmsError = Math.Sqrt(squaredError / (clip.Pcm.Length / 2));
                Check(peakError <= peakTolerance && rmsError <= 4,
                    $"paired voices reproduce the original uninterrupted music (peak {peakError}, RMS {rmsError:F2})");

                var voice = Enumerable.Range(0, NativeMusicVoices.Count)
                    .First(index => stems.Tracks[index].NoteStarts.Length > 10);
                var notes = stems.Tracks[voice].NoteStarts;
                Check(stems.HasNoteSince(voice, notes[1] - 1, notes[1]) &&
                      !stems.HasNoteSince(voice, notes[1], notes[2] - 1) &&
                      stems.HasNoteSince(voice, stems.Samples - 1, notes.First(sample => sample >= stems.LoopStart)),
                    "the interrupted voice resumes on a note, including after a loop");
            }
        }
    }

    private static void VerifyEffectResampling()
    {
        const int frames = 4096;
        const double leftTone = 12000;
        const double rightTone = 1500;
        var source = new byte[frames * 4];
        for (var i = 0; i < frames; i++)
        {
            Write(0, leftTone);
            Write(2, rightTone);

            void Write(int channel, double tone) => BinaryPrimitives.WriteInt16LittleEndian(source.AsSpan(i * 4 + channel, 2),
                (short)(12000 * Math.Sin(Math.Tau * tone * i / NativeSoundClip.SampleRate)));
        }

        var clip = new NativeSoundClip(-1, source);
        if (!ReferenceEquals(source, NativeEffectResampler.Convert(clip, NativeSoundClip.SampleRate)))
            throw new InvalidDataException("A native-rate effect must not be changed.");

        foreach (var rate in new[] { 44100, 48000 })
        {
            var output = NativeEffectResampler.Convert(clip, rate);
            var expectedFrames = (int)Math.Round((double)frames * rate / NativeSoundClip.SampleRate, MidpointRounding.AwayFromZero);
            if (output.Length != expectedFrames * 4)
                throw new InvalidDataException("Resampling must preserve native clip duration.");
            if (Tone(0, leftTone) is < 11800 or > 12200 || Tone(2, rightTone) is < 11800 or > 12200 ||
                Tone(0, rightTone) > 40 || Tone(2, leftTone) > 40 ||
                Tone(0, NativeSoundClip.SampleRate - leftTone) > 40)
                throw new InvalidDataException($"Resampling to {rate} Hz altered the native tones or introduced an out-of-band image.");

            double Tone(int channel, double frequency)
            {
                double sine = 0, cosine = 0, weight = 0;
                for (var i = 64; i < expectedFrames - 64; i++)
                {
                    var window = .5 - .5 * Math.Cos(Math.Tau * i / expectedFrames);
                    var angle = Math.Tau * frequency * i / rate;
                    var value = BinaryPrimitives.ReadInt16LittleEndian(output.AsSpan(i * 4 + channel, 2)) * window;
                    sine += value * Math.Sin(angle);
                    cosine += value * Math.Cos(angle);
                    weight += window;
                }
                return 2 * Math.Sqrt(sine * sine + cosine * cosine) / weight;
            }
        }
    }

}
