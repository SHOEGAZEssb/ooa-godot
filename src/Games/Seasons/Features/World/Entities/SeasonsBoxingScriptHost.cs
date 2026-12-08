namespace Oracles;

internal sealed class SeasonsBoxingScriptHost(SeasonsBoxingRoomEntity owner, SeasonsGameplaySession session,
    SeasonsTalkNpcDatabase data) : SeasonsTalkNpcScriptHost(owner,session,data,data.Program("blainoScript"))
{
    internal void BeginFightResult() => ReplaceObjectScript(NpcData.Program("blainoFightDoneScript"));
    private int Price => TreasureDatabase.For(SeasonsGameContent.AssetRoot).RupeeValue(Owner.ReadByte(0x78));
    public override void ShowText(int id, string message) =>
        base.ShowText(id, message.Replace("\\num1", Price.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal));
    public override void ScriptEnded() { if (Owner.ReadByte(0x44)==1) owner.EnterMatch(); }
    public override bool GateOpen(string gate) => gate=="PaletteDone" ? !Session.Transitions.NativePaletteFadeActive : base.GateOpen(gate);
    public override int ReadMemory(string binding) => binding=="$ccec" ? Session.Memory.ReadWramByte(0xccec) : base.ReadMemory(binding);
    public override void WriteMemory(string binding,int value)
    { if(binding=="$cced") Session.Memory.SetWramByte(0xcced,(byte)value); else base.WriteMemory(binding,value); }
    public override void InitializeActorCollisionRadii(string actor)
    { base.InitializeActorCollisionRadii(actor); Owner.Npc.SetBlocksLink(false); }
    public override void SetMusic(int music)
    {
        if(music==0xff) music=Session.Sound.NativeRoomMusic;
        Session.Sound.SetNativeActiveMusic(music); Session.Sound.PlayNativeSound(music);
    }
    public override void RunNativeHandler(string handler)
    {
        switch(handler)
        {
            case "asm15 scriptHelp.blainoScript_spawnBlaino": owner.SpawnStandIn(0x50); return;
            case "asm15 scriptHelp.blainoScript_saveVariables":
                Owner.WriteByte(0x78,Session.Save.HasGlobalFlag(0x1a) ? 5 : 4);
                Owner.WriteByte(0x77,Session.Inventory.Rupees < Price ? 1 : 0);
                Session.Memory.SetWramByte(0xcced,0); Owner.WriteByte(0x71,0); Owner.WriteByte(0x44,1); return;
            case "asm15 scriptHelp.blainoScript_adjustRupeesInText":
                Session.Memory.SetWramByte(0xcba8,(byte)((Price/10<<4) | Price%10));
                Session.Memory.SetWramByte(0xcba9,0); return;
            case "asm15 scriptHelp.blainoScript_takeRupees": Session.Inventory.AddRupees(-Price); return;
            case "asm15 scriptHelp.blainoScript_give30Rupees": Session.Inventory.GiveTreasure(TreasureId.Rupees,7); return;
            case "asm15 scriptHelp.blainoScript_clearItemsAndPegasusSeeds":
                Session.Link.ClearNativePegasusCounter(); Session.Link.ClearNativeItemParents();
                Session.Link.DropHeldItemsForScript(); Session.Entities.ClearPhysicalPlayerItems(); return;
            case "asm15 scriptHelp.blainoScript_setLinkPositionAndState":
                Session.Link.SetScriptedPosition(new(0x60,0x40)); Session.Link.RequestNativeScriptFacing(owner,3);
                Session.Memory.SetField("wLinkInAir",0); return;
            case "asm15 scriptHelp.blainoScript_spawnBlainoEnemy": owner.StartFighter(); return;
            case "asm15 scriptHelp.blainoScript_setBlainoPosition": owner.EndFighter(); return;
            case "asm15 scriptHelp.putAwayLinksItems, $00":
                var (b,a)=Session.Inventory.StowEquippedItems();
                int storage=Session.Memory.FieldAddress("wInventoryStorage");
                Session.Memory.SetWramByte(0xcfdf,unchecked((byte)(storage+b)));
                if(a.HasValue) Session.Memory.SetWramByte(0xcfde,unchecked((byte)(storage+a.Value)));
                Session.Inventory.SetActiveRingEnabled(false); return;
            case "asm15 fadeoutToWhite": owner.Fade(true); return;
            case "asm15 fadeinFromWhite": owner.Fade(false); return;
            default: base.RunNativeHandler(handler); return;
        }
    }
}
