
namespace Oracles;

/// <summary>Persistent sound request queue, original driver, and CGB audio output.</summary>
public partial class OracleSoundEngine : Node
{
    public const int SampleRate = 44100;
    // reserve space for mixer bursts independently of the playback target.
    internal const float OutputBufferLengthSeconds = 0.2f;
    private const int OutputLeadFrames = 1024;
    private const int MaximumOutputLeadFrames = SampleRate / 10;
    private const int MaximumQueuedOutputFrames = SampleRate / 15;
    // allow two updates of host jitter before trimming stale PCM to the target.
    private const int OutputQueueHeadroomFrames = SampleRate / 30;
    private const int OutputBridgeFrames = 64;

    private OracleSoundData _data = null!;
    private OracleSoundDriver _driver = null!;
    private readonly OracleApu _apu;
    private readonly ChannelState[] _channels = new ChannelState[8];
    private readonly byte[] _requests = new byte[16];
    private readonly Queue<Vector2> _samples = new();
    private readonly Vector2[] _outputBuffer = new Vector2[
        MaximumQueuedOutputFrames + MaximumOutputLeadFrames - OutputLeadFrames + OutputQueueHeadroomFrames];
    private readonly bool _enableOutput;
    private readonly bool _allowHeadlessOutput;
    private readonly FixedUpdateClock _updates = new();
    private IOracleSoundRequestObserver? _requestObserver;
    private AudioStreamPlayer? _player;
    private AudioStreamGeneratorPlayback? _playback;
    private int _requestHead, _requestTail;
    private int _requestedVolume = 3;
    private bool _volumePending;
    private long _clockOrigin, _updateCount;
    private int _outputCapacity, _outputSkips, _bridgeRemaining;
    private int _outputLeadFrames = OutputLeadFrames;
    private Vector2 _lastOutputSample, _bridgeStart;
    private bool _outputDiscontinuity;
    private OracleAudioOutputDiagnostics? _outputDiagnostics;
    internal bool ApplicationUpdateOwned { get; set; }

    /// <summary>Tracks queued music selection even before the driver consumes the request.</summary>
    public int ActiveMusic { get; private set; }
    /// <summary>Room-selection gate. Octogon clears wActiveMusic while MUS_BOSS keeps playing.</summary>
    internal int NativeActiveMusic { get; private set; } = 0xff;
    /// <summary>wActiveMusic2 retains the room selection across boss and cutscene overrides.</summary>
    internal int NativeRoomMusic { get; private set; } = 0xff;
    internal void SetNativeRoomMusic(int music) => NativeRoomMusic = music;
    internal void SetNativeActiveMusic(int music) => NativeActiveMusic = music;
    internal void SetNativeMusicSelection(int roomMusic, int activeMusic)
    { NativeRoomMusic = roomMusic; NativeActiveMusic = activeMusic; }
    public bool Disabled => _driver.ReadState(OracleWramLayout.Shared.Value.Require(_data.Game, "wSoundDisabled")) != 0;
    /// <summary>The last requested level, which may still be pending in the driver.</summary>
    public int MusicVolume => _requestedVolume;
    internal OracleSoundData Data => _data;
    internal OracleSoundDriver Driver => _driver;
    internal OracleApu Apu => _apu;
    internal ChannelState Channel(int channel) => _channels[channel];
    internal void SetNativeChannelVolume(int channel, byte value) => _driver.SetChannelVolumeByte(channel, value);
    internal void SetNativeChannelPitchSlide(int channel, byte value) => _driver.SetChannelPitchSlideByte(channel,value);
    internal byte ReadNativeAllocationAlias(int address) => _driver.ReadNativeAllocationAlias(address);
    internal void WriteNativeAllocationAlias(int address, byte value) => _driver.WriteNativeAllocationAlias(address, value);
    internal bool OutputResourcesActiveForValidation => _player is not null || _playback is not null;

