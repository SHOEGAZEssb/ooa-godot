
namespace Oracles;

internal sealed class PalacePossessionEvent(RoomEventContext context, System.Action beginMakuWarp) : IRoomEvent
{
    private readonly RoomEventResources _resources = new(context,new object());
    private bool _warpRequested;
    public bool HasState { get; private set; }
    public bool BlocksGameplay => false;
    internal bool PaletteActive => context.Transitions.NativePaletteFadeActive;
    internal void Fade(bool fadeOut,int delay)
    {
        HasState=true; _resources.CaptureFullScreenFade();
        context.Transitions.BeginNativeWhiteFade(fadeOut,delay);
    }
    internal void CompleteFight(PalacePossessionDatabase data)
    {
        context.Entities.Clear();
        context.Player.ClearNativeItemParents();
        context.Player.WarpTo(Vector2.Zero,recordSafe:false);
        HasState=true;
        context.Transitions.ResetCamera();
        context.Entities.AddEntity(new PalacePossessionRoomEntity(context.Entities,data,0x6e,0,Vector2.Zero));
    }
    internal void RequestWarp() { HasState=true; _warpRequested=true; }
    internal void ReleaseForNativeContinuation(bool restoreColor=true){HasState=false;_warpRequested=false;_resources.ReleaseFullScreenFade(restoreColor);}
    internal void AdvanceBeforeObjects()
    {
        if (!HasState) return;
        if (_warpRequested)
        {
            _warpRequested=false;
            // CUTSCENE_NAYRU_WARP_TO_MAKU_TREE takes ownership on the update
            // after INTERAC $6e:$00 writes its trigger.
            HasState=false;_resources.ReleaseFullScreenFade();beginMakuWarp();
            return;
        }
        context.Transitions.AdvanceNativeWhiteFade();
    }
    public void UpdateFrame() { }
    public void Cancel()
    {
        if (!HasState) return;
        HasState=false; _warpRequested=false;
        context.Transitions.CancelNativeWhiteFade(); _resources.ReleaseFullScreenFade();
        context.Entities.RuntimeState.SetWramByte(AgesWramAddress.wDisabledObjects,0);
        context.Entities.RuntimeState.SetWramByte(AgesWramAddress.wMenuDisabled,0);
    }
}
