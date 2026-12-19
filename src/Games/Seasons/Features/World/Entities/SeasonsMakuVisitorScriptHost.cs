namespace Oracles;

internal sealed class SeasonsMakuVisitorScriptHost(NativeNpcRoomEntity owner, SeasonsGameplaySession session,
    SeasonsTalkNpcDatabase data, string program) : SeasonsTalkNpcScriptHost(owner,session,data,data.Program(program))
{
    public override void RunNativeHandler(string handler)
    {
        switch(handler)
        {
            case "asm15 scriptHelp.forceLinkState8AndSetDirection, DIR_RIGHT":
                Session.Link.RequestNativeScriptFacing(Owner,1); return;
            default: base.RunNativeHandler(handler); return;
        }
    }
}
