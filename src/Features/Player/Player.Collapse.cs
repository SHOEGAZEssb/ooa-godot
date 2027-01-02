
namespace Oracles;

public partial class Player
{
    private bool _collapseRequested;
    private bool _stone;
    internal bool StoneActive => CollapsedActive && _stone;
    private void EnterStone() { _stone=true; _collapseRequested=false; _collapseSubstate=0; _collapseParameter=0; }
    private int _collapseSubstate = -1;
    private int _collapseParameter;
    private int _collapseCounter;
    private bool _collapseUpdated;
    internal bool CollapsePending => _collapseRequested;
    internal bool CollapsedActive => _collapseSubstate >= 0;
    internal int CollapseCounter => _collapseCounter;
    internal int CollapseSubstate => _collapseSubstate;
    internal void RequestCollapse(int parameter)
    {
        if (parameter is not(0 or 1)) throw new NotSupportedException($"linkState14: collapse parameter${parameter:x2} is not represented.");
        // repeated wLinkForceState writes do not restart an active state14.
        if(!CollapsedActive){_stone=false;_collapseRequested = true;}
        _collapseParameter = parameter;
    }
    private bool AdvanceCollapse()
    {
        if (_collapseRequested)
        {
            // normal Link consumes wLinkForceState and returns. State14's
            // substate0 runs on the following special-object update.
            _collapseRequested = false; _collapseSubstate = 0; _collapseUpdated = true;
            return true;
        }
        if (!CollapsedActive) return false;
        _collapseUpdated = true;
        if (_stone) SetNativePushAnimationOverride(0x80);
        if (_collapseSubstate == 0)
        {
            _collapseSubstate = 1; _collapseCounter = _stone ? 0xb4 : 0xf0;
            if (_stone)
            {
                var memory = _inventory.RuntimeState;
                NativeLinkSubstate=1; NativeLinkCounter=0xb4;
                memory.SetWramByte(0xd01b,0x0f); memory.SetWramByte(0xd01c,0x0f);
                memory.SetField("wcc50",0); _walking=false; QueueRedraw(); return true;
            }

            ClearNativeItemParents(); ClearShieldParent(); CancelSwordAttack(); _startedParentItemAnimations = 0;
            _walking = false; LinkNativeAnimationDatabase.For(AssetRoot).Set(_inventory.RuntimeState, 0x10);
            QueueRedraw(); return true;
        }
        OracleObjectMath.UpdateSpeedZ(ref _topDownAirZFixed,ref _topDownAirSpeedZ,0x40);
        _topDownAirborne = _topDownAirZFixed < 0;
        if (_collapseParameter != 0)
        {
            Vector2 input = Input.GetVector("move_left","move_right","move_up","move_down");
            if (input != Vector2.Zero)
            {
                var facing = FacingForInput(_facing,input);
                if (facing != _facing) { _facing = facing; LinkNativeAnimationDatabase.For(AssetRoot).Set(_inventory.RuntimeState, 0x10); }
            }
        }
        bool pressed = Input.IsActionJustPressed("attack") || Input.IsActionJustPressed("item") ||
            Input.IsActionJustPressed("move_up") || Input.IsActionJustPressed("move_right") ||
            Input.IsActionJustPressed("move_down") || Input.IsActionJustPressed("move_left") ||
            Input.IsActionJustPressed("inventory") || Input.IsActionJustPressed("map");
        bool contact = _collapseParameter != 0 && NativeContactSignal;
        if (_stone) pressed=_inventory.RuntimeState.ReadField("wGameKeysJustPressed")!=0;
        int next = contact ? _collapseCounter : _collapseCounter-(pressed ? 4 : 1);
        if (!contact) _collapseCounter = next&255;
        if (_stone) NativeLinkCounter=(byte)_collapseCounter;
        if (contact || next < 0)
        {
            // linkState13@restoreToNormal does not consume damageToApply.
            // Its retained damage is applied by the next normal-state update.
            if (_stone)
            {
                var memory=_inventory.RuntimeState;
                memory.SetWramByte(0xd01b,8);memory.SetWramByte(0xd01c,8);
                memory.SetField("wLinkForceState",0);NativeLinkSubstate=0;_stone=false;
            }
            else _enemyInvincibilityFrames=1;
            _enemyKnockbackFrames = 0;
            _collapseSubstate = -1;
            _walking = false; LinkNativeAnimationDatabase.For(AssetRoot).Set(_inventory.RuntimeState, 0x10);
        }
        QueueRedraw(); return true;
    }
    private void CancelCollapse() { _collapseRequested = false; _collapseSubstate = -1; _collapseCounter = 0; _collapseUpdated = false; _stone=false; }
}
