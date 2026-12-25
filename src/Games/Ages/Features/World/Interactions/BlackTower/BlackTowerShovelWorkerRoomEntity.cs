namespace Oracles;

/// <summary>INTERAC_HARDHAT_WORKER $58:$00; state zero installs its native script and always-update bit.</summary>
internal sealed class BlackTowerShovelWorkerRoomEntity : NativeNpcRoomEntity,
    IScreenTransitionPreloadRoomEntity, IAlwaysUpdateDuringScreenTransitionRoomEntity
{
    private readonly RoomEntityManager _entities;
    private readonly BlackTowerWorkerDatabase _data;
    private readonly List<RoomEntitySpawn> _scrollSpawns = new();
    private ICutsceneCommandTraceSink? _traceSink;

    internal BlackTowerShovelWorkerRoomEntity(NpcCharacter npc, BlackTowerWorkerDatabase data, RoomEntityManager entities)
        : base(npc, entities.RuntimeState, null, index => Animation(data, index), data.Text)
    {
        _entities = entities;
        _data = data;
        InitializationGraphics = () => InteractionGraphicsHeaders.For(AgesGameContent.AssetRoot).Get(AgesInteractionId.HardhatWorker, 0);
        npc.SetDialogue(0x1000, data.Text(0x1000), canFace: true);
        npc.SetScriptAnimation(Animation(data, 4));
        npc.ClearNativeVisibility();
    }

    private static string Animation(BlackTowerWorkerDatabase data, int index) => index switch
    {
        >= 0 and <= 3 => data.Visual($"hardhat-{index}").Animation,
        4 => data.Visual("hardhat-work").Animation,
        _ => throw new NotSupportedException($"Hardhat worker animation ${index:x2}.")
    };

    protected override int InitialNativeTextId => 0;
    public override bool UpdatesDuringDialogue => true;
    public override bool UpdatesDuringRoomEntityFreeze => true;
    internal void SetTraceSink(ICutsceneCommandTraceSink? traceSink)
    {
        _traceSink = traceSink;
        Script?.SetTraceSink(traceSink);
    }

    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        SetHighTextIndex(0x10);
        WriteByte(0x40, ReadByte(0x40) | 0x80);
        SetAnimation(4);
        Script = new HardhatShovelScriptHost(this, _entities, _data);
        Script.SetTraceSink(_traceSink);
        return true;
    }

    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        Script!.AdvanceObjectUpdate(frame.Player);
        if (!Finished) Npc.AnimateAsNpcOneUpdate(frame.Player);
        return true;
    }

    public void UpdateDuringScreenTransition(RoomEntityFrame frame) => UpdateFrame(frame, _scrollSpawns);

    ScreenTransitionPresentation IScreenTransitionPreloadRoomEntity.PrepareForScreenTransition(
        Player? player, ICollection<RoomEntitySpawn> spawns)
    {
        if (NativeInitializationPending && player is not null)
            UpdateFrame(new(player, _entities.FrameCounter, false, null), spawns);
        return Npc.Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }
}
