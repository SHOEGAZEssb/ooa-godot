
namespace Oracles;

/// <summary>Resolves timed tile uploads and distinguishes direct loads from eager initialization.</summary>
public sealed class OracleAnimationData
{

    private readonly Header[] _headers;
    private readonly Dictionary<int, Frame[][]> _groups = new();
    private readonly Dictionary<int,int> _initialStates=[];
    private readonly Dictionary<int, int[][]> _queuedSchedules = [];
    private readonly Image[] _sheets = new Image[3];

    private readonly string _assetRoot;
    private readonly int _headerCount;
    private readonly int _groupCount;


    internal OracleAnimationData(string assetRoot)
    {
        _assetRoot = assetRoot;
        _headerCount = assetRoot == SeasonsGameContent.AssetRoot ? 98 : 112;
        _groupCount = assetRoot == SeasonsGameContent.AssetRoot ? 27 : 22;
        _headers = LoadHeaders();
        LoadTracks();
        foreach(var row in GeneratedTable.Load(_assetRoot + "animations/groups.tsv",new("Animation group initial state",GeneratedTableKeySemantics.Unique,
            ["group","initial-state","source"],["group"],headerRequired:true)).Rows)
        {
            int group=row.Decimal(0,0,_groupCount - 1),state=row.HexByte(1);
            if((state&15)!=(1<<_groups[group].Length)-1)throw row.Invalid(1,"one active bit per native animation track");
            _initialStates.Add(group,state);
        }
        if(_initialStates.Count!=_groups.Count)throw new InvalidOperationException("animationGroups.s: missing initial animation state.");
        for (int sheet = 0; sheet < _sheets.Length; sheet++)
            _sheets[sheet] = OracleGraphicsCache.LoadImage(
                _assetRoot + $"gfx/gfx_animations_{sheet + 1}.png");
        ValidateHeaderRanges();
    }

    /// <summary>Returns DMA writes in order. Later uploads replace only overlapping tiles.</summary>
    public int[] GetActiveHeaders(int group, long tick)
    {
        if (group == 0xff || !_groups.TryGetValue(group, out Frame[][]? tracks))
            return Array.Empty<int>();

        if (_assetRoot == SeasonsGameContent.AssetRoot)
        {
            if (!_queuedSchedules.TryGetValue(group, out var schedule))
                _queuedSchedules[group] = schedule = BuildQueuedSchedule(tracks, _initialStates[group]);
            int period = schedule.Length / 2;
            long update = Math.Max(0, tick);
            return schedule[update < period ? update : period + update % period];
        }

        var result = new List<int>();
        foreach (Frame[] track in tracks)
            AppendAppliedHeaders(track, tick, result,(_initialStates[group]&0x80)!=0);
        return result.ToArray();
    }

    // animations.s: Seasons drains one initial data update, then one queued upload per tick.
    // keep the first cycle separate because initialization drains simultaneous writes immediately.
    private static int[][] BuildQueuedSchedule(Frame[][] tracks, int state)
    {
        int period = 1;
        foreach (var track in tracks)
        {
            int duration = track.Sum(frame => frame.Duration);
            int gcd = (int)System.Numerics.BigInteger.GreatestCommonDivisor(period, duration);
            period = checked(period / gcd * duration);
        }
        var playback = new DirectPlayback();
        playback.Load(tracks, state);
        var schedule = new int[2 * period][];
        int[] active = schedule[0] = playback.Initialize();
        for (int tick = 1; tick < schedule.Length; tick++)
        {
            if (playback.Advance() is int header)
                active = [.. active.Where(previous => previous != header), header];
            schedule[tick] = active;
        }
        return schedule;
    }

    /// <summary>Direct loads skip initialization and drain at most one prior header per update.</summary>
    public int[] GetActiveHeadersAfterDirectLoad(int group, long completedUpdates)
    {
        if (group == 0xff || !_groups.TryGetValue(group, out Frame[][]? tracks))
            return Array.Empty<int>();

        var playback = new DirectPlayback();
        playback.Load(tracks, _initialStates[group]);
        var applied = new List<int>();
        for (long update = 0; update < completedUpdates; update++)
            if (playback.Advance() is int header) applied.Add(header);
        return applied.ToArray();
    }

    internal void LoadDirect(DirectPlayback playback, int group) =>
        playback.Load(_groups[group], _initialStates[group]);

    internal sealed class DirectPlayback
    {
        private readonly Queue<int> _pending = new();
        private Frame[][] _tracks = [];
        private int[] _indices = [], _counters = [];
        private bool _forced;

        internal void Load(Frame[][] tracks, int state)
        {
            // bank0.s:loadAnimationData resets both queue cursors. Tiles already in VRAM stay visible.
            _pending.Clear();
            _tracks = tracks;
            _indices = new int[tracks.Length];
            _counters = tracks.Select(track => track[0].Duration).ToArray();
            _forced = (state & 0x80) != 0;
        }

        internal int[] Initialize()
        {
            Advance();
            int[] uploads = _pending.ToArray();
            _pending.Clear();
            return uploads;
        }

        internal int? Advance()
        {
            int? upload = _pending.TryDequeue(out int header) ? header : null;
            for (int track = 0; track < _tracks.Length; track++)
            {
                if (!_forced && --_counters[track] != 0) continue;
                var frames = _tracks[track];
                _pending.Enqueue(frames[_indices[track]].HeaderIndex);
                _indices[track] = (_indices[track] + 1) % frames.Length;
                _counters[track] = frames[_indices[track]].Duration;
            }
            _forced = false;
            return upload;
        }
    }

