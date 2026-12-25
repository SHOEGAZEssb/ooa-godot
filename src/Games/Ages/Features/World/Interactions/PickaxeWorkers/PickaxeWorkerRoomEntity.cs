namespace Oracles;

/// <summary>INTERAC_PICKAXE_WORKER $57:$00/$03 share the same always-update handler.</summary>
internal sealed class PickaxeWorkerRoomEntity : NativeNpcRoomEntity,
    IScreenTransitionPreloadRoomEntity, IAlwaysUpdateDuringScreenTransitionRoomEntity
{
    private readonly RoomEntityManager _entities;
    private readonly PickaxeRecord _strike;
    private readonly BlackTowerWorkerDatabase? _tower;
    private readonly List<RoomEntitySpawn> _scrollSpawns = new();

    internal PickaxeWorkerRoomEntity(NpcCharacter npc, PickaxeRecord strike,
        RoomEntityManager entities, BlackTowerWorkerDatabase? tower = null)
        : base(npc, entities.RuntimeState, null,
            animation => Animation(npc.Record.SubId, strike, tower, animation),
            text => npc.Record.SubId == 0 ? strike.Message : tower!.Text(text))
    {
        _entities = entities;
        _strike = strike;
        _tower = tower;
        if (npc.Record.SubId is not (0 or 3) || npc.Record.SubId == 3 && tower is null)
            throw new NotSupportedException($"Invalid pickaxe worker $57:${npc.Record.SubId:x2}.");
        InitializationGraphics = () => InteractionGraphicsHeaders.For(AgesGameContent.AssetRoot).Get(AgesInteractionId.PickaxeWorker, npc.Record.SubId);
        // Keep the correct source pose prepared but hidden until state zero.
        int animation = npc.Record.SubId == 0 ? 2 : tower!.PickaxeAnimation(npc.Record.Var03 & 7);
        npc.SetScriptAnimation(Animation(npc.Record.SubId, strike, tower, animation));
        npc.SetDialogue(npc.Record.SubId == 0 ? strike.TextId : 0x1b01,
            npc.Record.SubId == 0 ? strike.Message : tower!.Text(0x1b01), canFace: false);
        npc.ClearNativeVisibility();
    }

    private static string Animation(int subid, PickaxeRecord strike, BlackTowerWorkerDatabase? tower, int animation)
        => subid == 3 ? tower!.Visual($"pickaxe-{animation}").Animation :
            animation switch { 2 => strike.WorkAnimation, 3 => strike.TalkAnimation,
                _ => throw new NotSupportedException($"Pickaxe worker animation ${animation:x2}.") };

    protected override int InitialNativeTextId => 0;

    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        // loadScriptAndInitGraphics, then interactionSetAlwaysUpdateBit.
        SetHighTextIndex(0x1b);
        WriteByte(0x40, ReadByte(0x40) | 0x80);
        Script = new PickaxeWorkerScriptHost(this, _entities, _tower);
        return true;
    }

    public override bool UpdatesDuringDialogue => true;
    public override bool UpdatesDuringRoomEntityFreeze => true;

    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        Script!.AdvanceObjectUpdate(frame.Player);
        if (Finished) return true;
        Npc.AnimateAsNpcOneUpdate(frame.Player);
        int parameter = Npc.CurrentAnimationParameter;
        if (parameter == 0) return true;
        if (parameter is not (1 or 2))
            throw new InvalidOperationException($"Pickaxe worker produced animation parameter ${parameter:x2}.");

        _entities.OnSoundRequested(_strike.Sound);
        // Sound still occurs during scrolling, but @createDirtChips is
        // admitted only by wScrollMode bit zero.
        if ((_entities.RuntimeState.ReadField("wScrollMode") & 1) == 0) return true;
        var position = Npc.Position.Floor() + new Vector2(
            parameter == 1 ? -_strike.OffsetX : _strike.OffsetX, _strike.OffsetY);
        for (int index = _strike.DebrisCount - 1; index >= 0; index--)
        {
            int angle = index == 0 ? _strike.Angle0 : _strike.Angle1;
            if (_entities.TryCreateInteractionEntity(new PickaxeDirtChipSpawn(position, angle,
                ObjectDrawPriority.ToVisibleBucket(Npc.ZIndex))) is null) break;
        }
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

internal sealed record PickaxeDirtChipSpawn(Vector2 Position, int Angle, int ParentVisibleBucket) : RoomEntitySpawn;
