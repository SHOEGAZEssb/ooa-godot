namespace Oracles;

internal sealed class BusinessScrubDatabase
{
    private readonly Dictionary<int, BusinessScrubOffer> _offers = [];
    private readonly Dictionary<int, string> _animations = [];
    private readonly Dictionary<int, string> _texts = [];
    private readonly int _overworldBush, _interiorBush;
    private readonly int[] _bushOffsets;
    private readonly string _assetRoot;
    private readonly string _sprite;
    private readonly int _tileBase, _palette;

    internal int CollisionRadius => 6;
    internal int ProximityRadius => 0x20;
    internal int AButtonPointOffset => 10;
    internal int FloorTile => 0;
    internal int FloorCollision => 0x0f;
    internal int BushTileFor(int group) => group == 0 ? _overworldBush : _interiorBush;
    internal bool SourceGrayscaleInverted { get; }

    internal BusinessScrubDatabase(string assetRoot)
    {
        _assetRoot = assetRoot;
        var visual = Rows("", ["sprite", "tile-base", "palette", "inverted"]).Single();
        _sprite = visual.RequiredString(0);
        _tileBase = visual.UnsignedDecimal(1);
        _palette = visual.Decimal(2, 0, 7);
        SourceGrayscaleInverted = visual.Decimal(3, 0, 1) != 0;
        var constants = Rows("_constants", ["key", "value"]).ToDictionary(row => row.RequiredString(0), row => row.Decimal(1));
        _overworldBush = constants["overworld-bush"];
        _interiorBush = constants["interior-bush"];
        _bushOffsets = [constants["offset-0"], constants["offset-1"], constants["offset-2"]];
        foreach (var row in Rows("_animations", ["animation", "encoded-animation"]))
            _animations.Add(row.HexByte(0), row.RequiredString(1));
        foreach (var row in Rows("_texts", ["text-id", "utf8-base64"]))
            _texts.Add(row.HexWord(0), row.Base64Utf8(1));
        foreach (var row in Rows("_all_offers", ["subid", "price", "treasure", "parameter", "prompt", "source"]))
        {
            int subid = row.HexByte(0);
            _offers.Add(subid, new(subid, row.UnsignedDecimal(1), row.HexByte(2), row.HexByte(3), row.HexWord(4)));
            _ = row.RequiredString(5);
        }
    }

    private IEnumerable<GeneratedTableRow> Rows(string suffix, string[] columns) =>
        GeneratedTable.Load(_assetRoot + $"objects/business_scrub{suffix}.tsv",
            new("Business Scrub" + suffix, GeneratedTableKeySemantics.Unique, columns, [columns[0]], headerRequired: true)).Rows;

    internal bool Matches(NpcRecord npc) => npc.Id == InteractionId.BusinessScrub &&
        npc.SubId is 0 or 3 or 6 or 9 or 0x0a && _offers.ContainsKey(npc.SubId);
    internal BusinessScrubOffer OfferFor(int baseSubid, int shieldLevel) =>
        _offers[baseSubid < 9 ? baseSubid + Math.Max(0, shieldLevel - 1) : baseSubid];
    internal string Animation(int index) => _animations[index];
    internal string Text(int id) => _texts[id];
    internal int BushOffsetForParameter(int parameter) => _bushOffsets[parameter];

    internal NpcCharacter CreateActor(NativeObjectInstruction source, OracleRoomData room)
    {
        string hidden = Animation(0);
        return NpcCharacter.CreateFromRecord(new(room.Group, room.Id, source.Id, source.SubId, source.Y, source.X,
            source.Var03, 0, _sprite, _tileBase, _palette, 0, false, hidden, hidden, hidden, hidden, "",
            NpcImplementationClassification.SpecializedNative), _assetRoot);
    }
}

internal readonly record struct BusinessScrubOffer(int EffectiveSubId, int Price, int Treasure, int Parameter, int PromptText);
