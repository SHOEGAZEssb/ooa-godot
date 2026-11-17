
namespace Oracles;

internal sealed class CompanionUpdateGate : RoomEntityAdapter<Node2D>, IPlayerRestriction
{
    internal CompanionUpdateGate() : base(new Node2D(), static _ => { }, NativeObjectPool.None) { }
    internal bool Active { get; set; }
    public bool DisablesCompanion => Active;
    public bool DisablesSword => false;
}
