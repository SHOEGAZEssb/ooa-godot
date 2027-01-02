
namespace Oracles;

public partial class Player
{
    internal const byte BackgroundScrollState = 0x0e;
    internal bool BackgroundScrollActive { get; private set; }
    internal int? NativeBackgroundScrollRoom => BackgroundScrollActive && NativeLinkSubstate is 1 or 2
        ? _inventory.RuntimeState.ReadWramByte(0xd037) : null;

    // link.s:linkState0e records the room before the camera leaves Link behind.
    private void AdvanceBackgroundScroll()
    {
        const int var37 = 0xd037;
        int room = _world.ActiveRoomId;
        if (NativeLinkSubstate == 0)
        {
            NativeLinkSubstate = 1;
            _inventory.RuntimeState.SetWramByte(var37, (byte)room);
        }
        bool inside = OracleObjectMath.IsInsideOriginalScreenBoundary(_world.WorldToGameplayScreen(Position));
        if (NativeLinkSubstate == 1 && !inside)
        {
            NativeLinkSubstate = 2;
            Hide();
        }
        else if (NativeLinkSubstate == 2 && inside && room == _inventory.RuntimeState.ReadWramByte(var37))
        {
            NativeLinkSubstate = 1;
            Show();
        }
    }

    internal void CancelBackgroundScroll()
    {
        if (_inventory.RuntimeState.ReadField("wLinkForceState") == BackgroundScrollState)
            _inventory.RuntimeState.SetField("wLinkForceState", 0);
        if (!BackgroundScrollActive) return;
        BackgroundScrollActive = false;
        if (NativeLinkSubstate == 2) Show();
        NativeLinkSubstate = 0;
    }

    internal void RequestNativeScriptFacing(object owner,int direction)
    {
        Face(direction switch {0=>Vector2I.Up,1=>Vector2I.Right,2=>Vector2I.Down,3=>Vector2I.Left,
            _=>throw new System.NotSupportedException($"forceLinkDirection ${direction:x2}.")});
        RequestNativeState08Control(owner);
    }
    internal void RequestNativeState08Control(object owner, byte parameter = 0)
    {
        // setLinkForceStateToState08_withParam queues control for Link's next dispatch.
        // The spinner leaves Link's current sprite priority intact.
        _inventory.RuntimeState.SetField("wcc50", parameter);
        _inventory.RuntimeState.SetField("wLinkForceState", 8);
        // linkRidingAnimal never dispatches linkState08. companionDismount clears the pending bytes.
        if (_companionRideControlled) return;
        _scriptControl = ScriptControl.ForcedState08;
        _cutsceneControlOwner = owner;
        QueueRedraw();
    }
    internal void CancelOwnedNativeState08(object owner)
    {
        if (!IsCutsceneControlOwner(owner) || _scriptControl != ScriptControl.ForcedState08) return;
        bool active = _forcedState08Phase >= 2;
        RetireState08Control(cancelRequest: true);
        if (active) NativeLinkSubstate = 0;
        SetScriptedLinkAnimationMode(null);
        QueueRedraw();
    }

    private void RetireState08Control(bool cancelRequest=false)
    {
        if(cancelRequest && _inventory.RuntimeState.ReadField("wLinkForceState")==8)
            _inventory.RuntimeState.SetField("wLinkForceState",0);
        _forcedState08Phase=0;
        if(_scriptControl!=ScriptControl.ForcedState08)return;
        _scriptControl=ScriptControl.None;_cutsceneControlOwner=null;_forcedState08LowPriority=false;
    }

