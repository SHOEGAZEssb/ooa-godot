namespace Oracles;

internal sealed class SeasonsSmelterScriptHost(NativeNpcRoomEntity owner, SeasonsGameplaySession session,
    SeasonsTalkNpcDatabase data, string program) : SeasonsTalkNpcScriptHost(owner, session, data, data.Program(program))
{
    internal bool Fading { get; private set; }

    public override bool GateOpen(string gate) => gate == "PaletteDone"
        ? !Session.Transitions.NativePaletteFadeActive : base.GateOpen(gate);

    public override int ReadMemory(string binding) => binding.StartsWith("cfc0bit", StringComparison.Ordinal)
        ? (Session.Memory.ReadWramByte(0xcfc0) >> int.Parse(binding[7..])) & 1 : base.ReadMemory(binding);

    public override void WriteMemory(string binding, int value)
    {
        if (binding != "$d008") { base.WriteMemory(binding, value); return; }
        Session.Link.Face(value == 0 ? Vector2I.Up : Vector2I.Down);
        Session.Memory.SetWramByte(0xd008, (byte)value);
    }

    public override void SetActorMovementAnimation(string actor, int angle, string encodedAnimation) =>
        Owner.SetAnimation(angle >> 3);

    public override void ScriptEnded()
    {
        // bombFlower.s state3 stays invisible and ignores carry from interactionRunScript.
        if (Owner.Npc.Record.Id != 0x6f) base.ScriptEnded();
    }

    public override void RunNativeHandler(string handler)
    {
        if (handler.StartsWith("ClearCfc0Bit", StringComparison.Ordinal))
        {
            int mask = 1 << int.Parse(handler["ClearCfc0Bit".Length..]);
            Session.Memory.SetWramByte(0xcfc0, (byte)(Session.Memory.ReadWramByte(0xcfc0) ^ mask));
            return;
        }
        var fields = handler.Split(' ', 2);
        var args = fields.Length == 1 ? [] : fields[1].Split(',', StringSplitOptions.TrimEntries);
        switch (fields[0])
        {
            case "incstate": Owner.WriteByte(0x44, Owner.ReadByte(0x44) + 1); return;
            case "setangleandanimation":
                int angle = Hex(args[0]);
                Owner.WriteByte(0x49, angle);
                Owner.SetAnimation(angle >> 3);
                return;
            case "spawninteraction" when args[0] == "INTERAC_BOMB_FLOWER" && Hex(args[1]) == 1:
                var source = new NativeObjectInstruction(0, 0, 2, false, 0, 0x6f, 1, Hex(args[2]), Hex(args[3]),
                    0, 0, 0, 0, "scripts2.s:headSmelterScript_blowUpRocks");
                Session.Entities.TryAllocateInteraction(() => new SeasonsBombFlowerRoomEntity(Session, NpcData, source, Session.Room));
                return;
            case "ShakeScreen120": Session.Entities.BeginScreenShake(120); return;
            case "settilehere" when args[0] == "TILEINDEX_DUG_HOLE":
                Session.Rooms.TrySetTile((byte)Session.Room.GetPackedPosition(Owner.Npc.Position), 0xe1);
                return;
            case "settileat" when args[1] == "TILEINDEX_DUG_HOLE":
                Session.Rooms.TrySetTile((byte)Hex(args[0]), 0xe1);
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

    private static int Hex(string value) => Convert.ToInt32(value.TrimStart('$'), 16);
}
