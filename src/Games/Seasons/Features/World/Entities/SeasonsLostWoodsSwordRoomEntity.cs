namespace Oracles;

// lostWoodsSword.s: source interaction $59 chooses the actual sword from
// the saved sword level, then runs the imported native reward program.
internal sealed class SeasonsLostWoodsSwordRoomEntity : NativeNpcRoomEntity
{
    private readonly SeasonsGameplaySession _session;
    private readonly SeasonsTalkNpcDatabase _data;
    private readonly int _subId;
    private readonly OracleRoomData _room;
    private readonly NativeObjectInstruction _source;
    internal SeasonsLostWoodsSwordRoomEntity(SeasonsGameplaySession session,
        SeasonsTalkNpcDatabase data, NativeObjectInstruction source, OracleRoomData room)
        : base(data.Create(source with { SubId=NativeVariant(session) },room,session.World.SpritePalettes),
            session.Memory,session.Link,index=>data.Animation(0x59,index),data.Text)
    {
        _session=session;_data=data;_room=room;_source=source;_subId=NativeVariant(session);
        InitializationGraphics=()=>Eligible?InteractionGraphicsHeaders.For(AssetRoot).Get(0x59,_subId):null;
    }

    private static int NativeVariant(SeasonsGameplaySession session)=>Math.Clamp(session.Inventory.SwordLevel-1,0,1);
    private bool Eligible=>!_session.Save.HasRoomFlag(_room.Group,_room.Id,OracleSaveData.RoomFlag40)&&
        _session.Inventory.SwordLevel<3;

    public override void BindNativeInteractionSlot(int slot)
    {
        base.BindNativeInteractionSlot(slot);
        WriteByte(0x42,0); // placed source subid before state0 chooses upgraded sword
    }
    protected override bool InitializeNpc(RoomEntityFrame frame,ICollection<RoomEntitySpawn> spawns)
    {
        if(!Eligible){Delete();return false;}
        WriteByte(0x42,_subId);
        WriteByte(0x44,1);
        Npc.SetFixedDrawPriority(ObjectDrawPriority.FromVisible(0x80));
        Npc.SetScriptVisible(true);
        Script=new SeasonsTalkNpcScriptHost(this,_session,_data,_data.Program("lostWoodsSwordScript"));
        _session.Sound.PlaySound(SoundId.SndSolvePuzzle);
        _session.Entities.TryAllocateInteraction(()=>new SeasonsTempleSparkleRoomEntity(_session,_data,
            _source.FreshInteraction(InteractionId.Sparkle,4,(int)Npc.Position.Y,(int)Npc.Position.X),_room));
        return false;
    }
    protected override void AdvanceNpc(RoomEntityFrame frame) { } // no ordinary NPC walking/animation
}
