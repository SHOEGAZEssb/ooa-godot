namespace Oracles;

// ITEM_SHOOTER's visible weapon child is distinct from its parent and the
// dynamic seed projectile. seedShooter.s owns state zero and the post pass.
internal static class NativeShooterWeapon
{
    internal static bool Active(OracleRuntimeState memory) => NativeWeaponSlot.Active(memory, ItemId.Shooter);

    internal static void Allocate(OracleRuntimeState memory, NativeItemChildPose pose)
    {
        NativeWeaponSlot.Allocate(memory, ItemId.Shooter, 0, 3, pose);
        // itemCreateChild attaches the reserved child to ParentItem2.
        NativeWeaponSlot.Write(memory, 0x18, 0);
        NativeWeaponSlot.Write(memory, 0x19, 0xd2);
    }

    internal static void Advance(OracleRuntimeState memory, NativeItemAttributes attributes)
    {
        if (!Active(memory) || NativeWeaponSlot.Read(memory, 4) != 0) return;
        NativeWeaponSlot.Write(memory, 0x24, attributes.CollisionType);
        NativeWeaponSlot.Write(memory, 0x26, attributes.RadiusY);
        NativeWeaponSlot.Write(memory, 0x27, attributes.RadiusX);
        NativeWeaponSlot.Write(memory, 0x28, attributes.Damage);
        NativeWeaponSlot.Write(memory, 0x29, attributes.Health);
        NativeWeaponSlot.Write(memory, 0x1a, 0x81);
        NativeWeaponSlot.Write(memory, 0x30, 0xff);
        NativeWeaponSlot.Write(memory, 4, 1);
    }

    internal static void Publish(OracleRuntimeState memory, Vector2 position, int raisedFloor, int zHigh)
    {
        if (!Active(memory)) return;
        // itemCode0fPost checks relatedObj1.id before copying the high XYZ.
        if (memory.ReadWramByte(0xd201) != ItemId.Shooter)
        {
            Clear(memory);
            return;
        }
        NativeWeaponSlot.Write(memory, 0x26, 0);
        NativeWeaponSlot.Write(memory, 0x27, 0);
        NativeWeaponSlot.Write(memory, 0x0b, OracleObjectPosition.HighByte(position.Y) + raisedFloor);
        NativeWeaponSlot.Write(memory, 0x0d, OracleObjectPosition.HighByte(position.X));
        NativeWeaponSlot.Write(memory, 0x0f, zHigh);
        int angle = memory.ReadWramByte(0xd209);
        if (angle == NativeWeaponSlot.Read(memory, 0x30)) return;
        NativeWeaponSlot.Write(memory, 0x30, angle);
        // data/itemAnimations.s item0fAnimations: eight static $7f/$00 poses.
        NativeWeaponSlot.Write(memory, 0x20, 0x7f);
        NativeWeaponSlot.Write(memory, 0x21, 0);
    }

    internal static void Clear(OracleRuntimeState memory) => NativeWeaponSlot.Clear(memory, ItemId.Shooter);
}
