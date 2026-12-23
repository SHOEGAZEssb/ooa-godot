namespace Oracles;

internal sealed record KeepBombSpawn(SeasonsKingMoblin King) : RoomEntitySpawn;

// seasons/enemies/kingMoblin.s. The room script owns the door, music and collapse.
internal sealed partial class SeasonsKingMoblin : EnemyCharacter
{
    internal enum Phase { Initial, Waiting = 8, Choosing, Walking, Pickup, Raising, Resting, KnockedDown }
    private enum Fall { Pending, Recovering, WaitingForBlast, Explosions, Done }
    private const int HitUpdates = 30, RecoveryUpdates = 60, ExplosionInterval = 15, WarningText = 0x3f06;
    private const int ReleaseParameter = 3, Released = 0x80, TargetMask = 7, PairSize = 2;
    private const byte BrokenWall = 0xac;
    private readonly RoomEntityManager _world;
    private readonly RoomSession _rooms;
    private readonly SeasonsTalkNpcDatabase _data;
    private readonly MoblinCannonData _cannons;
    private readonly byte[] _targets, _speeds, _delays, _offsets, _explosions;
    private int _previous, _targetX, _angle, _speed, _recovery, _remaining;
    private bool _hit, _warned, _defeated;
    private Fall _fall;
    internal Phase State { get; private set; }
    internal int Counter { get; private set; }
    internal SeasonsKeepBomb? Bomb { get; set; }
    internal override bool InitializationPending => State == Phase.Initial;
    internal override bool CollisionEnabled => State != Phase.KnockedDown && base.CollisionEnabled;

    internal SeasonsKingMoblin(RoomEntityManager world, RoomSession rooms, SeasonsTalkNpcDatabase data,
        MoblinCannonData cannons, Vector2 position)
    {
        _world = world;
        _rooms = rooms;
        _data = data;
        _cannons = cannons;
        _targets = data.NativeTable("keep-targets");
        _speeds = data.NativeTable("keep-speeds");
        _delays = data.NativeTable("keep-delays");
        _offsets = data.NativeTable("keep-offsets");
        _explosions = data.NativeTable("keep-explosions");
        var definition = EnemyDefinitionDatabase.For(world.AssetRoot).Get(SeasonsEnemyId.KingMoblin);
        const int spriteSlot = 6;
        var colors = OracleGraphicsData.LoadPalette(world.AssetRoot + "objects/king_moblin_palette.bin", 1, spriteSlot);
        InitializeEnemy(position, EnemyCharacterConfiguration.FromImported(definition),
            paletteOverrides: new Dictionary<int, Color[]> {
                [spriteSlot] = [colors[spriteSlot,0], colors[spriteSlot,1], colors[spriteSlot,2], colors[spriteSlot,3]]
            }, positionedOam: true);
        Visible = false;
    }

    internal void HitByBlast(Rect2 bounds)
    {
        if (!CollisionEnabled || InvincibilityCounter != 0 ||
            !RoomEntityManager.ObjectCollisionXYOverlaps(bounds, CollisionBounds)) return;
        Health--;
        InvincibilityCounter = HitUpdates;
        _hit = true;
    }

    internal override bool TakeSwordHit(Vector2 origin, int damage) => false;
    internal override bool TakeBurnHit(int damage) => false;

