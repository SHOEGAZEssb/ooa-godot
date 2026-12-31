
namespace Oracles;

/// <summary>INTERAC $6b:$0a-$0c: visible native producer for the imported shared pickup script.</summary>
internal sealed class MiscellaneousTreasureRoomEntity : NativeNpcRoomEntity, IScreenTransitionPreloadRoomEntity
{
    private readonly RoomEntityManager _entities;
    internal GroundTreasureDatabaseRecord RewardRecord { get; }

    internal MiscellaneousTreasureRoomEntity(GroundTreasureDatabaseRecord record, int id, int subid,
        int animation, RoomEntityManager entities)
        : base(CreateActor(record, id, subid, animation, entities.AssetRoot), entities.RuntimeState,
            null, _ => record.Animation, _ => throw new InvalidOperationException("The treasure child owns text."))
    {
        if (id != 0x6b || subid is < 0x0a or > 0x0c)
            throw new ArgumentException("Expected a native miscellaneous treasure producer.");
        _entities = entities;
        RewardRecord = record;
        InitializationGraphics = () => Collected ? null : InteractionGraphicsHeaders.For(entities.AssetRoot).Get(id, subid);
        Npc.ClearNativeVisibility();
    }

    private bool Collected => _entities.SaveData?.HasRoomFlag(RewardRecord.Group, RewardRecord.Room, OracleSaveData.RoomFlagItem) == true;

    private static NpcCharacter CreateActor(GroundTreasureDatabaseRecord record, int id, int subid, int animation, string root)
    {
        var npc = NpcCharacter.CreateFromRecord(new NpcRecord(record.Group, record.Room, id, subid,
            record.Y, record.X, 0, 0, record.Sprite, record.TileBase, record.Palette,
            animation, false, record.Animation, record.Animation, record.Animation, record.Animation,
            string.Empty, NpcImplementationClassification.SpecializedNative), root);
        npc.SetScriptAnimation(record.Animation);
        return npc;
    }

    public override void BindNativeInteractionSlot(int slot)
    {
        base.BindNativeInteractionSlot(slot);
        Npc.SetCollisionRadii(0, 0);
    }

    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (Collected)
        {
            Delete();
            return false;
        }
        WriteByte(0x43, Npc.Record.SubId - 0x0a);
        SetAnimation(Npc.Record.DefaultAnimation);
        Script = new MiscellaneousTreasureScriptHost(this, _entities);
        return true;
    }

    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        Script!.AdvanceObjectUpdate(frame.Player);
        if (!Finished && ReadByte(0x45) == 0) Npc.AnimateAsNpcOneUpdate(frame.Player);
        return true;
    }

    public override bool BlocksBeforeInteractions => false;
    public override bool BlocksLink(Vector2 center) =>
        !NativeInitializationPending && !Finished && ReadByte(0x45) == 0 && base.BlocksLink(center);
    public override NpcCharacter? FindTalkTarget(Player player) => null;

    ScreenTransitionPresentation IScreenTransitionPreloadRoomEntity.PrepareForScreenTransition(
        Player? player, ICollection<RoomEntitySpawn> spawns)
    {
        if (NativeInitializationPending && player is not null)
            UpdateFrame(new(player, _entities.FrameCounter, false, null), spawns);
        return Npc.Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }
}

internal sealed class MiscellaneousTreasureScriptHost(
    MiscellaneousTreasureRoomEntity owner, RoomEntityManager entities)
    : NpcInteractionCommandHost(owner, entities,
        CutsceneCommandCatalog.Load(entities.AssetRoot + "cutscenes/miscellaneous_treasure_commands.tsv"))
{
    public override bool ScriptExecutionBlocked => base.ScriptExecutionBlocked || Entities.IsScriptTextActive();
    public override int ReadMemory(string binding) => binding == "Interaction.var03"
        ? owner.ReadByte(0x43) : throw UnsupportedCommand(binding);

    public override void WriteMemory(string binding, int value)
    {
        if (binding != "wRememberedCompanionId" || value != 0) throw UnsupportedCommand(binding);
        CompanionRuntimeState.ForgetRemembered(Entities.RuntimeState);
    }

    public override void RunNativeHandler(string handler)
    {
        switch (handler)
        {
            case "interaction6b_checkLinkCanCollect":
                if (ScriptPlayer.ObjectZHigh != 0 || Entities.RuntimeState.ReadField("wLinkGrabState") != 0) return;
                Vector2 delta = (ScriptPlayer.PrecisePosition.Floor() - ScriptActor.Position.Floor()).Abs();
                owner.WriteByte(0x78, delta.X + delta.Y < 0x0e ? 1 : 0);
                return;
            case "objectSetInvisible":
                ScriptActor.HideNativeSprite();
                return;
            case "interaction6b_refillBombs":
                ScriptPlayer.Inventory.RefillBombs();
                return;
            default:
                throw UnsupportedCommand(handler);
        }
    }

    public override void ScriptEnded()
    {
        InputControl.SetDisabledObjects(0);
        InputControl.SetMenuDisabled(0);
        base.ScriptEnded();
    }
}
