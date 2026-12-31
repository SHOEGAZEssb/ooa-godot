
namespace Oracles;

internal sealed class DefeatedMoblinEvent : RoomCutsceneCommandHost, IRoomEntryEvent, IUpdatesDuringDialogueRoomEvent
{
    private readonly List<DefeatedMoblinScriptHost> _actors=[];
    private readonly RemoteMakuMoblinEvent _remote;
    private bool _active;
    private int _fadeUpdates=-1;
    internal DefeatedMoblinDatabase Database {get;}=new();
    public override RoomEventContext Context {get;}
    public bool HasState=>_active;
    public bool BlocksGameplay=>_active && _remote.Stage!=RemoteMakuEventStage.Tail;
    public bool MenusDisabled=>BlocksGameplay;
    public bool AllScreenTransitionsDisabled=>BlocksGameplay;
    internal IReadOnlyList<DefeatedMoblinScriptHost> Actors=>_actors;
    internal RemoteMakuMoblinEvent Remote=>_remote;
    internal DefeatedMoblinEvent(RoomEventContext context) {Context=context;_remote=new(context);}
    public bool Matches(int group,OracleRoomData room)=>group==0 && room.Id==9;
    internal static bool IsAdmitted(OracleSaveData save) =>
        save.HasGlobalFlag(AgesGlobalFlag.MoblinsKeepDestroyed) &&
        !save.HasRoomFlag(0, 9, OracleSaveData.RoomFlag40);
    internal IRoomEntity CreateActor(NpcRecord record)
    {
        if (record.Id == AgesInteractionId.RemoteMakuCutscene)
        {
            var source = new NativeObjectInstruction(0,0,2,false,0,record.Id,record.SubId,
                record.Y,record.X,0,record.Var03,0,0,"kingMoblinDefeated_goron1");
            return new RemoteMakuPlacedInteraction(Context, Context.Rooms.CurrentRoom, source, _remote.Record,
                () => IsAdmitted(Context.Rooms.SaveData),
                state =>
                {
                    var host = _actors.Single(a => a.Remote && a.Slot == state.Page - 0xd0 && !a.Initialized);
                    host.Initialized = true;
                    _remote.StartMessage(state);
                }, _remote.AdvancePlacedScript, () => _remote.NativeWaitCursor);
        }
        var actor = NpcCharacter.CreateFromRecord(record, AgesGameContent.AssetRoot);
        actor.DeferNativeGraphics();
        actor.SetBlocksLink(false);
        return new NativeEventScriptNpcRoomEntity(actor, Context.Entities.RuntimeState, Context.Player,
            () => InteractionGraphicsHeaders.For(actor.AssetRoot).Get(record.Id, record.SubId),
            InitializeActor, AdvanceActor) { InitializationGraphicsOnlyOnRoomArrival = false };
    }

    public void Start(OracleRoomData room)
    {
        var king=Context.RequireNpc(0,9,AgesInteractionId.KingMoblinDefeated,0,"INTERAC_KING_MOBLIN_DEFEATED");
        if (_actors.Any(a => ReferenceEquals(a.Actor, king))) return;
        Cancel();
        if(!IsAdmitted(Context.Rooms.SaveData))
        {king.SetActive(false);return;}
        _actors.Add(new(this,king,Context.Entities.InteractionSlot(king)));
        _active=true;
    }

    private bool InitializeActor(NativeEventScriptNpcRoomEntity entity)
    {
        var actor = entity.Npc;
        if (actor.Record.SubId == 0 && !IsAdmitted(Context.Rooms.SaveData))
        {
            entity.Delete(); return false;
        }
        if (actor.Record.SubId == 0 && Context.Transitions.IsTransitioning &&
            !Context.Transitions.TryHandOffStationaryArrivalFade())
        {
            // State zero belongs to the first admitted destination interaction pass.
            entity.WriteByte(0x44, 0); return false;
        }
        var host = _actors.SingleOrDefault(a => ReferenceEquals(a.Actor, actor));
        if (host is null)
        {
            if (actor.Record.SubId != 0) throw new InvalidOperationException("Defeated Moblin follower has no script owner.");
            host = new(this, actor, Context.Entities.InteractionSlot(actor));
            _actors.Add(host); _active = true;
        }
        actor.InitializeDeferredGraphics();
        actor.SetScriptVisible(true);
        if (host.Initialized) return true;
        Initialize(host);
        return false; // state 0 installs the script; state 1 runs it next visit.
    }

