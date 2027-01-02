namespace Oracles;

// ENEMY_FRYPOLAR: counted physical enemy with two native forms. The entrance
// ring and attacks use actual allocated fire/ice parts, not a local timer proxy.
internal sealed partial class FrypolarCharacter : EnemyCharacter
{
    internal const int Id = 0x77;
    private readonly RoomEntityManager _world;
    private readonly FrypolarData _data = FrypolarData.Shared;
    private Vector2 _target;
    private int _counter1, _counter2, _angle, _speed, _height, _hover, _attacks, _transform, _lastTarget, _puffSlot = -1;
    private int _palette = 2;
    private bool _collision, _dying;
    internal int SubId { get; private set; }
    internal int State { get; private set; }
    internal int Substate { get; private set; }
    internal int Counter1 => _counter1;
    internal int Counter2 => _counter2;
    internal int Angle => _angle;
    internal int Speed => _speed;
    internal int ZHigh => _height;
    internal int TransformCounter => _transform;
    internal Vector2 AttackTarget => _target;
    internal override bool InitializationPending => State == 0;
    internal override bool NativeCollisionEnabled => _collision && base.NativeCollisionEnabled;
    internal override bool CollisionEnabled => NativeCollisionEnabled && Visible;
    protected override Vector2 AnimationDrawOffset => base.AnimationDrawOffset + Vector2.Down * _height;
    internal override Texture2D CurrentDrawTexture => Animation.CurrentTextureForPalette(_palette);
    protected override void CompleteKnockbackDeath() { }

    internal FrypolarCharacter(RoomEntityManager world, OracleRoomData room, Vector2 position, int subid)
    {
        _world = world; SubId = subid;
        var definition = EnemyDefinitionDatabase.For(world.AssetRoot).Get(Id, subid);
        InitializeEnemy(position, EnemyCharacterConfiguration.FromImported(definition), positionedOam: true,
            paletteVariants: [1, 2], deferNativeInitialization: true);
        _palette = definition.Palette;
        Visible = false;
    }

    internal override bool TakeSwordHit(Vector2 origin, int damage) => false;
    internal override bool TakeBurnHit(int damage) => false;

    internal bool TryChangeFormFromSeed(int itemCollision)
    {
        if (SubId != 1 || _transform != 0 || itemCollision is not (ItemCollisionType.MysterySeed or ItemCollisionType.EmberSeed))
            return false;
        StartDamage(1);
        return true;
    }

    internal bool TryHitByIce(Vector2 position)
    {
        if (SubId != 0 || InvincibilityCounter != 0 || IsDead ||
            !RoomEntityManager.ObjectCollisionXYOverlaps(CollisionBounds, new Rect2(position - new Vector2(6, 6), new(12, 12))))
            return false;
        StartDamage(6);
        return true;
    }

    private void StartDamage(int damage)
    {
        InvincibilityCounter = 0x3c;
        Health = Math.Max(0, Health - damage);
        if (Health == 0) _collision = false;
        _transform = 0x1e;
        _world.OnSoundRequested(0x63);
        _world.OnSoundRequested(0x83);
    }

    private void MoveToward(Vector2 target)
    {
        _angle = OracleObjectMovement.Shared.RelativeAngle(Position.Floor(), target);
        Position = NativeObjectMovement.ApplySpeed(_world.RuntimeState, OracleObjectPosition.FromPixels(Position), _speed, _angle).PrecisePosition;
    }
    private void SetHighPosition(Vector2 position) => Position = position + (Position - Position.Floor());

