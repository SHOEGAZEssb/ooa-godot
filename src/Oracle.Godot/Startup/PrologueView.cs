using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

internal sealed partial class PrologueView : Node2D
{
    private const int CursorCycleFrames = PrologueSequence.CapturedWaitFrames + 1;
    private readonly byte[] _rgb = new byte[StartupClip.Width * StartupClip.Height * 3];
    private readonly Queue<byte[]> _tail = new();
    private Func<byte, StartupClip> _open = null!;
    private Func<byte, AudioStreamWav> _sound = null!;
    private ProloguePresentation _presentation = null!;
    private PrologueSequence _flow = null!;
    private StartupClip? _active;
    private ImageTexture? _texture;
    private AudioStreamPlayer? _audio;
    private double _updates;
    private bool _finished;
    internal event Action<ProloguePresentation>? PlayRequested;

    internal void Initialize(ProloguePresentation presentation, Func<byte, StartupClip> open, Func<byte, AudioStreamWav> sound)
    {
        (_presentation, _open, _sound) = (presentation, open, sound);
        var lengths = new int[presentation.SegmentCount];
        for (byte i = 0; i < lengths.Length; i++)
        {
            using var clip = open(i);
            lengths[i] = clip.Length;
        }
        _flow = new(lengths);
    }

    public override void _Ready()
    {
        _audio = new AudioStreamPlayer();
        AddChild(_audio);
        OpenSegment();
    }

    private void OpenSegment()
    {
        _active?.Dispose();
        _tail.Clear();
        var index = (byte)_flow.Segment;
        _active = _open(index);
        var sound = _sound(index);
        if (index + 1 < _presentation.SegmentCount)
        {
            // Continue playing the captured waiting tail, rather than restart the whole scene.
            sound.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
            sound.LoopEnd = sound.Data.Length / 4;
            sound.LoopBegin = Math.Max(0, sound.LoopEnd - (int)(NativeSoundClip.SampleRate * CursorCycleFrames / StartupAttract.UpdatesPerSecond));
        }
        _audio!.Stream = sound;
        _audio.Play();
        GD.Print($"ORACLE_PROLOGUE_SEGMENT {index + 1}/{_presentation.SegmentCount}");
    }

    public override void _Process(double delta)
    {
        if (_finished)
            return;
        _updates += Math.Min(delta, 0.1) * StartupAttract.UpdatesPerSecond;
        var input = FileSelectView.SampleInput();
        while (_updates >= 1)
        {
            _updates--;
            var segment = _flow.Segment;
            var frame = _flow.Frame;
            var waiting = _flow.Waiting;
            _flow.Tick(input);
            if (_flow.Complete)
            {
                _finished = true;
                _audio!.Stop();
                PlayRequested?.Invoke(_presentation);
                return;
            }
            if (_flow.Segment != segment)
            {
                OpenSegment();
                AdvanceFrame();
            }
            else if (_flow.Frame != frame)
            {
                AdvanceFrame();
                if (!waiting && _flow.Waiting)
                    GD.Print($"ORACLE_PROLOGUE_WAIT {_flow.Segment + 1}");
            }
            else if (waiting && _tail.Count != 0)
            {
                var pixels = _tail.Dequeue();
                _tail.Enqueue(pixels);
                StartupClip.DecodeRgb565(pixels, _rgb);
                UpdatePicture();
            }
        }
    }

    private void AdvanceFrame()
    {
        var clip = _active!;
        var changed = clip.Advance();
        if (clip.Length - clip.Position < CursorCycleFrames && _flow.Segment + 1 < _presentation.SegmentCount)
            _tail.Enqueue(clip.Pixels.ToArray());
        if (changed)
        {
            clip.CopyRgb(_rgb);
            UpdatePicture();
        }
    }

    private void UpdatePicture()
    {
        using var buffer = Image.CreateFromData(StartupClip.Width, StartupClip.Height, false, Image.Format.Rgb8, _rgb);
        if (_texture is null)
            _texture = ImageTexture.CreateFromImage(buffer);
        else
            _texture.Update(buffer);
        QueueRedraw();
    }

    public override void _Draw()
    {
        DrawRect(HandheldDisplay.Bounds, Colors.Black);
        if (_texture is not null)
            DrawTexture(_texture, Vector2.Zero);
    }

    public override void _ExitTree() => _active?.Dispose();
}