    /// <summary>Reads the most recent matching tile from a shared, read-only sheet.</summary>
    public bool TryGetOverride(int[] activeHeaders, int destinationTile, out Image source, out int sourceTile)
    {
        for (int index = activeHeaders.Length - 1; index >= 0; index--)
        {
            int headerIndex = activeHeaders[index];
            Header header = _headers[headerIndex];
            int offset = destinationTile - header.DestinationTile;
            if (offset < 0 || offset >= header.TileCount)
                continue;

            source = _sheets[header.Sheet - 1];
            sourceTile = header.SourceTile + offset;
            return true;
        }

        source = null!;
        sourceTile = -1;
        return false;
    }

    private static void AppendAppliedHeaders(Frame[] frames, long tick, List<int> result,bool initiallyForced)
    {
        int cycleLength = 0;
        foreach (Frame frame in frames)
            cycleLength += frame.Duration;

        int frameIndex = 0;
        int counter = frames[0].Duration;

        void ApplyCurrentFrame()
        {
            result.Add(frames[frameIndex].HeaderIndex);
            frameIndex = (frameIndex + 1) % frames.Length;
            counter = frames[frameIndex].Duration;
        }

        // initializeAnimations retains the group's initial state for its
        // first data update, then forces two more updates. Bit7 in the source
        // group can therefore force all three eager writes.
        counter--;
        if (counter == 0||initiallyForced)
            ApplyCurrentFrame();
        ApplyCurrentFrame();
        ApplyCurrentFrame();

        void AdvanceTicks(long count)
        {
            // only counter expiry emits a DMA write. Jump over unchanged
            // updates while retaining the exact zero boundary and write order.
            while (count >= counter)
            {
                count -= counter;
                ApplyCurrentFrame();
            }
            counter -= (int)count;
        }

        // once one full cycle has executed, all destination ranges have a
        // persistent value and subsequent complete cycles can be skipped.
        long remaining = Math.Max(0, tick);
        long firstCycle = Math.Min(remaining, cycleLength);
        AdvanceTicks(firstCycle);
        remaining -= firstCycle;
        if (remaining > 0)
            AdvanceTicks(remaining % cycleLength);
    }

    private Header[] LoadHeaders()
    {
        GeneratedTable table = GeneratedTable.Load(
            _assetRoot + "animations/headers.tsv",
            new GeneratedTableSchema(
                "animation DMA headers",
                GeneratedTableKeySemantics.Unique,
                ["index", "sheet", "destination-tile", "tile-count", "source-tile"],
                ["index"],
                headerRequired: true));
        var headers = new List<Header>();
        foreach (GeneratedTableRow row in table.Rows)
        {
            if (row.UnsignedDecimal(0) != headers.Count)
                throw row.Invalid(0, $"sequential index {headers.Count}");
            headers.Add(new Header(
                row.UnsignedDecimal(1), row.UnsignedDecimal(2),
                row.UnsignedDecimal(3), row.UnsignedDecimal(4)));
        }
        if (headers.Count != _headerCount)
            throw new InvalidOperationException($"Expected {_headerCount} animation headers, loaded {headers.Count}.");
        return headers.ToArray();
    }

    private void LoadTracks()
    {
        GeneratedTable table = GeneratedTable.Load(
            _assetRoot + "animations/tracks.tsv",
            new GeneratedTableSchema(
                "animation tracks",
                GeneratedTableKeySemantics.Grouped,
                ["group", "track", "frames(duration:gfx-index)"],
                ["group"],
                headerRequired: true));
        var tracksByGroup = new Lookup<int, Frame[]>();
        foreach (GeneratedTableRow row in table.Rows)
        {
            int group = row.UnsignedDecimal(0);
            int track = row.UnsignedDecimal(1);
            List<Frame[]> tracks = tracksByGroup.GetOrAdd(group);
            if (track != tracks.Count)
                throw new InvalidOperationException($"Animation group {group:x2} has nonsequential tracks.");

            string[] encodedFrames = row.RequiredString(2).Split(',');
            var frames = new Frame[encodedFrames.Length];
            for (int index = 0; index < encodedFrames.Length; index++)
            {
                string[] pair = encodedFrames[index].Split(':');
                if (pair.Length != 2 ||
                    !int.TryParse(pair[0], out int duration) || duration <= 0 ||
                    !int.TryParse(pair[1], out int header) ||
                    header < 0 || header >= _headers.Length)
                {
                    throw row.Invalid(2, "comma-separated positive duration:header-index pairs");
                }
                frames[index] = new Frame(duration, header);
            }
            tracks.Add(frames);
        }

        foreach ((int group, IReadOnlyList<Frame[]> tracks) in tracksByGroup)
            _groups[group] = [.. tracks];
        if (_groups.Count != _groupCount)
            throw new InvalidOperationException($"Expected {_groupCount} animation groups, loaded {_groups.Count}.");
    }

    private void ValidateHeaderRanges()
    {
        foreach (Header header in _headers)
        {
            if (header.Sheet < 1 || header.Sheet > _sheets.Length ||
                header.DestinationTile < 0 || header.DestinationTile + header.TileCount > 256)
                throw new InvalidOperationException($"Animation header has an invalid destination: {header}.");

            Image sheet = _sheets[header.Sheet - 1];
            int availableTiles = (sheet.GetWidth() / 8) * (sheet.GetHeight() / 8);
            if (header.SourceTile < 0 || header.SourceTile + header.TileCount > availableTiles)
                throw new InvalidOperationException($"Animation header exceeds its source sheet: {header}.");
        }
    }
}

/// <summary>A tile upload replaces only its destination range. Sheet numbers are one-based.</summary>
public readonly record struct Header(int Sheet, int DestinationTile, int TileCount, int SourceTile);

/// <summary>Expiry queues a header. The corresponding upload can occur on a later update.</summary>
public readonly record struct Frame(int Duration, int HeaderIndex);
