namespace Oracles;

internal sealed class SeasonsStaticDecoration : NativeNpcRoomEntity, IAlwaysUpdateDuringScreenTransitionRoomEntity
{
    internal const int FamilyHouse = 1, FountainBase = 7, FountainSpray = 8;
    private const int VisibleByte = 0x5a, Foreground = 0x80;
    private readonly SeasonsGameplaySession _session;
    private bool Fountain => Npc.Record.SubId is FountainBase or FountainSpray;
    public override bool UpdatesDuringDialogue => Fountain;
    public override bool UpdatesDuringRoomEntityFreeze => Fountain;
    public void UpdateDuringScreenTransition(RoomEntityFrame frame)
    {
        if (Fountain) UpdateFrame(frame, []);
    }

    internal SeasonsStaticDecoration(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data,
        NativeObjectInstruction source, OracleRoomData room)
        : base(data.Create(source, room, session.World.SpritePalettes), session.Memory, session.Link,
            index => data.Animation(source.Id, index), _ => string.Empty)
    {
        _session = session;
        Npc.SetBlocksLink(false);
    }
    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        const int enabled = 0x40, alwaysUpdate = 0x81, behindLink = 0x82, lowPriority = 0x83;
        if (Fountain)
        {
            WriteByte(enabled, alwaysUpdate);
            // Both actors were constructed before $07 loads PALH_SEASONS_9b.
            var palettes = _session.World.SpritePalettes;
            if (Npc.Record.SubId == FountainBase)
            {
                const int fountainPalette = 6;
                var colors = OracleGraphicsData.LoadPaletteColors(SeasonsGameContent.AssetRoot + "npcs/fountain-palette.bin");
                for (int shade = 0; shade < colors.Length; shade++) palettes[fountainPalette, shade] = colors[shade];
            }
            SeasonsNpcPresentation.ApplySpritePalettes(Npc, palettes);
        }
        int flags = Npc.Record.SubId switch
        {
            FamilyHouse or FountainBase => behindLink,
            FountainSpray => Foreground,
            _ => lowPriority
        };
        WriteByte(VisibleByte, flags);
        Npc.SetFixedDrawPriority(ObjectDrawPriority.FromVisible(flags));
        Npc.SetScriptVisible(true);
        return Fountain; // Both fountain layers animate on the initialization visit.
    }
    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        Npc.AdvanceAnimationUpdates(1);
        if (Npc.Record.SubId == FountainSpray)
        {
            bool visible = (frame.Counter & 1) == 0;
            WriteByte(VisibleByte, visible ? Foreground : 0);
            Npc.SetScriptVisible(visible);
        }
        return true;
    }
    protected override void AdvanceNpc(RoomEntityFrame frame) { }
}
