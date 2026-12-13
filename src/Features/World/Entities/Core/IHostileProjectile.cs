
namespace Oracles;

/// <summary>Projectile motion and contact use separate phases of the object pass.</summary>
internal interface IHostileProjectile
{
    /// <summary>Signals retirement to the owning object pool.</summary>
    bool Finished { get; }
    bool InitializationPending { get; }
    /// <summary>Room-space bounds before transition draw offsets.</summary>
    Rect2 CollisionBounds { get; }
    void UpdateFrame(Player player);
    bool DeflectWithSword();
}
