using static Oracles.SeasonsTroyRoomEntity;

namespace Oracles;

internal sealed class SeasonsTroyScriptHost(SeasonsTroyRoomEntity troy, SeasonsGameplaySession session,
    SeasonsTalkNpcDatabase data, IReadOnlyList<CutsceneCommand> commands)
    : SeasonsUpgradeSecretScriptHost(troy, session, data, commands)
{
    private const byte Exit = 0x9d, Closed = 0xac, Upstairs = 0x44;
    private SeasonsTroyRoomEntity Troy => (SeasonsTroyRoomEntity)Owner;

    internal void FinishGame() => ReplaceObjectScript(NpcData.Program("troyScript_gameBegun"));


    // textbox.s:textControlCodeC_6 draws packed BCD without a leading zero.
    protected override int? TextNumber => Session.Memory.ReadField("wTextNumberSubstitution");
    public override void ShowText(int id, string message)
    {
        int bcd = Session.Memory.ReadWramByte(SecondsSubstitution);
        int seconds = (bcd >> 4) * 10 + (bcd & 15);
        base.ShowText(id, message.Replace("\\num2", seconds.ToString(System.Globalization.CultureInfo.InvariantCulture),
            StringComparison.Ordinal));
    }

    public override int ReadMemory(string binding) => binding switch
    {
        "Interaction.var03" => Owner.ReadByte(Reward),
        "Interaction.var3a" => Owner.ReadByte(GameResult),
        _ => base.ReadMemory(binding)
    };

    public override void WriteMemory(string binding, int value)
    {
        if (binding == "$cbea") Session.Memory.SetWramByte(0xcbea, checked((byte)value));
        else base.WriteMemory(binding, value);
    }


    public override void RunNativeHandler(string handler)
    {
        switch (handler)
        {
            case "settileat $9d, $ac": SetExit(Closed); return;
            case "settileat $9d, TILEINDEX_INDOOR_UPSTAIRCASE": SetExit(Upstairs); return;
            case "CreatePuff": Entities.TryCreatePuzzlePuff(Owner.Npc.Position); return;
            case "asm15 scriptHelp.seasonsFunc_15_6455": SetHidden(true); return;
            case "asm15 scriptHelp.seasonsFunc_15_645d": SetHidden(false); return;
            case "asm15 scriptHelp.seasonsFunc_15_6443": Troy.StartGame(); return;
            case "incstate": Owner.WriteByte(State, Playing); return;
            case "asm15 fadeoutToWhite": Troy.Fade(true); return;
            case "asm15 fadeinFromWhite": Troy.Fade(false); return;
            case "asm15 fadeinFromWhiteWithDelay, $04": Troy.Fade(false, 4); return;
            case "asm15 scriptHelp.seasonsFunc_15_6464": ClearArena(); return;
            case "asm15 scriptHelp.troyMinigame_createSparkle": Troy.CreateSparkle(); return;
            case "asm15 scriptHelp.createSwirlAtLink": Entities.CreateEnergySwirl(Session.Link.Position, 0x6e); return;
            default: base.RunNativeHandler(handler); return;
        }
    }

    private void SetHidden(bool hidden)
    {
        Owner.WriteByte(Hidden, hidden ? 1 : 0);
        Owner.Npc.SetScriptVisible(!hidden);
    }

    private void SetExit(byte tile)
    {
        if (Rooms.TrySetTile(Exit, tile)) Entities.OnRoomTileChanged();
    }

    private void ClearArena()
    {
        foreach (var actor in Entities.EntityAdapters<IRoomEntity>()
            .Where(actor => actor.NativePool is NativeObjectPool.Enemy or NativeObjectPool.Part).ToArray())
            Entities.RetireEntity(actor);
        Entities.ClearPhysicalPlayerItems();
        Entities.ClearRoomEnemyCount();
        Session.Memory.SetField("wLoadedTreeGfxIndex", 1);
        Session.Memory.SetField("wcc50", 0);
        Session.Memory.SetField("wLinkForceState", 8);
        Session.Link.WarpTo(new(0x78, 0x88));
        Session.Link.Face(Vector2I.Up);
    }
}