    // The headless display has no playback consumer. Keep the driver and
    // hardware clocks, but use the existing non-mixing APU path. Explicit
    // output fixtures can still request headless playback.
    public OracleSoundEngine() : this(enableOutput: DisplayServer.GetName() != "headless") { }

    internal OracleSoundEngine(bool enableOutput)
    {
        _enableOutput = enableOutput;
        _apu = new OracleApu(enableOutput ? QueueSample : null);
        _clockOrigin = _apu.Clocks;
    }

    internal OracleSoundEngine(OracleSoundData data, bool enableOutput, bool allowHeadlessOutput = false)
        : this(enableOutput)
    {
        _data = data;
        _allowHeadlessOutput = allowHeadlessOutput;
        _driver = new OracleSoundDriver(data, _apu);
        // driver initialization clocks the APU before the first standalone tick.
        _clockOrigin = _apu.Clocks;
        _samples.Clear();
        for (int i = 0; i < 8; i++) _channels[i] = new ChannelState(i, data, _driver);
    }

    public override void _Ready()
    {
        if (!_enableOutput || (!_allowHeadlessOutput && DisplayServer.GetName() == "headless")) return;
        using var stream = new AudioStreamGenerator { MixRate = SampleRate, BufferLength = OutputBufferLengthSeconds };
        _player = new AudioStreamPlayer { Name = "OracleApu", Stream = stream };
        AddChild(_player);
        _player.Play();
        _playback = _player.GetStreamPlayback() as AudioStreamGeneratorPlayback;
        _outputDiagnostics = OracleAudioOutputDiagnostics.CreateIfEnabled();
    }

    public override void _ExitTree()
    {
        ReleaseOutput();
        _requestObserver = null;
    }

    // release before tree destruction so AudioServer can drain its playback reference while the mixer
    // still runs.
    internal void ReleaseOutput()
    {
        _player?.Stop();
        if (_playback is not null)
        {
            _playback.Stop();
            _playback.ClearBuffer();
            _playback.Dispose();
            _playback = null;
        }
        if (_player is not null) _player.Stream = null;
        _player = null;
        _samples.Clear();
        _outputCapacity = _outputSkips = _bridgeRemaining = 0;
        _outputLeadFrames = OutputLeadFrames;
        _lastOutputSample = _bridgeStart = Vector2.Zero;
        _outputDiscontinuity = false;
        _outputDiagnostics = null;
    }

    public override void _Process(double delta)
    {
        if (_driver is null) return;
        if (!ApplicationUpdateOwned) AdvancePresentation(delta);
        FillAudioBuffer();
    }

    internal void AdvanceApplicationUpdate() => Tick();
    internal void AdvancePresentation(double delta)
    {
        int updates = _updates.Consume(delta);
        for (int i = 0; i < updates; i++) Tick();
    }
    public void PlayRoomMusic(int group, int room)
    {
        int music=SelectRoomMusic(group,room);
        if (NativeActiveMusic != 0) PlayMusicIfChanged(music);
    }
    public void PlayRoomMusic(int group, int room, OracleSaveData save)
    {
        int music=SelectRoomMusic(group,room,save);
        if (NativeActiveMusic != 0) PlayMusicIfChanged(music);
    }
    internal int SelectRoomMusic(int group,int room,OracleSaveData? save=null)=>
        NativeRoomMusic=save is null?_data.RoomMusic(group,room):_data.RoomMusic(group,room,save);

    internal void CheckPlayRoomMusic()
    {
        if (NativeActiveMusic != 0) PlayNativeMusicIfChanged(NativeRoomMusic);
    }

    internal void PlayNativeMusicIfChanged(int music)
    {
        if (NativeActiveMusic == music) return;
        NativeActiveMusic = music;
        PlayNativeSound(music);
    }

    /// <summary>Skips the active selection. Zero requests a stop.</summary>
    public void PlayMusicIfChanged(int music)
    {
        if (music != ActiveMusic) PlaySound(music == 0 ? SoundId.SndCtrlStopMusic : music);
    }

