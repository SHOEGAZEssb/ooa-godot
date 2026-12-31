
namespace Oracles;

/// <summary>INTERAC_SOLDIER $40:$0c.</summary>
internal sealed class BlackTowerSoldierRoomEntity : BlackTowerNpcRoomEntity,
    IFixedRoomEntity, INpcTalkLifecycle, INativeObjectGraphicsInitialization, IUpdatesDuringDialogueRoomEntity,
    IUpdatesDuringRoomEntityFreeze, IScreenTransitionPreloadRoomEntity
{
    private readonly BlackTowerWorkerDatabase _data;
    private readonly OracleRandom _random;
    private bool _initialized;
    internal bool Initialized => _initialized;
    public bool UpdatesDuringDialogue => !_initialized;
    public bool UpdatesDuringRoomEntityFreeze => !_initialized;
    public byte? PendingGraphicsHeader => !_initialized
        ? InteractionGraphicsHeaders.For(AgesGameContent.AssetRoot).Get(AgesInteractionId.Soldier, 0x0c) : null;

    internal BlackTowerSoldierRoomEntity(
        NpcCharacter npc,
        BlackTowerWorkerDatabase data,
        OracleRandom random)
        : base(npc, npc.SetTransitionDrawOffset)
    {
        _data = data;
        _random = random;
        npc.SetDirectionalAnimations(
            data.Visual("soldier-0").Animation,
            data.Visual("soldier-1").Animation,
            data.Visual("soldier-2").Animation,
            data.Visual("soldier-3").Animation);
        npc.SetDialogue(0x590d, data.Text(0x590d), canFace: true);
        npc.ResetNativeNpcFacingState();
    }

    public NpcCharacter TalkNpc => Entity;

    ScreenTransitionPresentation IScreenTransitionPreloadRoomEntity.PrepareForScreenTransition(
        Player? player, ICollection<RoomEntitySpawn> spawns)
    {
        if (!_initialized && player is not null)
            UpdateFrame(new RoomEntityFrame(player, 0, false), spawns);
        return PrepareForScreenTransition(spawns);
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (!Entity.Active)
            return;
        if (!_initialized)
        {
            _initialized = true;
            // soldierSubid0cScript starts with initcollisions before the first normal tail.
            Entity.SetCollisionRadii(6, 6);
        }
        Entity.FaceLinkAndAnimateOneUpdate(frame.Player);
    }

    public void OnNpcTalkStarted()
    {
        int textId = _data.SoldierText(_random.Next().Value & 0x03);
        Entity.SetDialogue(textId, _data.Text(textId), canFace: true);
    }

    public void OnNpcTalkEnded() { }
}
