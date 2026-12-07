
namespace Oracles;

/// <summary>Persistent sound request queue, original driver, and CGB audio output.</summary>
public partial class OracleSoundEngine : Node
{
    public const int SampleRate = 44100;
    // Capacity must also accommodate larger device mixer bursts. This is
    // storage capacity, not how far ahead we fill the playback.
    internal const float OutputBufferLengthSeconds = 0.2f;
    private const int OutputLeadFrames = 1024;
    private const int MaximumOutputLeadFrames = SampleRate / 10;
    private const int MaximumQueuedOutputFrames = SampleRate / 15;
    // Allow two fixed updates of mixer/host phase variation before treating
    // queued PCM as stale. Trim back to the target only beyond this high mark.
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

    public int ActiveMusic { get; private set; }
    // wActiveMusic is a room-selection gate, independent of the song queued
    // in the driver. Octogon clears it while MUS_BOSS continues playing.
    internal int NativeActiveMusic { get; private set; } = 0xff;
    // wActiveMusic2 retains the room's selected song while a boss or script
    // owns the active song. Native cutscenes restore this byte explicitly.
    internal int NativeRoomMusic { get; private set; } = 0xff;
    internal void SetNativeRoomMusic(int music) => NativeRoomMusic = music;
    internal void SetNativeActiveMusic(int music) => NativeActiveMusic = music;
    internal void SetNativeMusicSelection(int roomMusic, int activeMusic)
    { NativeRoomMusic = roomMusic; NativeActiveMusic = activeMusic; }
    public bool Disabled => _driver.ReadState(OracleWramLayout.Shared.Value.Require(_data.Game, "wSoundDisabled")) != 0;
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

    public OracleSoundEngine()
    {
        _enableOutput = true;
        _apu = new OracleApu(QueueSample);
        _clockOrigin = _apu.Clocks;
    }

    internal OracleSoundEngine(OracleSoundData data, bool enableOutput, bool allowHeadlessOutput = false)
    {
        _data = data;
        _enableOutput = enableOutput;
        _allowHeadlessOutput = allowHeadlessOutput;
        _apu = new OracleApu(enableOutput ? QueueSample : null);
        _driver = new OracleSoundDriver(data, _apu);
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
        // Godot 4.7.1 playback holds a raw generator pointer until the mixer retires it.
        _playback?.SetMeta("_oracle_generator", stream);
        _outputDiagnostics = OracleAudioOutputDiagnostics.CreateIfEnabled();
    }

    public override void _ExitTree()
    {
        ReleaseOutput();
        _requestObserver = null;
    }

    // Explicit shutdown may precede tree destruction so the AudioServer can
    // drain its mixer-owned playback reference while engine phases still run.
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
        if (NativeActiveMusic == 0 || NativeActiveMusic == NativeRoomMusic) return;
        NativeActiveMusic = NativeRoomMusic;
        PlayNativeSound(NativeRoomMusic);
    }

    public void PlayMusicIfChanged(int music)
    {
        if (music != ActiveMusic) PlaySound(music == 0 ? SoundId.SndCtrlStopMusic : music);
    }

    internal void ClearActiveMusic()
    {
        // essence.s state7 clears wActiveMusic to suppress room selection.
        // This does not enqueue SNDCTRL_STOPMUSIC or interrupt the driver.
        ActiveMusic = 0;
        NativeActiveMusic = 0;
    }

    public void SetMusicVolume(int volume)
    {
        // bank0.s:setMusicVolume writes hMusicVolume; timerInterrupt applies
        // its last requested value BEFORE draining wMusicQueue.
        _requestedVolume = Math.Clamp(volume, 0, 3);
        _volumePending = true;
    }

    internal void RestartNativeSound()
    {
        int roomMusic = NativeRoomMusic, activeMusic = NativeActiveMusic;
        RestartSound();
        SetNativeMusicSelection(roomMusic, activeMusic);
    }

    public void RestartSound()
    {
        _driver.Stop();
        // restartSound/enableTimer discard pending requests, retaining the
        // driver volume, fades, disabled state and pending hMusicVolume write.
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

    // Native playSound queues a request without writing wActiveMusic.
    internal void PlayNativeSound(int soundId) => QueueSound(soundId, updateNativeMusic: false);

    public void PlaySound(int soundId) => QueueSound(soundId, updateNativeMusic: true);

    private void QueueSound(int soundId, bool updateNativeMusic)
    {
        if (soundId == SoundId.MusNone) return;
        if ((uint)soundId >= OracleSoundData.SoundCount &&
            soundId is not (SoundId.SndCtrlStopMusic or SoundId.SndCtrlStopSfx or SoundId.SndCtrlDisable or SoundId.SndCtrlEnable or
                SoundId.SndctrlFastFadein or SoundId.SndctrlMediumFadein or SoundId.SndctrlSlowFadein or SoundId.SndCtrlFastFadeOut or SoundId.SndCtrlMediumFadeOut or SoundId.SndCtrlSlowFadeOut))
            throw new ArgumentOutOfRangeException(nameof(soundId), $"Unsupported original sound ${soundId:x2}.");
        _requestObserver?.OnSoundRequested(soundId);
        // The original 16-byte ring has no overflow guard. Tail meeting head
        // means empty, including when exactly 16 requests overwrite the queue.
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
        // Preserve every update's audio when a host frame batches gameplay.
        // Hardware clocks are independent of driver enable/mute state.
        long target = _clockOrigin + ++_updateCount * OracleApu.ClockRate / FixedUpdateClock.UpdatesPerSecond;
        if (_apu.Clocks < target) _apu.AdvanceClocks(checked((int)(target - _apu.Clocks)));
        if (_outputDiagnostics is not null) _outputDiagnostics.ObserveTick(diagnosticStart);
    }

    private void QueueSample(Vector2 sample)
    {
        // Bound latency after a host stall. This is presentation backpressure;
        // all driver and APU updates still execute, including discarded audio.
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
        // Learn a larger reserve only when this output device underruns.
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

        // Flush only after the complete host-frame batch. Count BOTH queues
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
            // Bridge only a presentation discontinuity. Ordinary APU samples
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
