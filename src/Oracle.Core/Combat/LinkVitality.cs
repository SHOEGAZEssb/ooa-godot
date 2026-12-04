namespace Oracle.Core;

public enum EnemyContact : byte { Body, Sword, Projectile }

/// <summary>Values queued by the enemy/body or sword collision pass after movement.</summary>
public readonly record struct LinkHit(byte RawDamage, byte Direction, byte Invulnerability,
    byte Knockback, EnemyContact Source);

/// <summary>Health, queued collision damage, and Link's protection and knockback clocks.</summary>
public sealed class LinkVitality
{
    private const int BaseHealth = 12;
    public int Health { get; private set; } = BaseHealth;
    public int MaxHealth { get; private set; } = BaseHealth;
    public bool HasPotion { get; private set; }

    internal void HoldPotion(bool held = true) => HasPotion = held;

    internal void RestoreHealth(int health, int maximum)
    {
        if (maximum < BaseHealth || maximum > 80 || maximum % 4 != 0 || health <= 0 || health > maximum)
            throw new InvalidDataException("Invalid saved health.");
        (Health, MaxHealth) = (health, maximum);
        (PendingDamage, Invulnerability, KnockbackAngle, Knockback) = (0, 0, 0, 0);
    }

    /// <summary>Apply a normal recovery item without exceeding the current health capacity.</summary>
    internal void Heal(byte amount)
    {
        if (Health > 0)
            Health = Math.Min(Health + amount, MaxHealth);
    }
    internal void Refill() => Health = MaxHealth;

    internal void GrantHeartContainer()
    {
        MaxHealth += 4;
        Refill();
    }

    public byte PendingDamage { get; private set; }
    public int Invulnerability { get; private set; }
    public byte KnockbackAngle { get; private set; }
    public int Knockback { get; private set; }
    private bool _contactSuppressed;
    public bool CanBeHit => !_contactSuppressed && Health > 0 && PendingDamage == 0 && Invulnerability == 0 && Knockback == 0;

    internal void SuppressContact(bool suppressed) => _contactSuppressed = suppressed;

    public bool QueueHit(LinkHit hit)
    {
        if (!CanBeHit)
            return false;

        PendingDamage = hit.RawDamage;
        Invulnerability = hit.Invulnerability;
        Knockback = hit.Knockback;
        KnockbackAngle = hit.Direction;
        return true;
    }

    public void ApplyWeaponRecoil(byte direction, byte ticks)
    {
        Knockback = Math.Max(Knockback, ticks);
        KnockbackAngle = direction;
    }

    internal void ApplyShieldRecoil(byte direction, byte ticks, byte protection)
    {
        ApplyWeaponRecoil(direction, ticks);
        Invulnerability = Math.Max(Invulnerability, protection);
    }

    internal void ApplyBombRecoil(byte direction)
    {
        PendingDamage = BombBlast.Damage;
        Invulnerability = 16;
        ApplyWeaponRecoil(direction, 12);
        ApplyPendingDamage();
    }

    // Native Link state $08 returns to standing with the non-flashing -8 clock.
    internal void ProtectAfterCutscene() => Invulnerability = Math.Max(Invulnerability, 8);

    // The native disable-input command starts the non-flashing -128 clock.
    internal void ProtectDuringSceneLock()
    {
        Invulnerability = 128;
        Knockback = 0;
    }

    public void BeginTick(bool applyQueuedDamage = true)
    {
        if (applyQueuedDamage)
            ApplyPendingDamage();

        if (Invulnerability > 0)
            Invulnerability--;
    }

    // Terrain damage is applied before the same update's knockback. The original
    // decrements the 40-update protection after Link runs, leaving 39 on the hit update.
    internal void ApplySpikeHit(byte direction)
    {
        if (Health == 0)
            return;
        PendingDamage = unchecked((byte)(PendingDamage - 4));
        Invulnerability = 39;
        Knockback += 10;
        KnockbackAngle = direction;
        ApplyPendingDamage();
    }

    private void ApplyPendingDamage()
    {
        if (PendingDamage == 0)
            return;
        // Native damage bytes are negated in half-health-unit increments.
        Health = Math.Max(0, Health - (256 - PendingDamage) / 2);
        if (Health == 0 && HasPotion)
        {
            HasPotion = false;
            Refill();
        }
        PendingDamage = 0;
    }

    public WalkingPosition ApplyKnockback(GroundWalking walking, WalkingPosition position, byte adjacentWalls)
    {
        if (Knockback == 0)
            return position;
        Knockback--;
        return walking.StepKnockback(position, KnockbackAngle, adjacentWalls).Position;
    }

    /// <summary>Side-view recoil is horizontal and counts down twice as fast while airborne.</summary>
    internal WalkingPosition ApplySideViewKnockback(GroundWalking walking, WalkingPosition position, byte adjacentWalls, bool airborne)
    {
        if (Knockback == 0)
            return position;

        var decrement = airborne ? 2 : 1;
        if (Knockback < decrement)
        {
            Knockback = 0;
            return position;
        }

        Knockback -= decrement;
        KnockbackAngle = SideViewWalking.HorizontalAngle(KnockbackAngle);
        return walking.StepKnockback(position, KnockbackAngle, adjacentWalls).Position;
    }

    /// <summary>Advance recoil and clamp Link within the active room.</summary>
    public WalkingPosition ApplyRoomKnockback(Game game, byte room, bool large, bool outdoors,
        GroundWalking walking, WalkingPosition position, byte adjacentWalls)
    {
        var pushed = ApplyKnockback(walking, position, adjacentWalls);
        return RoomBoundary.Check(game, room, large, outdoors, pushed, 0xff, delay: 0, knockback: true).Position;
    }

    internal void BeginTerrainHazard(int protection)
    {
        Invulnerability = protection;
        Knockback = 0;
        PendingDamage = 0;
    }

    internal void TakeTerrainRespawnDamage()
    {
        Health = Math.Max(0, Health - 2);
        Invulnerability = 59; // Native initial value $3c, decremented in this update.
        Knockback = 0;
        PendingDamage = 0;
    }
}