    private void AdvanceActor(NativeEventScriptNpcRoomEntity entity)
    {
        // The script interpreter gates newly opened text; the admitted
        // interaction still executes its native animation tail this visit.
        var host = _actors.Single(a => ReferenceEquals(a.Actor, entity.Npc));
        host.Runner.AdvanceFrame();
        if(!host.Ended) {host.Actor.AdvanceAnimationUpdates(1);return;}
        if(host.Record.SubId==0 && !Spawn(2,0,0x68,0)) return;
        host.Retire(); entity.Delete();
    }

    public void UpdateFrame()
    {
        if(!_active)return;
        _remote.UpdateFrame();
        UpdateFade();
        if(!_remote.HasState && _actors.All(a=>!GodotObject.IsInstanceValid(a.Actor)||!a.Actor.Active))
        {
            _active=false;EventResources.UnlockInput();
        }
    }
    private void Initialize(DefeatedMoblinScriptHost host)
    {
        var actor=host.Actor; int subid=actor.Record.SubId,index=actor.Record.Var03;
        host.Initialized=true;actor.SetAnimationRate(0);actor.SetFixedDrawPriority(ObjectDrawPriority.BehindLinkZIndex);
        host.Angle=ObjectAngle.Down;
        if(subid==0)
        {
            Context.Player.SetLocalRespawnPosition(Context.Player.Position);
            var facing=Context.Player.FacingVector;
            Context.Rooms.SaveData.SetDeathRespawnPoint(0,9,0,facing==Vector2I.Up?0:facing==Vector2I.Right?1:facing==Vector2I.Down?2:3,
                (int)Context.Player.Position.Y,(int)Context.Player.Position.X);
            // kingMoblinDefeated.s subid0State0 writes both masks and keeps Link in state $01.
            EventResources.ScriptInput.SetDisabledObjects(0x80);
            EventResources.ScriptInput.SetMenuDisabled(0x80);
            Spawn(1,0,0x68,0x38);Spawn(1,0,0x68,0x78);
            for(int address=0xcfd0;address<0xcfd4;address++)Context.Entities.RuntimeState.SetWramByte(address,0);
            EventResources.CaptureFullScreenFade(Context.Hud.ZIndex+1);_fadeUpdates=0;
        }
        if(subid==2)
        {
            var data=Database.Bytes("gorons"); int offset=index*4;
            actor.Position=new(data[offset+1],data[offset]);host.Angle=data[offset+2];
            actor.SetScriptAnimation(Database.Animation(data[offset+3]));
        }
        host.Runner.Start(Database.Commands,Database.Entry(subid,index));
        host.Runner.SetInitialMotionRegisters("Actor",Database.Bytes("speeds")[subid==2?1:0],host.Angle);
        if(subid==2 && index==0)for(int i=1;i<4;i++)Spawn(2,i,0,0);
    }
    private bool Spawn(int subid,int index,int y,int x)
    {
        if(!Context.Entities.InteractionSlotAvailable)return false;
        var actor=Context.Entities.Spawn<NpcCharacter>(new DefeatedMoblinActorSpawn(Database.Actor(subid,index,y,x)));
        _actors.Add(new(this,actor,Context.Entities.InteractionSlot(actor)));return true;
    }
    internal void SpawnRemote()
    {
        if(!Context.Entities.InteractionSlotAvailable)return;
        var actor=Context.Entities.Spawn<NpcCharacter>(new DefeatedMoblinActorSpawn(Database.Actor(0,0,0,0) with {Id=AgesInteractionId.RemoteMakuCutscene,Var03=6}));
        actor.SetScriptVisible(false);
        _actors.Add(new(this,actor,Context.Entities.InteractionSlot(actor),remote:true));
    }
    public void UpdateDuringDialogueFrame() {UpdateFade();_remote.UpdateDuringDialogueFrame();}
    private void UpdateFade()
    {
        if(_fadeUpdates<0)return;
        int step=Math.Min(32,(++_fadeUpdates+1)/2);
        Context.Fade.Color=new Color(1,1,1,1-step/32f);
        if(_fadeUpdates==65){_fadeUpdates=-1;EventResources.ReleaseFullScreenFade(restoreColor:false);}
    }
    public void Cancel()
    {
        foreach(var host in _actors)
        {
            if (!GodotObject.IsInstanceValid(host.Actor) || !host.Actor.Active) continue;
            host.Cancel();
            if (Context.Entities.InteractionSlots.Resolve(host.Slot) is NativeNpcRoomEntity entity &&
                ReferenceEquals(entity.Npc, host.Actor)) entity.Delete();
            else host.Actor.SetActive(false);
        }
        _actors.Clear();_remote.Cancel();EventResources.UnlockInput();EventResources.ReleaseFullScreenFade();
        _fadeUpdates=-1;_active=false;
    }
}
