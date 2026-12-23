namespace Oracles;

// object_code/seasons/interactions/guruguru.s: interactionCode58.
internal sealed class SeasonsGuruGuruRoomEntity : NativeNpcRoomEntity
{
    private const int Angle = 0x49, TurnTimer = 0x77, Talking = 0x78, Animate = 0x79,
        Facing = 0x7a, Idle = 0x7b, TurnUpdates = 0x78;
    private readonly SeasonsGameplaySession _session;
    private readonly SeasonsTalkNpcDatabase _data;

    internal SeasonsGuruGuruRoomEntity(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data,
        NativeObjectInstruction source, OracleRoomData room)
        : base(data.Create(source, room, session.World.SpritePalettes), session.Memory, session.Link,
            index => data.Animation(source.Id, index), data.Text)
    {
        _session = session;
        _data = data;
        // guruguru.s loads the placed interaction graphics before setting state $01.
        InitializationGraphics = () => InteractionGraphicsHeaders.For(AssetRoot).Get(source.Id, source.SubId);
    }

    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        const int var3c = 0x7c, speed = 0x50, initialSpeed = 0x0f, textPage = 0x73, tradePage = 0x0b;
        WriteByte(var3c, 1);
        WriteByte(TurnTimer, TurnUpdates);
        WriteByte(Idle, 1);
        WriteByte(Animate, 1);
        WriteByte(speed, initialSpeed);
        Face(left: true);
        WriteByte(textPage, tradePage);
        Script = new SeasonsTalkNpcScriptHost(this, _session, _data, _data.Program(Npc.Record.Id, Npc.Record.SubId, 0));
        Npc.SetScriptVisible(true);
        Npc.AnimateAsNpcOneUpdate(frame.Player);
        return false; // The first interactionRunScript is on the next visit.
    }

    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        Script!.AdvanceObjectUpdate(frame.Player);
        bool idle = ReadByte(Idle) != 0;
        if (ReadByte(Talking) == 0)
        {
            if (!idle)
            {
                WriteByte(Talking, 1);
                WriteByte(Animate, 0);
                Face((int)frame.Player.Position.X < (int)Npc.Position.X);
            }
            else
            {
                WriteByte(TurnTimer, ReadByte(TurnTimer) - 1);
                if (ReadByte(TurnTimer) == 0)
                {
                    WriteByte(TurnTimer, TurnUpdates);
                    Face(ReadByte(Angle) == ObjectAngle.Right);
                }
            }
        }
        else if (idle)
        {
            WriteByte(Talking, 0);
            WriteByte(Animate, 1);
            WriteByte(TurnTimer, TurnUpdates);
        }

        // The script restarts animation during the Phonograph handoff, before returning to idle.
        if (ReadByte(Animate) != 0) Npc.AdvanceAnimationUpdates(1);
        Npc.PushPlayerAwayAndUpdateDrawPriority(frame.Player);
        return true;
    }

    private void Face(bool left)
    {
        WriteByte(Angle, left ? ObjectAngle.Left : ObjectAngle.Right);
        WriteByte(Facing, left ? ObjectDirection.Left : ObjectDirection.Right);
        SetAnimation(ReadByte(Facing));
    }
}
