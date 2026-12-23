using System.Collections;
using System.Text.RegularExpressions;

namespace Oracles.Importer;

internal static partial class NativeIndexCompiler
{
    // declarations choose actors and presentation modes. Tile data, timing, loops and OAM
    // are read through the selected game's actual pointer tables.
    private sealed partial class VisualCatalog
    {
        private readonly bool _ages;
        private readonly AssemblySourceRepository _repository;
        private readonly Hashtable _symbols;
        private readonly NativeSymbols _bindings;
        private readonly byte[] _rom;
        private readonly Dictionary<int, string> _sprites = [];
        private readonly HashSet<int> _starts = [];
        private readonly Dictionary<(VisualActor, int, Format), NativeAnimation> _cache = [];
        private VisualTable? _current;

        internal VisualCatalog(string game, AssemblySourceRepository repository, Hashtable symbols, NativeSymbols bindings, byte[] rom)
        {
            _ages = game == "ages";
            _repository = repository;
            _symbols = symbols;
            _bindings = bindings;
            _rom = rom;
            foreach (string key in symbols.Keys)
                if (Regex.IsMatch(key, @"^(?:interaction|part|enemy|item)Animation[0-9a-f]+$"))
                    _starts.Add((int)symbols[key]!);
            foreach (string line in repository.Open($"data/{game}/objectGfxHeaders.s").Lines)
            {
                var match = Regex.Match(line, @"/\* \$(..) \*/ m_ObjectGfxHeader (\w+)");
                if (!match.Success) continue;
                string name = match.Groups[2].Value;
                _sprites[Convert.ToInt32(match.Groups[1].Value, 16)] = name;
                if (name.StartsWith("spr_", StringComparison.Ordinal) && symbols[name] is int address)
                    bindings.Addresses.TryAdd(name, address);
            }
            _sprites[0] = "spr_common_sprites";
        }

        internal void Bind()
        {
            Shared();
            if (_ages) Ages();
            else Seasons();
        }

        private void RegisterSprite(string name)
        {
            if (_bindings.SpriteInversions.ContainsKey(name)) return;
            foreach (string type in new[] { "gfx", "gfx_compressible" })
            foreach (string scope in new[] { _ages ? "ages" : "seasons", "common" })
            {
                string prefix = Path.Combine(_repository.Root, type, scope, name);
                if (!File.Exists(prefix + ".png")) continue;
                bool invert = name.StartsWith("spr_", StringComparison.Ordinal);
                if (File.Exists(prefix + ".properties"))
                {
                    var match = Regex.Match(File.ReadAllText(prefix + ".properties"), @"(?im)^\s*invert:\s*(\w+)");
                    if (match.Success) invert = bool.Parse(match.Groups[1].Value);
                }
                _bindings.SpriteInversions.Add(name, invert);
                return;
            }
            throw new InvalidDataException($"Unknown sprite {name} in {_current?.Path}.");
        }

        internal string Sprite(VisualActor actor) => _sprites[actor.Resolve(_rom, _bindings).Graphic];

        private static VisualActor Interaction(byte id, byte sub = 0) => new(VisualDomain.Interaction, id, sub);
        private static VisualActor Enemy(byte id, byte sub = 0) => new(VisualDomain.Enemy, id, sub);
        private static VisualActor Part(byte id, byte sub = 0) => new(VisualDomain.Part, id, sub);
        private static VisualActor Item(byte id, byte sub = 0) => new(VisualDomain.Item, id, sub);

        [Flags]
        private enum Format
        {
            Native = 0, Plain = 1, Full = 2, IgnoreLoop = 4, Tail = 8, BeforeEnd = 16,
            First = 32, AtLabel = 64, SecondLabel = 128, ThroughLoop = 256
        }

        private readonly record struct Pose(int Index, Format Encoding = Format.Native, string? Table = null)
        {
            public static implicit operator Pose(int index) => new(index);
        }

        private static Pose[] Sequence(int count, int first = 0, Format encoding = Format.Native, string? table = null) =>
            Enumerable.Range(first, count).Select(i => new Pose(i, encoding, table)).ToArray();

