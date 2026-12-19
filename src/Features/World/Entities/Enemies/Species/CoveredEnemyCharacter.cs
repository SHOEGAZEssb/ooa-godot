namespace Oracles;

// enemyCode58 follows either a Spiny Beetle or a Deku Scrub.
internal abstract partial class CoveredEnemyCharacter : EnemyCharacter
{
    internal ImportedEnemyDefinition Record { get; private set; }
    internal SpinyBeetleCoverData CoverData { get; private set; }
    internal Texture2D CoverTexture { get; private set; } = null!;
    internal ulong CoverTextureHash => OracleGraphicsCache.PixelHash(CoverTexture.GetImage());
    internal abstract int CoverZ { get; }
    internal abstract void DetachCover();

    protected void InitializeCovered(ImportedEnemyDefinition record, OracleRoomData room, Vector2 position)
    {
        AssetRoot = record.AssetRoot;
        Record = record;
        InitializeEnemy(position, EnemyCharacterConfiguration.FromImported(record),
            positionedOam: record.Id == EnemyId.DekuScrub);
        CoverData = SpinyBeetleCoverData.For(AssetRoot, record.SubId);
        CoverTexture = room.BuildMimickedMetatileTexture(CoverData.Tile);
        if (record.Id == EnemyId.DekuScrub)
        {
            // @checkDisableDestruction uses rock collision even for the bush tile.
            const int dungeonPot = 2;
            CoverData = CoverData with { Mode = SpinyBeetleCoverData.For(AssetRoot, dungeonPot).Mode };
        }
    }
}
