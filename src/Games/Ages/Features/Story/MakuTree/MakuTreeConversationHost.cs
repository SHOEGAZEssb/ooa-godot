namespace Oracles;

/// <summary>Shared native $87 advice/reward interaction lifecycle; distinct scripts supply content.</summary>
internal abstract class MakuTreeConversationHost(RoomEventContext context)
    : InteractiveInfiniteScriptHost<NpcCharacter>(context, "MakuTree")
{
    private readonly MakuTreeAdviceDatabase _presentation = new();
    private NativeEventScriptNpcRoomEntity? _tree;
    private MakuFlowerRoomEntity? _flower;
    public bool RequiresRoomEventUpdate => false;

    protected void StartTree(NpcCharacter tree, int nativeSubId, IReadOnlyList<CutsceneCommand> commands,
        int scriptVisitsOnInitialization, int mode = 0, int text = 0)
    {
        // Prepare the physical owner before the runner binds to its native
        // counter/button bytes. The first dispatch, not room parsing, spawns
        // the related flower while later placed actors still occupy slots.
        _tree = new NativeEventScriptNpcRoomEntity(tree, Context.Entities.RuntimeState,
            Context.Player, () => InteractionGraphicsHeaders.For(AgesGameContent.AssetRoot)
                .Get(AgesInteractionId.MakuTree, nativeSubId),
            actor =>
            {
                _flower = InitializeTreePresentation(Context, _presentation, actor, nativeSubId);
                actor.WriteByte(0x7e, mode);
                actor.WriteByte(0x7f, text);
                for (int i = 0; i < scriptVisitsOnInitialization; i++) AdvanceInfiniteScript();
                actor.Npc.AdvanceAnimationUpdates(1);
                return false;
            },
            actor =>
            {
                AdvanceInfiniteScript();
                actor.Npc.AdvanceAnimationUpdates(1);
            });
        Context.Entities.ReplaceEventOwnedNpc(tree, _tree);
        StartInfiniteScript(tree, commands, bindNativeState: true);
    }

    // makuTree.s: initializeMakuTree -> initGraphicsAndLoadScript ->
    // setVisibleAndSpawnFlower. Shared across the state-selected scripts.
    internal static MakuFlowerRoomEntity? InitializeTreePresentation(RoomEventContext context,
        MakuTreeAdviceDatabase presentation, NativeNpcRoomEntity tree, int nativeSubId)
    {
        tree.WriteByte(0x42, nativeSubId);
        tree.WriteByte(0x40, 0x81);
        tree.SetHighTextIndex(5);
        var memory = context.Entities.RuntimeState;
        memory.SetField("wInteractionIDToLoadExtraGfx", AgesInteractionId.MakuTree);
        memory.SetField("wLoadedTreeGfxIndex", AgesInteractionId.MakuTree);
        tree.Npc.AppendScriptGraphics(presentation.Graphics.ExtraSprite);
        tree.Npc.SetScriptAnimation(presentation.Graphics.Animation0);
        tree.Npc.SetAnimationRate(0);
        tree.Npc.SetFixedDrawPriority(ObjectDrawPriority.FixedLowPriorityZIndex);
        return context.Entities.TryAllocateInteraction(() => new MakuFlowerRoomEntity(
            context, presentation, tree.Npc, () => tree.ReadByte(0x7b), () => tree.ReadByte(0x42)));
    }

    public override void SetActorAnimation(string actor, int animation, string encodedAnimation)
    {
        if (encodedAnimation != _presentation.Graphics.Animation(animation))
            throw new InvalidOperationException($"Maku Tree animation ${animation:x2} disagrees with its import.");
        var npc = RequireScriptActor(actor);
        // makuTree_setAnimation writes var3b before selecting the animation.
        npc.NativeState![0x7b] = animation;
        npc.SetScriptAnimation(encodedAnimation);
    }

    public override void SetActorCollisionRadii(string actor, int radiusY, int radiusX)
    {
        var npc = RequireScriptActor(actor);
        npc.SetCollisionRadii(radiusY, radiusX);
        npc.NativeState![0x66] = radiusY;
        npc.NativeState![0x67] = radiusX;
    }

    public override bool TryRegisterActorButton(string actor, bool replace) =>
        RequireScriptActor(actor).RegisterScriptButton(replace);

    // All state updates come from the physical interaction dispatcher.
    public override void UpdateFrame() { }

    protected override void ResetEventState()
    {
        if (_flower is not null) Context.Entities.RetireEntity(_flower);
        _flower = null;
        _tree = null;
    }
}
