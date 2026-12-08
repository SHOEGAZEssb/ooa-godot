namespace Oracles;

internal sealed class SeasonsFloodgateScriptHost(SeasonsFloodgateRoomEntity owner, SeasonsGameplaySession session,
    SeasonsTalkNpcDatabase data, OracleRoomData room, IReadOnlyList<CutsceneCommand> commands)
    : SeasonsTalkNpcScriptHost(owner, session, data, commands)
{
    internal void BeginKeyReaction()
    {
        SetDisabledObjects(Session.DisabledObjects | 0x80);
        InputControl.SetMenuDisabled(1);
    }

    public override int ReadMemory(string binding) => binding switch
    {
        "$cfc1" => Session.Memory.ReadWramByte(0xcfc1),
        "wSwitchState" => Session.Memory.ReadField(binding),
        _ => base.ReadMemory(binding)
    };

    public override void RunNativeHandler(string handler)
    {
        switch (handler)
        {
            case "asm15 scriptHelp.floodgateKeeper_checkStage":
                int flags = Session.Save.GetRoomFlags(room.Group, room.Id);
                byte stage = (flags & OracleSaveData.RoomFlag80) != 0 ? (byte)3 :
                    Session.Save.HasRoomFlag(0, 0x81, OracleSaveData.RoomFlag80) ? (byte)2 :
                    (flags & OracleSaveData.RoomFlagItem) != 0 ? (byte)1 : (byte)0;
                Session.Memory.SetWramByte(0xcfc1, stage);
                return;
            case "asm15 scriptHelp.floodgate_disableObjectsScreenTransition":
                InputControl.SetScreenTransitionsDisabled(0x11);
                SetDisabledObjects(0x11);
                return;
            case "asm15 scriptHelp.floodgate_enableObjects":
                InputControl.SetScreenTransitionsDisabled(0);
                Session.Memory.SetField("wSwitchState", 0);
                return;
            case "asm15 objectSetVisible": ScriptActor.SetScriptVisible(true); return;
            case "asm15 objectSetInvisible": ScriptActor.SetScriptVisible(false); return;
        }
        const string tileWrite = "settilehere $";
        if (handler.StartsWith(tileWrite, StringComparison.Ordinal))
            Rooms.TrySetTile((byte)room.GetPackedPosition(ScriptActor.Position), Convert.ToByte(handler[tileWrite.Length..], 16));
        else base.RunNativeHandler(handler);
    }

    public override void PlaySound(int sound) => Session.Sound.PlayNativeSound(sound);
    public override void ScriptEnded()
    {
        if (Owner.Npc.Record.SubId == SeasonsFloodgateRoomEntity.Drain) Owner.Delete();
    }
}
