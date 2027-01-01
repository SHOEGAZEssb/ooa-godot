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

    // Execute the same native scroll phase fixture already used in the full
    // motion tests. Geometry and unique graphics are shared source inputs;
    // no clone camera, projection, or scroll frame enters this reference.
    private static ScrollRom CreateDrawScroll(OracleGame game, OracleRoomData source, OracleRoomData destination,
        Vector2I direction, Vector2 start)
    {
        var graphics = new ScreenTransitionGraphicsDatabase(source.AssetRoot);
        int Unique(OracleRoomData room) => graphics.ForTileset(room.TilesetId,room.TilesetStateModifier).Unique |
            (room.LoadsUniqueGraphicsAfterScroll?0x80:0);
        bool large=source.Width>160;
        start=DrawScrollBoundary(source,direction,start);
        var scroll=new ScrollRom(large,OracleObjectMath.StrictCardinalDirectionIndex(direction),
            (int)(start.X*256),(int)(start.Y*256),Unique(destination),Unique(source),game);
        int y=game==OracleGame.Ages?0xffaa:0xffa8;
        var camera=DrawScrollBoundaryCamera(source,direction,start);
        scroll.Word(y,(int)camera.Y);
        scroll.Word(y+2,(int)camera.X);
        return scroll;
    }

    private static Vector2 DrawScrollBoundary(OracleRoomData source, Vector2I direction, Vector2 start)
    {
        // Original screenTransitionState2 clamps the high coordinate before
        // entering scroll state3. Keep the supplied perpendicular and low bytes.
        if(direction.X!=0) start.X=(direction.X<0?6:source.Width-6)+start.X-Mathf.Floor(start.X);
        else start.Y=(direction.Y<0?6:source.Height-7)+start.Y-Mathf.Floor(start.Y);
        return start;
    }
    private static Vector2 DrawScrollBoundaryCamera(OracleRoomData source,Vector2I direction,Vector2 start)
    {
        start=DrawScrollBoundary(source,direction,start);
        return new(Math.Clamp((int)start.X-80,0,source.Width-160),
            Math.Clamp((int)start.Y-64,0,source.Height-128));
    }

    private static void AdvanceReferenceCompanionScrollDraw(ScrollRom? scroll, Func<int, byte> read, Action<int, byte> write)
    {
        if (scroll is null || scroll[0xcd04]==2 || (read(0xd100)&3)!=2 || (read(0xd11a)&0x80)==0) return;
        write(0xd11a,NativeScrollDrawFlags(OracleGame.Ages,read(0xd100),read(0xd11a),
            new Vector2(read(0xd10d),read(0xd10b)),scroll.CameraOrigin,0xd100));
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