        private string Game => _ages ? "ages" : "seasons";

        private void AnimationSet(VisualActor actor, int count, params int[] omitLoops)
        {
            for (int i = 0; i < count; i++)
            {
                var pose = new Pose(i, omitLoops.Contains(i) ? Format.IgnoreLoop : Format.Native);
                string id = actor.Id.ToString("x2"), index = i.ToString("x2");
                if (!_current!.Fields.Contains(VisualField.Source))
                {
                    Row(actor, [id, index], [pose]);
                    continue;
                }
                string kind = actor.Domain == VisualDomain.Part ? "part" : "interaction";
                string source = $"data/{Game}/{kind}Animations.s";
                if (_current.Path == "opening/animations.tsv")
                    source += $":{kind}Animation{Animation(actor, pose).Start:x}";
                Row(actor, [id, index, source], [pose]);
            }
        }

        private void ActorSet(byte id, int count) => ActorSet(id, null, count);
        private void ActorSet(byte id, byte[] subs) => ActorSet(id, null, subs);
        private void ActorSet(byte id, string? extra, int count) =>
            ActorSet(id, extra, Enumerable.Range(0, count).Select(i => checked((byte)i)).ToArray());

        private void ActorSet(byte id, string? extra, byte[] subs)
        {
            string key = id.ToString("x2");
            foreach (byte sub in subs)
            {
                if (_ages)
                    Row(Interaction(id, sub), [key, sub.ToString("x2"), null, extra ?? "-", "data/ages/interactionData.s"], [-1]);
                else
                {
                    var domain = _current!.Path == "npcs/visuals.tsv" ? VisualDomain.UnclampedInteraction : VisualDomain.Interaction;
                    Row(new(domain, id, sub), [key, sub.ToString("x2"), null, extra ?? "", $"data/seasons/interactionData.s:${key}"]);
                }
            }
        }

        private void LeeverAnimations(params byte[] subs) =>
            EnemySet(0x0b, subs, null, [new Pose(0, Format.AtLabel), 1, new Pose(2, Format.AtLabel)]);

        private void EnemySet(byte id, int count, params byte[] subs) => EnemySet(id, subs, null, Sequence(count));

        private void EnemySet(byte id, byte[] subs, string? sheets, params Pose[][] poses)
        {
            foreach (byte sub in subs)
                Row(Enemy(id, sub), [id.ToString("x2"), sub.ToString("x2"), sheets], poses);
        }

        private static string AnimationTable(VisualActor actor) => actor.Domain switch
        {
            VisualDomain.Interaction or VisualDomain.UnclampedInteraction => $"interaction{actor.Id:x2}",
            VisualDomain.Part or VisualDomain.Projectile or VisualDomain.KingMoblinShot => $"part{actor.Id:x2}",
            VisualDomain.Enemy => $"enemy{actor.Id:x2}",
            VisualDomain.Item => $"item{actor.Id:x2}",
            _ => throw new InvalidDataException($"Unknown animation domain for {actor}.")
        };

        internal NativeAnimation Direction(byte id, int index) => Animation(Interaction(id), new(index));