    private bool ConsumeNativeForcedState()
    {
        var memory=_inventory.RuntimeState;
        byte state=memory.ReadField("wLinkForceState");
        if(state==0)return false;
        if(state is not (1 or 2 or 3 or 4 or SpringLaunchState or 8 or 0x0b or BackgroundScrollState or 0x11 or 0x13))
            throw new System.NotSupportedException($"link.s: checkLinkForceState state${state:x2} requires its native dispatch binding.");
        if(_getItemStatePhase==1 && state!=4)CancelGetItemState();
        if(state!=8)RetireState08Control();
        // State02 substate4 can hand off after its terminal marker. Retire
        // its presentation owner while preserving native collision/visibility.
        if (_forcedRespawnPhase >= 2)
        {
            _forcedRespawnPhase=0;
            _nativeRespawnAnglePublished=false;
            _fallingInHole=false;_fallInHoleRespawning=false;_fallInHoleWarpPending=false;
            _drowning=false;_topDownDrownPhase=0;_drownRespawning=false;
        }
        memory.SetField("wLinkForceState",0);
        NativeLinkSubstate=0;
        switch(state)
        {
            case BackgroundScrollState: BackgroundScrollActive = true; break;
            case 1:_nativeForcedMovementSelected=false;break;
            case 2:_forcedRespawnPhase=2;break;
            case 3:_deathPending=true;break;
            case 0x13: EnterStone(); break;
            case 0x11:
                int squishParameter = memory.ReadField("wcc50");
                _squishAnimation = new LinkSquishAnimation((squishParameter & 0x7f) != 0, AssetRoot, (squishParameter & 0x80) != 0);
                break;
            case 4:
                _getItemStatePhase=2;break;
            case SpringLaunchState:
                SpringLaunchActive = true;
                break;
            case 8:
                _forcedState08Phase=2;_scriptControl=ScriptControl.ForcedState08;break;
            case 0x0b:
                _nativeForcedMovementSelected=true;
                _walking=true;QueueRedraw();break;
        }
        return true;
    }

    private void RetireSupersededNativeRequests()
    {
        byte request=_inventory.RuntimeState.ReadField("wLinkForceState");
        if(_forcedState08Phase==0 && request!=8)RetireState08Control();
        if(!_nativeForcedMovementSelected && request!=0x0b)_nativeForcedMovementOwner=null;
        if(_getItemStatePhase==1 && request!=4)CancelGetItemState();
    }
    private void AdvanceState08Control()
    {
        // State08 initialization precedes its first checkLinkForceState visit.
        if(NativeLinkSubstate==0)
        {
            NativeLinkSubstate=1;_forcedState08Phase=3;
            byte parameter = _inventory.RuntimeState.ReadField("wcc50");
            _inventory.RuntimeState.SetField("wcc50", 0);
            if (parameter == 0)
            {
                NativeAdjacentWalls=0;
                // The original state08 entry explicitly clears $33 without
                // running the normal motion owner. This is a comparable write.
                _nativeWallProbeRetained = NativeWallProbePublished;
                CancelNativeItemUsage();
                SetScriptedLinkAnimationMode(0x10);
            }
            return;
        }
        if(NativeLinkSubstate!=1)
            throw new System.NotSupportedException($"link.s: state$08 substate${NativeLinkSubstate:x2}.");
        if(ConsumeNativeForcedState())return;
        byte animation = _inventory.RuntimeState.ReadField("wcc50");
        if (animation != 0)
        {
            _inventory.RuntimeState.SetField("wcc50", 0);
            SetScriptedLinkAnimationMode(animation);
        }
        if (_inventory.RuntimeState.ReadField("wcc63") != 0)
            AdvanceState08ItemUse();
        if(_world.NativeObjectDisableMask!=0)return;
        RetireState08Control();NativeLinkSubstate=0;
        PublishNativeFlipperStroke(0);
        // initLinkStateAndAnimateStanding sets only visibility bit7.
        if (NativeLinkVisibilityPublished)
            PublishNativeLinkVisibility((byte)(_inventory.RuntimeState.ReadWramByte(0xd01a) | 0x80));
        else Visible = true;
        SetScriptedLinkAnimationMode(null);ResetLinkWalkAnimation();
    }

