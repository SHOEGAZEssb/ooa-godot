namespace Oracles;

internal sealed class SeasonsStaticDecoration : NativeNpcRoomEntity, IAlwaysUpdateDuringScreenTransitionRoomEntity
{
    internal const int Windmill = 0, FamilyHouse = 1, FountainBase = 7, FountainSpray = 8, Vase = 9;
    private const int VisibleByte = 0x5a, Foreground = 0x80;
    private readonly SeasonsGameplaySession _session;
    private bool Fountain => Npc.Record.SubId is FountainBase or FountainSpray;
    private bool AlwaysUpdate => Fountain || Npc.Record.SubId == Windmill;
    public override bool UpdatesDuringDialogue => AlwaysUpdate;
    public override bool UpdatesDuringRoomEntityFreeze => AlwaysUpdate;
    public void UpdateDuringScreenTransition(RoomEntityFrame frame)
    {
        if (AlwaysUpdate) UpdateFrame(frame, []);
    }

    internal SeasonsStaticDecoration(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data,
        NativeObjectInstruction source, OracleRoomData room)
        : base(data.Create(source, room, session.World.SpritePalettes), session.Memory, session.Link,
            index => data.Animation(source.Id, index), _ => string.Empty)
    {
        _session = session;
        // miscellaneous static objects load graphics in state zero; the vase
        // checks its room flag before interactionInitGraphics.
        InitializationGraphics = () => source.SubId == Vase &&
            !session.Save.HasRoomFlag(room.Group, room.Id, OracleSaveData.RoomFlag40) ? null :
                InteractionGraphicsHeaders.For(AssetRoot).Get(source.Id, source.SubId);
        Npc.SetBlocksLink(false);
    }
    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        const int enabled = 0x40, alwaysUpdate = 0x81, behindLink = 0x82, lowPriority = 0x83;
        if (Npc.Record.SubId == Vase)
        {
            if (!_session.Save.HasRoomFlag(_session.Rooms.ActiveGroup, _session.RoomId, OracleSaveData.RoomFlag40))
            {
                Delete();
                return false;
            }
            Npc.SetCollisionRadii(0, 0);
        }
        if (AlwaysUpdate) WriteByte(enabled, alwaysUpdate);
        if (Fountain)
        {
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
            Windmill or FountainSpray => Foreground,
            _ => lowPriority
        };
        WriteByte(VisibleByte, flags);
        Npc.SetFixedDrawPriority(ObjectDrawPriority.FromVisible(flags));
        Npc.SetScriptVisible(true);
        return Fountain; // Both fountain layers animate on the initialization visit.
    }
    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        // subid $09 returns immediately after its first visit, even with a live animation counter.
        if (Npc.Record.SubId == Vase) return true;
        // getThisRoomFlags already sees the destination while the outgoing blades still animate.
        const int slowFrame = 0x10, fastFrame = 2;
        if (Npc.Record.SubId == Windmill && Npc.CurrentAnimationCounter == slowFrame &&
            _session.Save.HasRoomFlag(_session.Rooms.ActiveGroup, _session.RoomId, OracleSaveData.RoomFlag40))
            Npc.SetAnimationCounter(fastFrame);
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
