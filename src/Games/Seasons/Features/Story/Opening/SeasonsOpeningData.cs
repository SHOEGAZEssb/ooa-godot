using System.IO;

namespace Oracles;

internal sealed class SeasonsOpeningData
{
    internal const string Root = SeasonsGameContent.AssetRoot;
    internal SeasonsWorldData World { get; }
    internal readonly byte[] OnoxFlash = OracleAssetCache.ReadBytes(Root + "opening/onox-flash.bin");
    private readonly byte[] _dinHeights = OracleAssetCache.ReadBytes(Root + "opening/din-height.bin");
    internal int OscillatingHeight(int frame) => unchecked((sbyte)_dinHeights[(frame >> 3) & 7]);
    private readonly GeneratedTableRow _forestExit = Table("native_tables", ["profile", "values", "source"]).SingleRow();
    internal NewGameIntroDatabase LinkSprites { get; } = NewGameIntroDatabase.For(Root);
    internal readonly IReadOnlyDictionary<string, IReadOnlyList<CutsceneCommand>> Scripts =
        CutsceneCommandCatalog.LoadPrograms(Root + "opening/commands.tsv");
    private readonly Dictionary<(int, int), (GeneratedTableRow Row, int OamFlags)> _actors = [];
    private readonly Dictionary<(int, int), string> _actorAnimations = [];
    private readonly Dictionary<(int, int), int[]> _actorAnimationCursors = [];
    private readonly Dictionary<int, string> _texts = [];
    private readonly Dictionary<int, byte[]> _registers = [];
    internal (int Duration, int Palette, int NativeAddress)[] CastleLightning { get; }

    internal SeasonsOpeningData(SeasonsWorldData world)
    {
        World = world;
        CastleLightning = Table("castle_lightning", ["duration", "palette", "native-address", "source"]).Rows
            .Select(row => (row.Decimal(0, 1, 254), row.Decimal(1, 0, 2), row.HexWord(2))).ToArray();
        foreach (var row in ActorTable().Rows)
        {
            // the source header is immutable for this imported actor identity;
            // decode it once, not once for every spawned presenter.
            int flags = row.HexByte(10);
            if ((flags & 7) != row.UnsignedDecimal(4))
                throw row.Invalid(10, "native OAM flags consistent with the render palette");
            _actors.Add((row.HexByte(0), row.HexByte(1)), (row, flags));
        }
        foreach (var row in Table("animations", ["id", "index", "frames", "source"]).Rows)
            _actorAnimations.Add((row.HexByte(0), row.HexByte(1)), row.RequiredString(2));
        foreach (var group in Table("animation_cursors", ["id", "index", "frame", "cursor"]).Rows
            .GroupBy(row => (row.HexByte(0), row.HexByte(1))))
        {
            if (!_actorAnimations.ContainsKey(group.Key))
                throw new InvalidDataException("Opening animation cursor has no imported frame stream.");
            _actorAnimationCursors.Add(group.Key, group.OrderBy(row => row.UnsignedDecimal(2))
                .Select((row, frame) => row.UnsignedDecimal(2) == frame && row.HexWord(3) is >= 0x4000 and <= 0x7fff
                    ? row.HexWord(3) : throw row.Invalid(3, "ordered native opening animation cursor")).ToArray());
        }
        foreach (var key in _actorAnimations.Keys.Where(key => key.Item1 is 0x4e or 0x4f or 0x86 or 0x88 or 0xa5))
            if (!_actorAnimationCursors.ContainsKey(key))
                throw new InvalidDataException($"Missing Opening animation cursor ${key.Item1:x2}:${key.Item2:x2}.");
        foreach (var row in Table("text", ["id", "message-base64", "source"]).Rows)
            _texts.Add(row.HexWord(0), row.Base64Utf8(1));
        foreach (var row in Table("gfx_registers", ["index", "registers", "source"]).Rows)
            _registers.Add(row.HexByte(0), row.RequiredString(1).Split(',').Select(value => Convert.ToByte(value, 16)).ToArray());
    }

    private static GeneratedTable ActorTable() => Table("actors", ["id", "subid", "sprite", "tile-base", "palette", "default-animation", "append-sprites", "source-offset", "source", "source-inverted", "native-oam-flags"]);

