
namespace Oracles;

/// <summary>
/// Fixed-update owner for room 2:2f's Postman. postman.s faces Link until
/// Interaction.var3f is set, then animates relative to SPEED_200 while leaving.
/// </summary>
internal sealed class PostmanRoomEntity
    : NpcTalkRoomEntity, IFixedRoomEntity, IUpdatesDuringDialogueRoomEntity
{
    private readonly PostmanCharacter _postman;
    public PostmanRoomEntity(PostmanCharacter postman) : base(postman) => _postman = postman;

    public bool UpdatesDuringDialogue => !_postman.Initialized;

    public void UpdateFrame(
        RoomEntityFrame frame,
        ICollection<RoomEntitySpawn> spawns) =>
        _postman.UpdatePostman(frame.Player);

    public override NpcCharacter? FindTalkTarget(Player player) =>
        Entity.ScriptButtonSensitive && Entity.CanTalkTo(player) ? Entity : null;
}
