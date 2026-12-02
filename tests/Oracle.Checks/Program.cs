using Oracle.Core;
using System.Security.Cryptography;

if (args.Length is not (1 or 2) || (args.Length == 2 && args[1] != "--entrances"))
{
    Console.Error.WriteLine("Usage: Oracle.Checks <generated-pack-directory> [--entrances]");
    return 2;
}

var ages = File.ReadAllBytes(Path.Combine(args[0], "ages.orly"));
var seasons = File.ReadAllBytes(Path.Combine(args[0], "seasons.orly"));
var checks = new List<(string Name, Action Run)>
{
    ("Ages physical layout inventory matches the clean US reference", () =>
        CheckPack(ages, Game.Ages, 1536, "6f3c43b6e18bc01e488f69672d77d8b844c89dabe24f8ef63d9c94c89bab4444")),
    ("Seasons physical layout inventory matches the pinned US build", () =>
        CheckPack(seasons, Game.Seasons, 1792, "2f5f98d37d1ab570b6ff5f520c2da21184715159a2323dbe5abbec8a1dd6d5c0")),
    ("Group four is small in Seasons and large in Ages", () =>
    {
        Equal(16, Parse(ages, Game.Ages).Get(new(4, 0)).Stride);
        Equal(10, Parse(seasons, Game.Seasons).Get(new(4, 0)).Stride);
    }),
    ("Ages aliases preserve layout bytes", () =>
    {
        var pack = Parse(ages, Game.Ages);
        var original = pack.Get(new(4, 0));
        var alias = pack.Get(new(4, 0x0e));
        for (var y = 0; y < original.Height; y++)
        for (var x = 0; x < original.Width; x++)
            Equal(original.TileAt(x, y), alias.TileAt(x, y));
    }),
    ("Padded column is not playable and next row uses storage stride", () =>
    {
        var input = new byte[176];
        input[15] = 18;
        input[16] = 29;
        var layout = new RoomLayout(large: true, input);
        input[16] = 0;
        Equal((byte)29, layout.TileAt(0, 1));
        Reject<ArgumentOutOfRangeException>(() => layout.TileAt(15, 0));
        Reject<ArgumentOutOfRangeException>(() => layout.TileAt(0, 11));
    }),
    ("Layout pack rejects wrong identity, version, truncation, and appended bytes", () =>
    {
        Reject<InvalidDataException>(() => Parse(ages, Game.Seasons));
        var wrongVersion = (byte[])ages.Clone();
        wrongVersion[4]++;
        Reject<InvalidDataException>(() => Parse(wrongVersion, Game.Ages));
        Reject<InvalidDataException>(() => Parse(ages[..4], Game.Ages));
        Reject<InvalidDataException>(() => Parse(ages[..^1], Game.Ages));
        Reject<InvalidDataException>(() => Parse([.. ages, 0], Game.Ages));
        Reject<ArgumentOutOfRangeException>(() => Parse(ages, Game.Ages).Get(new(6, 0)));
    }),
};

if (args.Length == 2)
{
    var agesEntries = File.ReadAllBytes(Path.Combine(args[0], "ages.orad"));
    var seasonsEntries = File.ReadAllBytes(Path.Combine(args[0], "seasons.orad"));
    checks.Add(("Ages Maku rescue and layout-swap select native tilesets", () =>
    {
        var catalog = ParseEntries(agesEntries, Game.Ages);
        CheckEntry(catalog.MakuTree(rescued: false), new(0, 0x38), "0f02007030110007");
        CheckEntry(catalog.MakuTree(rescued: true), new(3, 0x38), "0f02007030110307");
        CheckEntry(catalog.MakuTree(rescued: false, swapLayoutGroup: true), new(1, 0x38), "0f02007030110107");
        CheckEntry(catalog.MakuTree(rescued: true, swapLayoutGroup: true), new(0, 0x38), "0f020071311200ff");
    }));
    checks.Add(("Seasons Temple lava uses native alternate room indices and all four seasonal tilesets", () =>
    {
        var catalog = ParseEntries(seasonsEntries, Game.Seasons);
        for (byte season = 0; season < 4; season++)
        {
            var normal = catalog.TempleRemains((Season)season, lava: false);
            var lava = catalog.TempleRemains((Season)season, lava: true);
            CheckEntry(normal, new(season, 0x14),
                $"0f0115{0x48 + season:x2}{0x30 + season:x2}16{season:x2}00");
            CheckEntry(lava, new(4, (byte)(0xd0 + season * 4)),
                $"0f0100{0x48 + season:x2}{0x30 + season:x2}160408");
            _ = Parse(seasons, Game.Seasons).Get(lava.Layout);
        }
    }));
    checks.Add(("Entrance catalog rejects wrong game, damaged data and invalid season", () =>
    {
        Reject<InvalidDataException>(() => ParseEntries(agesEntries, Game.Seasons));
        Reject<InvalidDataException>(() => ParseEntries(seasonsEntries[..^1], Game.Seasons));
        Reject<InvalidDataException>(() => ParseEntries([.. seasonsEntries, 0], Game.Seasons));
        var catalog = ParseEntries(seasonsEntries, Game.Seasons);
        Reject<ArgumentOutOfRangeException>(() => catalog.TempleRemains((Season)4, lava: false));
        Reject<InvalidOperationException>(() => catalog.MakuTree(rescued: false));
    }));
}

var failures = 0;
foreach (var (name, check) in checks)
{
    try
    {
        check();
        Console.WriteLine($"PASS {name}");
    }
    catch (Exception error)
    {
        failures++;
        Console.Error.WriteLine($"FAIL {name}: {error}");
    }
}

Console.WriteLine($"{checks.Count - failures}/{checks.Count} checks passed");
return failures == 0 ? 0 : 1;

static void CheckPack(byte[] bytes, Game game, int count, string sha256)
{
    Equal(sha256, Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant());
    var pack = Parse(bytes, game);
    Equal(count, pack.Count);
    using var written = new MemoryStream();
    pack.Write(written);
    if (!written.ToArray().AsSpan().SequenceEqual(bytes))
        throw new Exception("Pack did not round-trip byte for byte.");
}

static LayoutPack Parse(byte[] bytes, Game game)
{
    using var stream = new MemoryStream(bytes, writable: false);
    return LayoutPack.Read(stream, game);
}

static void Equal<T>(T expected, T actual)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
        throw new Exception($"Expected {expected}; received {actual}.");
}

static void Reject<T>(Action action) where T : Exception
{
    try { action(); }
    catch (T) { return; }
    throw new Exception($"Expected {typeof(T).Name}.");
}


static RoomEntryCatalog ParseEntries(byte[] bytes, Game game)
{
    using var stream = new MemoryStream(bytes, writable: false);
    return RoomEntryCatalog.Read(stream, game);
}

static void CheckEntry(RoomEntry entry, LayoutAddress address, string tilesetBytes)
{
    Equal(address, entry.Layout);
    Equal(TilesetFields.Decode(Convert.FromHexString(tilesetBytes)), entry.Tileset);
}
