using System.IO.Compression;

namespace Oracle.Core;

/// <summary>A sourced room cue, full-screen illustration and shared stage program.</summary>
public sealed class RoomPresentation
{
    internal SceneProgram Scenario { get; }
    internal StageBeat[] Beats { get; }
    internal StageSound[][] AudioTracks { get; private set; } = [];
    internal Dictionary<ushort, ModalActor> TextActors { get; } = [];
    internal SceneStrike[] Strikes { get; }
    internal StageTile[] EffectTiles { get; }
    internal byte[][] PaletteFrames { get; }
    private readonly byte[] _image;
    public LayoutAddress Room { get; }
    public byte RequiredCues { get; }
    internal SceneBounds? StartBounds { get; }
    public int Width { get; }
    internal int[] BackdropActors { get; }
    public int BackdropCount => BackdropActors.Length;
    internal int SceneStart { get; }
    internal int FullColor { get; }
    internal byte[] PanoramaPrelude { get; }
    internal byte? PanoramaReturnHold { get; }
    internal int FirstScroll { get; }
    internal int ScrollPeriod { get; }
    internal int ExitFade { get; }
    internal int Hold { get; }
    internal int RemainingToSkip { get; }
    internal byte? PanoramaCueAge { get; }
    internal byte PanoramaCue { get; }
    public IEnumerable<ushort> TextIds => Scenario.TextIds.Distinct();
    public IEnumerable<StageActor> Actors => Beats.SelectMany(beat => beat.Actors).Concat(TextActors.Values.Select(clip => clip.Actor));

