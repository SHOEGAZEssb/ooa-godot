namespace Oracles;

internal sealed partial class ThwompCharacter : EnemyCharacter
{
    private readonly OracleRoomData _room;
    private readonly RoomEntityManager _world;
    private readonly int _originalY;
    private int _speedY, _angle;
    internal ImportedEnemyDefinition Record { get; }
    internal ThwompState State { get; private set; }
    internal int Counter { get; private set; }
    internal int NativeState => State switch
    {
        ThwompState.Cooldown => Small ? 8 : 11,
        ThwompState.Waiting => Small ? 9 : 8,
        ThwompState.Falling => Small ? 10 : 9,
        ThwompState.Resting => Small ? 11 : 10,
        ThwompState.Rising => Small ? 12 : 10,
        _ => 0
    };
    internal int NativeAngle => _angle;
    internal bool Small => Record.Id == EnemyId.Thwimp;
    internal override bool InitializationPending => State == ThwompState.Uninitialized;

    internal ThwompCharacter(ImportedEnemyDefinition record, OracleRoomData room, RoomEntityManager world, Vector2 position)
    {
        AssetRoot = record.AssetRoot;
        Record = record;
        _room = room;
        _world = world;
        _originalY = (int)position.Y;
        InitializeEnemy(position, EnemyCharacterConfiguration.FromImported(record), initialAnimation: Small ? 0 : 4,
            deferNativeInitialization: true);
        Visible = false;
        ZIndex = ObjectDrawPriority.BehindLinkZIndex; // thwomp visible82; thwimp visiblec2.
        Name = Small ? "Thwimp" : "Thwomp";
    }

    internal void UpdateFrame(Vector2 link, Vector2 target)
    {
        // thwomp.s and thwimp.s run the ordinary state on JUST_HIT.
        if (BeginFrame(continueDuringJustHit: true)) return;
        switch (State)
        {
            case ThwompState.Uninitialized:
                PrepareForScreenTransition();
                return;
            case ThwompState.Waiting:
                int range = Small ? 10 : 20;
                int dx = (int)(Small ? target.X : link.X) - (int)Position.X;
                if ((byte)(dx + range) <= 2 * range)
                {
                    State = ThwompState.Falling;
                    _speedY = 0;
                    RestartAnimation(Small ? 1 : 8);
                }
                else if (!Small)
                {
                    int angle = (OracleObjectMovement.Shared.RelativeAngle(Position, link) + 2) & 0x1c;
                    if (angle != _angle) { _angle = angle; RestartAnimation(angle >> 2); }
                }
                return;
            case ThwompState.Falling:
                var xy = OracleObjectPosition.FromPixels(Position);
                bool landed = OracleObjectMovement.Shared.UpdateSpeedZSidescroll(ref xy, ref _speedY, Small ? 0x40 : 0x30,
                    point => _room.IsSolidForEnemyMovement(point, holesAreWalls: false), Small ? 6 : 16);
                Position = xy.PrecisePosition;
                if (!landed)
                {
                    if (_speedY >= 0x300) _speedY = 0x200 | (_speedY & 255);
                    return;
                }
                State = ThwompState.Resting;
                Counter = Small ? 45 : 60;
                if (!Small) _world.SetVerticalScreenShake(45);
                _world.OnSoundRequested(Small ? SoundId.SndClink : SoundId.SndDoorClose);
                return;
            case ThwompState.Resting:
                if (--Counter != 0) return;
                State = ThwompState.Rising;
                if (Small) { RestartAnimation(0); return; }
                goto case ThwompState.Rising;
            case ThwompState.Rising:
                if (Small || (int)Position.Y != _originalY)
                {
                    Position = OracleObjectPosition.FromPixels(Position).Add(-0x80, 0).PrecisePosition;
                    if (!Small || (int)Position.Y != _originalY) return;
                }
                State = ThwompState.Cooldown;
                Counter = Small ? 24 : 32;
                return;
            case ThwompState.Cooldown:
                if (--Counter == 0) State = ThwompState.Waiting;
                return;
        }
    }

    internal void PrepareForScreenTransition()
    {
        if (!InitializationPending) return;
        ConsumeNativeStandardInit(_world.Random); // shared enemy properties, animation and var3d.
        _angle = ObjectAngle.Down;
        Counter = Small ? 1 : 0;
        State = Small ? ThwompState.Cooldown : ThwompState.Waiting;
        Visible = true;
        QueueRedraw();
    }

    internal bool IsLinkRiding(Player player, out float targetY)
    {
        float plane = Position.Floor().Y - Record.RadiusY - 6;
        targetY = plane - 3;
        return !Small && (byte)((int)player.Position.X - (int)Position.X + 19) < 39 &&
            (byte)((int)(player.Position.Y - plane) + 3) < 7;
    }
    internal int ArmoredAttackerKnockbackFrames(EnemyKnockbackStrength strength) =>
        strength == EnemyKnockbackStrength.None ? 0 : CommonEnemyBehavior.Shared.ArmoredSwordRecoil[(int)strength - 1].Value;
    internal override bool TakeSwordHit(Vector2 _, int __) => AcceptArmoredSwordHit(28);
    internal override bool TakeBurnHit(int _) => false;
}

internal enum ThwompState { Uninitialized, Waiting, Falling, Resting, Rising, Cooldown }
