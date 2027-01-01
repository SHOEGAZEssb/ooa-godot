
namespace Oracles;

internal sealed class CompanionVisualDatabase
{
    internal string AssetRoot { get; }
    internal string Sprite { get; }
    internal int TileBase => 0;
    internal int Palette { get; }
    internal string[] Animations { get; }
    internal int[][] SourceOffsets { get; }
    internal CompanionRiderVisual Rider => CompanionRiderVisual.For(AssetRoot);
    internal string Source { get; }
    private readonly int _id;
    internal NpcRecord CreateNativePresenter(int group,int room,Vector2 position,int animation)=>new(group,room,_id,0,
        (int)position.Y,(int)position.X,0,0,Sprite,TileBase,Palette,0,false,Animations[animation],Animations[animation],
        Animations[animation],Animations[animation],string.Empty,NpcImplementationClassification.EventOwned);

    internal CompanionVisualDatabase(string assetRoot,int id)
    {
        AssetRoot=assetRoot;_id=id;
        var (name,palette,count)=id switch
        {
            SpecialObjectId.Ricky=>("ricky",3,37),
            SpecialObjectId.Dimitri=>("dimitri",2,40),
            SpecialObjectId.Moosh=>("moosh",1,27),
            _=>throw new NotSupportedException($"specialObjectAnimationData.s: SPECIALOBJECT ${id:x2} has no shared visual binding.")
        };
        var row=GeneratedTable.Load(AssetRoot+$"metadata/{name}_visual.tsv",
            new($"SPECIALOBJECT ${id:x2} visuals",GeneratedTableKeySemantics.Ordered,
                ["sprite","palette","animations-base64","animation-source-offsets-base64",
                 "source"],headerRequired:true)).SingleRow();
        Sprite=row.RequiredString(0);Palette=row.UnsignedDecimal(1);
        if(Sprite!="spr_"+name || Palette!=palette)throw row.Invalid(0,$"native {name} sprite/palette{palette}");
        Animations=row.Base64Utf8(2).Split('\n');
        SourceOffsets=row.Base64Utf8(3).Split('\n').Select(line=>line.Split(',').Select(value=>Convert.ToInt32(value,16)).ToArray()).ToArray();
        if(Animations.Length!=count || SourceOffsets.Length!=count)throw row.Invalid(2,$"{count} native {name} animation/source-offset streams");
        for(int index=0;index<count;index++)
            if(OracleGraphicsCache.GetAnimationDefinition(Animations[index]).Frames.Length!=SourceOffsets[index].Length)
                throw row.Invalid(3,$"animation${index:x2} source offsets for every frame");
        Source=row.RequiredString(4);
    }
}

// SPECIALOBJECT_LINK_RIDING_ANIMAL ($09) is one source stream, not three
// animal-specific sprite packs. Compose its immutable textures once per game.
internal sealed class CompanionRiderVisual
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, CompanionRiderVisual> Sources = new(StringComparer.Ordinal);
    static CompanionRiderVisual() => OracleGraphicsCache.RegisterApplicationCache(Sources.Clear);
    internal static CompanionRiderVisual For(string assetRoot) => Sources.GetOrAdd(assetRoot, static root => new(root));

    internal string AssetRoot { get; }
    internal string Sprite { get; }
    internal int Palette { get; }
    internal string[] AnimationFrames { get; }
    internal int[] SourceOffsets { get; }
    private CompanionLinkFrames? _baseFrames;
    private CompanionLinkFrames? _chargedFrames;

    private CompanionRiderVisual(string assetRoot)
    {
        AssetRoot = assetRoot;
        var row = GeneratedTable.Load(assetRoot + "metadata/companion_rider_visual.tsv",
            new GeneratedTableSchema("SPECIALOBJECT $09 visuals", GeneratedTableKeySemantics.Ordered,
                ["sprite", "palette", "frames-base64", "source-offsets", "source"],
                headerRequired: true)).SingleRow();
        Sprite = row.RequiredString(0);
        Palette = row.UnsignedDecimal(1);
        AnimationFrames = row.Base64Utf8(2).Split('\n');
        SourceOffsets = row.RequiredString(3).Split(',').Select(value => Convert.ToInt32(value, 16)).ToArray();
        _ = row.RequiredString(4);
        if (Sprite != "spr_link" || Palette != 0 || AnimationFrames.Length != 0x33 || SourceOffsets.Length != 0x33)
            throw row.Invalid(2, "native riding Link poses $00-$32, source offsets and palette 0");
    }

    internal CompanionLinkFrames Frames(bool includeCharge = true)
    {
        _baseFrames ??= CompanionLinkFrames.LoadBase(this);
        if (!includeCharge) return _baseFrames.Value;
        _chargedFrames ??= _baseFrames.Value.WithCharge(this);
        return _chargedFrames.Value;
    }
}