    internal void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (InitializationPending)
        {
            _world.Random.Next();
            _world.RuntimeState.SetField("wEnemyIDToLoadExtraGfx", SeasonsEnemyId.KingMoblin);
            _speed = ObjectSpeed.Speed80;
            State = Phase.Waiting;
            RestartAnimation(ObjectDirection.Down);
            ZIndex = ObjectDrawPriority.FixedLowPriorityZIndex;
            Visible = true;
            return;
        }
        // ordinary weapon contacts continue through @normalStatus.
        if (NativeHitPending) ClearNativeHitStatus();
        // JUST_HIT precedes NO_HEALTH. The lethal hit retains the raised bomb for one visit.
        if (_hit)
        {
            _hit = false;
            if (Health > 0) _speed = _speeds[Health - 1];
            _world.OnSoundRequested(SoundId.SndBossDamage);
            AdvanceInvincibilityCounter();
            return;
        }
        if (Health == 0) State = Phase.KnockedDown;
        if (InvincibilityCounter != 0) AdvanceInvincibilityCounter();
        switch (State)
        {
            case Phase.Waiting:
                if ((_world.RuntimeState.ReadField("wTmpcfc0") & 1) == 0) break;
                _world.RuntimeState.SetField("wTmpcfc0", 0);
                goto case Phase.Choosing;
            case Phase.Choosing:
                while (true)
                {
                    int next = _world.Random.Next().Value & TargetMask;
                    if (next >= _targets.Length || next == _previous) continue;
                    _previous = next;
                    _targetX = _targets[next];
                    if (_targetX != (int)Position.X) break;
                }
                bool left = _targetX < (int)Position.X;
                _angle = left ? ObjectAngle.Left : ObjectAngle.Right;
                RestartAnimation(left ? ObjectDirection.Left : ObjectDirection.Right);
                State = Phase.Walking;
                return;
            case Phase.Walking:
                Position = ApplyMovementSpeed(OracleObjectPosition.FromPixels(Position), _speed, _angle).PrecisePosition;
                if (Math.Abs((int)Position.X - _targetX) > 1) break;
                State = Phase.Pickup;
                Counter = _delays[Health - 1];
                RestartAnimation(0);
                return;
            case Phase.Pickup:
                if (--Counter != 0) break;
                Counter = 1; // failed ecom_spawnProjectile retries on the next visit.
                if (TrySpawnNativePart(new KeepBombSpawn(this), spawns))
                {
                    State = Phase.Raising;
                    RestartAnimation(4);
                }
                return;
            case Phase.Raising:
                AdvanceAnimation();
                int parameter = AnimationParameter;
                if (parameter == byte.MaxValue)
                {
                    State = Phase.Resting;
                    Counter = _delays[Health - 1];
                    RestartAnimation(ObjectDirection.Down);
                }
                else if (parameter == ReleaseParameter)
                {
                    Animation.SetParameter(Released);
                    Bomb!.ThrowFromPlatform();
                }
                else if (parameter < ReleaseParameter)
                    Bomb!.Position = Position.Floor() + new Vector2((sbyte)_offsets[parameter * PairSize + 1],
                        (sbyte)_offsets[parameter * PairSize]);
                return;
            case Phase.Resting:
                if (--Counter == 0) State = Phase.Choosing;
                break;
            case Phase.KnockedDown:
                AdvanceFall(frame.Player);
                return;
        }
        AdvanceAnimation();
    }

    private void AdvanceFall(Player player)
    {
        switch (_fall)
        {
            case Fall.Pending:
                if (!player.PatchCollisionsEnabled) return;
                _fall = Fall.Recovering;
                Health = 1;
                _recovery = RecoveryUpdates;
                // only a lethal hit during the lift sends the live bomb into the wall.
                if (Bomb is { InHand: true })
                {
                    Bomb.ThrowAtWall();
                    _defeated = true;
                    _world.RuntimeState.SetField("wMenuDisabled", 1);
                    _world.RuntimeState.SetField("wDisabledObjects", 1);
                }
                RestartAnimation(5);
                return;
            case Fall.Recovering:
                if (--_recovery != 0) return;
                if (_defeated) { _fall = Fall.WaitingForBlast; return; }
                State = Phase.Choosing;
                _fall = Fall.Pending;
                if (_warned) return;
                _warned = true;
                _world.OnRoomEntityDialogueRequested(WarningText, _data.Text(WarningText), Position);
                return;
            case Fall.WaitingForBlast:
                if (Bomb?.Exploding != true) return;
                _fall = Fall.Explosions;
                Counter = 1;
                _remaining = _explosions.Length / PairSize;
                return;
            case Fall.Explosions:
                if (--Counter != 0) return;
                Counter = 1;
                int index = (_remaining - 1) * PairSize;
                byte x = _explosions[index + 1];
                if (_world.TryCreateInteraction(new InteractionExplosionSpawn(new(x, _explosions[index]), 0,
                    _cannons.Explosion, Var03: 0)) == null) return;
                if (_rooms.TrySetTile((byte)(x >> 4), BrokenWall)) _world.OnRoomTileChanged();
                Counter = ExplosionInterval;
                if (--_remaining != 0) return;
                _fall = Fall.Done;
                _world.RuntimeState.SetField("wTmpcfc0", 1);
                return;
        }
    }
}
