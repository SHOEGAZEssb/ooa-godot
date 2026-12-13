namespace Oracles;

/// <summary>Observers record successful cache operations without owning cached graphics.</summary>
internal interface IOracleGraphicsCacheObserver
{
    void OnGraphicsCacheOperation(OracleGraphicsCacheObservation observation);
}

internal readonly record struct OracleGraphicsCacheObservation(
    OracleGraphicsCacheOperation Operation,
    string Key);

internal enum OracleGraphicsCacheOperation
{
    SourceLoad,
    SourceHit,
    CompositeBuild,
    CompositeHit,
    OamFrameBuild,
    OamFrameHit,
    OamCellBuild,
    OamCellHit,
    AnimationBuild,
    AnimationHit
}
