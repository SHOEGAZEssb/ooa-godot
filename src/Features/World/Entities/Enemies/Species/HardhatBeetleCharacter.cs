
namespace Oracles;

/// <summary>
/// ENEMY_HARDHAT_BEETLE $4d:$00. It continuously tracks Link at SPEED_60,
/// cannot enter holes, and converts sword collisions into recoil without
/// losing health.
/// </summary>
internal partial class HardhatBeetleCharacter : EnemyCharacter, ITerrainShadowSource
{
    int? ITerrainShadowSource.TerrainShadowZHigh => !InitializationPending ? 0 : null;
    internal override bool InitializationPending => !_initialized;
    internal override bool CollisionEnabled => _initialized && base.CollisionEnabled;
    private EnemyTerrainMovement _movement = null!;
    private bool _initialized;
    private OracleRandom _random = null!;
    private int _angle;
    private bool _hookHitPending;

    internal ImportedEnemyDefinition Record { get; private set; }
    internal bool Initialized => _initialized;
    internal int Angle => _angle;
    internal void DeleteForRoomEvent() => Finish();

    internal void Initialize(
        ImportedEnemyDefinition record,
        OracleRoomData room,
        Vector2 position, OracleRandom random)
    {
        AssetRoot = record.AssetRoot;
        Record = record;
        _random = random;
        Dictionary<int, Color[]>? palettes = null;
        if (record.Id == AgesEnemyId.HarmlessHardhatBeetle)
        {
            var source = OracleGraphicsData.LoadPalette(AssetRoot + "objects/harmless_beetle_palette.bin", 1, 6);
            var colors = new Color[4];
            for (int shade = 0; shade < 4; shade++) colors[shade] = source[6, shade];
            palettes = new() { [6] = colors };
        }
        InitializeEnemy(
            position,
            EnemyCharacterConfiguration.FromImported(record), paletteOverrides: palettes, deferNativeInitialization: true);
        _movement = new EnemyTerrainMovement(this, room);
        ConfigureSwordKnockback(
            room,
            EnemyKnockbackMotion.Terrain,
            checksHazards: true,
            nativeSpeed: () => CommonEnemyBehavior.Shared.HardhatSpeed.Value);
        Visible = false;
    }

    internal void PrepareForScreenTransition()
    {
        if (_initialized) return;
        ConsumeNativeStandardInit(_random);
        _initialized = true;
        ZIndex = ObjectDrawPriority.BehindLinkZIndex; // ecom_setSpeedAndState8AndVisible: visiblec2.
        Visible = true;
    }

    internal void UpdateFrame(Vector2 linkPosition)
    {
        if (_hookHitPending)
        {
            // enemyCode4d checks hazards, then returns on JUST_HIT. The
            // common post-update advances invincibility, but not recoil.
            _hookHitPending = false;
            if (CheckHazards()) return;
            AdvanceInvincibilityCounter();
            return;
        }
        if (IsDead)
            return;
        if (BeginFrame())
            return;
        if (CheckHazards())
            return;
        if (!_initialized)
        {
            PrepareForScreenTransition();
            return;
        }

        _angle = OracleObjectMovement.Shared.RelativeAngle(
            OracleObjectMath.ToPixelPosition(Position),
            OracleObjectMath.ToPixelPosition(linkPosition));
        _movement.MoveUsingAdjacentWalls(
            _angle,
            CommonEnemyBehavior.Shared.HardhatSpeed.Value,
            allowHoles: false,
            topDown: false);
        AdvanceAnimation();
    }

    internal bool TakeBumpHit(Vector2 sourcePosition, int damage)
    {
        _ = sourcePosition;
        _ = damage;
        return !IsDead && CollisionEnabled && InvincibilityCounter == 0;
    }

    internal bool TakeSwitchHookHit(Vector2 linkPosition)
    {
        if (!TakeBumpHit(linkPosition, 0)) return false;
        // ENEMYDMG_$14: no health loss, -$15 invincibility, $0b recoil.
        ApplySwordBump(linkPosition, EnemyKnockbackStrength.Normal);
        _hookHitPending = true;
        return true;
    }

    internal override bool TakeBurnHit(int damage)
    {
        _ = damage;
        return false;
    }
}