    private void AdvanceState08ItemUse()
    {
        _world.AdvanceSwordJinxCounter();
        // parentItemUsage.s initializes $f1 on the $ff request; swordParent
        // state1 enters its spin on the following checkUseItems call.
        bool initialize = _inventory.RuntimeState.ReadField("wcc63") == 0xff;
        if (initialize)
        {
            CancelNativeItemUsage();
            NotifyParentItemAnimationStarted(TreasureId.Sword);
            ParentItemButtons.Set(_inventory.RuntimeState, 2, 0xff);
            _inventory.RuntimeState.SetField("wcc63", 0x80);
            _forcedSwordParentInitializing = true;
            InitializeNativeSwordParent(forced: true);
        }
        _swordUpdatedInPhysics = true;
        if (_world.SwordDisabled || _world.SwordJinxed)
        {
            if (initialize) _world.PlaySound(SoundId.SndError);
            CancelSwordAttack();
        }
        else if (initialize)
        {
            // The forced parent still creates an ordinary sword child this update.
            StartSwordChildInitialization();
        }
        else if (_forcedSwordParentInitializing)
        {
            _forcedSwordParentInitializing = false;
            SetScriptedLinkAnimationMode(null);
            BeginSwordSpin();
        }
        else if (!initialize && IsAttacking)
            AdvanceSwordFrame(IsSwordButtonHeld(), Vector2.Zero);
    }
    private bool _nativeForcedMovementSelected;
    private object? _nativeForcedMovementOwner;
    internal bool NativeForcedMovementActive => _nativeForcedMovementSelected;
    internal void RequestNativeForcedMovement(int parameter, int angle, int direction, object? owner = null)
    {
        if((uint)parameter>255)throw new System.ArgumentOutOfRangeException(nameof(parameter));
        if((uint)angle>31 && angle!=0xff)throw new System.NotSupportedException($"LINK_STATE_FORCE_MOVEMENT $0b angle${angle:x2}.");
        var facing = direction switch { 0 => Vector2I.Up, 1 => Vector2I.Right, 2 => Vector2I.Down, 3 => Vector2I.Left,
            _ => throw new System.NotSupportedException($"LINK_STATE_FORCE_MOVEMENT $0b direction${direction:x2}.") };
        _nativeForcedMovementOwner=owner;
        Face(facing);_topDownMovementAngle=angle;
        _inventory.RuntimeState.SetWramByte(0xd009,(byte)angle);
        _inventory.RuntimeState.SetField("wLinkStateParameter",(byte)parameter);
        _inventory.RuntimeState.SetField("wLinkForceState",0x0b);
    }
    private void CancelNativeForcedMovement()
    {
        if(_inventory.RuntimeState.ReadField("wLinkForceState")==0x0b)
            _inventory.RuntimeState.SetField("wLinkForceState",0);
        _nativeForcedMovementSelected=false;_nativeForcedMovementOwner=null;
    }
    internal void CancelNativeForcedMovement(object owner)
    {
        if (ReferenceEquals(_nativeForcedMovementOwner, owner)) EndForcedRoomEntryMovement();
    }
    private bool AdvanceNativeForcedMovement()
    {
        if(!_nativeForcedMovementSelected)return false;
        if(NativeLinkSubstate==0)
        {
            NativeLinkSubstate=1;
            NativeLinkCounter=_inventory.RuntimeState.ReadField("wLinkStateParameter");
            InitializeForcedRoomEntryMovement();
            SetScriptedLinkAnimationMode(null);ResetLinkWalkAnimation();
        }
        if(NativeLinkSubstate!=1)
            throw new System.NotSupportedException($"link.s: state$0b substate${NativeLinkSubstate:x2}.");
        LinkNativeAnimationDatabase.For(AssetRoot).Animate(_inventory.RuntimeState);NativeAdjacentWalls=0;
        // state0b consumes the actual initialized planar speed on every
        // admitted visit. It also clears the adjacent-wall byte every time;
        // its target and terrain mode are retained until normal motion resumes.
        _nativePlanarMotionPublished = _nativeGroundTargetPublished = true;
        NativeLinkCounter=unchecked((byte)(NativeLinkCounter-1));
        if(NativeLinkCounter==0)
        {
            _nativeForcedMovementSelected=false;
            if(_inventory.RuntimeState.ReadField("wLinkForceState")!=0x0b)_nativeForcedMovementOwner=null;
            _walking=false;
            NativeLinkSubstate=0;PublishNativeFlipperStroke(0);
            // initLinkStateAndAnimateStanding sets only visibility bit 7.
            if (NativeLinkVisibilityPublished)
                PublishNativeLinkVisibility((byte)(_inventory.RuntimeState.ReadWramByte(0xd01a) | 0x80));
            else Visible=true;
            ResetLinkWalkAnimation();
        }
        else
        {
            _walking=true;
            _precisePosition=_world.ApplyNativeUnblockedMovement(_precisePosition,_topDownMovementSpeedRaw,
                _inventory.RuntimeState.ReadWramByte(0xd009));
            Position=OracleObjectMath.ToPixelPosition(_precisePosition);
        }
        QueueRedraw();
        return true;
    }
}
