
namespace Oracles;

/// <summary>Native PART_LIGHTNING allocation and its shared effect handler.</summary>
internal sealed class LightningRoomEntity : IRoomEntity, IFixedRoomEntity, IRoomEntityLifetime,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze, INativeObjectGraphicsInitialization
{
    private readonly LightningEffect _effect;
    private readonly bool _alwaysUpdate;
    public bool UpdatesDuringDialogue => _alwaysUpdate || State == 0;
    public bool UpdatesDuringRoomEntityFreeze => UpdatesDuringDialogue;
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => State == 0 && !Finished
        ? PartGraphicsHeaders.For(((NpcCharacter)Node).AssetRoot).Get(PartId.Lightning) : null;
    public NativeObjectPool NativePool => NativeObjectPool.Part;
    public Node2D Node { get; }
    public bool Finished => _effect.Finished;
    internal int? NativeSubId { get; }
    internal bool AllocatedByGetFreePartSlot { get; }
    internal int? NativeVar03 { get; }
    internal int State => _effect.State;
    internal int RandomOffset => _effect.RandomOffset;
    internal int AnimationCounter => _effect.AnimationCounter;
    internal int AnimationParameter => _effect.AnimationParameter;
    internal int ZFixed => (int)(((NpcCharacter)Node).ScriptDrawOffset.Y * 256);
    // partData $27 installs the actual render palette in bank zero.
    internal int NativeRenderOamFlags => ((NpcCharacter)Node).Record.Palette;
    internal int? VisibleFlags => ((NpcCharacter)Node).NativeDrawFlags;

    internal LightningRoomEntity(NpcCharacter actor, LightningEffect effect, int? subId = null, int? var03 = null, bool allocatedByGetFreePartSlot = false)
    {
        Node = actor;
        _effect = effect;
        AllocatedByGetFreePartSlot = allocatedByGetFreePartSlot;
        NativeSubId = subId;
        NativeVar03 = var03;
    }

    internal LightningRoomEntity(RoomEventContext context, Vector2 position, bool signalCutscene = true,
        int? subId = null, int? var03 = null, Action<IRoomEntity>? onDebrisCreated = null, bool allocatedByGetFreePartSlot = false, bool alwaysUpdate = false)
    {
        _alwaysUpdate = alwaysUpdate;
        var owner = context.Entities;
        var actor = NpcCharacter.CreateFromRecord(
            new SharedEffectDatabase(owner.AssetRoot).Effect("Lightning").ToNpcRecord(0, 0x38,
                (int)position.Y, (int)position.X), owner.AssetRoot);
        Node = actor;
        NativeSubId = subId;
        NativeVar03 = var03;
        AllocatedByGetFreePartSlot = allocatedByGetFreePartSlot;
        _effect = new(actor, () => owner.Random.Next().Value, context.Sound.PlaySound, owner.BeginScreenShake,
            point =>
            {
                var debris = owner.TryCreateInteractionEntity(new KillEnemyPuffSpawn(point));
                if (debris != null) onDebrisCreated?.Invoke(debris);
            }, owner.AssetRoot,
            signalCutscene ? () => owner.RuntimeState.SetWramByte(0xcfd2, 0xff) : null);
    }

    internal void Cancel() => _effect.Cancel();
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) => _effect.UpdateFrame();
    public void SetTransitionDrawOffset(Vector2 offset) => ((NpcCharacter)Node).SetTransitionDrawOffset(offset);
}
