namespace Oracles;

internal class SeasonsUpgradeSecretScriptHost(NativeNpcRoomEntity owner, SeasonsGameplaySession session,
    SeasonsTalkNpcDatabase data, IReadOnlyList<CutsceneCommand> commands) : SeasonsTalkNpcScriptHost(owner, session, data, commands)
{
    internal const int SecretIndex = 0x7e;
    private const int SecretBegun = 0x7f;
    private LinkedSecretDialogue LinkedDialogue => NpcData.LinkedDialogue(Owner.ReadByte(SecretIndex));
    private string _secret = string.Empty;

    public override int ReadMemory(string binding) => binding switch
    {
        "wTextInputResult" or "$cca3" => Session.Memory.ReadField("wTextInputResult"),
        "Interaction.var38" => Owner.ReadByte(0x78),
        "Interaction.var3f" => Owner.ReadByte(SecretBegun),
        _ => base.ReadMemory(binding)
    };

    public override void ShowText(int id, string message) =>
        base.ShowText(id, LinkedSecretDialogue.InsertSecret(message, _secret));

    public override void RunNativeHandler(string handler)
    {
        const string giveRing = "asm15 scriptHelp.linkedScript_giveRing, ";
        var fields = handler.Split(' ', 2);
        if (fields[0] == "askforsecret")
        {
            int index = Convert.ToInt32(fields[1], 16);
            // scriptCmd_showPasswordScreen marks a five-symbol code. openSecretInputMenu
            // starts with the cancelled result until the menu accepts the code.
            const int shortSecret = 0x80;
            Session.Memory.SetField("wSecretInputType", (byte)(shortSecret | index));
            Session.Memory.SetField("wTextInputResult", 1);
            if (!Session.SecretEntry.Open(index, accepted =>
                Session.Memory.SetField("wTextInputResult", (byte)(accepted ? 0 : 1))))
                throw new InvalidOperationException($"Seasons askforsecret ${index:x2} could not open MENU_SECRET.");
            return;
        }
        if (fields[0] == "generatesecret")
        {
            _secret = Session.SecretEntry.GenerateShortSecret(Convert.ToInt32(fields[1], 16));
            return;
        }
        switch (handler)
        {
            case "asm15 fadeoutToWhite" when Owner is SeasonsSecretRewardRoomEntity fadeOut:
                fadeOut.Fade(true);
                return;
            case "asm15 fadeinFromWhite" when Owner is SeasonsSecretRewardRoomEntity fadeIn:
                fadeIn.Fade(false);
                return;
            case "asm15 fadeinFromWhiteWithDelay, $04" when Owner is SeasonsSecretRewardRoomEntity delayed:
                delayed.Fade(false, 4);
                return;
            case "asm15 scriptHelp.createSwirlAtLink":
                const int swirlDurationUpdates = 0x6e;
                Entities.CreateEnergySwirl(Session.Link.Position, swirlDurationUpdates);
                return;
            case "asm15 scriptHelp.masterDiver_forceLinkState":
                const int returnY = 0x60, returnX = 0x50;
                ScriptPlayer.RequestNativeScriptFacing(Owner, ObjectDirection.Up);
                ScriptPlayer.SetScriptedCoordinateHigh(horizontal: false, returnY);
                ScriptPlayer.SetScriptedCoordinateHigh(horizontal: true, returnX);
                ScriptPlayer.SetScriptedZHigh(0);
                return;
            case var give when give.StartsWith(giveRing, StringComparison.Ordinal):
                SeasonsRingReward.Spawn(Session, Convert.ToInt32(give[giveRing.Length..], 16), handler);
                return;
            case "linkedNpc_checkSecretBegun":
                if (Session.Save.HasGlobalFlag(LinkedDialogue.BeganFlag)) Owner.WriteByte(SecretBegun, 1);
                return;
            case "linkedNpc_generateSecret":
                _secret = Session.SecretEntry.BeginLinkedSecret(LinkedDialogue);
                return;
            case var selector when selector.StartsWith("linkedNpc_select", StringComparison.Ordinal):
                var text = LinkedDialogue.Select(selector);
                // linkedNpc_initHighTextIndex also sets useTextID before selecting the low byte.
                if (selector is "linkedNpc_selectOffer" or "linkedNpc_selectRepeatExplanation")
                    Owner.SetHighTextIndex(text.Id >> 8);
                Owner.Npc.SetDialogue(text.Id, text.Message, Owner.Npc.Record.CanFace);
                return;
            case "asm15 scriptHelp.unluckySailor_checkHave777OreChunks":
                Owner.WriteByte(0x79, Session.Inventory.OreChunks == 777 ? 1 : 0);
                return;
            case "asm15 scriptHelp.unluckySailor_increaseBombCapacityAndCount":
                Session.Inventory.IncreaseBombCapacityAndRefill();
                return;
            case "asm15 scriptHelp.dekuScrub_upgradeSatchel":
                int level = Session.Inventory.SeedSatchelLevel;
                var counts = NpcData.NativeTable("deku-full-counts");
                if (level < 1 || level > counts.Length) return;
                for (int seed = 0; seed < 5; seed++)
                    if (!Session.Inventory.HasTreasure(TreasureId.EmberSeeds + seed) ||
                        Session.Save.ReadField("wNumEmberSeeds", seed) != counts[level - 1]) return;
                Owner.WriteByte(0x78, 1);
                return;
            case "asm15 refillSeedSatchel":
                Session.Inventory.RefillSeedSatchel();
                return;
            default:
                base.RunNativeHandler(handler);
                return;
        }
    }
}
