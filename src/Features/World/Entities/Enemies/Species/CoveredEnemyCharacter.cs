namespace Oracles;

// enemyCode58 follows either a Spiny Beetle or a Deku Scrub.
internal abstract partial class CoveredEnemyCharacter : EnemyCharacter
{
    internal ImportedEnemyDefinition Record { get; private set; }
    internal EnemyCoverSettings CoverData { get; private set; }
    internal Texture2D CoverTexture { get; private set; } = null!;
    internal ulong CoverTextureHash => OracleGraphicsCache.PixelHash(CoverTexture.GetImage());
    internal abstract int CoverZ { get; }
    internal abstract void DetachCover();

    protected void InitializeCovered(ImportedEnemyDefinition record, OracleRoomData room, Vector2 position,
        EnemyCoverSettings cover, bool positionedOam, bool deferNativeInitialization = false)
    {
        AssetRoot = record.AssetRoot;
        Record = record;
        InitializeEnemy(position, EnemyCharacterConfiguration.FromImported(record), positionedOam: positionedOam, deferNativeInitialization: deferNativeInitialization);
        CoverData = cover;
        CoverTexture = room.BuildMimickedMetatileTexture(cover.Tile);
    }
}
