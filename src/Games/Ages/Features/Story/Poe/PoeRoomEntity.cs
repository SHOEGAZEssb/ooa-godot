namespace Oracles;

// Poe's source-specific collision and talk suppression; physical allocation,
// state-zero dispatch, graphics and animation scheduling belong to the shared adapter.
internal sealed class PoeRoomEntity(PoeCharacter poe, OracleRuntimeState memory, Player player,
    Func<byte?> graphics, Func<NativeEventScriptNpcRoomEntity, bool> initialize,
    Action<NativeEventScriptNpcRoomEntity> advance)
    : NativeEventScriptNpcRoomEntity(poe, memory, player, graphics, initialize, advance)
{
    public override bool BlocksLink(Vector2 linkCenter) =>
        !poe.Disappearing && !poe.NoFace && base.BlocksLink(linkCenter);

    public override NpcCharacter? FindTalkTarget(Player player) =>
        !poe.Disappearing && !poe.NoFace ? base.FindTalkTarget(player) : null;
}