    private RoomPresentation(BinaryReader data, byte version)
    {
        Room = new(data.ReadByte(), data.ReadByte());
        RequiredCues = data.ReadByte();
        SceneStart = data.ReadByte();
        FullColor = data.ReadByte();
        FirstScroll = data.ReadByte();
        ScrollPeriod = data.ReadByte();
        ExitFade = data.ReadByte();
        Hold = data.ReadUInt16();
        RemainingToSkip = data.ReadUInt16();
        Width = data.ReadUInt16();
        if (Room.Group > 3 || RequiredCues == 0 || SceneStart == 0 || FullColor <= SceneStart ||
            ScrollPeriod == 0 || FirstScroll > ScrollPeriod || ExitFade == 0 ||
            Hold <= RemainingToSkip || Width <= StartupClip.Width || Width > 320)
            throw new InvalidDataException("Invalid room presentation.");
        _image = new byte[Width * StartupClip.Height * 2];
        data.BaseStream.ReadExactly(_image);
        PanoramaPrelude = version >= 10 ? data.ReadBytes(SceneStart) : [];
        if (version >= 10 && (PanoramaPrelude.Length != SceneStart || PanoramaPrelude.Any(level => level > 31)))
            throw new InvalidDataException("Invalid panorama room fade.");
        PanoramaReturnHold = version >= 11 ? data.ReadByte() : null;
        if (PanoramaReturnHold is > 60)
            throw new InvalidDataException("Invalid panorama room reload duration.");
        Scenario = SceneProgram.Read(data);
        var count = data.ReadByte();
        if (count > 32)
            throw new InvalidDataException("Too many stage beats.");
        Beats = new StageBeat[count];
        for (var i = 0; i < count; i++)
        {
            var duration = data.ReadUInt16();
            var actorCount = data.ReadByte();
            if (duration == 0 || actorCount is 0 or > 16)
                throw new InvalidDataException("Invalid stage beat.");
            var actors = new StageActor[actorCount];
            var anchors = new HashSet<ushort>();
            for (var j = 0; j < actors.Length; j++)
            {
                actors[j] = StageActor.Read(data, version);
                if (!anchors.Add(actors[j].Anchor))
                    throw new InvalidDataException("Duplicate stage actor.");
            }
            var colors = version >= 8 && data.ReadBoolean() ? new ushort[duration] : [];
            for (var age = 0; age < colors.Length; age++)
                colors[age] = data.ReadUInt16();
            Beats[i] = new(duration, actors, colors, []);
        }
        Strikes = new SceneStrike[data.ReadByte()];
        for (var i = 0; i < Strikes.Length; i++)
        {
            var strike = new SceneStrike(data.ReadByte(), data.ReadByte(), data.ReadByte(), data.ReadSByte());
            if (strike.X >= 160 || strike.Y >= 128 || Math.Abs(strike.StartAge) > 2)
                throw new InvalidDataException("Lightning target is outside the room.");
            Strikes[i] = strike;
        }
        EffectTiles = new StageTile[data.ReadByte()];
        for (var i = 0; i < EffectTiles.Length; i++)
        {
            var tile = new StageTile(data.ReadByte(), data.ReadByte(), data.ReadByte(), data.ReadByte());
            if (tile.Cue == 0 || tile.Cell >= 128 || (tile.Cell & 15) >= 10)
                throw new InvalidDataException("Invalid staged tile effect.");
            EffectTiles[i] = tile;
        }
        PaletteFrames = new byte[version >= 8 ? data.ReadUInt16() : data.ReadByte()][];
        if (PaletteFrames.Length > (version >= 8 ? 512 : 64))
            throw new InvalidDataException("Excessive native palette frames.");
        for (var i = 0; i < PaletteFrames.Length; i++)
        {
            PaletteFrames[i] = new byte[64];
            data.BaseStream.ReadExactly(PaletteFrames[i]);
        }
        if (Beats.Any(beat => beat.PaletteTrack.Any(index => index >= PaletteFrames.Length)))
            throw new InvalidDataException("A stage beat refers to an unknown palette.");
        var backdropCount = version >= 6 ? data.ReadByte() : 0;
        if (backdropCount > 16)
            throw new InvalidDataException("Too many staged backgrounds.");
        BackdropActors = new int[backdropCount];
        for (var index = 0; index < backdropCount; index++)
        {
            var beat = data.ReadByte() - 1;
            if (beat >= Beats.Length)
                throw new InvalidDataException("Unknown actor beat for a staged background.");
            BackdropActors[index] = beat;
        }
        if (version >= 7 && data.ReadBoolean())
        {
            var bounds = new SceneBounds(data.ReadByte(), data.ReadByte(), data.ReadByte(), data.ReadByte());
            if (!bounds.IsValid)
                throw new InvalidDataException("Invalid presentation approach bounds.");
            StartBounds = bounds;
        }
        var trailer = data.BaseStream.ReadByte();
        if (trailer == 'O' && data.ReadBytes(3).AsSpan().SequenceEqual("RPS"u8))
        {
            PanoramaCueAge = data.ReadByte();
            PanoramaCue = data.ReadByte();
            if (PanoramaCueAge >= SceneStart || PanoramaCue is < NativeSoundClip.FirstEffect or >= 0xf0)
                throw new InvalidDataException("Invalid panorama sound cue.");
            trailer = data.BaseStream.ReadByte();
        }
        else if (trailer != -1)
            throw new InvalidDataException("Unexpected panorama payload.");

        if (trailer == 'O' && data.ReadBytes(3).AsSpan().SequenceEqual("RSA"u8))
        {
            ReadStageSounds(data);
            trailer = data.BaseStream.ReadByte();
        }
        if (trailer == 'O' && data.ReadBytes(3).AsSpan().SequenceEqual("RTQ"u8))
        {
            ReadAudioTracks(data);
            trailer = data.BaseStream.ReadByte();
        }
        if (trailer == 'O' && data.ReadBytes(3).AsSpan().SequenceEqual("RMA"u8))
        {
            ReadTextActors(data, version);
            trailer = data.BaseStream.ReadByte();
        }
        if (trailer != -1)
            throw new InvalidDataException("Unexpected stage payload.");
    }

    private void ReadTextActors(BinaryReader data, byte version)
    {
        var count = data.ReadByte();
        if (count is 0 or > 16)
            throw new InvalidDataException("Invalid modal actor count.");
        var lines = TextIds.ToHashSet();
        for (var index = 0; index < count; index++)
        {
            var line = data.ReadUInt16();
            var duration = data.ReadUInt16();
            var loop = data.ReadUInt16();
            if (!lines.Contains(line) || duration is 0 or > 5000 || loop != ushort.MaxValue && loop >= duration ||
                TextActors.ContainsKey(line))
                throw new InvalidDataException("Invalid native modal actor.");
            var actor = StageActor.Read(data, version);
            TextActors.Add(line, new(actor, duration, loop));
        }
    }

    private void ReadAudioTracks(BinaryReader data)
    {
        var count = data.ReadByte();
        if (count is 0 or > 16)
            throw new InvalidDataException("Invalid timed scene audio track count.");
        AudioTracks = new StageSound[count][];
        for (var track = 0; track < count; track++)
        {
            var length = data.ReadUInt16();
            if (length is 0 or > 512)
                throw new InvalidDataException("Invalid timed scene audio track length.");
            var sounds = new StageSound[length];
            var prior = -1;
            for (var cue = 0; cue < length; cue++)
            {
                var age = data.ReadUInt16();
                var command = data.ReadByte();
                if (age < prior || !RoomAudio.Supports(command))
                    throw new InvalidDataException("Invalid timed scene audio cue.");
                sounds[cue] = new(age, command);
                prior = age;
            }
            AudioTracks[track] = sounds;
        }
    }

