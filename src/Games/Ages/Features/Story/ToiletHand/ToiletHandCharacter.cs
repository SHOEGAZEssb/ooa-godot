
namespace Oracles;

/// <summary>Native rendering, collision, and direction state for INTERAC_TOILET_HAND $5b:$00 in room 2:3e.</summary>
internal sealed partial class ToiletHandCharacter : NpcCharacter
{
    private ToiletHandEventRecord _metadata;

    internal int Direction { get; private set; }
    internal bool HasVisiblePriority { get; private set; }
    internal int NativeCollisionRadiusY => _metadata.CollisionRadiusY;
    internal int NativeCollisionRadiusX => _metadata.CollisionRadiusX;

    internal void InitializeToiletHand(
        NpcRecord record,
        ToiletHandEventRecord metadata)
    {
        AssetRoot = AgesGameContent.AssetRoot;
        if (record is not
            {
                Group: 2,
                Room: 0x3e,
                Id: AgesInteractionId.ToiletHand,
                SubId: 0x00,
                Var03: 0x00
            })
        {
            throw new InvalidOperationException(
                "ToiletHandCharacter requires room 2:3e " +
                "INTERAC_TOILET_HAND $5b:$00 var03=$00.");
        }

        _metadata = metadata;
        Initialize(record, AgesGameContent.AssetRoot);
        SetCollisionRadii(
            metadata.CollisionRadiusY,
            metadata.CollisionRadiusX);
        SetScriptAnimation(metadata.Animation(0));
        SetAnimationRate(0.0f);
        Direction = 0;
        HasVisiblePriority = false;
    }

    internal void SetToiletAnimation(
        int animation,
        string encodedAnimation)
    {
        if (encodedAnimation != _metadata.Animation(animation))
        {
            throw new InvalidOperationException(
                $"Toilet Hand animation ${animation:x2} diverged from " +
                "its imported metadata.");
        }

        Direction = animation;
        if (NativeState is { } memory) memory[0x48] = animation;
        SetScriptAnimation(encodedAnimation);
    }

    internal void UpdateVisibleState(Player player, int animationUpdates)
    {
        if (!ScriptVisible)
            return;

        AnimateAsNpcOneUpdate(player);
        if (animationUpdates == 2) AdvanceAnimationUpdates(1);
        HasVisiblePriority = true;
    }
}

internal sealed class ToiletHandRoomEntity(ToiletHandCharacter hand, ToiletHandEvent script)
    : NativeEventScriptNpcRoomEntity(hand, script.Context.Entities.RuntimeState, script.Context.Player,
        () => InteractionGraphicsHeaders.For(AgesGameContent.AssetRoot).Get(hand.Record.Id, hand.Record.SubId),
        script.InitializePlacedHand, script.AdvancePlacedHand)
{
    public override void BindNativeInteractionSlot(int slot)
    {
        base.BindNativeInteractionSlot(slot);
        // interactionInitGraphics does not set the collision radii;
        // the first initcollisions opcode owns those bytes.
        WriteByte(0x66, 0);
        WriteByte(0x67, 0);
    }

    public override bool BlocksLink(Vector2 linkCenter) =>
        hand.ScriptVisible && base.BlocksLink(linkCenter);

    public override NpcCharacter? FindTalkTarget(Player player) =>
        NativeInitializationPending ? null :
        hand.CanScriptTalkTo(player, hand.NativeCollisionRadiusY, hand.NativeCollisionRadiusX,
            NpcCharacter.AButtonPointOffset) ? hand : null;
}
