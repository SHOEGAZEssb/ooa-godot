
namespace Oracles;

/// <summary>Native allocation, update eligibility and retirement are independent of scene-tree presentation.</summary>
internal interface IRoomEntity
{
    NativeObjectPool NativePool => NativeObjectPool.None;
    /// <summary>Controllers without a scene node return null.</summary>
    Node2D? PresentationNode => Node;
    /// <summary>Logical sprite owner for native draw clipping; may be a child of a composite presenter.</summary>
    TransitionOffsetNode2D? NativeDrawNode => PresentationNode as TransitionOffsetNode2D;
    /// <summary>Visual operations require a node. Use <see cref="PresentationNode"/> for controllers.</summary>
    Node2D Node => throw new InvalidOperationException($"{GetType().Name} has no presentation node.");
    void SetTransitionDrawOffset(Vector2 offset);
    /// <summary>Release entity-owned state even when teardown bypasses normal completion.</summary>
    void OnRetired() { }
}

// Physical identity is consumed by placement and child lifetime checks, independently of TAS.
internal interface INativeEnemySlotIdentity : IRoomEntity
{
    EnemyCombatSourceDescriptor? Source { get; }
    int? NativeObjectId => Source?.Id;
}

// Only combat owners with an established source expose the live collision and item-reaction bytes.
internal interface INativeEnemyCombatState : INativeEnemySlotIdentity
{
    int? NativeCollisionTypeByte { get; }
    int? NativeItemReactionByte { get; }
}

// Physical non-character enemies still participate in the native raw slot
// obstacle scan, even with zero collision radii and no drawn sprite.
internal interface INativeGroundObstacleTarget : IRoomEntity
{
    void PreventPassingGroundObject(Vector2 obstacle,int radiusY,int radiusX);
}
