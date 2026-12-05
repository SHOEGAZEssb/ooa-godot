using System.IO.Compression;

namespace Oracle.Core;

/// <summary>Original publication frames for a sourced Oracle textbox.</summary>
public sealed class NativeTextbox
{
    public const int Width = 144;
    public const int Height = 40;
    private const int MaximumUpdates = 8192;
    private const int MaximumShortcutUpdates = 128;
    private const int PixelBytes = Width * Height * 3;

    private readonly byte[][] _art;
    private readonly DialogueFrame[] _timeline;
    private readonly byte[][]? _sounds;
    private readonly TimedInput?[]? _timedInputs;
    private readonly Action<byte>? _playSound;
    private int _tick = -1;
    private TimedInput? _activeInput;
    private int _inputUpdate;
    private bool _arrowState;
    private bool _showArrow;

    private enum InputGate : byte { Timed, NextPage, Close }
    private readonly record struct DialogueFrame(ushort Image, InputGate Gate, ushort Arrow);
    private readonly record struct TimedInput(ushort Target, InputUpdate[] Updates);
    private readonly record struct InputUpdate(ushort Image, byte[] Sounds);

    private NativeTextbox(byte[][] art, DialogueFrame[] timeline, byte top, bool followsPlayer, byte[][]? sounds,
        TimedInput?[]? timedInputs, Action<byte>? playSound)
        => (_art, _timeline, Top, FollowsPlayer, _sounds, _timedInputs, _playSound) =
            (art, timeline, top, followsPlayer, sounds, timedInputs, playSound);

    public int Left => 8;
    public int Top { get; }
    public bool FollowsPlayer { get; }

    /// <summary>Place an ordinary world textbox opposite the player's on-screen position.</summary>
    public (int Left, int Top) WorldPosition(WalkingPosition player, RoomCamera camera)
    {
        if (!FollowsPlayer)
            return (Left, Top);
        var fieldY = unchecked((byte)((player.Y >> 8) - camera.Y));
        return (Left + GridOffset(camera.X), (fieldY < 0x48 ? 80 : 8) + GridOffset(camera.Y));

        static int GridOffset(int coordinate) => ((coordinate + 4) & ~7) - coordinate;
    }
    public bool IsOpen => _tick >= 0;
    public int PublicationIndex => _tick;
    public bool AwaitsInput => IsOpen && _timeline[_tick].Gate != InputGate.Timed;
    public int? ImageIndex => _activeInput is { } input ? input.Updates[_inputUpdate].Image
        : IsOpen ? (_showArrow ? _timeline[_tick].Arrow : _timeline[_tick].Image) : null;
    public int ImageCount => _art.Length;
    public ReadOnlySpan<byte> RenderRgb(int index) => _art[index];

    public void Open()
    {
        _activeInput = null;
        _arrowState = true;
        _showArrow = false;
        _tick = 0;
        PublishSound();
    }

    internal void EmitSound(byte command) => _playSound?.Invoke(command);

    private void PublishSound()
    {
        if (_sounds is null || _playSound is null || !IsOpen)
            return;
        foreach (var command in _sounds[_tick])
            _playSound(command);
    }

    /// <summary>Advance the visible dialogue or apply a captured native input transition.</summary>
    public void Tick(bool aOrBPressed, bool otherPressed = false, int frameCounter = 1)
    {
        if (!IsOpen)
            return;

        if (_activeInput is not null)
        {
            AdvanceTimedInput();
            return;
        }

        var gate = _timeline[_tick].Gate;
        if (gate == InputGate.Timed && aOrBPressed && _timedInputs?[_tick] is { } input)
        {
            _activeInput = input;
            _inputUpdate = -1;
            _showArrow = false;
            AdvanceTimedInput();
            return;
        }

        if (gate == InputGate.NextPage && !aOrBPressed)
        {
            if ((frameCounter & 15) == 0)
            {
                _arrowState = !_arrowState;
                _showArrow = _arrowState;
            }
            return;
        }

        if (gate == InputGate.Close && !aOrBPressed && !otherPressed)
            return;

        _showArrow = false;
        if (++_tick == _timeline.Length)
            _tick = -1;
        PublishSound();
    }

    private void AdvanceTimedInput()
    {
        if (_activeInput is not { } input)
            return;
        var update = input.Updates[++_inputUpdate];
        foreach (var command in update.Sounds)
            EmitSound(command);
        if (_inputUpdate + 1 == input.Updates.Length)
        {
            _tick = input.Target;
            _activeInput = null;
        }
    }