    private void ReadStageSounds(BinaryReader data)
    {
        var count = data.ReadUInt16();
        if (count > 2048)
            throw new InvalidDataException("Too many stage audio cues.");
        var sounds = Beats.Select(_ => new List<StageSound>()).ToArray();
        var lastPosition = -1;
        for (var index = 0; index < count; index++)
        {
            var beat = data.ReadByte();
            var age = data.ReadUInt16();
            var sound = data.ReadByte();
            var position = beat << 16 | age;
            if (position < lastPosition || beat >= Beats.Length || age >= Beats[beat].Duration ||
                !RoomAudio.Supports(sound))
                throw new InvalidDataException("Invalid timed stage sound.");
            sounds[beat].Add(new(age, sound));
            lastPosition = position;
        }
        for (var beat = 0; beat < Beats.Length; beat++)
            Beats[beat] = Beats[beat] with { Sounds = [.. sounds[beat]] };
    }

    public static RoomPresentation Read(Stream source, Game game)
    {
        using var header = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!header.ReadBytes(4).AsSpan().SequenceEqual("ORCP"u8))
            throw new InvalidDataException("Invalid room scene header.");
        var version = header.ReadByte();
        if (version is not (4 or 5 or 6 or 7 or 8 or 9 or 10 or 11) || header.ReadByte() != (byte)game)
            throw new InvalidDataException("Invalid room scene header.");
        using var zip = new ZLibStream(source, CompressionMode.Decompress, leaveOpen: true);
        using var data = new BinaryReader(zip);
        return new(data, version);
    }

    public void CopyRgb(Span<byte> destination) => StartupClip.DecodeRgb565(_image, destination);
    internal readonly record struct StageTile(byte Cue, byte Cell, byte Metatile, byte Collision);
    internal readonly record struct StageSound(ushort Age, byte Command);
    internal sealed record StageBeat(ushort Duration, StageActor[] Actors, ushort[] PaletteTrack, StageSound[] Sounds);
    internal sealed record ModalActor(StageActor Actor, ushort Duration, ushort Loop)
    {
        internal RoomActorPose At(int age) => Actor.At(age < Duration ? age : Loop == ushort.MaxValue
            ? Duration - 1 : Loop + (age - Loop) % (Duration - Loop));
    }
}

public readonly record struct PanoramaFrame(bool ShowIllustration, int X, float White);

internal sealed class PanoramaTimeline(RoomPresentation data)
{
    private int _age = -1;
    private int _exitAge = -1;
    internal PanoramaFrame Frame { get; private set; }
    internal byte SoundCue => (_age == data.PanoramaCueAge || _exitAge == 0) ? data.PanoramaCue : (byte)0;

    internal static float ReturnWhite(int elapsed, int hold) =>
        (elapsed < hold ? 31 : Math.Max(0, 27 - 3 * (elapsed - hold))) / 31f;

    internal bool Advance(bool aPressed)
    {
        _age++;
        if (_exitAge >= 0)
        {
            _exitAge++;
            var white = data.PanoramaReturnHold.HasValue
                ? Math.Min(31, 1 + 3 * (_exitAge - 1)) / 31f
                : Math.Min(1, (float)_exitAge / data.ExitFade);
            Frame = Frame with { White = white };
            return _exitAge > data.ExitFade;
        }
        if (_age < data.SceneStart)
        {
            // New packs record the palette steps over the room before the illustration is loaded.
            var white = data.PanoramaPrelude.Length != 0 ? data.PanoramaPrelude[_age] / 31f
                : Math.Min(1, (_age + 1) / 11f);
            Frame = new(false, 0, white);
        }
        else if (_age < data.FullColor)
        {
            var white = _age == data.SceneStart ? 31 : Math.Min(31, 3 * (data.FullColor - _age));
            Frame = new(true, 0, white / 31f);
        }
        else
        {
            var elapsed = _age - data.FullColor;
            var scroll = elapsed < data.FirstScroll ? 0 : 1 + (elapsed - data.FirstScroll) / data.ScrollPeriod;
            Frame = new(true, Math.Min(data.Width - StartupClip.Width, scroll), 0);
            if (elapsed >= data.Hold || aPressed && elapsed > data.Hold - data.RemainingToSkip)
                _exitAge = 0;
        }
        return false;
    }
}
