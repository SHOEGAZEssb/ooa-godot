namespace Oracles;

// ITEM_PUNCH is an invisible physical weapon in w1WeaponItem ($d600).
// The parent controls Link's animation; the item owns its four admitted
// visits and its post-object sword-arc geometry independently.
internal static class NativePunchWeapon
{
    internal const int Address = NativeWeaponSlot.Address;
    internal static bool Active(OracleRuntimeState memory) =>
        NativeWeaponSlot.Active(memory, ItemId.Punch);
    internal static bool Expert(OracleRuntimeState memory) => (Read(memory, 2) & 1) != 0;
    internal static int Damage(OracleRuntimeState memory) => -unchecked((sbyte)Read(memory, 0x28));
    internal static int Z(OracleRuntimeState memory) => unchecked((sbyte)Read(memory, 0x0f));

    internal static void Allocate(OracleRuntimeState memory, NativeItemChildPose pose, bool expert)
    {
        NativeWeaponSlot.Allocate(memory, ItemId.Punch, expert ? 1 : 0, 1, pose);
    }

    // Returns true only on the native state-zero visit, for its sound/tile hit.
    internal static bool Advance(OracleRuntimeState memory, NativeItemAttributes attributes, bool frozen)
    {
        if (!Active(memory)) return false;
        if (Read(memory, 4) == 0)
        {
            bool expert = Expert(memory);
            Write(memory, 0x24, attributes.CollisionType + (expert ? 1 : 0));
            Write(memory, 0x26, expert ? 6 : attributes.RadiusY);
            Write(memory, 0x27, expert ? 6 : attributes.RadiusX);
            Write(memory, 0x28, attributes.Damage - (expert ? 3 : 0));
            Write(memory, 0x29, attributes.Health);
            Write(memory, 0x3a, attributes.Damage);
            Write(memory, 0x3c, 0xff);
            Write(memory, 4, 1);
            Write(memory, 6, 4);
            return true;
        }
        if (!frozen)
        {
            int remaining = Read(memory, 6) - 1;
            Write(memory, 6, remaining);
            if (remaining == 0) Clear(memory);
        }
        return false;
    }

    // itemInitializeFromLinkPosition writes only high XYZ, retaining the
    // subpixels copied by itemCreateChild. The collision arc is imported.
    internal static Rect2 Publish(OracleRuntimeState memory, SwordArc arc,
        Vector2 linkPosition, int raisedFloor, int linkZ)
    {
        Vector2 pixel = OracleObjectMath.ToPixelPosition(linkPosition);
        int x = ((int)pixel.X + arc.OffsetX) & 0xff;
        int y = ((int)pixel.Y + arc.OffsetY + raisedFloor) & 0xff;
        Write(memory, 0x26, arc.RadiusY);
        Write(memory, 0x27, arc.RadiusX);
        Write(memory, 0x0b, y);
        Write(memory, 0x0d, x);
        Write(memory, 0x0f, linkZ - 2);
        return new Rect2(new Vector2(x - arc.RadiusX, y - arc.RadiusY),
            new Vector2(arc.RadiusX * 2, arc.RadiusY * 2));
    }

    internal static void Clear(OracleRuntimeState memory)
    {
        NativeWeaponSlot.Clear(memory, ItemId.Punch);
    }

    private static int Read(OracleRuntimeState memory, int offset) => NativeWeaponSlot.Read(memory, offset);
    private static void Write(OracleRuntimeState memory, int offset, int value) =>
        NativeWeaponSlot.Write(memory, offset, value);
}
