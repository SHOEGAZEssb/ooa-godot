namespace Oracles;

// ingo.s switches between the trade conversation and guarding the collection.
internal sealed class SeasonsIngoRoomEntity : NativeNpcRoomEntity, IAlwaysUpdateDuringScreenTransitionRoomEntity
{
    private const int State = 0x44, Substate = 0x45, Trading = 1, Guarding = 2, Running = 0x7e;
    private readonly SeasonsGameplaySession _session;
    private readonly SeasonsTalkNpcDatabase _data;
    public override bool UpdatesDuringDialogue => true;
    public override bool UpdatesDuringRoomEntityFreeze => true;
    public void UpdateDuringScreenTransition(RoomEntityFrame frame) => UpdateFrame(frame, []);

    internal SeasonsIngoRoomEntity(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data,
        NativeObjectInstruction source, OracleRoomData room)
        : base(data.Create(source, room, session.World.SpritePalettes), session.Memory, session.Link,
            index => data.Animation(source.Id, index), data.Text)
    {
        _session = session;
        _data = data;
    }

    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        const int enabled = 0x40, alwaysUpdate = 0x81;
        WriteByte(enabled, alwaysUpdate);
        // initcollisions runs on the next visit, after the first push check.
        Npc.SetCollisionRadii(0, 0);
        Npc.SetScriptVisible(true);
        Script = new IngoScript(this, _session, _data);
        BeginTrading(frame.Player);
        return false;
    }

    private void BeginTrading(Player player)
    {
        const int textPage = 0x73, tradePage = 0x0b;
        WriteByte(State, Trading);
        WriteByte(textPage, tradePage);
        SetAnimation(ObjectDirection.Down);
        Npc.PushPlayerAwayAndUpdateDrawPriority(player);
    }

    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        const int shelfY = 0x20, stopY = 0x22, slowFrame = 0x0d;
        var host = (IngoScript)Script!;
        if (ReadByte(State) == Trading)
        {
            if (frame.Player.Position.Y < shelfY)
            {
                frame.Player.SetScriptedCoordinateHigh(horizontal: false, stopY);
                // the clamp precedes the airborne check. Switching scripts skips this visit's tail.
                if (!frame.Player.NativeInAirForInteraction)
                {
                    host.Guard();
                    WriteByte(State, Guarding);
                    WriteByte(Substate, 0);
                    return true;
                }
            }
            host.AdvanceObjectUpdate(frame.Player);
            Npc.FaceLinkAndAnimateOneUpdate(frame.Player);
            return true;
        }

        host.AdvanceObjectUpdate(frame.Player);
        if (!host.HasState)
        {
            host.ResumeTrading();
            BeginTrading(frame.Player);
            return true;
        }
        Npc.AdvanceAnimationUpdates(1);
        if (ReadByte(Running) != 0 && Npc.CurrentAnimationCounter == slowFrame)
            Npc.SetAnimationCounter(1);
        Npc.PushPlayerAwayAndUpdateDrawPriority(frame.Player);
        return true;
    }

    private sealed class IngoScript(SeasonsIngoRoomEntity actor, SeasonsGameplaySession session,
        SeasonsTalkNpcDatabase data) : SeasonsTalkNpcScriptHost(actor, session, data,
            data.Program(SeasonsInteractionId.Ingo, 0, TradeScript))
    {
        private const int TradeScript = 0, GuardScript = 1;
        internal void Guard()
        {
            const int disableLink = 0x80;
            InputControl.SetDisabledObjects(disableLink);
            InputControl.SetMenuDisabled(1);
            ReplaceObjectScript(NpcData.Program(SeasonsInteractionId.Ingo, 0, GuardScript));
        }

        internal void ResumeTrading() => ReplaceObjectScript(Commands);
        // scriptend returns carry to state 2, which restarts the trade script in the same slot.
        public override void ScriptEnded() { }

        public override void RunNativeHandler(string handler)
        {
            const int speed = 0x50, jumpSpeedZ = -0x200, gravity = 0x30, landed = 0x7d;
            switch (handler)
            {
                case "asm15 scriptHelp.ingo_animatePlaySound":
                    Owner.WriteByte(speed, ObjectSpeed.Speed100);
                    Owner.SetSpeedZ(jumpSpeedZ);
                    PlaySound(SoundId.SndJump);
                    return;
                case "asm15 scriptHelp.ingo_jump":
                    if (((SeasonsIngoRoomEntity)Owner).AdvanceScriptedJump(gravity)) Owner.WriteByte(landed, 1);
                    return;
                default:
                    base.RunNativeHandler(handler);
                    return;
            }
        }
    }
}
