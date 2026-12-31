namespace Oracles;

/// <summary>
/// Owns references to the physical objects of one time-warp effect. The shared
/// slot dispatcher advances each object; the transition only creates the ground
/// and trail at their native cutscene command boundaries.
/// </summary>
internal sealed class TimeWarpEffect
{
    private readonly RoomEntityManager _entities;
    private readonly TimeWarpEffectDatabase _data;
    private readonly int _paletteSelector;
    private readonly List<IRoomEntity> _allocated = new();
    private readonly List<InteractionSparkleEffect> _sparkles = new();
    private readonly TimeWarpInteractionRoomEntity? _primary;
    private TimeWarpInteractionRoomEntity? _beam;
    private TimeWarpInteractionRoomEntity? _trail;

    internal int ParticleSpawnCount { get; private set; }
    internal int SparkleSpawnCount { get; private set; }
    internal bool PrimaryVisible => _primary is { Finished: false, State: > 0 };
    internal bool BeamVisible => _beam is { Finished: false, State: > 0 };
    internal bool TrailVisible => _trail is { Finished: false, State: > 0 };
    internal int ActiveSparkleCount => _sparkles.Count(sparkle => !sparkle.Finished);
    internal bool BeamContracting => _beam is { Contracting: true };
    internal int SourceCounter => _primary?.Counter1 ?? 0;
    internal int BeamFrameIndex => BeamVisible ? _beam!.AnimationFrame : -1;
    internal int PrimaryZIndex => ObjectDrawPriority.FromVisible(_data.PrimaryPriority);
    internal int BeamZIndex => ObjectDrawPriority.FromVisible(_data.BeamPriority);
    internal int TrailZIndex => ObjectDrawPriority.FromVisible(_data.TrailPriority);
    internal bool UsesIndoorBeamPalette => _paletteSelector == 2;

    internal TimeWarpEffect(RoomEntityManager entities, TimeWarpEffectDatabase data,
        Vector2 linkPosition, bool source, int paletteSelector)
    {
        _entities = entities;
        _data = data;
        _paletteSelector = paletteSelector;
        _primary = Allocate(source ? 0 : 1, paletteSelector, linkPosition, source ? data.SourceEffectFrames : 0);
    }

    private TimeWarpInteractionRoomEntity? Allocate(int subid, int var03, Vector2 position, int counter = 0)
    {
        var entity = _entities.TryAllocateInteraction(() =>
            new TimeWarpInteractionRoomEntity(this, _data, subid, var03, position, counter));
        if (entity is not null) _allocated.Add(entity);
        return entity;
    }

    // timewarp_spawnChild copies var03 and YH-8/XH to the next free slot.
    internal TimeWarpInteractionRoomEntity? SpawnBeam(TimeWarpInteractionRoomEntity primary)
    {
        _beam = Allocate(primary.Subid == 0 ? 3 : 4, primary.Var03, primary.Position - Vector2.Down * 8);
        return _beam;
    }

    internal void BeginSourceTrail(Vector2 linkPosition)
        => _trail = Allocate(2, 0, linkPosition.Floor());

    internal void SpawnParticle(TimeWarpInteractionRoomEntity primary, TimeWarpInteractionRoomEntity beam, ParticleRecord record)
    {
        if (!_entities.PartSlotAvailable) return;
        var part = new TimeWarpParticleRoomEntity(_data, beam, primary.Position + Vector2.Right * record.XOffset, record, _entities.RuntimeState);
        _entities.AddEntity(part);
        _allocated.Add(part);
        ParticleSpawnCount++;
    }

    internal void SpawnSparkle(Vector2 position)
    {
        var visual = new InteractionSparkleVisual(AgesGameContent.AssetRoot, _data.SparkleSprite,
            _data.SparkleTileBase, _data.SparklePalette, _data.SparkleAnimation);
        // objectCreateInteraction followed by inc Interaction.var03.
        var entity = _entities.TryCreateInteractionEntity(new InteractionSparkleSpawn(position, 1, visual, Subid: 1));
        if (entity?.PresentationNode is InteractionSparkleEffect sparkle)
        {
            _allocated.Add(entity);
            _sparkles.Add(sparkle);
            SparkleSpawnCount++;
        }
    }

    internal void StopImmediately()
    {
        foreach (var entity in _allocated) _entities.RetireEntity(entity);
        _allocated.Clear();
    }
}