    internal void Update(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (State == 0)
        {
            ConsumeNativeStandardInit(_world.Random);
            if (!_world.TryCreatePart(new BossShadowSpawn(this, () => _height, () => !IsDead, 1, 12))) return;
            State = 8;
            _world.InitializeBossRoomWithExtraGraphics(Id);
            return;
        }

        bool hit = NativeHitPending;
        AdvanceInvincibilityCounter();
        ConsumeNativeHitStatus();
        if (!hit && Health == 0)
        {
            _counter1 = AdvanceBossDeath(_world, Id, ref _dying, _counter1, spawns, _height);
            return;
        }

        if (_attacks >= 4)
        {
            _counter1 = (_counter1 - 1) & 255;
            if (_counter1 != 0) { AdvanceAnimation(); return; }
            _attacks = 0; _transform = 0x5a;
            _world.OnSoundRequested(0x83);
        }
        if (_transform != 0)
        {
            if (InvincibilityCounter != 0) return;
            if (--_transform != 0)
            {
                if ((_transform & 3) == 0) _palette = (_palette & 1) + 1;
                AdvanceAnimation(); return;
            }
            SubId ^= 1;
            _palette = 2 - SubId;
            State = 10; _collision = true; _attacks = 0;
        }

        Vector2 link = frame.LinkTarget ?? frame.Player?.EnemyContactPosition ?? Vector2.Zero;
        if (State == 8)
        {
            switch (Substate)
            {
                case 0:
                    if (_world.BossEntrySignal != 0) return;
                    Substate = 1;
                    _world.RuntimeState.SetField("wDisabledObjects", 1);
                    return;
                case 1:
                    if (_counter2 != 0 && --_counter2 != 0) return;
                    if (!_world.PartSlots.CanAllocate(2)) return;
                    Vector2 fire = _data.RingPoint(_counter1);
                    Vector2 ice = new Vector2(240, 176) - fire;
                    _world.TryCreatePart(new FrypolarFireSpawn(this, fire, 3, 0, true));
                    _world.TryCreatePart(new FrypolarIceSpawn(this, ice, true));
                    _counter2 = 15;
                    if (++_counter1 == 16) Substate = 2;
                    return;
                case 2:
                    if (--_counter1 != 0) return;
                    _puffSlot = _world.TryCreateVirePuff(Position, 0, 2);
                    if (_puffSlot < 0) { _counter1 = 1; return; }
                    Substate = 3; return;
                case 3:
                    if ((_world.InteractionAnimationParameter(_puffSlot) & 0x80) == 0) return;
                    State = 9; _collision = true; _counter1 = 60; _height = -2;
                    SetHighPosition(new(Position.Floor().X, 0x56));
                    Visible = true; ZIndex = ObjectDrawPriority.FromVisible(0x83);
                    _world.RuntimeState.SetField("wDisabledObjects", 0);
                    _world.SetNativeActiveMusic(0x2d); _world.OnSoundRequested(0x2d);
                    return;
            }
        }
        if (State == 9)
        {
            if (--_counter1 == 0) State = 10;
            else AdvanceAnimation();
            return;
        }
        _hover = (_hover - 1) & 255;
        if ((_hover & 15) == 0) _height = _data.Hover((_hover >> 4) & 3);
        switch (State)
        {
            case 10:
                State = 11;
                _speed = SubId == 0 ? 0x55 : 0x6e;
                if (SubId == 0) { _target = link.Floor(); AdvanceAnimation(); }
                else SelectIceDestination();
                return;
            case 11:
                if ((frame.Counter & 15) == 0) _world.OnSoundRequested(0xae);
                if (Math.Abs(Position.Floor().X - _target.X) <= 2 && Math.Abs(Position.Floor().Y - _target.Y) <= 2)
                { State = 12; _counter1 = 0x28; }
                else MoveToward(_target);
                break;
            case 12:
                if (--_counter1 != 0)
                {
                    Position += new Vector2(_data.Tremble(_counter1 & 3), 0);
                    break;
                }
                State = 13; _counter1 = 0x78; _counter2 = 0x96; _attacks++;
                if (SubId == 0)
                {
                    int angle = OracleObjectMovement.Shared.RelativeAngle(Position.Floor(), link.Floor());
                    if (_world.Random.Next().Value < 0x55)
                        _world.TryCreatePart(new FrypolarFireSpawn(this, Position.Floor(), 0, angle, false, _height));
                    else
                    {
                        _world.TryCreatePart(new FrypolarFireSpawn(this, Position.Floor(), 0, (angle - 2) & 31, false, _height));
                        _world.TryCreatePart(new FrypolarFireSpawn(this, Position.Floor(), 0, (angle + 2) & 31, false, _height));
                    }
                }
                else _world.TryCreatePart(new FrypolarIceSpawn(this, Position.Floor(), false, _height));
                break;
            case 13:
                if (--_counter1 == 0)
                {
                    State = SubId == 0 ? 10 : 11;
                    if (SubId == 1) SelectIceDestination();
                }
                break;
        }
        AdvanceAnimation();
    }

    private void SelectIceDestination()
    {
        int index;
        do index = (_world.Random.Next().Value & 0x0e) / 2; while (index == _lastTarget);
        _lastTarget = index;
        _target = _data.Destination(index);
    }
}

internal sealed record FrypolarFireSpawn(FrypolarCharacter Parent, Vector2 Position, int SubId, int Angle, bool Intro, int ZHigh = 0) : PartSlotSpawn;
internal sealed record FrypolarIceSpawn(FrypolarCharacter Parent, Vector2 Position, bool Intro, int ZHigh = 0) : PartSlotSpawn;
