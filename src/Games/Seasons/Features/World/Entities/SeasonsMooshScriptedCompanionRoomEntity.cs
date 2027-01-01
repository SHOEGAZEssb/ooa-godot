
namespace Oracles;

// moosh.s: Seasons state0 and native waiting/force-mount states in stateA.
internal sealed class SeasonsMooshScriptedCompanionRoomEntity(NpcCharacter npc, OracleRuntimeState memory,
    OracleSaveData save, Func<OracleRoomData> currentRoom, CompanionVisualDatabase visual,
    Action<ScriptedCompanionRoomEntity, Player, bool> transfer)
    : ScriptedCompanionRoomEntity(npc, SpecialObjectId.Moosh, memory, currentRoom,
        visual.AssetRoot, visual.Animations, visual.SourceOffsets)
{
    private int _paletteFlags = -1;

    protected override void UpdateNativeFrame(RoomEntityFrame frame, bool initializing)
    {
        if (initializing)
        {
            Memory.SetWramByte(0xd126, 6); Memory.SetWramByte(0xd127, 6);
            Memory.SetWramByte(0xd108, 2); Memory.SetWramByte(0xd109, 2); Npc.SetActive(true);
            int flags = save.ReadField("wMooshState");
            if ((flags & SeasonsCompanionInteraction.FedMoosh) != 0 || save.ReadField("wAnimalCompanion") == SpecialObjectId.Moosh &&
                ((flags & 0x20) != 0 ? Room.Id != 0x2f : Room.Id != 0x90))
            {
                SetAnimation(3 + Memory.ReadWramByte(0xd138)); SetVisible(0xc1);
                transfer(this, frame.Player, false); return;
            }
            Memory.SpecialObjectSlotState = AnimalCompanionState.Scripted;
        }
        if (Memory.SpecialObjectSlotState != AnimalCompanionState.Scripted)
            throw new NotSupportedException($"moosh.s: Seasons scripted state${Memory.SpecialObjectSlotState:x2} requires its ordinary body.");
        switch (Memory.ReadWramByte(0xd103))
        {
            case 0:
                Memory.SetWramByte(0xd103, 1);
                if (save.ReadField("wAnimalCompanion") == 0x0d && (save.ReadField("wMooshState") & 0x20) == 0)
                {
                    Memory.SetWramByte(0xd103, 2);
                    SetAnimation(1 + Memory.ReadWramByte(0xd108) + Memory.ReadWramByte(0xd138));
                }
                else
                {
                    Memory.SetWramByte(0xd13f, 0); SetAnimation(0);
                }
                SetVisible(0xc3); Npc.SetScriptButtonSensitive(true);
                break;
            case 1:
            case 7:
                UpdateWaitingNpc(frame.Player, 6, 6);
                if ((save.ReadField("wMooshState") & SeasonsCompanionInteraction.FedMoosh) != 0)
                {
                    if (TryForceMountWaitingNpc(frame.Player, value => Memory.SetField("wMenuDisabled", value), transfer)) return;
                }
                else if (Memory.ReadWramByte(0xd13d) != 0)
                    Memory.SetField("wDisabledObjects", 0x81);
                break;
            case 2:
                byte invincibility = Memory.ReadWramByte(0xd12b);
                if (invincibility != 0)
                {
                    Memory.SetWramByte(0xd12b, (byte)(invincibility - 1));
                    byte flags = (frame.Counter & 4) == 0 ? (byte)0x0d : Memory.ReadWramByte(0xd11b);
                    Memory.SetWramByte(0xd11c, flags);
                    if (_paletteFlags != flags)
                    {
                        _paletteFlags = flags;
                        Npc.SetScriptPaletteOverride(flags == 0x0d ? OracleOamCompositor.GetStandardSpritePalette(5) : null);
                    }
                }
                break;
            case 5:
            case 6:
                UpdateWaitingNpc(frame.Player, 6, 6);
                if ((save.ReadField("wMooshState") & 0x20) != 0)
                {
                    Memory.SetField("wStatusBarNeedsRefresh", 0xff);
                    if (TryForceMountWaitingNpc(frame.Player, value => Memory.SetField("wMenuDisabled", value), transfer)) return;
                }
                break;
            default:
                throw new NotSupportedException($"moosh.s: Seasons state$0a var03=${Memory.ReadWramByte(0xd103):x2} requires its scripted movement/departure binding.");
        }
        PublishAnimation();
    }

}
