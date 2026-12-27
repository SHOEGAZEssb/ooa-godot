
namespace Oracles;

// each host retains one original interaction slot. The shared bytes live in
// OracleRuntimeState; room cancellation must not clear the WRAM union.
internal sealed class GoronCaveEvent(RoomEventContext context) : IRoomEvent, IRoomEntryEvent,
    IUpdatesDuringDialogueRoomEvent
{
    internal RoomEventContext Context => context;
    internal GoronCaveDatabase Database => Source;
    private static readonly GoronCaveDatabase Source = new();
    internal System.Func<int,System.Action<bool>,bool>? OpenSecretMenu { get; set; }
    private readonly List<GoronCaveScriptHost> _actors = new();
    private readonly List<GoronExplosion> _explosions = new();
    private NpcCharacter? _bombFlower, _exclamation;
    private int _exclamationSlot;
    private bool _exclamationFresh;
    private int _exclamationCounter;
    private int _fadeDirection, _fadeCounter, _fadeDelay, _fadeOffset;
    private RoomEventResources? _resources;
    private OracleRoomData? _ownedRoom;
    internal bool PaletteBusy => _fadeDirection != 0;
    internal bool MovingLink => context.Player.AgesLinkCutscenePathActive(this);
    internal IReadOnlyList<GoronCaveScriptHost> Actors => _actors;
    internal int DanceJumpZ => _actors.FirstOrDefault(a=>a.Actor.Record is {Id:AgesInteractionId.Goron,SubId:2}&&a.Actor.Active)?.JumpZ??0;
    public bool HasState => _actors.Count != 0;
    public bool BlocksGameplay => _actors.Any(actor => actor.InputLocked);
    public bool MenusDisabled => BlocksGameplay||_actors.Any(actor=>actor.MenusDisabled);
    public bool ScreenTransitionsDisabled => BlocksGameplay;
    public bool Matches(int group, OracleRoomData room) => context.Entities.Entities<NpcCharacter>().Any(n =>
        n.Record.Implementation == NpcImplementationClassification.EventOwned && (n.Record.Id is AgesInteractionId.Goron or AgesInteractionId.GoronElder||n.Record is {Id:AgesInteractionId.ShootingGallery,SubId:1} or {Id:AgesInteractionId.Troy,SubId:0}));
    public void Start(OracleRoomData room)
    {
        _ownedRoom=room;
        _resources = new(context, this);
        foreach (var actor in context.Entities.Entities<NpcCharacter>().Where(n =>
            n.Record.Implementation == NpcImplementationClassification.EventOwned && (n.Record.Id is AgesInteractionId.Goron or AgesInteractionId.GoronElder||n.Record is {Id:AgesInteractionId.ShootingGallery,SubId:1} or {Id:AgesInteractionId.Troy,SubId:0})).ToArray())
        {
            var host = new GoronCaveScriptHost(this, actor);
            _actors.Add(host);
        }
    }
    public void UpdateFrame()
    {
        UpdatePresentation();
        UpdateSlots(false);
    }
    public void UpdateDuringDialogueFrame() => UpdateSlots(true);
    private void UpdateSlots(bool dialogue)
    {
        // Script actors and falling rocks are visited by the native interaction
        // scheduler. Only the remaining presentation effects need this tail.
        if (dialogue) return;
        for (int slot=2;slot<16;slot++)
        {
            if (_exclamation is not null && _exclamationSlot==slot)
                RoomEventResources.UpdateExclamation(ref _exclamation,ref _exclamationFresh,ref _exclamationCounter);
            var explosion=_explosions.FirstOrDefault(e=>e.Slot==slot&&e.Actor.Active);
            explosion?.Update(context.Sound);
        }
        _explosions.RemoveAll(effect=>!effect.Actor.Active);
    }
    public bool TryInteractNpc(NpcCharacter npc) =>
        _actors.Any(actor => actor.TryInteract(npc));
    internal void EnableActorInput()
    {
        // scripting.s enableinput/enableallobjects clear shared wDisabledObjects.
        // Target carts B@selectedYes retains its lock while A starts the retry;
        // A must release the lock held by B as well as one it acquired itself.
        // Owner-checked release keeps unrelated successor control intact.
        foreach (var actor in _actors) actor.ReleaseSharedInput();
    }
    public void ReleaseOutgoingActors(int group, OracleRoomData room)
    {
        // setObjectsEnabledTo2 retains initialized outgoing interactions for
        // drawing until clearObjectsWithEnabled2 at scroll completion.
        if (HasState && context.Entities.ScreenTransitionActive)
            Cancel(deactivateActors: false);
    }
    public void Cancel() => Cancel(deactivateActors: true);
    private void Cancel(bool deactivateActors)
    {
        if (deactivateActors && HasState && ReferenceEquals(context.Rooms.CurrentRoom,_ownedRoom))
            foreach (var rock in context.Entities.EntityAdapters<FallingRockRoomEntity>().ToArray())
                context.Entities.RetireEntity(rock);
        foreach (var actor in _actors) actor.Cancel(deactivateActors);
        _actors.Clear();
        foreach (var effect in _explosions) if (deactivateActors && GodotObject.IsInstanceValid(effect.Actor)) effect.Actor.SetActive(false);
        _explosions.Clear();
        if (deactivateActors && _bombFlower is not null && GodotObject.IsInstanceValid(_bombFlower)) _bombFlower.SetActive(false);
        _bombFlower = null;
        if (deactivateActors)
            RoomEventResources.RetireExclamation(ref _exclamation, ref _exclamationFresh, ref _exclamationCounter);
        else
        {
            _exclamation = null;
            _exclamationFresh = false;
            _exclamationCounter = 0;
        }
        _resources?.ReleaseFullScreenFade();
        context.Player.CancelAgesLinkCutscenePath(this);
        context.Player.EndCutsceneControl(this);
        _fadeDirection=0; _ownedRoom=null;
    }
    internal void SpawnElder()
    {
        if (!context.Entities.InteractionSlotAvailable) return;
        NpcCharacter actor = context.Entities.Spawn<NpcCharacter>(new GoronCaveNpcSpawn(
            Database.Actor(0x8b, 0, 0x38, 0x50)));
        var host = new GoronCaveScriptHost(this, actor);
        _actors.Add(host);
    }
    internal void SpawnTunnelGoron()
    {
        if(!context.Entities.InteractionSlotAvailable) return;
        _resources=new(context,this);
        var record=Database.Actor(0x66,3,0xa8,0x58) with {Group=context.Rooms.ActiveGroup,Room=context.Rooms.CurrentRoom.Id};
        var actor=context.Entities.Spawn<NpcCharacter>(new GoronCaveNpcSpawn(record));
        var host=new GoronCaveScriptHost(this,actor); _actors.Add(host); host.Initialize();
    }
    internal void SpawnDancers(bool subrosians)
    {
        int[] objects=Database.Bytes(subrosians?"dancers-subrosian":"dancers-goron");
        for(int i=0;i<7;i++)
        {
            if(!context.Entities.InteractionSlotAvailable) return;
            var record=Database.Actor(objects[i*5],objects[i*5+1],objects[i*5+3],objects[i*5+2]) with
            {Group=context.Rooms.ActiveGroup,Room=context.Rooms.CurrentRoom.Id,Var03=objects[i*5+4]};
            var actor=context.Entities.Spawn<NpcCharacter>(new GoronCaveNpcSpawn(record));
            _actors.Add(new(this,actor));
        }
    }
    internal bool SpawnDanceJump()
    {
        if(!context.Entities.InteractionSlotAvailable) return false;
        var record=Database.Actor(0x66,2,(int)context.Player.Position.X,(int)context.Player.Position.Y);
        var actor=context.Entities.Spawn<NpcCharacter>(new GoronCaveNpcSpawn(record,false));
        _actors.Add(new(this,actor)); return true;
    }
    internal void BeginMoveLink() => context.Player.RequestAgesLinkCutscenePath(this, 1);
    internal void BeginFade(bool toWhite, int delay)
    {
        _resources!.CaptureFullScreenFade();
        _fadeDirection=toWhite ? 1 : -1; _fadeOffset=toWhite ? 0 : 32;
        _fadeDelay=delay; _fadeCounter=1;
    }
    private void UpdatePresentation()
    {
        if (_fadeDirection != 0 && --_fadeCounter == 0)
        {
            _fadeCounter=_fadeDelay; _fadeOffset+=_fadeDirection;
            if (_fadeOffset is >=32 or <0) _fadeDirection=0;
            context.Fade.Color=new Color(1,1,1,System.Math.Clamp(_fadeOffset,0,31)/31f);
        }
    }
    internal void ClearBarrier()
    {
        int[] tiles=Database.Bytes("barrier");
        for (int y=3;y<=5;y++) for (int x=1;x<=5;x++)
            context.Rooms.CurrentRoom.SetPositionTileAndCollision(new Vector2(x*16+8,y*16+8),
                (byte)tiles[(y-3)*5+x-1], null, context.AnimationTick());
    }
    internal void CreateExclamation(Vector2 position, int frames)
    {
        if (!context.Entities.InteractionSlotAvailable) return;
        _exclamation=SpawnEffect(Database.Effect(0x9f,0), position+new Vector2(0,-13));
        _exclamationSlot=context.Entities.InteractionSlot(_exclamation);
        _exclamationFresh=true; _exclamationCounter=frames;
    }
    internal void CreateBombFlower()
    {
        if (!context.Entities.InteractionSlotAvailable) return;
        var item=context.Treasures.GetObject("TREASURE_OBJECT_BOMB_FLOWER_01");
        var visual=context.Treasures.GetObjectVisual(item.Graphic);
        var record=new NpcRecord(5,0xc3,InteractionId.Treasure,0x49,0x60,0x38,1,0,visual.Sprite,visual.TileBase,
            visual.Palette,visual.DefaultAnimation,false,visual.Animation,visual.Animation,
            visual.Animation,visual.Animation,"",NpcImplementationClassification.EventOwned);
        _bombFlower=SpawnEffect(record,new Vector2(0x38,0x60));
        // treasure.s state0: BOMB_FLOWER_01 uses spawn-mode $00/visiblec2.
        _bombFlower.SetFixedDrawPriority(ObjectDrawPriority.BehindLinkZIndex);
    }
    internal void DeleteBombFlower() { _bombFlower?.SetActive(false); _bombFlower=null; }
    internal void DisplayPrize(string name,Vector2 position,int z)
    {
        if(!context.Entities.InteractionSlotAvailable) return;
        var item=context.Treasures.GetObject(name);
        var visual=context.Treasures.GetObjectVisual(item.Graphic);
        var record=new NpcRecord(context.Rooms.ActiveGroup,context.Rooms.CurrentRoom.Id,InteractionId.Treasure,0,0,0,0,0,
            visual.Sprite,visual.TileBase,visual.Palette,visual.DefaultAnimation,false,
            visual.Animation,visual.Animation,visual.Animation,visual.Animation,"",NpcImplementationClassification.EventOwned);
        _bombFlower=SpawnEffect(record,position); _bombFlower.SetScriptDrawOffset(new(0,z));
        // treasure.s state0 publishes spawn-mode $00 with objectSetVisiblec2.
        // Graphics setup alone leaves a newly allocated renderer slot hidden.
        _bombFlower.SetFixedDrawPriority(ObjectDrawPriority.BehindLinkZIndex);
    }
    internal void CreateExplosion(int index)
    {
        if (!context.Entities.InteractionSlotAvailable) return;
        int[] positions=Database.Bytes("explosion-positions");
        var visual=Database.Effect(0x56,0);
        var actor=SpawnEffect(visual,new Vector2(positions[index*2+1],positions[index*2]));
        actor.SetFixedDrawPriority(ObjectDrawPriority.InFrontOfLinkZIndex);
        _explosions.Add(new(actor,context.Entities.InteractionSlot(actor)));
    }
    private NpcCharacter SpawnEffect(NpcRecord record, Vector2 position)
    {
        var actor=context.Entities.Spawn<NpcCharacter>(new GoronCaveNpcSpawn(
            record with { X=(int)position.X,Y=(int)position.Y },false));
        actor.SetAnimationRate(0); return actor;
    }
    internal void CreateDebris(Vector2 position, bool punching)
    {
        if (!punching) context.Sound.PlaySound(SoundId.SndBreakRock);
        int pattern=context.Entities.NextRandomValue() & (punching ? 1 : 3);
        for (int i=0;i<4;i++)
            if (!context.Entities.TryCreateFallingRock(2, punching ? 1 : 0, position.Floor(), pattern, i)) break;
        if (punching) context.Sound.PlaySound(SoundId.SndBreakRock);
    }
    internal void StartFallingRocks() => context.Entities.TryCreateFallingRock(0,0,Vector2.Zero);
}
