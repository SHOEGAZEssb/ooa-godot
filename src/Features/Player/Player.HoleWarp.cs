
namespace Oracles;

public partial class Player
{
    // constants/common/linkStates.s: LINK_STATE_WARPING
    internal const byte WarpingState = 0x0a;
    private bool _holeWarpActive;

    // bank1.initiateWarp publishes the same source request for tile and edge
    // warps. Special transitions may own the mask for cancellation.
    internal void RequestNativeWarp(byte transition, NativeScriptInputControl? control = null)
    {
        var memory = _inventory.RuntimeState;
        memory.SetField("wScrollMode", 0);
        if (control is null) memory.SetField("wDisabledObjects", 0x1e);
        else control.SetDisabledObjects(0x1e);
        memory.SetField("wLinkForceState", WarpingState);
        memory.SetField("wWarpTransition", transition);
    }

    internal void RequestHoleWarp(byte transition)
    {
        _holeWarpActive=true;
        RequestNativeWarp(transition);
    }

    internal void CancelHoleWarp()
    {
        if(!_holeWarpActive)return;
        _holeWarpActive=false;
        if(_inventory.RuntimeState.ReadField("wLinkForceState")==WarpingState)
            _inventory.RuntimeState.SetField("wLinkForceState",0);
        SetScriptedLinkAnimationMode(null);
    }

    private bool AdvanceHoleWarp()
    {
        if(!_holeWarpActive)return false;
        var memory=_inventory.RuntimeState;
        if(memory.ReadField("wLinkForceState")==WarpingState)
        {
            if(_world.NativePaletteChanging || memory.ReadField("wPaletteThread_mode")!=0 ||
                (memory.ReadField("wScrollMode")&0x0e)!=0)return true;
            memory.SetField("wLinkForceState",0);
            NativeLinkSubstate=0;
        }
        // checkLinkForceState dispatches state$0a immediately on consumption.
        if(NativeLinkSubstate==0)
        {
            BeginRoomWarpTransition();NativeLinkSubstate=1;
            int y=unchecked((byte)((int)_precisePosition.Y+8));
            SetScriptedPosition(new(((int)_precisePosition.X&0xf0)+8,(y&0xf0)+8));
            ClearNativeItemParents();SetScriptedLinkAnimationMode(0x0d);
            _world.PlaySound(SoundId.SndLinkFall);
        }
        else if(memory.ReadWramByte(0xd021)==0xff)
            memory.SetField("wWarpTransition2",3);
        else
            AdvanceNativeLinkAnimation();
        return true;
    }
}
