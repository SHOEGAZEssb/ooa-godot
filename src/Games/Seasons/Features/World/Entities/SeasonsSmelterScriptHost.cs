namespace Oracles;

internal sealed class SeasonsSmelterScriptHost(NativeNpcRoomEntity owner, SeasonsGameplaySession session,
    SeasonsTalkNpcDatabase data, string program) : SeasonsTalkNpcScriptHost(owner, session, data, data.Program(program))
{
    internal bool Fading { get; private set; }

    public override void SetActorMovementAnimation(string actor, int angle, string encodedAnimation) =>
        Owner.SetAnimation(angle >> 3);

    public override void ScriptEnded()
    {
        // bombFlower.s state3 stays invisible and ignores carry from interactionRunScript.
        if (Owner.Npc.Record.Id != 0x6f) base.ScriptEnded();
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
                        int slot = Session.Memory.ReadWramByte(0xcfde) - 0xd0;
                        if (slot >= 0 && Session.Entities.InteractionSlots.At(slot) is SeasonsTalkNpcRoomEntity assistant &&
                            Session.Memory.ReadWramByte(0xcfdf) == 0x58)
                            assistant.Script = new SeasonsSmelterScriptHost(assistant, Session, NpcData, "headSmelterAtTempleScript_hideFromBomb");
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
}
