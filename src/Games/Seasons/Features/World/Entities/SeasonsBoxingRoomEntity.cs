namespace Oracles;

// blainoScript.s runs independently of the visible $72 interaction and the two enemy slots.
internal sealed class SeasonsBoxingRoomEntity : NativeNpcRoomEntity, ISeasonsPaletteUpdate
{
    private readonly SeasonsGameplaySession _session;
    private readonly SeasonsTalkNpcDatabase _data;
    private NativeNpcRoomEntity? _standIn;
    private SeasonsBlainoEnemy? _fighter;
    public override bool UpdatesDuringDialogue => NativeInitializationPending || (ReadByte(0x40) & 0x80) != 0;
    public override bool UpdatesDuringRoomEntityFreeze => UpdatesDuringDialogue;

    internal SeasonsBoxingRoomEntity(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data, NativeObjectInstruction source, OracleRoomData room)
        : base(data.CreateUninitializedActor(source,room,session.World.SpritePalettes), session.Memory, session.Link,
            index => data.Animation(0x72,index), data.Text)
    { _session = session; _data = data; Npc.SetScriptVisible(false); Npc.SetBlocksLink(false); }

    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        const int boxingPage = 0x23;
        WriteByte(0x40,0x81);
        SetHighTextIndex(boxingPage);
        Script = new SeasonsBoxingScriptHost(this,_session,_data);
        return true;
    }

    protected override void AdvanceNpc(RoomEntityFrame frame) { }

    private bool _fading;
    internal void Fade(bool fadeOut) { _session.Transitions.BeginNativeWhiteFade(fadeOut); _fading=true; }
    void ISeasonsPaletteUpdate.AdvancePaletteBeforeObjects()
    {
        if (!_fading) return;
        if (_session.Transitions.NativePaletteFadeActive) _session.Transitions.AdvanceNativeWhiteFade();
        else _fading=false;
    }
    public override void ReleaseNativeInteractionSlot()
    {
        if (_fading) _session.Transitions.CancelNativeWhiteFade(clearPresentation:true);
        base.ReleaseNativeInteractionSlot();
    }

    internal void SpawnStandIn(int x)
    {
        var source = new NativeObjectInstruction(0,0,2,false,0,0x72,0,0x40,x,0,0,0,0,"scriptHelper.s:spawnBlainoAtPosition");
        _standIn = _session.Entities.TryAllocateInteraction(() => new SeasonsBlainoNpc(_session,_data,source)) as NativeNpcRoomEntity;
        if (_standIn != null) WriteByte(0x79, 0xd0 + _session.Entities.InteractionSlots.RequireIndex(_standIn));
    }

    internal void StartFighter()
    {
        _standIn?.WriteByte(0x44,2);
        _fighter = _session.Entities.TryAllocateEnemy(slot => new SeasonsBlainoEnemy(_session,_data)) as SeasonsBlainoEnemy;
        if (_fighter != null) { WriteByte(0x56,0x80); WriteByte(0x57,0xd0 + _fighter.Slot); }
    }

    internal void EndFighter()
    {
        _fighter?.Glove?.Delete();
        _fighter?.Delete();
        SpawnStandIn(0x40);
        if (_standIn != null) Npc.SetStatePosition(_standIn.Npc.Position);
    }

    internal void EnterMatch()
    {
        WriteByte(0x40,1);
        WriteByte(0x44,2);
        _session.Memory.SetWramByte(0xcced,2);
        _session.Memory.SetWramByte(0xccec,0);
        _session.Memory.SetField("wInBoxingMatch",1);
    }

    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (ReadByte(0x44) != 2) return false;
        int result = _session.Memory.ReadField("wLinkPlayingInstrument") != 0 || _session.Inventory.EquippedA != 0 ||
            _session.Inventory.EquippedB != 0 ? 3 : !Inside(_fighter?.Position ?? Vector2.Zero) ? 1 :
            !Inside(frame.Player.Position) ? 2 : 0;
        _session.Memory.SetWramByte(0xccec,(byte)result);
        if (result == 0) return true;
        _session.Sound.RestartNativeSound();
        WriteByte(0x40,0x81);
        WriteByte(0x44,3);
        _session.Memory.SetWramByte(0xcced,3);
        _session.Memory.SetField("wLinkPlayingInstrument",0);
        _session.Memory.SetField("wInBoxingMatch",0);
        frame.Player.ResetEnemyInvincibility();
        ((SeasonsBoxingScriptHost)Script!).BeginFightResult();
        return false;
    }

    private static bool Inside(Vector2 p) => (int)p.Y is >= 0x16 and < 0x62 && (int)p.X is >= 0x22 and < 0x7e;
}
