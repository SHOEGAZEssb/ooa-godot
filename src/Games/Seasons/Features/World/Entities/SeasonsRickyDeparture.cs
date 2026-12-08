namespace Oracles;

// ricky.s, Seasons state $0a. The interaction script owns var03 and var3f.
internal static class SeasonsRickyDeparture
{
    internal static void Update(RickyCompanionRoomEntity body, Player player, SeasonsGameplaySession session)
    {
        var memory = session.Memory;
        int stage = memory.ReadWramByte(0xd103);
        byte signals = memory.ReadWramByte(0xd13e);
        int y = OracleObjectPosition.HighByte(body.PrecisePosition.Y);
        void Hop(int angle)
        {
            memory.SetWramByte(0xd109, (byte)angle);
            body.StartCutsceneHop();
        }
        void ApproachCliff() => Hop(OracleObjectMovement.Shared.RelativeAngle(body.PrecisePosition, new(0x58, 0x30)) & 0x1c);
        if (stage is 3 or 4 or 6 or 7 or 8)
        {
            int animation = memory.ReadWramByte(0xd13f);
            if (body.NativeAnimation.AnimationIndex != animation) body.NativeAnimation.SetAnimation(animation);
        }
        switch (stage)
        {
            case 2:
                memory.SetField("wDisabledObjects", 1);
                memory.SetWramByte(0xd108, 0);
                memory.SetWramByte(0xd13f, 5);
                memory.SetWramByte(0xd103, 3);
                ApproachCliff();
                return;
            case 3:
                if ((signals & 1) != 0 || !body.DepartureHopComplete(5)) return;
                if (y >= 0x38) ApproachCliff();
                else memory.SetWramByte(0xd13e, (byte)(signals | 1));
                return;
            case 4:
                if ((signals & 2) != 0) return;
                memory.SetWramByte(0xd13e, (byte)(signals | 2));
                CompanionRuntimeState.DismountAnimal(memory, SpecialObjectId.Ricky);
                player.BeginCompanionDismount(body.PrecisePosition, memory.ReadWramByte(0xd108));
                return;
            case 5:
                Hop(ObjectAngle.Down);
                return;
            case 6:
            case 8:
                if (!body.DepartureHopComplete(5)) return;
                if (OracleObjectMath.IsInsideOriginalScreenBoundary(body.PrecisePosition))
                {
                    if (y >= 0x60) memory.SetWramByte(0xd13e, (byte)(signals | 4));
                    Hop(ObjectAngle.Down);
                    return;
                }
                memory.SetField("wLinkForceState", 1);
                memory.SetField("wDisabledObjects", 0);
                body.FinishDeparture(player);
                return;
            case 7:
                body.NativeAnimation.Advance();
                int parameter = body.NativeAnimation.CurrentParameter;
                if (parameter == 0) session.Sound.PlaySound(SoundId.SndRicky);
                else if ((parameter & 0x80) != 0) Hop(ObjectAngle.Down);
                return;
            default:
                throw new NotSupportedException($"ricky.s: Seasons departure var03=${stage:x2}.");
        }
    }
}
