
namespace Oracles;

// INTERAC_EXCLAMATION_MARK $9f; state zero initializes without consuming counter1.
internal sealed class ExclamationMarkRoomEntity(NpcCharacter actor,int frames)
    : NpcCharacterRoomEntityAdapter(actor,actor.SetTransitionDrawOffset), IFixedRoomEntity,
    IRoomEntityLifetime, IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze,
    IAlwaysUpdateDuringScreenTransitionRoomEntity, INativeObjectGraphicsInitialization
{
    private bool _initialized;
    bool INativeObjectGraphicsInitialization.GraphicsOnlyOnRoomArrival => false;
    byte? INativeObjectGraphicsInitialization.PendingGraphicsHeader => !_initialized && !Finished
        ? InteractionGraphicsHeaders.For(Entity.AssetRoot).Get(InteractionId.ExclamationMark, 0) : null;
    private int _counter=frames;
    internal int Counter => _counter;
    internal bool Initialized => _initialized;
    public bool Finished { get; private set; }
    public bool UpdatesDuringDialogue => true;
    public bool UpdatesDuringRoomEntityFreeze => true;
    public void UpdateFrame(RoomEntityFrame frame,ICollection<RoomEntitySpawn> spawns) => Advance();
    public void UpdateDuringScreenTransition(RoomEntityFrame frame) => Advance();
    public override ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if(!_initialized)Advance();
        return Finished || !Entity.Visible ? ScreenTransitionPresentation.Hidden : ScreenTransitionPresentation.Visible;
    }
    internal void Cancel()
    {
        if (Finished) return;
        Finished = true;
        // interactionDelete releases the page on this actual handler visit.
        // Deactivate instead of mutating the manager's entity collection
        // while a parent room actor is being retired during room cleanup.
        if (GodotObject.IsInstanceValid(Entity) && !Entity.IsRetired)
            Entity.SetActive(false);
    }
    private void Advance()
    {
        if(Finished)return;
        if(!_initialized) {_initialized=true;
            Entity.SetFixedDrawPriority(ObjectDrawPriority.FixedHighPriorityZIndex); // $9f state 0: objectSetVisible80
            return;}
        if(_counter!=255)
        {
            _counter=unchecked((byte)(_counter-1));
            if(_counter==0) {Cancel(); return;}
        }
        Entity.AdvanceAnimationUpdates(1);
    }
}

internal sealed record ExclamationMarkSpawn(Godot.Vector2 Position, bool InitializeThisFrame = false, int Duration = 30, NpcRecord? Record = null, bool PlaySound = true)
    : RoomEntitySpawn(InitializeThisFrame);