    internal void ClearActiveMusic()
    {
        // essence.s state7 suppresses room selection without queuing SNDCTRL_STOPMUSIC.
        ActiveMusic = 0;
        NativeActiveMusic = 0;
    }

    /// <summary>Clamps to 0–3. The timer applies the last request before draining wMusicQueue.</summary>
    public void SetMusicVolume(int volume)
    {
        _requestedVolume = Math.Clamp(volume, 0, 3);
        _volumePending = true;
    }

    internal void RestartNativeSound()
    {
        int roomMusic = NativeRoomMusic, activeMusic = NativeActiveMusic;
        RestartSound();
        SetNativeMusicSelection(roomMusic, activeMusic);
    }

    /// <summary>
    /// Clears requests and track selection but preserves volume, pending volume, fades and disable state.
    /// </summary>
    public void RestartSound()
    {
        _driver.Stop();
        _requestHead = _requestTail = 0;
        ActiveMusic = 0;
        NativeActiveMusic = 0xff;
        NativeRoomMusic = 0xff;
    }

    internal void SelectContent(OracleSoundData data)
    {
        if (_driver is not null) RestartSound();
        _data = data;
        _driver = new OracleSoundDriver(data, _apu);
        for (int index = 0; index < _channels.Length; index++)
            _channels[index] = new ChannelState(index, data, _driver);
        _samples.Clear();
        _requestedVolume = 3;
        _volumePending = true;
    }

    /// <summary>Queues native playSound without writing wActiveMusic.</summary>
    internal void PlayNativeSound(int soundId) => QueueSound(soundId, updateNativeMusic: false);

    /// <summary>Queues a driver request and publishes music selection immediately.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The ID is outside the sound and control tables.</exception>
    public void PlaySound(int soundId) => QueueSound(soundId, updateNativeMusic: true);

    private void QueueSound(int soundId, bool updateNativeMusic)
    {
        if (soundId == SoundId.MusNone) return;
        if ((uint)soundId >= OracleSoundData.SoundCount &&
            soundId is not (SoundId.SndCtrlStopMusic or SoundId.SndCtrlStopSfx or SoundId.SndCtrlDisable or SoundId.SndCtrlEnable or
                SoundId.SndctrlFastFadein or SoundId.SndctrlMediumFadein or SoundId.SndctrlSlowFadein or SoundId.SndCtrlFastFadeOut or SoundId.SndCtrlMediumFadeOut or SoundId.SndCtrlSlowFadeOut))
            throw new ArgumentOutOfRangeException(nameof(soundId), $"Unsupported original sound ${soundId:x2}.");
        _requestObserver?.OnSoundRequested(soundId);
        // the unguarded 16-byte ring reads as empty whenever tail meets head, even after 16 writes.
        _requests[_requestTail] = (byte)soundId;
        _requestTail = (_requestTail + 1) & 15;
        if (soundId == SoundId.SndCtrlStopMusic) ActiveMusic = 0;
        else if (soundId < OracleSoundData.MusicCount)
        {
            ActiveMusic = soundId;
            if (updateNativeMusic) NativeActiveMusic = soundId;
        }
    }

    internal void SetRequestObserver(IOracleSoundRequestObserver? observer) => _requestObserver = observer;

    /// <summary>Advances one original update, including hardware time while the driver is disabled.</summary>
    internal void Tick()
    {
        long diagnosticStart = _outputDiagnostics is null ? 0 : System.Diagnostics.Stopwatch.GetTimestamp();
        if (_volumePending)
        {
            _driver.SetVolume(_requestedVolume);
            _volumePending = false;
        }
        while (_requestHead != _requestTail)
        {
            _driver.Play(_requests[_requestHead]);
            _requestHead = (_requestHead + 1) & 15;
        }
        _driver.Update();
        // batch every update's audio. The hardware clock runs even while muted or disabled.
        long target = _clockOrigin + ++_updateCount * OracleApu.ClockRate / FixedUpdateClock.UpdatesPerSecond;
        if (_apu.Clocks < target) _apu.AdvanceClocks(checked((int)(target - _apu.Clocks)));
        if (_outputDiagnostics is not null) _outputDiagnostics.ObserveTick(diagnosticStart);
    }