    public static NativeTextbox Read(Stream source, byte expectedIndex, DialogueFont? font = null, string? name = null, Action<byte>? playSound = null)
    {
        using var header = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        try
        {
            if (!header.ReadBytes(4).AsSpan().SequenceEqual("ORDG"u8))
                throw new InvalidDataException("Not a native Oracle textbox capture.");
            var format = header.ReadByte();
            if (format is not (2 or 3) || header.ReadByte() != 8)
                throw new InvalidDataException("Not a native Oracle textbox capture.");

            var placement = header.ReadByte();
            var followsPlayer = (placement & 0x80) != 0;
            var top = (byte)(placement & 0x7f);
            if (followsPlayer && top is not (8 or 80) || top + Height > RoomBackground.Height || header.ReadByte() != Width ||
                header.ReadByte() != Height || header.ReadByte() != expectedIndex)
                throw new InvalidDataException("Incorrect native Oracle textbox identity or dimensions.");

            var ticks = header.ReadUInt16();
            var images = header.ReadUInt16();
            if (ticks is 0 or > MaximumUpdates || images is 0 or > 1024)
                throw new InvalidDataException("Invalid textbox capture size.");

            if (format == 3 && (font is null || name is null || name.Length != header.ReadByte() || !new StartupFile(name, 0).IsValid))
                throw new InvalidDataException("The named textbox does not match the file name or font.");
            using var expanded = new ZLibStream(source, CompressionMode.Decompress, leaveOpen: true);
            using var reader = new BinaryReader(expanded);
            var timeline = new DialogueFrame[ticks];
            for (var index = 0; index < ticks; index++)
            {
                var image = reader.ReadUInt16();
                var gate = (InputGate)reader.ReadByte();
                var arrow = reader.ReadUInt16();
                if (image >= images || gate > InputGate.Close ||
                    (gate == InputGate.NextPage ? arrow >= images : arrow != ushort.MaxValue))
                    throw new InvalidDataException("Invalid textbox publication frame.");
                timeline[index] = new DialogueFrame(image, gate, arrow);
            }
            var frames = new byte[images][];
            for (var index = 0; index < images; index++)
            {
                frames[index] = reader.ReadBytes(PixelBytes);
                if (frames[index].Length != PixelBytes)
                    throw new InvalidDataException("Truncated textbox image.");
            }
            if (format == 3)
                foreach (var frame in frames)
                {
                    var substitutions = reader.ReadByte();
                    if (substitutions > 32)
                        throw new InvalidDataException("Invalid number of name slots in a textbox frame.");
                    for (var glyph = 0; glyph < substitutions; glyph++)
                    {
                        var character = reader.ReadByte();
                        var x = reader.ReadByte();
                        var y = reader.ReadSByte();
                        var ink = reader.ReadBytes(3);
                        if (character >= name!.Length || x > Width - 8 || x % 8 != 0 || y is < -15 or >= Height || ink.Length != 3)
                            throw new InvalidDataException("Invalid name character position in a textbox frame.");
                        font!.Draw(name[character], ink, frame, x, y);
                    }
                }
            byte[][]? sounds = null;
            TimedInput?[]? timedInputs = null;
            var prefix = expanded.ReadByte();
            if (prefix != -1)
            {
                var kind = reader.ReadBytes(3);
                var namedAudio = kind.AsSpan().SequenceEqual("RDM"u8);
                if (prefix != 'O' || !(kind.AsSpan().SequenceEqual("RDA"u8) || namedAudio && format == 3))
                    throw new InvalidDataException("Unexpected bytes after the textbox capture.");
                var variants = namedAudio ? 1 << name!.Length : 1;
                var selected = 0;
                if (namedAudio)
                    for (var index = 0; index < name!.Length; index++)
                        if (name[index] == ' ')
                            selected |= 1 << index;
                sounds = new byte[ticks][];
                for (var variant = 0; variant < variants; variant++)
                for (var index = 0; index < ticks; index++)
                {
                    var commands = ReadSounds();
                    if (variant == selected)
                        sounds[index] = commands;
                }
                prefix = expanded.ReadByte();
                if (prefix != -1)
                {
                    var inputKind = reader.ReadBytes(3);
                    var namedInput = namedAudio && inputKind.AsSpan().SequenceEqual("RDN"u8);
                    if (prefix != 'O' || !(namedInput || inputKind.AsSpan().SequenceEqual("RDK"u8)))
                        throw new InvalidDataException("Unexpected bytes after textbox audio.");
                    var inputVariants = namedInput ? variants : 1;
                    var inputSelected = namedInput ? selected : 0;
                    var entries = reader.ReadUInt16();
                    if (entries is 0 || entries > ticks)
                        throw new InvalidDataException("Invalid timed textbox input count.");
                    timedInputs = new TimedInput?[ticks];
                    var previous = -1;
                    for (var index = 0; index < entries; index++)
                    {
                        var from = reader.ReadUInt16();
                        var target = reader.ReadUInt16();
                        var length = reader.ReadUInt16();
                        if (from <= previous || from >= target || target >= ticks ||
                            timeline[from].Gate != InputGate.Timed || timeline[target].Gate == InputGate.Timed ||
                            length is 0 or > MaximumShortcutUpdates)
                            throw new InvalidDataException("Invalid timed textbox input transition.");
                        for (var between = from + 1; between < target; between++)
                            if (timeline[between].Gate != InputGate.Timed)
                                throw new InvalidDataException("A timed input skipped a textbox input gate.");
                        var updates = new InputUpdate[length];
                        for (var age = 0; age < length; age++)
                        {
                            var image = reader.ReadUInt16();
                            if (image >= images)
                                throw new InvalidDataException("Invalid timed textbox input image.");
                            for (var variant = 0; variant < inputVariants; variant++)
                            {
                                var commands = ReadSounds();
                                if (variant == inputSelected)
                                    updates[age] = new InputUpdate(image, commands);
                            }
                        }
                        if (updates[^1].Image != timeline[target].Image)
                            throw new InvalidDataException("Timed textbox input does not match its destination.");
                        timedInputs[from] = new TimedInput(target, updates);
                        previous = from;
                    }
                    if (expanded.ReadByte() != -1)
                        throw new InvalidDataException("Unexpected bytes after timed textbox input.");
                }
            }
            return new NativeTextbox(frames, timeline, top, followsPlayer, sounds, timedInputs, playSound);

            byte[] ReadSounds()
            {
                var count = reader.ReadByte();
                if (count > 15)
                    throw new InvalidDataException("Invalid textbox audio event count.");
                var commands = reader.ReadBytes(count);
                if (commands.Length != count || commands.Contains((byte)0))
                    throw new InvalidDataException("Invalid native textbox audio commands.");
                return commands;
            }
        }
        catch (EndOfStreamException error)
        {
            throw new InvalidDataException("Truncated textbox capture.", error);
        }
    }
}
