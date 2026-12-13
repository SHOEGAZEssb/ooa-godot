
namespace Oracles;

/// <summary>Native allocation, update eligibility and retirement are independent of scene-tree presentation.</summary>
internal interface IRoomEntity
{
    NativeObjectPool NativePool => NativeObjectPool.None;
    /// <summary>Controllers without a scene node return null.</summary>
    Node2D? PresentationNode => Node;
    /// <summary>Visual operations require a node. Use <see cref="PresentationNode"/> for controllers.</summary>
    Node2D Node => throw new InvalidOperationException($"{GetType().Name} has no presentation node.");
    void SetTransitionDrawOffset(Vector2 offset);
    /// <summary>Release entity-owned state even when teardown bypasses normal completion.</summary>
    void OnRetired() { }
}
