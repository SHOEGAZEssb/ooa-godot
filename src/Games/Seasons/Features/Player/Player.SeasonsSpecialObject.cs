namespace Oracles;

public partial class Player
{
    private const byte CutsceneLinkId = 8, RescueWalkSubId = 8, OverrideBit = 0x80;
    private const int LinkIdAddress = 0xd001, LinkSubIdAddress = 0xd002, LinkStateAddress = 0xd004;
    private sealed record RescueWalk(object Owner, Vector2 Destination, byte[] Directions, int AnimationPointer);
    private RescueWalk? _rescueWalk;
    internal bool ZeldaRescueWalkActive => _rescueWalk != null &&
        _inventory.RuntimeState.ReadWramByte(LinkIdAddress) == CutsceneLinkId;

    internal void RequestSeasonsLinkId(int id)
    {
        var memory = _inventory.RuntimeState;
        memory.SetField("wLinkIDOverride", (byte)(OverrideBit | id));
        for (int offset = 2; offset <= 5; offset++) memory.SetWramByte(0xd000 + offset, 0);
    }

    internal void RequestZeldaRescueWalk(object owner, byte[] destination, byte[] directions, int animationPointer)
    {
        _rescueWalk = new(owner, new(destination[1], destination[0]), directions, animationPointer);
        RequestSeasonsLinkId(CutsceneLinkId);
        _inventory.RuntimeState.SetWramByte(LinkSubIdAddress, RescueWalkSubId);
    }

    internal void CancelZeldaRescueWalk(object owner)
    {
        if (_rescueWalk?.Owner != owner) return;
        _rescueWalk = null;
        var memory = _inventory.RuntimeState;
        memory.SetField("wLinkIDOverride", 0);
        memory.SetWramByte(LinkIdAddress, 0);
        memory.SetWramByte(LinkStateAddress, 1);
        ResetLinkWalkAnimation();
    }

    private bool AdvanceSeasonsSpecialObject()
    {
        var memory = _inventory.RuntimeState;
        if (memory.Game != OracleGame.Seasons) return false;
        int requested = memory.ReadField("wLinkIDOverride");
        if (requested is 0x80 or 0x81 || requested == (OverrideBit | CutsceneLinkId) && _rescueWalk != null)
        {
            memory.SetField("wLinkIDOverride", 0);
            memory.SetWramByte(LinkIdAddress, (byte)(requested & ~OverrideBit));
            if (requested == OverrideBit)
            {
                _danceGrid = _danceAnimations = null;
                ResetLinkWalkAnimation();
                if (_rescueWalk != null)
                {
                    // linkState00 consumes a pending state $08 on this same visit.
                    _rescueWalk = null;
                    ClearNativeItemParents();
                    Visible = true;
                    ConsumeNativeForcedState();
                    return true;
                }
                _nativeInitializationPending = true;
                return false;
            }
        }
        if (_rescueWalk is not { } walk || memory.ReadWramByte(LinkIdAddress) != CutsceneLinkId)
            return AdvanceSubrosianDance();

        // linkCutscene8 moves before checking the destination, even on initialization.
        var animations = LinkNativeAnimationDatabase.For(AssetRoot);
        if (memory.ReadWramByte(LinkStateAddress) == 0)
        {
            memory.SetWramByte(LinkStateAddress, 1);
            memory.SetWramByte(0xd010, ObjectSpeed.Speed100);
            // mode zero is walking for SPECIALOBJECT $08, unlike normal Link.
            animations.SetPointer(memory, 0, walk.AnimationPointer, "specialObject08AnimationDataPointers");
        }
        animations.Animate(memory);
        int angle = OracleObjectMovement.Shared.RelativeAngle(Position, walk.Destination);
        memory.SetWramByte(0xd009, (byte)angle);
        SetScriptedPosition(_world.ApplyNativeUnblockedMovement(_precisePosition, ObjectSpeed.Speed100, angle));
        if ((memory.FrameCounter & 7) == 0) memory.SetWramByte(0xd008, walk.Directions[angle]);
        var delta = (Position - walk.Destination).Abs();
        if (delta.X <= 1 && delta.Y <= 1) RequestSeasonsLinkId(0);
        return true;
    }
}
