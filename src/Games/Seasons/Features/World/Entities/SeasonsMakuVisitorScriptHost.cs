namespace Oracles;

internal sealed class SeasonsMakuVisitorScriptHost(NativeNpcRoomEntity owner, SeasonsGameplaySession session,
    SeasonsTalkNpcDatabase data, string program) : SeasonsTalkNpcScriptHost(owner,session,data,data.Program(program))
{
    public override bool GateOpen(string gate) => gate=="HeartDisplayUpdated" ?
        Session.StatusBar.DisplayedHealth==Session.Inventory.HealthQuarters : base.GateOpen(gate);

    public override void RunNativeHandler(string handler)
    {
        if(handler.StartsWith("setangleandanimation $",StringComparison.Ordinal))
        {
            int angle=Convert.ToInt32(handler.Split('$')[1],16);
            Owner.WriteByte(0x49,angle); Owner.SetAnimation(angle>>3); return;
        }
        switch(handler)
        {
            case "asm15 scriptHelp.child_giveHeartRefill":
                Session.Inventory.GiveTreasure(TreasureId.HeartRefill,0x40); return;
            case "asm15 scriptHelp.forceLinkState8AndSetDirection, DIR_RIGHT":
                Session.Link.RequestNativeScriptFacing(Owner,1); return;
            default: base.RunNativeHandler(handler); return;
        }
    }
}
