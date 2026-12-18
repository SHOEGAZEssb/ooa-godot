namespace Oracles;

// ricky.s and moosh.s state $0a share the route but use different counters and animation timing.
internal static class SeasonsSunkenCityDeparture
{
    internal const byte WaitForScript = 8, StartRicky = 9, MooshFacingRight = 0x14;
    private const byte Approach = 9, AtWater = 10, Dismount = 11, Leave = 12;
    private const byte Arrived = 1, FinishedLooking = 2, PauseUpdates = 30, StopX = 0x38;
    private const int RickyText = 0x2004, MooshText = 0x220f;
    private const int Gravity = 0x10, JumpSpeedZ = -0x140;

    internal static void UpdateRicky(RickyCompanionRoomEntity body, SeasonsGameplaySession session,
        SeasonsTalkNpcDatabase data, ICollection<RoomEntitySpawn> spawns)
    {
        const int mountedAnimation = 0x20, leavingAnimation = 0x24;
        var memory = session.Memory;
        var animation = body.NativeAnimation;
        switch (memory.ReadWramByte(0xd103))
        {
            case StartRicky:
                memory.SetField("wMenuDisabled", 0x80);
                memory.SetWramByte(0xd108, ObjectDirection.Right);
                memory.SetWramByte(0xd103, AtWater);
                animation.SetAnimation(mountedAnimation + body.Direction + memory.ReadWramByte(0xd138));
                Aim(memory, body.PrecisePosition);
                break;
            case AtWater:
                animation.Advance();
                body.AdvanceGroundMovement(spawns);
                if (OracleObjectPosition.HighByte(body.PrecisePosition.X) < StopX)
                    Aim(memory, body.PrecisePosition);
                else
                {
                    session.ShowText(RickyText, data.Text(RickyText));
                    memory.SetWramByte(0xd103, Dismount);
                }
                break;
            case Dismount:
                if (session.Entities.TextActiveSource()) return;
                JumpOff(session, SpecialObjectId.Ricky, body.PrecisePosition, body.Direction);
                memory.SetWramByte(0xd108, ObjectDirection.Left);
                memory.SetWramByte(0xd107, PauseUpdates);
                animation.SetAnimation(leavingAnimation);
                break;
            case Leave:
                if (!ReadyToLeave(session.Link, body)) return;
                byte counter = memory.ReadWramByte(0xd107);
                if (counter != 0)
                {
                    memory.SetWramByte(0xd107, (byte)(counter - 1));
                    return;
                }
                animation.Advance();
                body.AdvanceGroundMovement(spawns);
                CheckExit(memory, SpecialObjectId.Ricky, body.PrecisePosition);
                break;
            default:
                throw new NotSupportedException($"ricky.s: state $0a var03=${memory.ReadWramByte(0xd103):x2}.");
        }
    }

    internal static void UpdateMoosh(MooshCompanionRoomEntity body, SeasonsGameplaySession session,
        SeasonsTalkNpcDatabase data, ICollection<RoomEntitySpawn> spawns)
    {
        const int leavingAnimation = 0x0c;
        var memory = session.Memory;
        var animation = body.NativeAnimation;
        byte stage = memory.ReadWramByte(0xd103);
        if (stage is WaitForScript or AtWater && body.AnimationIndex != memory.ReadWramByte(0xd13f))
            animation.SetAnimation(memory.ReadWramByte(0xd13f));
        switch (stage)
        {
            case WaitForScript:
                memory.SetWramByte(0xd13e, 0);
                body.AdvanceJump(Gravity);
                break;
            case Approach:
                body.AdvanceJump(Gravity);
                animation.Advance();
                body.ApplyMovement(spawns);
                if (OracleObjectPosition.HighByte(body.PrecisePosition.X) < StopX)
                    Aim(memory, body.PrecisePosition);
                else
                {
                    memory.SetWramByte(0xd13e, Arrived);
                    memory.SetWramByte(0xd103, AtWater);
                }
                break;
            case AtWater:
                if ((CompanionRuntimeState.ReadScriptSignals(memory) & FinishedLooking) == 0) return;
                session.ShowText(MooshText, data.Text(MooshText));
                memory.SetWramByte(0xd103, Dismount);
                break;
            case Dismount:
                if (session.Entities.TextActiveSource()) return;
                JumpOff(session, SpecialObjectId.Moosh, body.PrecisePosition, body.Direction);
                body.SetJumpSpeed(JumpSpeedZ);
                memory.SetWramByte(0xd106, PauseUpdates);
                animation.SetAnimation(leavingAnimation + body.Direction + memory.ReadWramByte(0xd138));
                break;
            case Leave:
                animation.Advance();
                if ((body.SpeedZ >> 8) != 0) body.AdvanceJump(Gravity);
                if (!ReadyToLeave(session.Link, body)) return;
                // companionDecCounter1IfNonzero moves on the zero update. Ricky waits one more.
                byte counter = memory.ReadWramByte(0xd106);
                if (counter != 0) memory.SetWramByte(0xd106, --counter);
                if (counter != 0) return;
                body.ApplyMovement(spawns);
                CheckExit(memory, SpecialObjectId.Moosh, body.PrecisePosition);
                break;
            default:
                throw new NotSupportedException($"moosh.s: state $0a var03=${stage:x2}.");
        }
    }

    private static void Aim(OracleRuntimeState memory, Vector2 position)
    {
        const int octantMask = 0x1c;
        memory.SetWramByte(0xd109, (byte)(OracleObjectMovement.Shared.RelativeAngle(position, new(0x70, 0x40)) & octantMask));
    }

    private static void JumpOff(SeasonsGameplaySession session, int id, Vector2 position, int direction)
    {
        CompanionRuntimeState.DismountAnimal(session.Memory, id);
        session.Link.BeginCompanionDismount(position, direction);
        session.Link.SetCompanionJumpMovement(ObjectAngle.Left, ObjectSpeed.Speed140);
        session.Memory.SetWramByte(0xd109, ObjectAngle.Left);
        session.Memory.SetWramByte(0xd103, Leave);
    }

    private static bool ReadyToLeave(Player player, INativeSpecialObjectRoomEntity body)
    {
        if (player.CompanionJumpActive) return false;
        int x = unchecked((sbyte)OracleObjectPosition.HighByte(body.NativeSpecialObjectPosition.X));
        player.RequestNativeScriptFacing(body, x >= OracleObjectPosition.HighByte(player.Position.X)
            ? ObjectDirection.Right : ObjectDirection.Left);
        return true;
    }

    private static void CheckExit(OracleRuntimeState memory, int id, Vector2 position)
    {
        if (OracleObjectMath.IsInsideOriginalScreenBoundary(position)) return;
        CompanionRuntimeState.ForgetRemembered(memory);
        if (id == SpecialObjectId.Ricky) memory.SetField("wDisabledObjects", 0);
        memory.SetField("wMenuDisabled", 0);
        CompanionRuntimeState.Clear(memory, id);
    }
}
