namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedScrollDrawBoundaryRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        foreach (int address in new[] { 0xd240, 0xd100 })
        foreach (byte enabled in new byte[] { 1, 2, 3, 0x81, 0x82, 0x83 })
        foreach (int x in new[] { -280, -25, -24, -23, 0, 159, 182, 183, 184, 440 })
        foreach (int y in new[] { -304, -49, -48, -47, 0, 127, 158, 159, 160, 416 })
        {
            byte flags = address == 0xd100 ? (byte)0xc0 : (byte)0x82;
            int nativeFlags = NativeScrollDrawFlags(game, enabled, flags, new Vector2(0x70, 0x68),
                new Vector2(0x70 - x, 0x68 - y), address);
            bool outgoing = (enabled & 3) == 2;
            int expected = outgoing && !OracleObjectMath.IsInsideScrollDrawBoundary(new Vector2(x, y)) ? 0 : flags;
            FailIf(nativeFlags != expected,
                $"{game}: native draw boundary ({x},{y}), slot ${address:x4} enabled ${enabled:x2}: {expected:x2}/{nativeFlags:x2}.");
        }
    }

    // The logic-only scroll fixtures do not execute drawAllSprites. Feed
    // their measured outgoing projection to the original draw routine,
    // which owns the visible byte even for SPECIALOBJECT $d1.
    private void AdvanceReferenceCompanionScrollDraw(Func<int, byte> read, Action<int, byte> write)
    {
        if (!_transitions.ScrollActive || (read(0xd100) & 3) != 2 || (read(0xd11a) & 0x80) == 0) return;
        var outgoing = SomariaPrivate<List<IRoomEntity>>(_entities, "_outgoingEntities");
        var owner = outgoing.OfType<INativeSpecialObjectRoomEntity>().SingleOrDefault(_entities.IsSpecialObjectOwner);
        if (owner?.PresentationNode is not TransitionOffsetNode2D node) return;
        Vector2 effectiveCameraOrigin = -_entities.ToScreen(node.TransitionDrawOffset);
        write(0xd11a, NativeScrollDrawFlags(OracleGame.Ages, read(0xd100), read(0xd11a),
            new Vector2(read(0xd10d), read(0xd10b)), effectiveCameraOrigin, 0xd100));
    }

    private static byte NativeScrollDrawFlags(OracleGame game, byte enabled, byte flags,
        Vector2 nativePosition, Vector2 effectiveCameraOrigin, int address = 0xd240)
    {
        const int yh = 0x0b, xh = 0x0d, visible = 0x1a;
        var native = new LinkCollisionRom(bankedStack: true, game: game);
        int cameraY = game == OracleGame.Ages ? 0xffaa : 0xffa8;
        native[0xff8a] = 1; // outgoing coordinates already use the effective camera origin.
        native[address] = enabled;
        native[address + yh] = (byte)nativePosition.Y; native[address + xh] = (byte)nativePosition.X;
        native[address + visible] = flags;
        native.Word(cameraY, (int)effectiveCameraOrigin.Y);
        native.Word(cameraY + 2, (int)effectiveCameraOrigin.X);
        native.Call(game == OracleGame.Ages ? 0x0fc1 : 0x0f8f, bank: 0,
            objectPage: address >> 8, dataAddress: address + yh);
        return native[address + visible];
    }
}
