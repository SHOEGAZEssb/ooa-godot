namespace Oracles;

internal sealed partial class MagunesuCharacter : EnemyCharacter, ITerrainShadowSource
{
    private readonly byte[] _heights = UnicornsCaveData.Shared.Values("magunesuTable_0d_6cde", 8);
    private readonly byte[] _waits = UnicornsCaveData.Shared.Values("magunesuTable_0d_6d14", 4);
    private EnemyTerrainMovement _movement = null!;
    private OracleRandom _random = null!;
    private const int DodgeRadiusPixels = 0x30;
    private int _state, _polarity, _angle, _wait, _dodge, _height;
    internal int State => _state;
    internal int Wait => _wait;
    internal override Texture2D CurrentDrawTexture => _polarity == 0 || DrawsDamagePalette
        ? base.CurrentDrawTexture : AnimationTextureForPalette(2);
    internal override bool InitializationPending => _state == 0;
    int? ITerrainShadowSource.TerrainShadowZHigh => _height;
    protected override Vector2 AnimationDrawOffset => base.AnimationDrawOffset + Vector2.Down * _height;
    internal static IRoomEntity Create(RoomEntityManager owner, OracleRoomData room, Vector2 position, EnemyCombatSourceDescriptor source)
    {
        var record = EnemyDefinitionDatabase.For(room.AssetRoot).Get(SeasonsEnemyId.Magunesu);
        var actor = new MagunesuCharacter { AssetRoot = room.AssetRoot, _random = owner.Random, Visible = false };
        actor.InitializeEnemy(position, EnemyCharacterConfiguration.FromImported(record) with { Palette = 1 },
            paletteVariants: [2], deferNativeInitialization: true);
        actor._movement = new(actor, room);
        actor.ConfigureSwordKnockback(room, EnemyKnockbackMotion.Terrain, checksHazards: false, nativeSpeed: () => ObjectSpeed.Speed80);
        return new MagunesuRoomEntity(actor, source, record.DamageQuarters, owner);
    }

    private sealed class MagunesuRoomEntity(MagunesuCharacter enemy, EnemyCombatSourceDescriptor source, int damage, RoomEntityManager owner)
        : CombatEnemyRoomEntityAdapter<MagunesuCharacter>(enemy, enemy.SetTransitionDrawOffset,
            EnemyCombatDescriptor.WithContactDamage(source, enemy, damage, enemy.TakeSwordHit,
                enemy.TakeBurnHit, enemy.ApplySwordKnockback, owner.OnSoundRequested), collisionZ: () => enemy._height),
            IFixedRoomEntity, IScreenTransitionPreloadRoomEntity, IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze
    {
        public bool UpdatesDuringDialogue => Entity.InitializationPending;
        public bool UpdatesDuringRoomEntityFreeze => Entity.InitializationPending;
        public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns) =>
            PrepareForScreenTransition(null, spawns);

        public ScreenTransitionPresentation PrepareForScreenTransition(Player? player, ICollection<RoomEntitySpawn> spawns)
        {
            // enemyCode3c samples height and glove motion before its state-zero wait draw.
            if (Entity.InitializationPending)
                Entity.Update(owner.FrameCounter, player?.PrecisePosition ?? Entity.Position,
                    owner.RuntimeState.ReadField("wMagnetGloveState"), spawns);
            return ScreenTransitionPresentation.Visible;
        }

        public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) =>
            Entity.Update(frame.Counter, frame.LinkTarget ?? frame.Player.EnemyContactPosition,
                owner.RuntimeState.ReadField("wMagnetGloveState"), spawns);
    }

    private void Update(int counter, Vector2 target, int magnet, ICollection<RoomEntitySpawn> spawns)
    {
        if (IsDead || BeginFrame()) return;
        if (_state == 0) ConsumeNativeStandardInit(_random);
        _height = (sbyte)_heights[(counter >> 3) & 7];
        QueueRedraw();
        int toward = OracleObjectMovement.Shared.RelativeAngle(Position, target);
        if (magnet != 0)
            Move(((magnet + _polarity) & Player.MagnetSouth) == 0 ? toward ^ ObjectAngle.Down : toward, ObjectSpeed.Speed1c0);
        switch (_state)
        {
            case 0:
                _state = 8;
                _wait = _waits[_random.Next().Value & 3];
                Visible = true;
                return;
            case 8:
            case 11:
                if (OracleObjectMath.TryObjectDirectionWithinDistance(Position, target, DodgeRadiusPixels, out _))
                {
                    _state = 14;
                    _dodge = 45;
                    _angle = (toward - 12) & ObjectAngle.CardinalMask;
                }
                else if (--_wait != 0) Move(_angle, ObjectSpeed.Speed80);
                else SetAnimation(++_state == 9 ? 1 : 4);
                return;
            case 9:
            case 12:
                AdvanceAnimation();
                if (AnimationParameter == 0) return;
                if (AnimationParameter == 1) { _polarity = _state == 9 ? 2 : 0; return; }
                SetAnimation(++_state == 10 ? 5 : 2);
                _wait = 30;
                _angle = _random.NextCardinalAngle();
                return;
            case 10:
            case 13:
                if (--_wait == 15) TrySpawnNativePart(new ZoraFireSpawn(Position.Floor() + Vector2.Down * 4, PartId.GopongaProjectile), spawns);
                if (_wait != 0) return;
                _state = _state == 10 ? 11 : 8;
                _wait = _waits[_random.Next().Value & 3];
                SetAnimation(_state == 11 ? 3 : 0);
                return;
            case 14:
                if (--_dodge == 0) _state = _polarity == 0 ? 8 : 11;
                else if (!Move(_angle, ObjectSpeed.Speed180))
                    _angle = (_angle + ((((toward ^ ObjectAngle.Down) - _angle) & 16) != 0 ? -8 : 8)) & ObjectAngle.CardinalMask;
                return;
        }
    }

    private bool Move(int angle, int speed) =>
        _movement.MoveUsingAdjacentWalls(angle, speed, allowHoles: true, topDown: true);
}
