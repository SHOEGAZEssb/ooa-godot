
namespace Oracles;

// Ages mooshStateA var03 $00-$06; Seasons has a different native cutscene dispatch.
internal sealed class AgesMooshScriptedCompanionRoomEntity(
    NpcCharacter npc, OracleRuntimeState memory, OracleSaveData save, Func<OracleRoomData> currentRoom,
    CompanionVisualDatabase visual, MooshGoodbyeEventRecord farewell,
    Action<ScriptedCompanionRoomEntity, Player, bool> transfer,
    Action<byte> writeObjects, Action<byte> writeMenu, Action<int, string, Vector2> showText)
    : ScriptedCompanionRoomEntity(npc, SpecialObjectId.Moosh, memory, currentRoom,
        visual.AssetRoot, visual.Animations, visual.SourceOffsets, publishOnSetAnimation: false)
{
    protected override void UpdateNativeFrame(RoomEntityFrame frame, bool initializing)
    {
        if (initializing)
        {
            Memory.SetWramByte(0xd108, 2); Memory.SetWramByte(0xd109, 2);
            Memory.SetWramByte(0xd126, 6); Memory.SetWramByte(0xd127, 6);
            Npc.SetActive(true);
            int flags = save.ReadField("wMooshState");
            int activeRoom = Room.Id;
            if ((flags & 0x80) != 0 || activeRoom != 0x54 && (flags & 0x60) == 0x20 &&
                (!save.HasTreasure(TreasureId.ChevalRope) || activeRoom != 0x6b))
            {
                SetAnimation(3 + Memory.ReadWramByte(0xd138)); SetVisible(0xc1);
                PublishAnimation();
                transfer(this, frame.Player, false);
                return;
            }
            Memory.SpecialObjectSlotState = AnimalCompanionState.Scripted;
        }
        switch (Memory.ReadWramByte(0xd103))
        {
            case 0:
            case 2:
                bool addButton = Memory.ReadWramByte(0xd103) == 2 || (save.ReadField("wMooshState") & 0x60) == 0x60;
                bool goodbye = Memory.ReadWramByte(0xd103) == 0 && (save.ReadField("wMooshState") & 0x60) == 0x20;
                Memory.SetWramByte(0xd103, 1);
                if (goodbye)
                {
                    writeMenu(1); writeObjects(1);
                    Memory.SetWramByte(0xd103, 4);
                    SetAnimation(farewell.InitialAnimation);
                    SetVisible(0xc3);
                    break;
                }
                Npc.SetScriptButtonSensitive(addButton);
                int animation = save.HasGlobalFlag(AgesGlobalFlag.SavedCompanionFromForest) ? 3 : 0;
                Memory.SetWramByte(0xd13f, (byte)animation);
                SetAnimation(animation);
                SetVisible(0xc3);
                break;
            case 1:
                if (Memory.ReadWramByte(0xd13d) != 0)
                {
                    writeObjects(1); writeMenu(1);
                }
                UpdateWaitingNpc(frame.Player, 6, 6);
                if ((save.ReadField("wMooshState") & 0x80) != 0 && TryForceMountWaitingNpc(frame.Player, writeMenu, transfer)) return;
                break;
            case 3:
                UpdateWaitingNpc(frame.Player, 6, 6);
                if ((save.ReadField("wMooshState") & 0x20) == 0) break;
                Memory.SetField("wStatusBarNeedsRefresh", 0xff);
                if (TryForceMountWaitingNpc(frame.Player, writeMenu, transfer)) return;
                break;
            case 4:
                Memory.SetWramByte(0xd103, 5);
                showText(farewell.TextId, farewell.Text, NativeSpecialObjectPosition);
                break;
            case 5:
                new NativeObjectSlotBytes(Memory, 0xd100).SetWord(0x14, farewell.InitialSpeedZ);
                Memory.SetWramByte(0xd109, (byte)farewell.FlightAngle);
                Memory.SetWramByte(0xd110, (byte)farewell.FlightSpeed);
                SetAnimation(farewell.FlightAnimation);
                Memory.SetWramByte(0xd103, 6);
                break;
            case 6:
                Npc.AdvanceAnimationUpdates(1);
                if (Memory.ReadWramByte(0xd115) != 0)
                {
                    var slot = new NativeObjectSlotBytes(Memory, 0xd100);
                    int z = unchecked((short)slot.Word(0x0e)), speedZ = unchecked((short)slot.Word(0x14));
                    OracleObjectMath.UpdateSpeedZ(ref z, ref speedZ, farewell.FlightGravity);
                    slot.SetWord(0x0e, z); slot.SetWord(0x14, speedZ);
                }
                else
                {
                    OracleObjectPosition position = NativeObjectMovement.ApplySpeed(Memory,
                        OracleObjectMovement.Shared.PositionFromPixels(NativeSpecialObjectPosition),
                        Memory.ReadWramByte(0xd110), Memory.ReadWramByte(0xd109));
                    CompanionRuntimeState.UpdatePosition(Memory, SpecialObjectId.Moosh, position.PrecisePosition);
                    NativeSpecialObjectPosition = position.PrecisePosition;
                    if (Memory.ReadWramByte(0xd10b) >= farewell.ExitY)
                    {
                        writeObjects(0); writeMenu(0);
                        CompanionRuntimeState.ForgetRemembered(Memory);
                        save.WriteWramByte(farewell.MooshStateAddress,
                            (byte)(save.ReadWramByte(farewell.MooshStateAddress) | farewell.LeftMask));
                        CompanionRuntimeState.Clear(Memory, SpecialObjectId.Moosh);
                        Finished = true;
                        Npc.SetActive(false);
                        return;
                    }
                }
                break;
            default:
                throw new NotSupportedException($"moosh.s: Ages SPECIALOBJECT_MOOSH $0d state $0a var03=${Memory.ReadWramByte(0xd103):x2} is outside the native dispatch $00-$06.");
        }
        PublishAnimation();
    }

}
