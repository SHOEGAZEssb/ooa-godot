namespace Oracles;

internal sealed class SeasonsSmelterScriptHost(NativeNpcRoomEntity owner, SeasonsGameplaySession session,
    SeasonsTalkNpcDatabase data, string program) : SeasonsTalkNpcScriptHost(owner, session, data, data.Program(program))
{
    internal bool Fading { get; private set; }
    private const int FurnaceY = 0x1c, FurnaceX = 0x70;

    public override void ScriptEnded()
    {
        // bombFlower.s state3 stays invisible and ignores carry from interactionRunScript.
        if (Owner.Npc.Record.Id != SeasonsInteractionId.BombFlower) base.ScriptEnded();
    }

    public override void RunNativeHandler(string handler)
    {
        var fields = handler.Split(' ', 2);
        var args = fields.Length == 1 ? [] : fields[1].Split(',', StringSplitOptions.TrimEntries);
        switch (fields[0])
        {
            case "ShakeScreen120": Session.Entities.BeginScreenShake(120); return;
            case "settilehere" when args is [var tile]:
                TrySetScriptTile((byte)Session.Room.GetPackedPosition(Owner.Npc.Position), Convert.ToByte(tile, 16));
                return;
            case "asm15":
                switch (args[0])
                {
                    case "scriptHelp.headSmelter_throwRedOreIn":
                        ThrowOre(SeasonsStaticDecoration.RedOre);
                        return;
                    case "scriptHelp.headSmelter_throwBlueOreIn":
                        ThrowOre(SeasonsStaticDecoration.BlueOre);
                        return;
                    case "scriptHelp.headSmelter_setTiles":
                        SetFurnaceTiles(lit: true);
                        Session.Sound.PlaySound(SoundId.SndDoorClose);
                        return;
                    case "scriptHelp.headSmelter_resetTiles":
                        SetFurnaceTiles(lit: false);
                        return;
                    case "scriptHelp.headSmelter_loadDanceMovements":
                        const int audienceY = 0x68;
                        ScriptPlayer.RequestNativeForcedMovement((audienceY - (int)ScriptPlayer.Position.Y) & 0xff,
                            ObjectAngle.Down, ObjectDirection.Down);
                        LoadAssistantScript(FirstAssistant, "headSmelterScript_danceMovementText1");
                        LoadAssistantScript(SecondAssistant, "headSmelterScript_danceMovementText2");
                        return;
                    case "scriptHelp.headSmelter_smeltingDone":
                        Entities.TryCreatePart(new BossDeathExplosionSpawn(new(FurnaceX, FurnaceY), 0,
                            NativeSubid: 0, AllocatedByGetFreePartSlot: true));
                        return;
                    case "scriptHelp.headSmelter_giveHardOre":
                        // both ores are lost even if the interaction pool is full.
                        Session.Inventory.LoseTreasure(SeasonsTreasureId.RedOre);
                        Session.Inventory.LoseTreasure(SeasonsTreasureId.BlueOre);
                        Entities.TryCreateGroundTreasure(GroundTreasureGrantRequest.FromNativeObject(Session.Room,
                            0, FurnaceY, FurnaceX, Entities.Treasures.GetObject(SeasonsTreasureId.HardOre, 0), args[0]));
                        return;
                    case "scriptHelp.headSmelter_disableScreenTransitions":
                    case "scriptHelp.headSmelter_enableScreenTransitions":
                        byte locked = (byte)(args[0].EndsWith("_disableScreenTransitions", StringComparison.Ordinal) ? 1 : 0);
                        Session.Memory.SetField("wDisableScreenTransitions", locked);
                        Session.Memory.SetField("wInShop", locked);
                        return;
                    case "scriptHelp.headSmelter_loseBombFlower":
                        Session.Inventory.LoseTreasure(TreasureId.BombFlowerLowerHalf);
                        Session.Inventory.LoseTreasure(TreasureId.BombFlower);
                        return;
                    case "scriptHelp.headSmelter_loadHideFromBombScript":
                        LoadAssistantScript(FirstAssistant, "headSmelterAtTempleScript_hideFromBomb");
                        return;
                    case "scriptHelp.createBossDeathExplosion":
                        Session.Entities.TryCreatePart(new BossDeathExplosionSpawn(Owner.Npc.Position, 0, NativeSubid: 0));
                        return;
                    case "fadeoutToWhite":
                    case "fadeinFromWhite":
                        Fading = true;
                        Session.Transitions.BeginNativeWhiteFade(args[0] == "fadeoutToWhite");
                        return;
                }
                break;
        }
        base.RunNativeHandler(handler);
    }

    private void LoadAssistantScript(int address, string script)
    {
        int slot = Session.Memory.ReadWramByte(address) - FirstPage;
        if (slot >= 0 && Entities.InteractionSlots.At(slot) is SeasonsTalkNpcRoomEntity assistant &&
            Session.Memory.ReadWramByte(address + 1) == ScriptPointer)
            assistant.Script = new SeasonsSmelterScriptHost(assistant, Session, NpcData, script);
    }

    private void ThrowOre(int subId)
    {
        Entities.TryCreateInteraction(new SeasonsScriptInteractionSpawn("INTERAC_MISC_STATIC_OBJECTS",
            subId, (int)ScriptActor.Position.Y, (int)ScriptActor.Position.X, CurrentCommand!.Source));
    }

    private void SetFurnaceTiles(bool lit)
    {
        const int unlitTile = 0xe4, litTile = 0xe8;
        ReadOnlySpan<byte> positions = [0x06, 0x07, 0x16, 0x17];
        int tile = lit ? litTile : unlitTile;
        foreach (byte position in positions)
            TrySetScriptTile(position, (byte)tile++);
    }
}
