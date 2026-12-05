using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

/// <summary>Mixes the runtime's native audio commands without depending on individual rooms or items.</summary>
internal sealed partial class NativeAudioPlayer(Game game, RoomAudio state, Func<byte, Stream?> open, bool verify,
    Func<byte, Stream?>? openVoices = null, Func<byte, Stream?>? openEffectMix = null, Func<byte, AudioStreamWav?>? fallback = null) : Node
{
    private const int ReleasedTailBudget = 8;
    private static readonly int[] HardwareEffectChannels = [2, 3, 5, 7];
    private static readonly StringName MusicBus = "GameplayMusic";
    private static readonly StringName EffectsBus = "GameplayEffects";
    private static bool _scoreOutputConfigured;
    private sealed record Playback(AudioStreamWav Stream, NativeSoundClip.Voice? Effect);
    private readonly Dictionary<byte, Playback?> _clips = [];
    private readonly Dictionary<byte, Playback[]?> _effectMixes = [];
    private readonly Dictionary<byte, long> _activeEffectVoices = [];
    private readonly List<long> _releasedEffectTails = [];
    private readonly ulong[] _voiceQueuedAtUsec = new ulong[8];
    private readonly EffectVoices _nativeVoices = new();
    private readonly AudioStreamPlayer _music = new() { Bus = MusicBus };
    private readonly AudioStreamPlayer _effects = new() { Bus = EffectsBus, Stream = new AudioStreamPolyphonic { Polyphony = 8 + ReleasedTailBudget } };
    private readonly List<(int Bus, AudioEffectCapture Capture, string Name)> _verification = [];
    private byte _volume = byte.MaxValue;
    private byte _masterLevel = 7;
    private float _masterGain = 1f;
    private int _revision = -1;
    private int _mixedMusicRevision = -1;
    private NativeMusicVoices? _score;
    private AudioStreamSynchronized? _synchronized;
    private readonly bool[] _scoreInterrupted = new bool[NativeMusicVoices.Count];
    private int _scoreSample;

    internal RoomAudio State => state;

    internal static void ConfigureScoreOutput()
    {
        if (_scoreOutputConfigured || AudioServer.GetMixRate() <= NativeSoundClip.SampleRate)
            return;
        var bus = AudioServer.GetBusIndex(MusicBus);
        if (bus < 0)
            throw new InvalidOperationException($"Missing gameplay audio bus {MusicBus}.");
        _scoreOutputConfigured = true;
        // WAV score streams resample on the device clock. Reject the resulting
        // images above the original PCM band without changing effects or cue timing.
        // These are the four biquad sections of an eighth-order Butterworth filter.
        foreach (var resonance in new[] { .5097956f, .6013449f, .8999762f, 2.5629154f })
            AudioServer.AddBusEffect(bus, new AudioEffectLowPassFilter
            {
                CutoffHz = NativeSoundClip.SampleRate / 2f,
                Resonance = resonance,
            });
    }

    internal void VerifyHandoff()
    {
        if (verify)
            GD.Print($"ORACLE_PROLOGUE_AUDIO_HANDOFF {game} command=${state.Music:x2} volume={state.MusicVolume} revision={_revision} position={_music.GetPlaybackPosition():F4}");
    }

    public override void _Ready()
    {
        if (verify)
        {
            Capture(MusicBus, "MUSIC");
            Capture(EffectsBus, "EFFECTS");
        }
        AddChild(_music);
        AddChild(_effects);
        _effects.Play();
        RefreshMusic();
    }

    /// <summary>Consume one simulation update in order, even during a catch-up frame.</summary>
    internal void UpdateAudio()
    {
        RefreshMusic();
        foreach (var command in state.Effects)
            PlayEffect(command, textbox: false);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_score is not { } currentScore || !_music.Playing)
            return;
        var update = Engine.GetPhysicsFrames();
        var sample = Math.Clamp((int)(_music.GetPlaybackPosition() * NativeSoundClip.SampleRate), 0, currentScore.Samples - 1);
        for (var voice = 0; voice < HardwareEffectChannels.Length; voice++)
        {
            if (!_scoreInterrupted[voice] || _nativeVoices.IsHeld(HardwareEffectChannels[voice], update))
                continue;
            // Wave effects restore the music waveform and gain at release.
            // Other voices remain interrupted until music starts another note.
            if (HardwareEffectChannels[voice] == 5 || currentScore.HasNoteSince(voice, _scoreSample, sample))
                SetVoiceInterrupted(voice, false);
        }
        _scoreSample = sample;
    }

    private void SetVoiceInterrupted(int voice, bool interrupted)
    {
        if (_synchronized is null || _scoreInterrupted[voice] == interrupted)
            return;
        _scoreInterrupted[voice] = interrupted;
        _synchronized.SetSyncStreamVolume(voice, interrupted ? -80f : 0f);
        if (verify)
            GD.Print($"ORACLE_GAMEPLAY_MUSIC_VOICE {game} voice={voice} interrupted={interrupted} sample={_scoreSample}");
    }

    internal void SetMusic(byte command)
    {
        if (command == 0)
            state.StopMusic();
        else
            state.Submit(command);
        RefreshMusic();
    }

    internal void PlayCue(byte command) => PlayImmediateCommand(command, textbox: false);

    internal void SetMasterGain(float gain)
    {
        _masterGain = gain;
        ApplyGain();
    }

    private void ApplyGain()
    {
        var master = _masterGain * (_masterLevel + 1) / 8;
        _music.VolumeLinear = master * (_volume switch { 0 => 0f, 1 => .25f, 2 => .5f, _ => 1f });
        _effects.VolumeLinear = master;
    }

    internal void PlayTextboxCommand(byte command) => PlayImmediateCommand(command, textbox: true);

    private void PlayImmediateCommand(byte command, bool textbox)
    {
        var cue = state.ApplyCommand(command);
        RefreshMusic();
        if (cue is { } effect)
            PlayEffect(effect, textbox);
    }

    private void PlayEffect(byte command, bool textbox)
    {
        if (_effects.GetStreamPlayback() is not AudioStreamPlaybackPolyphonic voices)
            return;
        if (command == RoomAudio.StopEffectsCommand)
        {
            StopEffects(voices);
            return;
        }
        if (command >= 0xf0)
            return;
        if (FindEffectMix(command) is { } tracks)
        {
            foreach (var track in tracks)
                PlayVoice(command, textbox, voices, track);
        }
        else if (Find(command) is { } clip)
            PlayVoice(command, textbox, voices, clip);
    }

    private void StopEffects(AudioStreamPlaybackPolyphonic voices)
    {
        _nativeVoices.Reset(Stop);
        foreach (var stream in _activeEffectVoices.Values)
            Stop(stream);
        _activeEffectVoices.Clear();
        foreach (var tail in _releasedEffectTails)
            Stop(tail);
        _releasedEffectTails.Clear();
        SetVoiceInterrupted(Array.IndexOf(HardwareEffectChannels, 5), false);
        if (verify)
            GD.Print($"ORACLE_GAMEPLAY_STOP_EFFECTS {game}");

        void Stop(long stream)
        {
            if (voices.IsStreamPlaying(stream))
                voices.StopStream(stream);
        }
    }

    private void PlayVoice(byte command, bool textbox, AudioStreamPlaybackPolyphonic voices, Playback clip)
    {
        var update = Engine.GetPhysicsFrames();
        var origin = textbox ? "TEXTBOX_SOUND" : "SOUND";
        long previous = -1;
        var keepReleasedTail = false;
        if (clip.Effect is { } effect)
        {
            if (!_nativeVoices.CanStart(effect, update, out previous))
            {
                if (verify)
                    GD.Print($"ORACLE_GAMEPLAY_{origin} {game} command=${command:x2} suppressed=True channel={effect.Channel}");
                return;
            }
            keepReleasedTail = previous >= 0 && !_nativeVoices.IsHeld(effect.Channel, update) &&
                HasMixedSince(_voiceQueuedAtUsec[effect.Channel]);
        }
        else if (_activeEffectVoices.TryGetValue(command, out var sameCommand))
            previous = sameCommand;
        var replaced = previous >= 0 && voices.IsStreamPlaying(previous);
        _releasedEffectTails.RemoveAll(stream => !voices.IsStreamPlaying(stream));
        // A new waveform can preempt an active hardware voice. After
        // release, the output filter still carries the preceding decay, but only
        // if the previous stream has reached the mixer. With a long audio buffer
        // or catch-up updates, two unplayed attacks must not start together.
        var letDecay = replaced && keepReleasedTail && _releasedEffectTails.Count < ReleasedTailBudget;
        if (replaced && !letDecay)
            voices.StopStream(previous);
        var queuedAt = Time.GetTicksUsec();
        var id = voices.PlayStream(clip.Stream);
        if (id >= 0)
        {
            if (letDecay)
                _releasedEffectTails.Add(previous);
            if (clip.Effect is { } metadata)
            {
                _nativeVoices.Start(metadata, update, id);
                _voiceQueuedAtUsec[metadata.Channel] = queuedAt;
                var voice = Array.IndexOf(HardwareEffectChannels, metadata.Channel);
                if (voice >= 0)
                    SetVoiceInterrupted(voice, true);
            }
            else
                _activeEffectVoices[command] = id;
        }
        if (verify)
        {
            GD.Print($"ORACLE_GAMEPLAY_{origin} {game} command=${command:x2} voice={id} retrigger={replaced} channel={clip.Effect?.Channel} releasedTail={letDecay && id >= 0}");
        }
    }

    private static bool HasMixedSince(ulong queuedAt)
    {
        var sinceMix = AudioServer.GetTimeSinceLastMix();
        return Time.GetTicksUsec() - queuedAt > sinceMix * 1_000_000;
    }

    private Playback[]? FindEffectMix(byte command)
    {
        if (_effectMixes.TryGetValue(command, out var cached))
            return cached;
        using var pack = openEffectMix?.Invoke(command);
        return _effectMixes[command] = pack is null ? null : NativeEffectMix.Read(pack, game, command)
            .Select(clip => new Playback(CreateEffectStream(clip), clip.EffectVoice)).ToArray();
    }

    public override void _Process(double delta)
    {
        if (!verify)
            return;
        foreach (var (bus, capture, name) in _verification.ToArray())
        {
            var count = capture.GetFramesAvailable();
            if (count < 128)
                continue;
            var frames = capture.GetBuffer(count);
            var peak = frames.Length == 0 ? 0f : frames.Max(frame => Math.Max(Math.Abs(frame.X), Math.Abs(frame.Y)));
            if (peak <= 0.0005f)
                continue;
            if (name == "MUSIC")
            {
                if (_mixedMusicRevision == _revision || _music.Stream is null)
                    continue;
                _mixedMusicRevision = _revision;
                GD.Print($"ORACLE_GAMEPLAY_MUSIC_MIXED {game} frames={frames.Length} peak={peak:F5} command=${state.Music:x2}");
            }
            else
            {
                GD.Print($"ORACLE_GAMEPLAY_{name}_MIXED {game} frames={frames.Length} peak={peak:F5}");
                RemoveCapture(bus, capture);
                _verification.Remove((bus, capture, name));
            }
        }
    }

    public override void _ExitTree()
    {
        foreach (var (bus, capture, _) in _verification)
            RemoveCapture(bus, capture);
        _verification.Clear();
    }

    private void Capture(StringName name, string label)
    {
        var index = AudioServer.GetBusIndex(name);
        if (index < 0)
            throw new InvalidOperationException($"Missing gameplay audio bus {name}.");
        var capture = new AudioEffectCapture { BufferLength = 1.0f };
        AudioServer.AddBusEffect(index, capture);
        _verification.Add((index, capture, label));
    }

    private static void RemoveCapture(int bus, AudioEffectCapture capture)
    {
        for (var index = AudioServer.GetBusEffectCount(bus) - 1; index >= 0; index--)
            if (AudioServer.GetBusEffect(bus, index) == capture)
                AudioServer.RemoveBusEffect(bus, index);
    }

    private void RefreshMusic()
    {
        if (state.MasterLevel != _masterLevel)
        {
            _masterLevel = state.MasterLevel;
            ApplyGain();
            if (verify)
                GD.Print($"ORACLE_GAMEPLAY_MASTER_VOLUME {game} level={_masterLevel}");
        }

        if (state.MusicVolume != _volume)
        {
            _volume = state.MusicVolume;
            // Original amplitude steps. PCM gains cannot reproduce per-channel integer quantization.
            ApplyGain();
            if (verify)
                GD.Print($"ORACLE_GAMEPLAY_MUSIC_VOLUME {game} level={_volume}");
        }

        if (state.MusicRevision == _revision)
            return;
        _revision = state.MusicRevision;
        _music.Stop();
        foreach (var (_, capture, name) in _verification)
            if (name == "MUSIC")
                capture.ClearBuffer();
        _music.Stream = BuildScore(state.Music);
        if (_music.Stream is not null)
        {
            _music.Play();
            if (verify)
                GD.Print($"ORACLE_GAMEPLAY_MUSIC {game} command=${state.Music:x2} revision={_revision}");
        }
        else if (verify && state.Music == 0)
            GD.Print($"ORACLE_GAMEPLAY_MUSIC_STOPPED {game} revision={_revision}");
    }

    private AudioStream? BuildScore(byte command)
    {
        _score = null;
        _synchronized = null;
        _scoreSample = -1;
        Array.Clear(_scoreInterrupted);
        if (command == 0)
            return null;
        using var pack = openVoices?.Invoke(command);
        if (pack is null)
            return Find(command)?.Stream;

        _score = NativeMusicVoices.Read(pack, game, command);
        _synchronized = new AudioStreamSynchronized { StreamCount = NativeMusicVoices.Count };
        for (var voice = 0; voice < NativeMusicVoices.Count; voice++)
        {
            _synchronized.SetSyncStream(voice, CreateStream(_score.Tracks[voice].Clip));
            if (_nativeVoices.IsHeld(HardwareEffectChannels[voice], Engine.GetPhysicsFrames()))
                SetVoiceInterrupted(voice, true);
        }
        return _synchronized;
    }

    private Playback? Find(byte command)
    {
        if (_clips.TryGetValue(command, out var cached))
            return cached;
        using var pack = open(command);
        if (pack is null)
            return _clips[command] = fallback?.Invoke(command) is { } stream ? new Playback(stream, null) : null;
        var clip = NativeSoundClip.Read(pack, game, command);
        return _clips[command] = new Playback(command < NativeSoundClip.FirstEffect ? CreateStream(clip) : CreateEffectStream(clip), clip.EffectVoice);
    }

    private static AudioStreamWav CreateEffectStream(NativeSoundClip clip)
    {
        var rate = (int)AudioServer.GetMixRate();
        return new()
        {
            MixRate = rate,
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            Stereo = true,
            Data = NativeEffectResampler.Convert(clip, rate),
        };
    }

    internal static AudioStreamWav CreateStream(NativeSoundClip clip)
        => new()
        {
            MixRate = NativeSoundClip.SampleRate,
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            Stereo = true,
            Data = clip.Pcm,
            LoopMode = clip.Loops ? AudioStreamWav.LoopModeEnum.Forward : AudioStreamWav.LoopModeEnum.Disabled,
            LoopBegin = Math.Max(0, clip.LoopStart),
            LoopEnd = clip.Samples,
        };
}
