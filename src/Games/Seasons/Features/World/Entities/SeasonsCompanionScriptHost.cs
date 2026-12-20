namespace Oracles;

internal sealed class SeasonsCompanionScriptHost(SeasonsCompanionInteraction owner, SeasonsGameplaySession session,
    SeasonsTalkNpcDatabase data) : SeasonsTalkNpcScriptHost(owner, session, data,
        data.Program(owner.Npc.Record.Id, owner.Npc.Record.SubId, 0))
{
    public override int ReadMemory(string binding) => binding switch
    {
        "mask:$d13e:01" => Session.Memory.ReadWramByte(0xd13e) & 1,
        "mask:$d13e:02" => (Session.Memory.ReadWramByte(0xd13e) >> 1) & 1,
        "mask:$d13e:04" => (Session.Memory.ReadWramByte(0xd13e) >> 2) & 1,
        "$cc77" => Session.Link.CompanionJumpActive ? 0x80 : 0,
        "$d13d" => CompanionRuntimeState.ReadScriptButton(Session.Memory),
        "$cc48" => Session.Memory.ReadField("wLinkObjectIndex"),
        "wAnimalCompanion" => Session.Inventory.AnimalCompanion,
        "mask:wRickyState:10" => (Session.Save.ReadField("wRickyState") & SeasonsCompanionInteraction.TalkedBefore) != 0 ? 1 : 0,
        _ => base.ReadMemory(binding)
    };

    public override void WriteMemory(string binding, int value)
    {
        switch (binding)
        {
            case "wMooshState": Session.Save.WriteField(binding, checked((byte)value)); break;
            case "$d13d": CompanionRuntimeState.WriteScriptButton(Session.Memory, value); break;
            case "$d126": Session.Memory.SetWramByte(0xd126, checked((byte)value)); break;
            case "$d127": Session.Memory.SetWramByte(0xd127, checked((byte)value)); break;
            case "$d103": Session.Memory.SetWramByte(0xd103, checked((byte)value)); break;
            case "$d108": Session.Memory.SetWramByte(0xd108, checked((byte)value)); break;
            case "$d13f": Session.Memory.SetWramByte(0xd13f, checked((byte)value)); break;
            case "$d008":
                Session.Link.Face((Vector2I)OracleObjectMath.StrictCardinalVector(value << 3));
                Session.Memory.SetWramByte(0xd008, checked((byte)value));
                break;
            default: base.WriteMemory(binding, value); break;
        }
    }

    public override void RunNativeHandler(string handler)
    {
        if (handler == "remember-ricky-conversation")
            Session.Save.WriteField("wRickyState", (byte)(Session.Save.ReadField("wRickyState") | SeasonsCompanionInteraction.TalkedBefore));
        else if (handler == "asm15 scriptHelp.seasonsFunc_15_5eb4")
        {
            Session.Link.SetCompanionJumpMovement(ObjectAngle.Left, ObjectSpeed.Speed140);
            WriteMemory("$d13f", 0x1d);
        }
        else if (handler == "asm15 scriptHelp.seasonsFunc_15_5ec7")
        {
            WriteMemory("$d008", 2);
            WriteMemory("$d108", 2);
            Session.Memory.SetWramByte(0xd109, ObjectAngle.Down);
            WriteMemory("$d103", 6);
            WriteMemory("$d13f", 3);
        }
        else if (handler == "asm15 scriptHelp.seasonsFunc_15_5ede")
            Owner.WriteByte(0x7b, Session.Inventory.AnimalCompanion == SpecialObjectId.Moosh ? 1 : 0);
        else base.RunNativeHandler(handler);
    }

    public override void ScriptEnded()
    {
        if (Owner.Npc.Record.SubId is SeasonsCompanionInteraction.RickyFarewell or SeasonsCompanionInteraction.DimitriRescue)
            Session.Memory.SetField("wStatusBarNeedsRefresh", (byte)(Session.Memory.ReadField("wStatusBarNeedsRefresh") | 2));
        else if (Owner.Npc.Record.SubId == SeasonsCompanionInteraction.SunkenCityEntrance)
            // mooshStateASubstateC keeps the menu locked after the interaction deletes itself.
            RelinquishInputControl();
        else if (Owner.Npc.Record.SubId == SeasonsCompanionInteraction.RickyGloves)
        {
            SetDisabledObjects(0);
            Session.Memory.SetField("wMenuDisabled", 0);
        }
        base.ScriptEnded();
    }
}
