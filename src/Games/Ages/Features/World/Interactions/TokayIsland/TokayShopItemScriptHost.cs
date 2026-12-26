namespace Oracles;

// All branching, waits, choice routing and dialogue placement come from the
// imported tokayShopItemScript. Only the original ASM helpers are bound here.
internal sealed class TokayShopItemScriptHost : RoomCutsceneCommandHost
{
    private readonly TokayTradingEvent _owner;
    private readonly TokayShopItemRoomEntity _stock;
    private readonly NativeInteractionState _state;
    private readonly CutsceneCommandRunner _runner;
    private GroundTreasurePickup? _reward;
    private TokayTradingStage _stage;

    public override RoomEventContext Context => _owner.Context;
    internal bool InputDisabled => InputControlHeld;
    internal TokayTradingStage Stage => _reward is { Finished: false } ? TokayTradingStage.ShopReward : _stage;

    internal TokayShopItemScriptHost(TokayTradingEvent owner, TokayShopItemRoomEntity stock, NativeInteractionState state)
    {
        _owner = owner; _stock = stock; _state = state;
        _runner = new(this, state);
        _runner.Start(CutsceneCommandCatalog.Load(AgesGameContent.AssetRoot + "cutscenes/tokay_shop_item_commands.tsv"));
    }

    internal void Queue()
    {
        _state[0x71] = 1;
        _stage = TokayTradingStage.Pending;
        _owner.Select(this);
    }

    internal void Advance() => _runner.AdvanceFrame();
    internal void Cancel() => ReleaseInputControl();

    public override bool HasActorBinding(CutsceneActorId actor) => actor == (CutsceneActorId)"Stock";
    public override bool TryConsumeActorButton(CutsceneActorId actor)
    {
        if ((_state[0x71] & 1) == 0) return false;
        _state[0x71] = 0;
        return true;
    }

    public override void SetInputEnabled(bool enabled)
    {
        base.SetInputEnabled(enabled);
        if (enabled && _stage != TokayTradingStage.Pending)
            _stage = TokayTradingStage.Inactive;
    }

    public override int ReadMemory(string binding) => binding switch
    {
        "Interaction.subid" => _state[0x42],
        "wSelectedTextOption" => Context.TryTakeDialogueChoice(out int choice) ? choice :
            throw UnsupportedCommand("read a missing Tokay shop text choice"),
        _ => throw UnsupportedCommand($"read '{binding}'")
    };

    public override void ShowText(int textId, string message, int? textboxPosition)
    {
        if (message.Contains("\\opt(", StringComparison.Ordinal))
        {
            _stage = TokayTradingStage.ShopPrompt;
            Context.ShowChoiceDialogue(message, textboxPosition: textboxPosition, sourceTextId: textId);
        }
        else
        {
            _stage = textId == 0x0a28 ? TokayTradingStage.ShopReturnText : TokayTradingStage.ShopResultText;
            Context.ShowDialogue(message, textboxPosition, sourceTextId: textId);
        }
    }

    public override void ShowText(int textId, string message) => ShowText(textId, message, null);

    public override void RunNativeHandler(string handler)
    {
        var inventory = Context.Inventory;
        switch (handler)
        {
            case "tokayShopItem_lose10MysterySeeds":
                Consume(TreasureId.MysterySeeds); return;
            case "tokayShopItem_lose10ScentSeeds":
                Consume(TreasureId.ScentSeeds); return;
            case "tokayShopItem_giveFeatherToLink":
                Give(TreasureId.Feather, 2, "TREASURE_OBJECT_FEATHER_02"); return;
            case "tokayShopItem_giveBraceletToLink":
                Give(TreasureId.Bracelet, 3, "TREASURE_OBJECT_BRACELET_03"); return;
            case "tokayShopItem_giveFeatherAndLoseShovel":
                GiveAndLose(TreasureId.Feather, 2, "TREASURE_OBJECT_FEATHER_02", TreasureId.Shovel); return;
            case "tokayShopItem_giveBraceletAndLoseShovel":
                GiveAndLose(TreasureId.Bracelet, 3, "TREASURE_OBJECT_BRACELET_03", TreasureId.Shovel); return;
            case "tokayShopItem_giveShovelAndLoseFeather":
                GiveAndLose(TreasureId.Shovel, 2, "TREASURE_OBJECT_SHOVEL_02", TreasureId.Feather); return;
            case "tokayShopItem_giveShovelAndLoseBracelet":
                GiveAndLose(TreasureId.Shovel, 2, "TREASURE_OBJECT_SHOVEL_02", TreasureId.Bracelet); return;
            case "tokayShopItem_giveShieldToLink":
                int variant = _state[0x42] - 4;
                Give(TreasureId.Shield, variant, $"TREASURE_OBJECT_SHIELD_{variant:x2}"); return;
            default: throw UnsupportedCommand($"run '{handler}'");
        }

        void Consume(int id)
        {
            if (!inventory.TryConsumeSeedsFromScript(id, 10))
                throw UnsupportedCommand("subtract ten seeds after the native affordability test");
            Context.Entities.RuntimeState.SetField("wStatusBarNeedsRefresh", 0xff);
        }

        void GiveAndLose(int id, int subid, string name, int lost)
        {
            _state[0x7b] = lost;
            Give(id, subid, name);
            inventory.LoseTreasure(lost);
        }

        void Give(int id, int subid, string name)
        {
            _state[0x7c] = id;
            if (Context.Entities.InteractionSlotAvailable)
                _reward = Context.GrantNativeHelperTreasure(Context.Rooms.ActiveGroup, Context.Rooms.CurrentRoom.Id,
                    id, subid, name, "scripts/ages:tokayShopItemScript",
                    objectParameter: TokayTradingEvent.ShopRewardObjectParameter(id, subid), nativeDispatch: true);
            _stage = TokayTradingStage.ShopReward;
        }
    }

    public override void ScriptEnded()
    {
        // interactionCode81 clears the object mask, then deletes the stock.
        Context.Entities.RuntimeState.SetField("wDisabledObjects", 0);
        RelinquishInputControl();
        _stage = TokayTradingStage.Inactive;
        _stock.Delete();
    }
}
