
namespace Oracles;

// INTERAC_BIPIN $28:$00 consumes the imported @bipin0/@updateSpeed native
// record, including its raw speed, angle, X interval, and var3a toggle.
internal sealed class RunningBipinRoomEntity
    : FamilyActorRoomEntity, IVariableRoomEntity
{
    private readonly RunningBipinRecord _data;
    private readonly OracleRuntimeState _runtime;
    private Vector2 _precisePosition;
    private int _angle;
    private int _animation;

    public RunningBipinRoomEntity(NpcCharacter npc, RunningBipinRecord data, OracleRuntimeState runtime)
        : base(npc, initialized: runtime.Game == OracleGame.Ages)
    {
        _data = data;
        _runtime = runtime;
        _precisePosition = npc.Position;
        _angle = data.InitialAngle;
        _animation = data.InitialAnimation;
    }

    public void Update(double delta, Player player)
    {
        if (Entity.NativeState is null) Entity.UpdateNpc(delta, player.Position);
    }

    protected override void InitializeActor(Player player)
    {
        WriteMotion();
        base.InitializeActor(player);
    }

    private void WriteMotion()
    {
        const int angle = 0x49, speed = 0x50, animation = 0x7a;
        if (Entity.NativeState is not { } state) return;
        state[angle] = _angle;
        state[speed] = _data.SpeedRaw;
        state[animation] = _animation;
    }

    protected override void AdvanceActor(RoomEntityFrame frame)
    {
        Entity.Position = NativeObjectMovement.ApplySpeed(
            _runtime, ref _precisePosition, _data.SpeedRaw, _angle);
        float relativeX = Entity.Position.X - _data.MinimumX;
        if (relativeX < 0 || relativeX >= _data.SpanX)
        {
            _angle ^= _data.ReverseAngleXor;
            _animation ^= _data.AnimationToggleXor;
            WriteMotion();
            Entity.SetScriptAnimation(
                _animation == _data.InitialAnimation
                    ? _data.InitialAnimationData
                    : _data.AlternateAnimationData);
        }

        Script?.Advance(frame.Player);
        if (Entity.NativeState is not null) Entity.AdvanceAnimationUpdates(1);
        // bipin.s calls objectPreventLinkFromPassing after objectApplySpeed,
        // so Bipin pushes Link to the nearest collision edge when his own
        // movement creates the overlap.
        Entity.PreventPlayerPassing(frame.Player);
        Entity.UpdateDrawPriority(frame.Player.Position, withTerrainEffects: true);
    }
}
