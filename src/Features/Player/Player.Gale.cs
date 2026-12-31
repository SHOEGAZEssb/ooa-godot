
namespace Oracles;

public partial class Player
{
    private int _galePending;
    private bool _galeReturning;
    private bool _galeReturnPending;
    private bool _galeMenuReady;
    internal bool GaleActive { get; private set; }
    // linkState07 initializes both registers before spin animation and
    // neither the retained animation nor the menu publication rewrites them.
    internal bool NativeGaleRegistersRetained => GaleActive && _galePending == 0 &&
        !_galeReturning && NativeDispatchState == 7;

    internal int GaleZFixed => _topDownAirborne ? _topDownAirZFixed : 0;
    internal int GaleCollisionZ => GaleZFixed >> 8;
    internal Vector2 GalePosition => _precisePosition;
    internal bool CanBeCaughtByGale => NativeObjectVulnerable && _activeTransformation == 0 &&
        !_world.RidingObject && (_inventory.RuntimeState.ReadField("wLinkObjectIndex") & 1) == 0 &&
        !_world.NativeWarpsDisabled && !NativeMovementSuppressed &&
        _inventory.RuntimeState.ReadField("wLinkDeathTrigger") == 0 && _inventory.RuntimeState.ReadField("wMenuDisabled") == 0 &&
        _inventory.RuntimeState.ReadField("wDisableLinkCollisionsAndMenu") == 0 &&
        (_inventory.RuntimeState.ReadField("wLinkInAir") & 0x80) == 0 && BraceletObjectWeight != 4;

    internal void BeginGale()
    {
        GaleActive = true;
        // the next state01 dispatch consumes wLinkForceState and returns;
        // linkState07 substate 0 initializes on the following dispatch.
        _galePending = 2;
        _galeReturning = false;
        _galeMenuReady = false;
    }

    internal void SetGalePosition(Vector2 position, int zFixed)
    {
        SetScriptedPosition(position);
        SetCutsceneDrawZFixed(zFixed);
        _topDownSwimmingState = 0;
    }

    // seeds.s publishes w1Link.substate=$02 on the item visit that
    // opens the Gale menu, before the next special-object update.
    internal void CompleteGaleCapture() => _galeMenuReady = true;

    private void AdvanceGale()
    {
        if (_galeReturning)
        {
            // linkState07 substate 2 dispatches warpTransition5_00, which
            // initializes the fall and returns before its first gravity step.
            if (_galeReturnPending)
            {
                _galeReturnPending = false;
                return;
            }
            AdvanceRoomWarpFall();
            if (!IsRoomWarpFalling) EndGale();
            return;
        }
        if (_galePending != 0)
        {
            if (--_galePending != 0) return;
            PublishNativeLinkCollisionType(0); // linkState07 substate0.
            NativeAdjacentWalls = 0; // linkCancelAllItemUsageAndClearAdjacentWallsBitset.
            // clearVariousLinkVariables cancels the shared physical
            // planar movement before switching to the Gale animation.
            _topDownMovementAngle = _sideScrollAngle = _topDownSwimAngle = 0xff;
            _topDownMovementSpeedRaw = _sideScrollSpeedRaw = _topDownSwimSpeedRaw = 0;
            _world.InterruptBracelet(this, discard: false);
            _world.InterruptBomb(this, discard: false);
            _world.InterruptSeedShooter();
            ClearShieldParent();
            CancelSwordAttack();
            CancelShovelAction();
            StartNativeSpinAnimation();
        }
        else AdvanceNativeSpinAnimation();
        _walking = false;
    }

    // LINK_ANIM_MODE_03 is the shared spinning pose for Gale and forced
    // airborne releases. The original animation cursor owns its visual frame.
    private void StartNativeSpinAnimation()
    {
        LinkNativeAnimationDatabase.For(AssetRoot).Set(_inventory.RuntimeState, 3);
        PublishNativeSpinSprite();
    }

    private void AdvanceNativeSpinAnimation()
    {
        LinkNativeAnimationDatabase.For(AssetRoot).Animate(_inventory.RuntimeState);
        PublishNativeSpinSprite();
    }

    private void PublishNativeSpinSprite()
    {
        var frames = _linkItems.GaleFrames;
        int frame = LinkNativeAnimationDatabase.For(AssetRoot).FrameIndex(_inventory.RuntimeState, 3, frames.Length);
        SetCutsceneSpriteFrame(frames[frame]);
    }

    internal void ReturnFromGale(int? gameplayScreenY = null)
    {
        _galeReturning = true;
        _galeReturnPending = true;
        SetCutsceneSpriteFrame(null);
        SetCutsceneDrawZFixed(0);
        // linkState07 adds $04; warpTransition5 destInit subtracts it again.
        BeginRoomWarpFall(RoomWarpFallInitialZ((gameplayScreenY ?? (int)Position.Y) + 4));
    }

    private void EndGale()
    {
        GaleActive = false;
        _galePending = 0;
        _galeReturning = false;
        _galeReturnPending = false;
        _galeMenuReady = false;
        SetCutsceneSpriteFrame(null);
        SetCutsceneDrawZFixed(0);
    }
}
