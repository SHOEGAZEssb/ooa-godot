using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

public partial class LogicalRoomWalkPreview
{
    private RingListArtwork? _listArt;
    private NativeTextbox? _listText;
    private byte _listRing = 0xff;
    private int? _listTextFrame;
    private (int Page, int Cursor, int Slot, bool Selecting, byte FirstSlot)? _observedRingList;

    private sealed record RingListArtwork(Texture2D[] Shells, Texture2D[] Digits, Texture2D Cursor, Texture2D Carried);

    private void ReadRingListArtwork(Stream stream)
    {
        using var reader = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(5).AsSpan().SequenceEqual("ORBL\x01"u8) || reader.ReadByte() != (byte)_game)
            throw new InvalidDataException("Invalid ring box artwork.");
        var shells = Enumerable.Range(0, 3).Select(_ => ReadRgbTexture(reader, 160, 144)).ToArray();
        var digits = Enumerable.Range(0, 10).Select(_ => ReadRgbTexture(reader, 8, 8)).ToArray();
        _listArt = new(shells, digits, ReadObject(reader, 8, 16), ReadObject(reader, 8, 16));
        if (stream.ReadByte() >= 0)
            throw new InvalidDataException("Extra ring collection artwork.");
    }

    private void TickRingList(RingList list, byte pressed)
    {
        list.Input((DPad)(pressed & 0xf0), (pressed & 1) != 0, (pressed & 2) != 0, Input.IsActionJustPressed(MapAction));
        if (list.Closed)
        {
            _observedRingList = null;
            GD.Print($"LOGICAL_ROOM_RING_LIST_CLOSED {_game} {_walk.Room.Address} stored={list.Carried[0]:x2}");
            return;
        }
        var state = (list.Page, list.Cursor, list.BoxIndex, list.SelectingRing, list.Carried[0]);
        if (state != _observedRingList)
        {
            _observedRingList = state;
            GD.Print($"LOGICAL_ROOM_RING_LIST {_game} {_walk.Room.Address} page={list.Page} cursor={list.Cursor} " +
                $"box={list.BoxIndex} selecting={list.SelectingRing} stored={list.Carried[0]:x2}");
        }
        var ring = list.Highlighted;
        if (ring != _listRing)
        {
            _listRing = ring;
            _listTextFrame = null;
            _listText = list.Owns(ring) ? GetRingText($"ring-list-{ring:x2}", 0xc1) : null;
            _listText?.Open();
        }
        if (_listText is { IsOpen: true } box)
        {
            _listTextFrame = box.ImageIndex;
            box.Tick(false, frameCounter: _walk.Frame);
        }
    }

    private bool DrawRingList(RingList list, RingArtwork ring)
    {
        if (_listArt is not { } art)
            return false;
        DrawTexture(art.Shells[list.BoxLevel - 1], Vector2.Zero);
        for (var index = 0; index < list.Carried.Length; index++)
            if (list.Carried[index] is < 64 and var carried)
            {
                DrawTexture(ring.Rings[carried], new(40 + index * 24, 0));
                if (carried == list.Worn && _wornRingMark is { } mark)
                    DrawTexture(mark, new(48 + index * 24, 0));
            }
        for (var index = 0; index < 16; index++)
        {
            var id = (byte)(list.Page * 16 + index);
            if (!list.Owns(id))
                continue;
            var at = new Vector2(16 + 16 * (index % 8), 32 + 24 * (index / 8));
            DrawTexture(ring.Rings[id], at);
            if (list.Carried.Contains(id))
                DrawTexture(art.Carried, at + new Vector2(8, 0));
        }
        var number = list.Highlighted + 1;
        if (number <= 64)
        {
            DrawTexture(art.Digits[number / 10], new(32, 80));
            DrawTexture(art.Digits[number % 10], new(40, 80));
        }
        DrawTexture(ring.Digits[list.Page], new(120, 80));
        if (list.SelectingRing && (_walk.Frame & 8) == 0)
            DrawTexture(ring.Cursor, new(20 + 16 * (list.Cursor % 8), 46 + 24 * (list.Cursor / 8)));
        if (!list.SelectingRing && (_walk.Frame & 8) == 0 || list.SelectingRing)
            DrawTexture(art.Cursor, new(44 + 24 * list.BoxIndex, 14));
        DrawTexture(ring.Arrow, new(4, 44));
        DrawSetTransform(new Vector2(156, 44), scale: new Vector2(-1, 1));
        DrawTexture(ring.Arrow, Vector2.Zero);
        DrawSetTransform(MenuScreenOffset);
        if (_listText is { } text && _listTextFrame is int frame)
            DrawTexture(TextboxTexture(text, frame), new(text.Left, 88));
        return true;
    }
}
