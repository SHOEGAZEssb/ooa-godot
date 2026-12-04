using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

public partial class LogicalRoomWalkPreview
{
    private RingArtwork? _ringArt;
    private NativeTextbox? _ringBox;
    private Func<string, string, Stream?>? _ringAsset;
    private StatusBarArt? _ringHud;
    private readonly Dictionary<ushort, Texture2D> _ringGiftPoses = [];
    private (string? Key, RingAppraisalStage? Stage) _ringTextState;
    private readonly Dictionary<string, NativeTextbox> _ringTexts = [];
    private byte _ringPreviousKeys;
    private int _ringChoice;
    private bool _ringChoosing;

    private sealed record RingArtwork(Texture2D Shell, Texture2D[] Rings, Texture2D[] Digits, Texture2D Cursor,
        Texture2D Arrow, Texture2D[] Actors, Texture2D Select, IReadOnlyDictionary<string, Texture2D[]> Choices);

    internal void EnableImportedRings(RoomObjectCatalog objects, byte mode, Stream stream,
        Func<string, string, Stream?> asset, StatusBarArt? hud)
    {
        using var reader = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(5).AsSpan().SequenceEqual("ORVE\x01"u8) || reader.ReadByte() != (byte)_game)
            throw new InvalidDataException("Invalid ring appraisal artwork.");
        var shell = ReadRgbTexture(reader, 160, 144);
        var rings = Enumerable.Range(0, 65).Select(_ => ReadRgbTexture(reader, 16, 16)).ToArray();
        var digits = Enumerable.Range(0, 4).Select(_ => ReadRgbTexture(reader, 8, 8)).ToArray();
        var cursor = ReadObject(reader, 8, 16);
        var arrow = ReadObject(reader, 8, 16);
        var actors = Enumerable.Range(0, 3).Select(_ => ReadObject(reader, 48, 48)).ToArray();
        if (stream.ReadByte() >= 0)
            throw new InvalidDataException("Extra ring artwork data.");
        using var selectStream = asset("ring-select", "rgb") ?? throw new InvalidDataException("Missing native ring selection text.");
        using var select = new BinaryReader(selectStream);
        var selection = ReadRgbTexture(select, NativeTextbox.Width, NativeTextbox.Height);
        _ringArt = new(shell, rings, digits, cursor, arrow, actors, selection, new Dictionary<string, Texture2D[]>
        {
            ["ring-welcome"] = ReadChoices("ring-welcome", "ortc", "ORTC\x01"u8, 3),
            ["ring-fee"] = ReadChoices("ring-fee", "orcp", "ORCP\x01"u8, 2),
            ["ring-free"] = ReadChoices("ring-free", "orcp", "ORCP\x01"u8, 2),
            ["ring-npc-3000"] = ReadChoices("ring-npc-3000", "orcp", "ORCP\x01"u8, 2),
            ["ring-npc-303a"] = ReadChoices("ring-npc-303a", "orcp", "ORCP\x01"u8, 2),
        });
        using var list = asset("ring-list", "orbl") ?? throw new InvalidDataException("Missing native ring box menu artwork.");
        ReadRingListArtwork(list);
        using var gifts = asset("ring-gifts", "orrg") ?? throw new InvalidDataException("Missing native ring gift poses.");
        using var giftReader = new BinaryReader(gifts);
        if (!giftReader.ReadBytes(5).AsSpan().SequenceEqual("ORRG\x01"u8))
            throw new InvalidDataException("Invalid ring gift artwork.");
        for (var index = 0; index < 2; index++)
            _ringGiftPoses.Add((ushort)(0x400 + giftReader.ReadByte()), ReadObject(giftReader, 48, 48));
        if (gifts.ReadByte() >= 0)
            throw new InvalidDataException("Extra ring gift artwork.");
        (_ringAsset, _ringHud) = (asset, hud);
        _walk.EnableRingCounter(objects, mode);

