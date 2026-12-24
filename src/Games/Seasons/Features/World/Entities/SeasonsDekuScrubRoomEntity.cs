namespace Oracles;

// dekuScrub.s $d6 selects one of three companion caves and four script entries.
internal sealed class SeasonsDekuScrubRoomEntity : NativeNpcRoomEntity, IAlwaysUpdateDuringScreenTransitionRoomEntity
{
    private readonly SeasonsGameplaySession _session;
    private readonly SeasonsTalkNpcDatabase _data;
    public override bool UpdatesDuringDialogue => !NativeInitializationPending;
    public override bool UpdatesDuringRoomEntityFreeze => UpdatesDuringDialogue;

    internal SeasonsDekuScrubRoomEntity(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data,
        NativeObjectInstruction source, OracleRoomData room)
        : base(data.Create(source, room, session.World.SpritePalettes), session.Memory, session.Link,
            index => data.Animation(source.Id, index), data.Text)
    {
        _session = session;
        _data = data;
        // dekuScrub.s tests the companion before loading its palette and graphics.
        InitializationGraphics = () => HasMatchingCompanion
            ? InteractionGraphicsHeaders.For(AssetRoot).Get(source.Id, source.SubId) : null;
    }

    private bool HasMatchingCompanion =>
        _session.Save.ReadField("wAnimalCompanion") == _data.NativeTable("deku-companions")[Npc.Record.SubId];

    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (!HasMatchingCompanion)
        { Delete(); return false; }
        WriteByte(0x40, ReadByte(0x40) | 0x80);
        SetHighTextIndex(SeasonsTalkNpcDatabase.LinkedSecretPage);
        for (int shade=0; shade<4; shade++) _session.World.SpritePalettes[6,shade]=_session.Room.TilesetPaletteColor(6,shade);
        SeasonsNpcPresentation.ApplySpritePalettes(Npc,_session.World.SpritePalettes);
        Npc.SetScriptVisible(true);
        var save = _session.Save;
        string program = !save.HasGlobalFlag(0x28) ? "dekuScrubScript_notFinishedGame" :
            save.HasGlobalFlag(0x61) ? "dekuScrubScript_doneSecret" :
            save.HasRoomFlag(Npc.Record.Group, Npc.Record.Room, 0x80) ? "dekuScrubScript_gaveSecret" :
            "dekuScrubScript_beginningSecret";
        Script = new SeasonsUpgradeSecretScriptHost(this, _session, _data, _data.Program(program));
        return false;
    }

    protected override void AdvanceNpc(RoomEntityFrame frame)
    {
        bool shown = DekuScrubAnimation.Advance(Npc, frame.Player, ReadByte(0x77) != 0, SetAnimation);
        WriteByte(0x77, shown ? 1 : 0);
    }

    public void UpdateDuringScreenTransition(RoomEntityFrame frame)
    {
        if (!Finished && !NativeInitializationPending) UpdateFrame(frame, []);
    }
}