        private NativeAnimation Animation(VisualActor actor, Pose pose)
        {
            int index = pose.Index < 0 ? actor.Resolve(_rom, _bindings).Default : pose.Index;
            var key = (actor, index, pose.Encoding);
            if (pose.Table is null && _cache.TryGetValue(key, out var cached)) return cached;
            string table = pose.Table ?? AnimationTable(actor);
            int Symbol(string suffix) => _symbols[table + suffix] is int value ? value :
                throw new InvalidDataException($"Unknown source {table}{suffix} for {_current?.Path}.");
            int pointers = Symbol("OamDataPointers");
            bool special = table.StartsWith("specialObject", StringComparison.Ordinal);
            int poses = Symbol(special ? "AnimationDataPointers" : "Animations");
            int Entry(int i) => NativeAnimation.CellAddress(_rom, poses, i * sizeof(ushort), poses / 0x4000);
            int start = Entry(index);
            byte actorBank = (byte)(_ages ? 0x13 : 0x12);
            if (special)
            {
                bool maple = table == "specialObject0e";
                var entries = Enumerable.Range(0, maple ? 32 : 2).Select(Entry).ToHashSet();
                int end = start;
                do { end += NativeAnimation.FrameSize; } while (_rom[end] != 255 && !entries.Contains(end) && end != pointers);
                return new(start, pointers, actorBank, checked((byte)((end - start) / NativeAnimation.FrameSize)), true, false,
                    Graphics: Symbol("GfxPointers"), Sheet: _bindings[maple ? "spr_maple" : "spr_dungeon_sprites"]);
            }
            if (!_starts.Contains(start))
                throw new InvalidDataException($"Unknown frame pointer in {table} animation {index:x2}.");
            if (table.StartsWith("interaction", StringComparison.Ordinal) || table.StartsWith("part", StringComparison.Ordinal)) actorBank++;
            bool Has(Format flag) => (pose.Encoding & flag) != 0;
            int at = start, labels = 0;
            bool loop = false, wrapped = false;
            for (byte count = 1; count <= 64; count++)
            {
                int next = at + NativeAnimation.FrameSize;
                if (_starts.Contains(next)) labels++;
                bool stop = Has(Format.First) || Has(Format.AtLabel) && labels == 1 || Has(Format.SecondLabel) && labels == 2 ||
                    Has(Format.BeforeEnd) && _rom[next + 2] == 255;
                if (!stop && _rom[next] == 255)
                {
                    int target = next + 1 + _rom[next + 1] - 256;
                    if (target < start && !wrapped && !Has(Format.IgnoreLoop))
                    {
                        at = target;
                        wrapped = true;
                        continue;
                    }
                    loop = !Has(Format.IgnoreLoop) && (wrapped || target != start || Has(Format.Full));
                    stop = true;
                }
                if (!stop && _rom[at + 2] == 255 && !Has(Format.ThroughLoop) &&
                    !Has(Format.AtLabel) && !Has(Format.SecondLabel)) stop = true;
                if (!stop)
                {
                    at = next;
                    continue;
                }
                var animation = new NativeAnimation(start, pointers, actorBank, count, !Has(Format.Plain), loop, Has(Format.Full), Has(Format.Tail));
                if (pose.Table is null) _cache.Add(key, animation);
                return animation;
            }
            throw new InvalidDataException($"Missing frame boundary in {table} animation {index:x2}.");
        }

        private void Table(string path, string header, params VisualField[] fields)
        {
            _current = new(path + ".tsv", "# " + header, fields, []);
            _bindings.Visuals.Add(_current);
        }

        // a null sprite selects the actor's primary graphics header.
        private void Row(VisualActor actor, string?[] names, params Pose[][] poses)
        {
            var table = _current ?? throw new InvalidOperationException("No visual table selected.");
            var row = new VisualRow(actor, [], []);
            foreach (var field in table.Fields)
            {
                if (field is VisualField.Sprite or VisualField.Selector or VisualField.Source or VisualField.ExtraSprites or VisualField.AppendSprites)
                {
                    string name = names[row.Names.Count] ?? Sprite(actor);
                    if (field is VisualField.Sprite or VisualField.ExtraSprites or VisualField.AppendSprites)
                        foreach (string sprite in name.Split(',', StringSplitOptions.RemoveEmptyEntries))
                            if (sprite != "-") RegisterSprite(sprite);
                    row.Names.Add(name);
                }
                if (field is VisualField.Animation or VisualField.StaticOam or VisualField.EncodedAnimation)
                    row.Animations.Add(poses[row.Animations.Count].Select(p => Animation(actor, p)).ToArray());
            }
            if (row.Names.Count != names.Length || row.Animations.Count != poses.Length)
                throw new InvalidDataException($"Invalid selectors in {table.Path}.");
            table.Rows.Add(row);
        }
    }
}
