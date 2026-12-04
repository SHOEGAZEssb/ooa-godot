using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

public partial class LogicalRoomWalkPreview
{
    private enum GalePrompt { None, Warp, GoBack }
    private GalePrompt _galePrompt;
    private GaleTravelMenu? _galeDepartureMap;
    private int _galeChoice;
    private Texture2D[] _galePoses = [];
    private Texture2D[] _galeMarkers = [];
    private Texture2D[] _galeExit = [];
    private readonly Dictionary<byte, Texture2D[]> _galeChoices = [];

    internal void EnableImportedGale(GaleTravelCatalog destinations, EmberSeedRules seedRules, Stream artwork)
    {
        using var reader = new BinaryReader(artwork, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(5).AsSpan().SequenceEqual("ORGV\x02"u8) || reader.ReadByte() != (byte)_game)
            throw new InvalidDataException("Invalid Gale Seed presentation.");
        _galePoses = Enumerable.Range(0, 5).Select(_ => ReadSprite(24, 24)).ToArray();
        _galeMarkers = Enumerable.Range(0, 4).Select(_ => ReadSprite(8, 16)).ToArray();
        _galeExit = ReadChoice();
        var choices = reader.ReadByte();
        for (var index = 0; index < choices; index++)
            _galeChoices.Add(reader.ReadByte(), ReadChoice());
        if (choices is < 1 or > 8 || artwork.ReadByte() != -1)
            throw new InvalidDataException("Unexpected Gale Seed presentation length.");
        _walk.EnableGaleTravel(destinations, seedRules);

        Texture2D ReadSprite(int width, int height)
        {
            var bytes = reader.ReadBytes(width * height * 4);
            if (bytes.Length != width * height * 4)
                throw new InvalidDataException("Truncated Gale Seed sprite.");
            using var image = Image.CreateFromData(width, height, false, Image.Format.Rgba8, bytes);
            return ImageTexture.CreateFromImage(image);
        }

        Texture2D[] ReadChoice() => [ReadRgbTexture(reader, 144, 40), ReadRgbTexture(reader, 144, 40)];
    }

    internal void EquipFixtureGaleSeeds(IEnumerable<byte> visits)
    {
        if (_galePoses.Length == 0 || _worldMapArt is null)
            throw new InvalidDataException("Generate the native Gale Seed and overworld map artwork first.");
        _walk.Inventory.Grant(InventoryItem.SeedSatchel, 1);
        _walk.SelectSatchelSeed(SatchelSeed.Gale);
        _walk.SetGaleSeeds(2);
        foreach (var room in visits)
            _walk.SeedRoomFlags(new(0, room), DungeonMapRules.VisitedFlag);
    }

    private bool TickGaleMap()
    {
        if (_walk.GaleMenu is not { } menu)
            return false;
        if (_overworldMap is null)
        {
            _overworldMap = _walk.OpenOverworldMap();
            GD.Print($"LOGICAL_ROOM_GALE_OPEN {_game} {_walk.Room.Address} cursor={menu.Selected.Room.Index:x2} seeds={_walk.GaleSeeds}");
        }
        var pressA = Input.IsActionJustPressed(ItemA);
        var pressB = Input.IsActionJustPressed(ItemB);
        var direction = Directions.FirstOrDefault(input => Input.IsActionJustPressed(input.Action)).Button;
        if (_galePrompt == GalePrompt.None)
        {
            if (pressA || pressB)
            {
                _galePrompt = pressB ? GalePrompt.GoBack : GalePrompt.Warp;
                _galeChoice = 0;
            }
            else if (menu.Move(direction))
                GD.Print($"LOGICAL_ROOM_GALE_CURSOR {_game} room={menu.Selected.Room.Index:x2}");
        }
        else if (pressA)
        {
            if (_galePrompt == GalePrompt.Warp && _galeChoice == 0 && _walk.ConfirmGaleDestination())
            {
                _galeDepartureMap = menu;
                GD.Print($"LOGICAL_ROOM_GALE_DEPART {_game} room={menu.Selected.Room.Index:x2} tile={menu.Selected.LandingTile:x2}");
            }
            else if (_galePrompt == GalePrompt.GoBack && _galeChoice == 1)
            {
                _walk.CancelGaleTravel();
                _overworldMap = null;
            }
            _galePrompt = GalePrompt.None;
        }
        else if (direction != DPad.None)
            _galeChoice ^= 1;
        QueueRedraw();
        return true;
    }

    private bool KeepGaleDepartureMap()
    {
        if (_galeDepartureMap is null)
            return false;
        if (_walk.GaleDeparting)
            return true;
        _galeDepartureMap = null;
        _overworldMap = null;
        return false;
    }

    private void DrawGaleSeed(Vector2 origin, Action<Texture2D, Vector2> draw)
    {
        if (_galePoses.Length == 0 || _walk.GaleSeed is not { } seed || seed.Phase == GaleSeedPhase.ChoosingDestination)
            return;
        var pose = _galePoses[seed.Phase == GaleSeedPhase.Falling ? 0 : 1 + (_walk.Frame >> 2 & 3)];
        var point = origin + new Vector2(seed.Position.X >> 8, (seed.Position.Y >> 8) + (seed.Z >> 8));
        draw(pose, point - pose.GetSize() / 2);
    }
}
