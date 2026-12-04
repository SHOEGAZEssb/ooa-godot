using System.IO.Compression;
using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

public partial class LogicalRoomWalkPreview
{
    private RingEquipmentMenu? _ringEquipment;
    private Texture2D[] _ringEquipmentShells = [];
    private Texture2D? _wornRingMark, _ringEquipmentCursor;
    private StatusBarArt? _ringEquipmentHud;
    private Func<byte, Stream?>? _ringInventoryText;
    private Texture2D[] _ringTextFrames = [];
    private ushort[] _ringTextDurations = [];
    private byte? _hoveredEquipmentRing;
    private int _ringTextFrame, _ringTextAge, _ringEquipmentFrame;

    internal void EnableRingEquipment(RingEquipmentRules rules, Stream artwork, StatusBarArt? hud, Func<byte, Stream?> nativeText)
    {
        if (_equipmentMenu is null)
            return;
        using var reader = new BinaryReader(artwork, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(5).AsSpan().SequenceEqual("OREA\x02"u8) || reader.ReadByte() != (byte)_game)
            throw new InvalidDataException("Invalid Ring Box Item Screen art.");
        _ringEquipmentShells = Enumerable.Range(0, 4).Select(_ => ReadRgbTexture(reader, 160, 128)).ToArray();
        _wornRingMark = ReadObject(reader, 8, 16);
        _ringEquipmentCursor = ReadObject(reader, 8, 16);
        if (artwork.ReadByte() >= 0)
            throw new InvalidDataException("Trailing Ring Box Item Screen art.");
        (_ringEquipmentHud, _ringInventoryText) = (hud, nativeText);
        _ringEquipment = new(_walk.RingBox, rules);
        Bind(MapAction, Key.M, JoyButton.Back);
    }

    internal void SeedRingEquipment()
    {
        if (_ringEquipment is null)
            throw new InvalidDataException("This fixture needs the native Item Screen.");
        _walk.SeedFixtureRing(0x1a);
    }

    private void TickRingEquipment(RingEquipmentMenu menu, DPad directions, ItemButtons items)
    {
        var before = menu.Active;
        var cursor = menu.Cursor;
        menu.Tick(directions, items);
        if (before != menu.Active || cursor != menu.Cursor)
            GD.Print($"LOGICAL_ROOM_RING_EQUIPMENT {_game} {_walk.Room.Address} cursor={menu.Cursor:x2} worn={menu.Active ?? 0xff:x2}");
        if (_hoveredEquipmentRing != menu.Hovered)
        {
            _hoveredEquipmentRing = menu.Hovered;
            LoadRingInventoryText(_hoveredEquipmentRing);
        }
        else if (_ringTextFrames.Length != 0 && ++_ringTextAge >= _ringTextDurations[_ringTextFrame])
            (_ringTextFrame, _ringTextAge) = ((_ringTextFrame + 1) % _ringTextFrames.Length, 0);
        _ringEquipmentFrame++;
    }

    private void LoadRingInventoryText(byte? ring)
    {
        (_ringTextFrame, _ringTextAge) = (0, 0);
        _ringTextFrames = [];
        _ringTextDurations = [];
        if (ring is not byte id)
            return;
        using var pack = _ringInventoryText?.Invoke(id);
        if (pack is null)
            return;
        using var header = new BinaryReader(pack, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!header.ReadBytes(5).AsSpan().SequenceEqual("ORIE\x01"u8) || header.ReadByte() != id)
            throw new InvalidDataException("Invalid Ring Box Item Screen scroll strip.");
        var frames = header.ReadUInt16();
        if (frames is 0 or > 256)
            throw new InvalidDataException("Invalid Ring Box text frame count.");
        using var data = new ZLibStream(pack, CompressionMode.Decompress, leaveOpen: true);
        using var reader = new BinaryReader(data);
        _ringTextDurations = Enumerable.Range(0, frames).Select(_ => reader.ReadUInt16()).ToArray();
        _ringTextFrames = Enumerable.Range(0, frames).Select(_ => ReadRgbTexture(reader, 128, 16)).ToArray();
        if (_ringTextDurations.Contains((ushort)0) || data.ReadByte() >= 0)
            throw new InvalidDataException("Invalid Ring Box Item Screen text timing.");
    }

    private bool DrawRingEquipment(RingEquipmentMenu menu)
    {
        DrawTexture(_ringEquipmentShells[menu.Level], new(0, 16));
        DrawStartupPresentation(Vector2.Zero, _ringEquipmentHud);
        if (_ringArt is { } rings)
            for (var index = 0; index < menu.Slots.Length; index++)
            {
                var ring = menu.Slots[index];
                if (ring >= 64)
                    continue;
                DrawTexture(rings.Rings[ring], new(32 + index * 24, 96));
                if (ring == menu.Active)
                    DrawTexture(_wornRingMark!, new(38 + index * 24, 94));
            }
        var (x, y) = menu.CursorPosition;
        if ((_ringEquipmentFrame & 8) == 0)
        {
            var left = x + (menu.Cursor is 0x0f or 0x0e ? 0 : 4);
            var right = x + (menu.Cursor is 0x0f or 0x0e ? 32 : 28);
            var cursorY = y - 16;
            DrawTexture(_ringEquipmentCursor!, new(right, cursorY));
            DrawSetTransform(new Vector2(left + 8, cursorY) + MenuScreenOffset, scale: new Vector2(-1, 1));
            DrawTexture(_ringEquipmentCursor!, Vector2.Zero);
            DrawSetTransform(MenuScreenOffset);
        }
        if (_ringTextFrames.Length != 0)
            DrawTexture(_ringTextFrames[_ringTextFrame], new(16, 120));
        return true;
    }
}