    private void QueueSample(Vector2 sample)
    {
        // trim output latency after stalls without skipping driver or APU updates.
        if (_samples.Count >= SampleRate / 4)
        {
            _samples.Dequeue();
            _outputDiscontinuity = true;
        }
        _samples.Enqueue(sample);
    }

    private void FillAudioBuffer()
    {
        if (_playback is null || _samples.Count == 0) return;
        int available = _playback.GetFramesAvailable();
        bool starting = _outputCapacity == 0;
        if (starting) _outputCapacity = available;
        int queued = _outputCapacity - available;
        int skips = _playback.GetSkips();
        bool recovering = skips != _outputSkips;
        _outputSkips = skips;
        // learn a larger reserve only when this output device underruns.
        // Bluetooth/mobile mixer bursts and host jitter can exceed the
        // desktop reserve. Never change the driver or APU update clock.
        if (recovering && !starting)
            _outputLeadFrames = Math.Min(MaximumOutputLeadFrames, _outputLeadFrames * 2);

        // Godot consumes blocks on its audio thread, independently of the
        // application update. Keep a small initial reserve instead of feeding
        // an empty playback exactly one 60 Hz update at a time.
        if (starting || recovering)
        {
            int lead = Math.Min(Math.Max(0, _outputLeadFrames - queued), available);
            Array.Clear(_outputBuffer, 0, lead);
            _playback.PushBuffer(_outputBuffer.AsSpan(0, lead));
            queued += lead;
            available -= lead;
            if (lead > 0) _lastOutputSample = Vector2.Zero;
        }

        // flush only after the complete host-frame batch. Count BOTH queues
        // when bounding latency; retaining 250 ms behind a full native ring
        // delays every subsequent effect even after the host has recovered.
        int target = MaximumQueuedOutputFrames + _outputLeadFrames - OutputLeadFrames;
        int keep = Math.Max(0, target - queued);
        bool trim = _samples.Count > Math.Max(0, target + OutputQueueHeadroomFrames - queued);
        _outputDiagnostics?.ObserveFill(skips, queued, _samples.Count, _outputLeadFrames,
            trim ? Math.Max(0, _samples.Count - keep) : 0, _updateCount);
        while (trim && _samples.Count > keep)
        {
            _samples.Dequeue();
            _outputDiscontinuity = true;
        }
        if (_outputDiscontinuity || recovering)
        {
            // bridge only a presentation discontinuity. Ordinary APU samples
            // and source register transitions pass through unchanged.
            _bridgeStart = _lastOutputSample;
            _bridgeRemaining = OutputBridgeFrames;
            _outputDiscontinuity = false;
        }
        int frames = Math.Min(available, _samples.Count);
        for (int i = 0; i < frames; i++)
        {
            Vector2 sample = _samples.Dequeue();
            if (_bridgeRemaining > 0)
            {
                sample = _bridgeStart.Lerp(sample, 1f - _bridgeRemaining / (float)OutputBridgeFrames);
                _bridgeRemaining--;
            }
            _outputBuffer[i] = _lastOutputSample = sample;
        }
        _playback.PushBuffer(_outputBuffer.AsSpan(0, frames));
    }

    internal static float ToneFrequencyForValidation(int channel, int frequencyRegister) =>
        (channel is 4 or 5 ? 65536.0f : 131072.0f) / (2048 - (frequencyRegister & 0x7ff));

    internal static float NoiseClockForValidation(int noiseRegister)
    {
        int divider = noiseRegister & 7, shift = noiseRegister >> 4;
        return shift >= 14 ? 0 : 262144.0f / (divider == 0 ? 0.5f : divider) / (1 << shift);
    }

    internal static double CgbHighPassFactorForValidation => OracleApu.HighPassFactor;
}