        Texture2D[] ReadChoices(string name, string extension, ReadOnlySpan<byte> signature, int count)
        {
            using var source = asset(name, extension) ?? throw new InvalidDataException($"Missing native {name} choices.");
            using var input = new BinaryReader(source);
            if (!input.ReadBytes(5).AsSpan().SequenceEqual(signature))
                throw new InvalidDataException("Invalid ring choice artwork.");
            return Enumerable.Range(0, count).Select(_ => ReadRgbTexture(input, NativeTextbox.Width, NativeTextbox.Height)).ToArray();
        }
    }

    private static Texture2D ReadObject(BinaryReader input, int width, int height)
    {
        var bytes = input.ReadBytes(width * height * 4);
        if (bytes.Length != width * height * 4)
            throw new InvalidDataException("Incomplete ring artwork sprite.");
        using var image = Image.CreateFromData(width, height, false, Image.Format.Rgba8, bytes);
        return ImageTexture.CreateFromImage(image);
    }

    internal void SeedRingCounterFixture(bool duplicate)
    {
        if (_walk.RingCounter is null)
            throw new InvalidDataException("This fixture needs a native room with a ring counter.");
        _walk.SeedRingAppraisal(duplicate);
    }

    private bool TickRingCounterText(DPad directions, ItemButtons items)
    {
        var keys = (byte)((byte)directions | (byte)items);
        var pressed = (byte)(keys & ~_ringPreviousKeys);
        _ringPreviousKeys = keys;
        if (_walk.RingCounter is not { Active: true } counter)
        {
            _ringTextState = default;
            _ringBox = null;
            _listRing = 0xff;
            _listText = null;
            return false;
        }

        if (counter.List is { } list)
        {
            _ringTextState = default;
            _ringBox = null;
            TickRingList(list, pressed);
            return false;
        }
        var menu = counter.Appraisal;
        var choose = counter.Choice is not null || menu?.Stage == RingAppraisalStage.Confirm;
        var key = menu?.Stage switch
        {
            RingAppraisalStage.Name => $"ring-name-{menu.SelectedRing:x2}",
            RingAppraisalStage.Confirm => menu.Text == 0x3011 ? "ring-free" : "ring-fee",
            RingAppraisalStage.SelectRing when menu.Text == 0x3004 => null,
            RingAppraisalStage.Closed => null,
            not null => $"ring-text-{menu.Text:x4}",
            _ when counter.Choice == 0x3003 => "ring-welcome",
            _ when (counter.Choice ?? counter.Text) is ushort text => $"ring-npc-{text:x4}",
            _ => null,
        };
        var spec = (key, menu?.Stage);
        if (_ringTextState != spec)
        {
            _ringTextState = spec;
            _ringChoice = 0;
            _ringChoosing = false;
            _ringBox = key is null ? null : GetRingText(key, (byte)(menu?.Text ?? counter.Choice ?? counter.Text ?? 0));
            _ringBox?.Open();
            GD.Print($"LOGICAL_ROOM_RING {_game} {_walk.Room.Address} stage={menu?.Stage} " +
                $"text={menu?.Text ?? counter.Choice ?? counter.Text:x4} balance={_walk.Rupees} " +
                $"pending={_walk.Rings.Rings.Count} inspected={_walk.RingCollection.AppraisalCount}");
        }

        var a = (pressed & 1) != 0;
        var b = (pressed & 2) != 0;
        var movement = (DPad)(pressed & 0xf0);
        if (_ringBox is { IsOpen: true } box)
        {
            box.Tick(a || b, movement != DPad.None, _walk.Frame);
            if (box.IsOpen)
                return false;
            _ringChoosing = choose;
            return !choose;
        }
        if (_ringChoosing)
        {
            var threeChoices = counter.Choice == 0x3003;
            if (a)
            {
                _ringChoosing = false;
                if (menu is null)
                    counter.Choose((byte)_ringChoice);
                else
                    menu.Confirm(_ringChoice == 0);
            }
            else if (b)
                _ringChoice = threeChoices ? 2 : 1;
            else if (threeChoices)
            {
                if (movement is DPad.Up or DPad.Down)
                    _ringChoice = _ringChoice == 2 ? 0 : 2;
                else if (movement is DPad.Left or DPad.Right)
                    _ringChoice = _ringChoice == 0 ? 1 : 0;
            }
            else if (movement is DPad.Left or DPad.Right)
                _ringChoice ^= 1;
        }
        else if (menu is { Stage: RingAppraisalStage.SelectRing })
        {
            if (b)
                menu.Cancel();
            else if (a)
                menu.Select();
            else if (Input.IsActionJustPressed(MapAction))
                menu.NextPage();
            else
                menu.Move(movement);
        }
        return false;
    }

    private NativeTextbox GetRingText(string key, byte text)
    {
        if (_ringTexts.TryGetValue(key, out var existing))
            return existing;
        using var file = _ringAsset?.Invoke(key, "ordg") ?? throw new InvalidDataException($"Missing native text {key}.");
        return _ringTexts[key] = NativeTextbox.Read(file, text, playSound: PlayTextboxCommand);
    }

    private Texture2D? RingGiftPose() => _walk.RingCounter?.Text is ushort text && _ringGiftPoses.TryGetValue(text, out var pose)
        ? pose : null;

    private void DrawRingCounter(Vector2 origin, Action<Texture2D, Vector2> draw)
    {
        if (_ringArt is not { } art || _walk.RingCounter is not { } counter || _walk.Scrolling is not null)
            return;
        foreach (var actor in counter.Actors)
        {
            var index = actor.Subtype switch { 0 => 0, 1 => 1, 6 => 2, _ => -1 };
            if (index >= 0)
                draw(art.Actors[index], origin + new Vector2(actor.X - 24, actor.Y - 24));
        }
        if (counter.Appraisal is null && counter.List is null)
            DrawRingText(0, draw, art);
    }

    private void DrawRingText(int offsetY, Action<Texture2D, Vector2> draw, RingArtwork art)
    {
        if (_ringBox is not { } box)
            return;
        var position = new Vector2(box.Left, box.Top + offsetY);
        if (_ringChoosing && _ringTextState.Key is { } key && art.Choices.TryGetValue(key, out var choices))
            draw(choices[_ringChoice], position);
        else if (box.ImageIndex is int index)
            draw(TextboxTexture(box, index), position);
    }

    private bool DrawRingMenu()
    {
        if (_ringArt is not { } art)
            return false;
        if (_walk.RingCounter?.List is { } list)
            return DrawRingList(list, art);
        if (_walk.RingCounter?.Appraisal is not { } menu)
            return false;
        DrawTexture(art.Shell, Vector2.Zero);
        DrawStartupPresentation(Vector2.Zero, _ringHud);
        for (var index = 0; index < menu.Slots.Length; index++)
        {
            var ring = menu.Slots[index];
            if (ring != 0xff)
                DrawTexture(art.Rings[Math.Min((int)ring, 0x40)], new Vector2(16 + 16 * (index % 8), 32 + 24 * (index / 8)));
        }
        DrawTexture(art.Digits[menu.Page], new(120, 80));
        DrawTexture(art.Digits[menu.Pages - 1], new(136, 80));
        if (menu.Pages > 1)
        {
            DrawTexture(art.Arrow, new(4, 44));
            DrawSetTransform(new Vector2(156, 44), scale: new Vector2(-1, 1));
            DrawTexture(art.Arrow, Vector2.Zero);
            DrawSetTransform(MenuScreenOffset);
        }
        if ((_walk.Frame & 8) == 0)
            DrawTexture(art.Cursor, new(20 + 16 * (menu.Cursor % 8), 46 + 24 * (menu.Cursor / 8)));
        if (menu.Stage == RingAppraisalStage.SelectRing && _ringTextState.Key is null)
            DrawTexture(art.Select, new(8, 96));
        else
            DrawRingText(16, DrawAt, art);
        return true;

        void DrawAt(Texture2D sprite, Vector2 position) => DrawTexture(sprite, position);
    }
}