    private static GeneratedTable Table(string name, string[] columns) => GeneratedTable.Load(
        Root + $"opening/{name}.tsv", new($"Seasons opening {name}", GeneratedTableKeySemantics.Ordered, columns, headerRequired: true));

    internal string Text(int id) => _texts.TryGetValue(id, out var text) ? text :
        throw new NotSupportedException($"Seasons opening: unbound TX_{id:x4}.");

    internal Warp ForestExit(int group, int room)
    {
        string source = _forestExit.RequiredString(2);
        byte[] bytes = _forestExit.SplitRequired(1, ',').Select(value => Convert.ToByte(value, 16)).ToArray();
        if (_forestExit.RequiredString(0) != "forest-exit") throw new InvalidDataException($"{source}: expected forest-exit.");
        return DelayedStandingWarp(group, room, bytes, source);
    }

    internal static Warp DelayedStandingWarp(int group, int room, byte[] bytes, string source)
    {
        if (bytes is not [0x80, _, WarpDestinationTransition.Basic, _, 0x83])
            throw new InvalidDataException($"{source}: expected a direct-room delayed fade and standing arrival.");
        // m_HardcodedWarpA stores wWarpTransition separately from wWarpTransition2.
        // $83 requests cutscene03 with the delayed fade; it is not the arrival mode.
        const int fadeDelay = 4;
        return new(group, room, -1, 0, 0, bytes[0] & 7, bytes[1], bytes[3], 0,
            WarpDestinationTransition.Basic, DirectFadeOut: true, NativeFadeDelay: fadeDelay, NativeSource: source);
    }
    internal byte[] Registers(int index) => _registers[index];
    internal ObjectSpriteFrame[] LinkFrames(int animation, int direction = 0) => LinkSprites.SpriteFrames($"link-native-{animation:x2}-{direction}");
    internal string Animation(int id, int animation) => _actorAnimations.TryGetValue((id, animation), out var frames) ? frames :
        throw new NotSupportedException($"data/seasons/interactionAnimations.s: missing ${id:x2} animation ${animation:x2}.");

    internal int[]? AnimationCursors(int id, int animation) => _actorAnimationCursors.GetValueOrDefault((id, animation));

    private (GeneratedTableRow Row, int OamFlags) ActorSource(int id, int subid)
    {
        if (_actors.TryGetValue((id, subid), out var source)) return source;
        // interactionGetData clamps beyond the terminating subid record.
        int last = _actors.Keys.Where(key => key.Item1 == id).Max(key => key.Item2);
        return _actors[(id, Math.Min(subid, last))];
    }

    internal int NativeOamFlags(int id, int subid) => ActorSource(id, subid).OamFlags;

    internal NpcCharacter CreateActor(int id, int subid, Vector2 position)
    {
        var row = ActorSource(id, subid).Row;
        var actor = SeasonsNpcPresentation.CreateActor(row, id, subid, position, index => Animation(id, index), World.SpritePalettes);
        int animation = row.UnsignedDecimal(5);
        if (AnimationCursors(id, animation) is { } cursors)
            actor.SetScriptAnimation(Animation(id, animation), frameSourceOffsets: null, nativeAnimationCursors: cursors);
        return actor;
    }
    internal static NpcCharacter CreateLoadingDin()
    {
        var row = ActorTable().Rows
            .Single(value => value.HexByte(0) == 0x4e && value.HexByte(1) == 6);
        string frames = Table("animations", ["id", "index", "frames", "source"]).Rows
            .Single(value => value.HexByte(0) == 0x4e && value.HexByte(1) == row.UnsignedDecimal(5)).RequiredString(2);
        return SeasonsNpcPresentation.CreateActor(row, 0x4e, 6, Vector2.Zero, _ => frames,
            OracleGraphicsData.LoadPalette(Root + "world/rooms/room0098-0-spr.bin"));
    }

    internal IReadOnlyList<(int Id, int Subid, Vector2 Position)> TroupePlacements() =>
        Table("troupe", ["index", "id", "subid", "y", "x", "source"]).Rows.Select(row =>
            (row.HexByte(1), row.HexByte(2), new Vector2(row.HexByte(4), row.HexByte(3)))).ToArray();

}
