namespace Oracles;

internal sealed class RosaDateScriptHost(RosaDate rosa, SeasonsGameplaySession session,
    SeasonsTalkNpcDatabase data, string program) : SeasonsTalkNpcScriptHost(rosa, session, data, data.Program(program))
{
    public override void RunNativeHandler(string handler)
    {
        switch (handler)
        {
            case "asm15 scriptHelp.rosa_tradeRibbon":
                rosa.WriteByte(RosaDate.AnimationOffset, 0);
                Session.Inventory.LoseTreasure(SeasonsTreasureId.Ribbon);
                break;
            case "asm15 scriptHelp.rosa_startDate":
                rosa.BeginDate();
                break;
            default:
                base.RunNativeHandler(handler);
                break;
        }
    }

    // both native scripts return to interactionCode31 in this same slot.
    public override void ScriptEnded() { }
}
