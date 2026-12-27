namespace Oracles;

internal sealed class RemoteMakuMoblinEvent(RoomEventContext context):RemoteMakuEvent(context,new RemoteMakuMoblinDatabase())
{
    internal void StartMessage(NativeInteractionState state)=>Begin(state);
}
