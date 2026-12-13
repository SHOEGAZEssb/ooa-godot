namespace Oracles;

internal sealed class HoronShopScriptHost(HoronShopkeeper keeper, SeasonsGameplaySession session, SeasonsTalkNpcDatabase data)
    : SeasonsTalkNpcScriptHost(keeper, session, data, data.Program(HoronShopkeeper.Welcome))
{
    internal void Load(string name) => ReplaceObjectScript(NpcData.Program(name));

    protected override int? TextNumber => NpcData.ShopItem(Owner.ReadByte(HoronShopkeeper.Product), Session.Entities.Treasures).Price;

    public override int ReadMemory(string binding) => binding switch
    {
        "Interaction.var37" => Owner.ReadByte(HoronShopkeeper.Product),
        "Interaction.var38" => Owner.ReadByte(HoronShopkeeper.AlreadyOwned),
        "Interaction.var3e" => Owner.ReadByte(HoronShopkeeper.Member),
        "wShopHaveEnoughRupees" => Session.Memory.ReadField(binding),
        _ => base.ReadMemory(binding)
    };

    public override void WriteMemory(string binding, int value)
    {
        // textbox.s extraTextIndices@index0f selects the continuation after the prompt.
        const int full = 2, alreadyOwnedText = 0x0e05;
        if (binding == "wcbad") Session.Memory.SetField(binding, checked((byte)value));
        else if (binding == "wTextIsActive" && value == 1 && Session.Memory.ReadField("wcbad") == full)
            ShowText(alreadyOwnedText, NpcData.Text(alreadyOwnedText));
        else base.WriteMemory(binding, value);
    }

    public override void RunNativeHandler(string handler)
    {
        const int faceRight = 1, purchased = 0x20;
        if (handler == "setangleandanimation $08")
        {
            Owner.WriteByte(0x49, ObjectAngle.Right);
            Owner.SetAnimation(faceRight);
            return;
        }
        string? flag = handler switch
        {
            "shop-purchase wRickyState, $20" => "wRickyState",
            "shop-purchase wBoughtShopItems1, $20" => "wBoughtShopItems1",
            _ => null
        };
        if (flag is null) base.RunNativeHandler(handler);
        else Session.Save.WriteField(flag, (byte)(Session.Save.ReadField(flag) | purchased));
    }

    // shopItemState5 releases the menu after the reward text finishes.
    public override void ScriptEnded() => RelinquishInputControl();
}
