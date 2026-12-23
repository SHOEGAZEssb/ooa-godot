namespace Oracles;

// INTERAC_SEASON_SPIRITS_SCRIPTS $23 remains an invisible, A-sensitive native slot.
internal sealed class SeasonsTempleScriptRoomEntity : NativeNpcRoomEntity, ISeasonsPaletteUpdate, IAlwaysUpdateDuringScreenTransitionRoomEntity
{
    private readonly SeasonsGameplaySession _session;
    private readonly SeasonsTalkNpcDatabase _npcs;
    private readonly RodOfSeasonsDatabase _data;
    void ISeasonsPaletteUpdate.AdvancePaletteBeforeObjects() => Host?.AdvancePaletteBeforeObjects();
    internal SeasonsTempleScriptHost? Host { get; private set; }
    // seasonSpiritsScripts.s dispatches on substate and never increments
    // Interaction.state. The native state-zero handler remains eligible
    // during text, disabled-object updates and scroll-in.
    protected override bool Initialized { get => Npc.NativeState is not null && ReadByte(0x45) != 0; set { } }
    public override bool UpdatesDuringDialogue => true;
    public override bool UpdatesDuringRoomEntityFreeze => true;
    public void UpdateDuringScreenTransition(RoomEntityFrame frame) => UpdateFrame(frame, []);
    internal SeasonsTempleScriptRoomEntity(SeasonsGameplaySession session, SeasonsTalkNpcDatabase npcs,
        RodOfSeasonsDatabase data, NativeObjectInstruction source, OracleRoomData room)
        : base(NpcCharacter.CreateLogicOnly(room, source), session.Memory, session.Link,
            index => npcs.Animation(0x30, index), data.Text)
    {
        _session = session; _npcs = npcs; _data = data;
        Npc.SetScriptVisible(false); Npc.SetBlocksLink(false);
    }
    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        const int spiritPage = 0x08;
        WriteByte(0x45, 1);
        SetHighTextIndex(spiritPage);
        WriteByte(0x43, ReadByte(0x42) >> 4);
        WriteByte(0x7e, _session.Save.ReadField("wc6e5") >= 9 ? 1 : 0);
        string program = ReadByte(0x42) == 0x40 ? "seasonsSpiritsScript_enteringTempleArea" :
            (ReadByte(0x42) & 15) == 0 ? "seasonsSpiritsScript_winterTempleOrbBridge" : "seasonsSpiritsScript_spiritStatue";
        Script = Host = new(this, _session, _npcs, _data, program);
        Script.AdvanceObjectUpdate(frame.Player);
        if (Host.Completed) Delete();
        return false;
    }
    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    { Script!.AdvanceObjectUpdate(frame.Player); if (Host!.Completed) Delete(); return true; }
    public override void ReleaseNativeInteractionSlot() { Host?.CancelPalette(); base.ReleaseNativeInteractionSlot(); }
    protected override void AdvanceNpc(RoomEntityFrame frame) { }
}
