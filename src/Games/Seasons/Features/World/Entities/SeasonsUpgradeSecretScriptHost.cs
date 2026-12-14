namespace Oracles;

internal sealed class SeasonsUpgradeSecretScriptHost(NativeNpcRoomEntity owner, SeasonsGameplaySession session,
    SeasonsTalkNpcDatabase data, IReadOnlyList<CutsceneCommand> commands) : SeasonsTalkNpcScriptHost(owner, session, data, commands)
{
    internal const int SecretIndex = 0x7e;
    private const int SecretBegun = 0x7f;
    private int LinkedSecret => Owner.ReadByte(SecretIndex);
    private int BegunFlag => SeasonsGlobalFlag.FirstSeasonsBeganSecret + LinkedSecret;
    private string _secret = string.Empty;

    public override int ReadMemory(string binding) => binding switch
    {
        "wTextInputResult" or "$cca3" => Session.Memory.ReadField("wTextInputResult"),
        "Interaction.var38" => Owner.ReadByte(0x78),
        "Interaction.var3f" => Owner.ReadByte(SecretBegun),
        _ => base.ReadMemory(binding)
    };

    public override void ShowText(int id, string message) =>
        base.ShowText(id, message.Replace("\\secret1", _secret, StringComparison.OrdinalIgnoreCase));

    private void SetLinkedText(int offset)
    {
        const int firstText = 0x5300, textsPerSecret = 6;
        int id = firstText + LinkedSecret * textsPerSecret + offset;
        Owner.Npc.SetDialogue(id, Owner.Text(id), Owner.Npc.Record.CanFace);
    }

    public override void RunNativeHandler(string handler)
    {
        var fields = handler.Split(' ', 2);
        if (fields[0] == "askforsecret")
        {
            int index = Convert.ToInt32(fields[1], 16);
            Session.Memory.SetField("wSecretInputType", (byte)index);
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
            case "asm15 scriptHelp.linkedNpc_checkSecretBegun":
                if (Session.Save.HasGlobalFlag(BegunFlag)) Owner.WriteByte(SecretBegun, 1);
                return;
            case "asm15 scriptHelp.linkedNpc_initHighTextIndex, $00":
                SetLinkedText(0);
                return;
            case "asm15 scriptHelp.linkedNpc_initHighTextIndex, $05":
                SetLinkedText(5);
                return;
            case "asm15 scriptHelp.linkedNpc_calcLowTextIndex, <TX_5302":
                SetLinkedText(2);
                return;
            case "asm15 scriptHelp.linkedNpc_calcLowTextIndex, <TX_5303":
                SetLinkedText(3);
                return;
            case "asm15 scriptHelp.linkedNpc_generateSecret":
                Session.Save.SetGlobalFlag(BegunFlag);
                _secret = Session.SecretEntry.GenerateShortSecret(LinkedSecret);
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
