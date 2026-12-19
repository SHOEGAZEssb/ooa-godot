namespace Oracles;

public partial class Player
{
    private const byte CutsceneLinkId = 8, RescueWalkSubId = 8, OverrideBit = 0x80;
    private const int LinkIdAddress = 0xd001, LinkSubIdAddress = 0xd002, LinkStateAddress = 0xd004;
    private sealed record RescueWalk(object Owner, Vector2 Destination, byte[] Directions, int AnimationPointer);
    private RescueWalk? _rescueWalk;
    private const byte CaptureSubId = 9, CaptureAnimation = 0x13;
    private int _capturePointer, _captureZ, _captureSpeedZ;
    private RoomEntityManager? _captureRoom;
    private bool MoblinCaptureActive => _captureRoom != null &&
        _inventory.RuntimeState.ReadWramByte(LinkIdAddress) == CutsceneLinkId &&
        _inventory.RuntimeState.ReadWramByte(LinkSubIdAddress) == CaptureSubId;

    internal void RequestMoblinCapture(byte[] pointers, RoomEntityManager room)
    {
        _capturePointer = System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(pointers.AsSpan(2 * CaptureAnimation));
        _captureRoom = room;
        RequestSeasonsLinkId(CutsceneLinkId);
        _inventory.RuntimeState.SetWramByte(LinkSubIdAddress, CaptureSubId);
    }

    // linkInCutscene.s linkCutscene9 holds each pose until the next movement boundary.
    private void AdvanceMoblinCapture(OracleRuntimeState memory)
    {
        const int phase = 0xd005, counter = 0xd006, angle = 0xd009, speed = 0xd010;
        var animations = LinkNativeAnimationDatabase.For(AssetRoot);
        if (memory.ReadWramByte(LinkStateAddress) == 0)
        {
            memory.SetWramByte(LinkStateAddress, 1);
            Visible = true;
            ClearNativeItemParents();
            animations.SetPointer(memory, CaptureAnimation, _capturePointer, "linkCutscene9");
            return;
        }
        switch (memory.ReadWramByte(phase))
        {
            case 0:
                if (memory.ReadField(SeasonsMoblinHouse.Departures) == 0) return;
                memory.SetWramByte(phase, 1);
                memory.SetWramByte(counter, 40);
                memory.SetWramByte(speed, ObjectSpeed.Speed20);
                memory.SetWramByte(angle, ObjectAngle.Down);
                return;
            case 1:
                if (!Expired()) { Move(); return; }
                memory.SetWramByte(phase, 2);
                memory.SetWramByte(counter, 25);
                return;
            case 2:
                if (!Expired()) return;
                memory.SetWramByte(phase, 3);
                memory.SetWramByte(speed, ObjectSpeed.Speed300);
                memory.SetWramByte(angle, ObjectAngle.Up);
                _captureZ = -6 << 8;
                SetScriptedZHigh(unchecked((byte)(_captureZ >> 8)));
                break;
            case 3:
                Move();
                if (OracleObjectPosition.HighByte(Position.Y) >= 0x10) return;
                _world.PlaySound(SoundId.SndRoller);
                memory.SetWramByte(phase, 4);
                memory.SetWramByte(counter, 30);
                break;
            case 4:
                if (Expired()) { memory.SetWramByte(phase, 5); _captureSpeedZ = -0xc0; }
                else if ((memory.FrameCounter & 3) == 0) _captureRoom!.SetVerticalScreenShake(4);
                return;
            case 5:
                bool landed = OracleObjectMath.UpdateSpeedZ(ref _captureZ, ref _captureSpeedZ, 0x10);
                SetScriptedZHigh(unchecked((byte)(_captureZ >> 8)));
                if (!landed) return;
                memory.SetWramByte(phase, 6);
                break;
            default: return;
        }
        memory.SetWramByte(0xd020, 1);
        animations.Animate(memory);

        void Move() => SetScriptedPosition(_world.ApplyNativeUnblockedMovement(_precisePosition,
            memory.ReadWramByte(speed), memory.ReadWramByte(angle)));
        bool Expired()
        {
            byte remaining = (byte)(memory.ReadWramByte(counter) - 1);
            memory.SetWramByte(counter, remaining);
            return remaining == 0;
        }
    }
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
        if (requested is 0x80 or 0x81 || requested == (OverrideBit | CutsceneLinkId) &&
            (_rescueWalk != null || _captureRoom != null && memory.ReadWramByte(LinkSubIdAddress) == CaptureSubId))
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
        if (MoblinCaptureActive) { AdvanceMoblinCapture(memory); return true; }
        _captureRoom = null;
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
