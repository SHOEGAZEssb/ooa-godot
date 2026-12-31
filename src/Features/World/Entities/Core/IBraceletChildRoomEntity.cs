namespace Oracles;

// reserved ITEM C follows Link and item parents. Its related object retains
// its own native category and update gates.
internal interface IBraceletChildRoomEntity
{
    bool ReservedBraceletChildActive { get; }
    NativeBraceletThrow? NativeThrow => null;
    NativeBraceletChildMotion? NativeMotion => NativeThrow is { } motion
        ? new(motion.Initialized, motion.Position, motion.ZFixed, motion.Angle,
            motion.Speed, motion.SpeedZ, motion.Gravity) : null;
    void WriteReservedBraceletAngle(int angle);
    void UpdateBraceletChild(Player player, bool frozen = false);
}

// Actual physical child motion, distinct from the related object's high-byte copies.
internal readonly record struct NativeBraceletChildMotion(bool Initialized, Vector2 Position,
    int ZFixed, int Angle, int Speed, int SpeedZ, int Gravity);
