namespace Oracles;

// INTERAC_BLAINO $72:$00, the bouncing talk-scene sprite.
internal sealed class SeasonsBlainoNpc : NativeNpcRoomEntity
{
    private readonly SeasonsGameplaySession _session;
    private int _z, _speedZ;
    internal SeasonsBlainoNpc(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data, NativeObjectInstruction source)
        : base(data.Create(source,session.Room,session.World.SpritePalettes),session.Memory,session.Link,
            index=>data.Animation(0x72,index),data.Text)
    {
        _session=session;
        InitializationGraphics = () => InteractionGraphicsHeaders.For(AssetRoot).Get(source.Id, source.SubId);
        InitializationGraphicsOnlyOnRoomArrival = false;
    }

    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        bool standing = _session.Memory.ReadWramByte(0xcced) == 1;
        WriteByte(0x78,standing ? 0 : 1);
        Npc.SetScriptVisible(true);
        Npc.SetBlocksLink(true);
        if (standing)
            SetAnimation(ObjectDirection.Right);
        else
        {
            WriteByte(0x77, ObjectDirection.Down);
            _speedZ = -0x80;
            // interactionInitGraphics selected the imported default pose before @animate.
            Npc.AdvanceAnimationUpdates(1);
        }
        return false;
    }

    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (ReadByte(0x44)==2) { Delete(); return true; }
        if (ReadByte(0x78)==0) return true;
        if ((frame.Counter & 7)==0)
        {
            int facing=((OracleObjectMovement.Shared.RelativeAngle(Npc.Position,frame.Player.Position)+4)>>3)&3;
            if (facing!=ReadByte(0x77)) { WriteByte(0x77,facing); SetAnimation(facing); }
        }
        _z+=_speedZ; _speedZ+=0x0e;
        if (_z>=0) { _z=0; _speedZ=-0x80; }
        Npc.SetScriptDrawOffset(new(0,_z>>8));
        Npc.AdvanceAnimationUpdates(1);
        return true;
    }
}
