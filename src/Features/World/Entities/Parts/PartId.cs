namespace Oracles;

/// <summary>Part dispatch IDs are independent of enemy and interaction IDs.</summary>
public static class PartId
{
    public const int ItemDrop = 0x01;
    public const int EnemyDestroyed = 0x02;
    // constants/common/parts.s: PART_ORB
    public const int Orb = 0x03;
    public const int BossDeathExplosion = 0x04;
    public const int Switch = 0x05;
    public const int LightableTorch = 0x06;
    // constants/common/parts.s: PART_SHADOW
    public const int Shadow = 0x07;
    // constants/common/parts.s: PART_BLUE_ENERGY_BEAD
    public const int BlueEnergyBead = 0x53;
    public const int DarkRoomHandler = 0x08;
    // constants/common/parts.s: PART_BUTTON
    public const int Button = 0x09;
    // constants/common/parts.s: PART_MOVING_ORB
    public const int MovingOrb = 0x0b;
    // constants/common/parts.s: PART_DETECTION_HELPER
    public const int DetectionHelper = 0x0e;
    // constants/common/parts.s: PART_RESPAWNABLE_BUSH
    public const int RespawnableBush = 0x0f;
    public const int SeedOnTree = 0x10;
    // constants/common/parts.s: PART_OWL_STATUE
    public const int OwlStatue = 0x13;
    // constants/common/parts.s: PART_GASHA_TREE
    public const int GashaTree = 0x17;
    public const int OctorokProjectile = 0x18;
    // constants/common/parts.s: PART_ZORA_FIRE
    public const int ZoraFire = 0x19;
    // constants/common/parts.s: PART_ENEMY_ARROW
    public const int EnemyArrow = 0x1a;
    // constants/common/parts.s: PART_ENEMY_SWORD
    public const int EnemySword = 0x1d;
    // constants/common/parts.s: PART_DEKU_SCRUB_PROJECTILE
    public const int DekuScrubProjectile = 0x1e;
    // constants/common/parts.s: PART_WIZZROBE_PROJECTILE
    public const int WizzrobeProjectile = 0x1f;
    // constants/common/parts.s: PART_MOBLIN_BOOMERANG
    public const int MoblinBoomerang = 0x21;
    // constants/common/parts.s: PART_FALLING_FIRE
    public const int FallingFire = 0x23;
    // constants/common/parts.s: PART_SMALL_FAIRY
    public const int SmallFairy = 0x28;
    // constants/common/parts.s: PART_GOPONGA_PROJECTILE
    public const int GopongaProjectile = 0x31;
    // constants/common/parts.s: PART_WALL_ARROW_SHOOTER
    public const int WallArrowShooter = 0x25;
    public const int Lightning = 0x27;
    // constants/ages/parts.s: PART_ROTATABLE_SEED_THING
    public const int RotatableSeedThing = 0x33;
    // constants/ages/parts.s: PART_CANDLE_FLAME
    public const int CandleFlame = 0x36;
    // constants/ages/parts.s: PART_KING_MOBLIN_BOMB and PART_BOMB
    public const int KingMoblinBomb = 0x3f;
    public const int Bomb = 0x47;
    // constants/ages/parts.s: PART_SHADOW_HAG_SHADOW
    public const int ShadowHagShadow = 0x41;
    // constants/ages/parts.s: PART_TINGLE_BALLOON
    public const int TingleBalloon = 0x44;
    // constants/ages/parts.s: PART_TRIFORCE_STONE
    public const int TriforceStone = 0x5a;
}
