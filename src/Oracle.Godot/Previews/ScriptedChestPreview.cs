using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

internal sealed record DoorwayPreviewSetup(RoomEntry Entry, RoomCollision Collision, RoomTerrain Terrain, Texture2D Background,
    DoorwayPlacement Placement, DoorwayCapture Proof, ActorMotion Motion, PositionedEnemyPlacement[] Enemies, FixedKeeseCapture Keese);

/// <summary>Development viewport for a source-backed scripted chest.</summary>
public partial class ScriptedChestPreview : Node2D
{
    private static readonly (StringName Action, DPad Button)[] Directions =
    [
        ("ui_right", DPad.Right), ("ui_left", DPad.Left), ("ui_up", DPad.Up), ("ui_down", DPad.Down),
    ];

    private ScriptedChestAcquisition _chest = null!;
    private RoomTileState _tiles = null!;
    private RoomTerrain _terrain = null!;
    private GroundWalking _walking = null!;
    private NativeTextbox _box = null!;
    private RoomEntry _entry;
    private Game _game;
    private string _title = "";
    private WalkingPosition _position;
    private RoomCamera _camera;
    private Texture2D _background = null!, _open = null!, _treasure = null!;
    private RoomEntry _destination;
    private RoomTerrain _destinationTerrain = null!;
    private RoomCollision _destinationCollision = null!;
    private Texture2D _destinationBackground = null!;
    private DirectRoomLanding _landing;
    private readonly DirectRoomFade _fade = new();
    private readonly ColorRect _fadeOverlay = new();
    private int _fadeFrame;
    private bool _returned;
    private bool _showcaseReturn;
    private TreasureReturnCapture _returnProof = null!;
    private Texture2D[] _presentation = [];
    private readonly ItemInventory _inventory = new();
    private readonly LinkSwordSwing _sword = new();
    private Texture2D[,] _swordPoses = null!;
    private EquipReturnCapture _equipmentProof = null!;
    private bool _showcaseEquip;
    private RoomEntry _caveEntrance;
    private RoomCollision _entranceCollision = null!;
    private RoomTerrain _entranceTerrain = null!;
    private Texture2D _entranceBackground = null!;
    private DoorwayCapture _doorwayProof = null!;
    private RoomDoorway _doorway = null!;
    private int _doorwayFacing;
    private bool _showcaseEntrance;
    private bool _showcaseKeese;
    private KeeseFlock _entranceKeese = null!;
    private OracleRandom _entranceRandom = null!;
    private FixedKeeseCapture _keeseProof = null!;
    private Texture2D[] _keesePoses = [];
    private int _keeseFrame;
    private int _afterEntry;
    private Texture2D[,] _link = null!;
    private LinkWalkPose _pose = null!;
    private readonly Dictionary<int, Texture2D> _text = [];
    private ScriptedChestCapture? _capture;
    private bool _showcase;
    private bool _opened;
    private byte _tile;
    private int _frames;

    internal void Initialize(Game game, RoomEntry entry, GroundWalking walking, RoomCollision collision, RoomTerrain terrain, RoomLayout layout,
        ScriptedChestRecipe recipe, ScriptedChestCapture capture, NativeTextbox box, LinkWalkSprite link,
        Texture2D background, string title, bool check, bool showcase, bool showcaseReturn,
        RoomEntry destination, RoomCollision destinationCollision, RoomTerrain destinationTerrain, Texture2D destinationBackground,
        TreasureReturnCapture returnProof, EquipReturnCapture equipmentProof, LinkSwordArtwork sword, bool showcaseEquip,
        DoorwayPreviewSetup entrance, bool showcaseEntrance, bool showcaseKeese)
    {
        (_game, _entry, _walking, _terrain, _box, _background, _showcase, _tile) =
            (game, entry, walking, terrain, box, background, showcase, recipe.Tile);
        _title = title;
        (_equipmentProof, _showcaseEquip) = (equipmentProof, showcaseEquip);
        (_caveEntrance, _entranceCollision, _entranceTerrain, _entranceBackground, _doorwayProof, _doorwayFacing, _showcaseEntrance) =
            (entrance.Entry, entrance.Collision, entrance.Terrain, entrance.Background, entrance.Proof, entrance.Placement.Facing, showcaseEntrance);
        _showcaseKeese = showcaseKeese;
        _doorway = new RoomDoorway(entrance.Placement, suppressed: true);
        _keeseProof = entrance.Keese;
        _entranceRandom = new OracleRandom(entrance.Keese.Seed);
        _entranceKeese = new KeeseFlock(entrance.Motion, entrance.Collision, _entranceRandom, entrance.Enemies);
        _keesePoses = entrance.Keese.Poses.Select(pixels => Texture(pixels, KeeseArtwork.Size, KeeseArtwork.Size, Image.Format.Rgba8)).ToArray();
        _capture = check || showcase || showcaseReturn || showcaseEquip || showcaseEntrance || showcaseKeese ? capture : null;
        (_destination, _destinationCollision, _destinationTerrain, _destinationBackground, _landing, _returnProof, _showcaseReturn) =
            (destination, destinationCollision, destinationTerrain, destinationBackground, recipe.Return, returnProof, showcaseReturn);
        _presentation = Enumerable.Range(0, returnProof.PoseCount)
            .Select(i => Texture(returnProof.Pose(i), TreasureReturnCapture.Size, TreasureReturnCapture.Size, Image.Format.Rgba8)).ToArray();
        _fadeOverlay.Size = new Vector2(RoomBackground.Width, RoomBackground.Height);
        _fadeOverlay.MouseFilter = Control.MouseFilterEnum.Ignore;
        _fadeOverlay.Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
        _fadeOverlay.Visible = false;
        AddChild(_fadeOverlay);
        _tiles = new RoomTileState(collision);
        _tiles.Replace(recipe.Tile, layout.TileAt(recipe.Tile & 15, recipe.Tile >> 4), collision.Tiles[recipe.Tile]);
        _chest = new ScriptedChestAcquisition(_tiles, recipe, _inventory);
        _position = new WalkingPosition(0x7800, (ushort)(_capture is null ? 0x5800 : 0x3200));
        _camera = RoomCamera.CenterAt(_position, background.GetWidth(), background.GetHeight());
        _open = Texture(capture.OpenTile, 16, 16, Image.Format.Rgb8);
        _treasure = Texture(capture.Sprite, ScriptedChestCapture.SpriteSize, ScriptedChestCapture.SpriteSize, Image.Format.Rgba8);
        _pose = new LinkWalkPose(link, 0);
        _link = new Texture2D[4, link.FrameCount];
        for (var direction = 0; direction < 4; direction++)
        for (var frame = 0; frame < link.FrameCount; frame++)
            _link[direction, frame] = Texture(link.RenderRgba(direction, frame), LinkWalkSprite.Size, LinkWalkSprite.Size, Image.Format.Rgba8);
        _swordPoses = new Texture2D[4, 4];
        for (var direction = 0; direction < 4; direction++)
        for (var phase = 0; phase < 4; phase++)
            _swordPoses[direction, phase] = Texture(sword.RenderRgba(direction, phase),
                LinkSwordArtwork.Size, LinkSwordArtwork.Size, Image.Format.Rgba8);
        Bind("chest_confirm", Key.Z, JoyButton.A);
        Bind("chest_back", Key.X, JoyButton.B);
    }

    private static void Bind(StringName action, Key key, JoyButton button)
    {
        if (InputMap.HasAction(action))
            return;
        InputMap.AddAction(action);
        InputMap.ActionAddEvent(action, new InputEventKey { PhysicalKeycode = key });
        InputMap.ActionAddEvent(action, new InputEventJoypadButton { ButtonIndex = button });
    }

    public override void _PhysicsProcess(double delta)
    {
        try { Advance(); }
        catch (InvalidDataException error)
        {
            GD.PushError(error.Message);
            GetTree().Quit(1);
        }
    }

    private void Advance()
    {
        _frames++;
        var confirm = Input.IsActionJustPressed("chest_confirm");
        var heldItems = (Input.IsActionPressed("chest_confirm") ? ItemButtons.A : ItemButtons.None) |
            (Input.IsActionPressed("chest_back") ? ItemButtons.B : ItemButtons.None);
        if (!_returned || !_fade.Complete)
            _sword.Tick(_inventory.IsHeld(InventoryItem.Sword, heldItems), available: false);
        if (_box.IsOpen)
        {
            if (_showcase && _box.AwaitsInput)
            {
                GD.Print("NATIVE_SCRIPTED_CHEST_ON_SCREEN");
                SetPhysicsProcess(false);
            }
            else
            {
                _box.Tick(confirm || Input.IsActionJustPressed("chest_back") ||
                    (_capture is not null && _box.AwaitsInput), frameCounter: _frames);
                if (!_box.IsOpen)
                {
                    _chest.CloseText();
                    if (_capture is not null)
                        GD.Print($"NATIVE_SCRIPTED_CHEST_OK updates={ScriptedChestCapture.Frames}");
                }
            }
            QueueRedraw();
            return;
        }

        if (_chest.WarpRequested && !_fade.Complete)
        {
            AdvanceFade();
            return;
        }

        if (_doorway.BlocksControl)
        {
            AdvanceDoorway();
            return;
        }

        var walls = _walking.ScanWalls(_position, _tiles.Collisions);
        if (!_returned)
            _chest.Tick(_position, (byte)_pose.Direction, walls, confirm || (_capture is not null && !_opened));
        if (_capture is not null && _chest.PresentationAge is not null && !_returned)
            _returnProof.VerifyPresentation(_chest);
        if (!_opened && _chest.Open)
        {
            _opened = true;
            GD.Print($"SCRIPTED_CHEST_OPEN x={_position.X:x4} y={_position.Y:x4}");
        }
        if (_capture is { Complete: false } proof)
            proof.VerifyTick(_chest);
        if (_chest.Text is not null)
            _box.Open();
        if (_returned || !_chest.BlocksControl && _capture is null)
        {
            var buttons = DPad.None;
            var checkingEntrance = _capture is not null && _returned && _equipmentProof.Complete && !_doorwayProof.Complete;
            if (_doorway.Loaded && _capture is not null)
                buttons = _afterEntry < 106 ? DPad.Up : DPad.None;
            else if (checkingEntrance)
                (buttons, heldItems) = (_doorwayProof.Input, ItemButtons.None);
            else if (_capture is not null && _returned)
                (buttons, heldItems) = (_equipmentProof.Direction, _equipmentProof.Buttons);
            else
                foreach (var (action, mask) in Directions)
                    if (Input.IsActionPressed(action))
                        buttons |= mask;
            var started = _sword.Tick(_inventory.IsHeld(InventoryItem.Sword, heldItems),
                available: _returned && _inventory.Level(InventoryItem.Sword) != 0);
            var angle = _sword.Active && !started ? (byte)0xff : _walking.AngleFor(buttons);
            if ((angle & 0x80) == 0)
                _position = _walking.MoveInRoom(_entry.Layout.Index, large: !_returned || _doorway.Loaded, outdoors: _returned && !_doorway.Loaded,
                    _tiles.Collisions, _position, angle, out walls, _terrain).Position;
            _pose.Tick(angle, false, buttons, walls);
            if (started)
                GD.Print($"EQUIPPED_SWORD_SWING x={_position.X:x4} y={_position.Y:x4}");
            if (_returned && !_doorway.Loaded && !_sword.Active)
                _doorway.TryRequest(_position, _tiles.Collisions);
            if (checkingEntrance)
                _doorwayProof.Verify(_entry.Layout.Index, _position, _pose.Direction, _doorway.BlocksControl);
            else if (_capture is not null && _returned && !_doorway.Loaded)
            {
                _equipmentProof.Verify(_inventory, _position, _pose.Direction, _sword.Active);
                if (_showcaseEquip && _sword.Active && _sword.Phase == 2)
                {
                    GD.Print("NATIVE_EQUIPPED_SWORD_ON_SCREEN");
                    SetPhysicsProcess(false);
                }
                else if (_equipmentProof.Complete)
                {
                    GD.Print("NATIVE_EQUIPPED_SWORD_OK slot=B level=1");
                }
            }
        }
        _camera = _camera.Follow(_position, _background.GetWidth(), _background.GetHeight());
        if (_doorway.Loaded)
        {
            AdvanceKeese();
            _afterEntry++;
            if (_showcaseKeese && _keeseFrame == 216)
            {
                GD.Print($"NATIVE_FIXED_KEESE_ON_SCREEN x={_position.X:x4} y={_position.Y:x4}");
                SetPhysicsProcess(false);
            }
            else if (_capture is not null && _keeseFrame == _keeseProof.Frames)
            {
                GD.Print($"NATIVE_FIXED_KEESE_OK actors={_entranceKeese.Actors.Count} updates={_keeseFrame}");
                GetTree().Quit();
            }
        }
        QueueRedraw();
    }

    private void AdvanceKeese()
    {
        _entranceKeese.Tick(_keeseFrame);
        if (_capture is not null && _keeseFrame < _keeseProof.Frames)
            _keeseProof.Verify(_keeseFrame, _entranceKeese, _entranceRandom);
        _keeseFrame++;
    }

    private void AdvanceDoorway()
    {
        var loaded = _doorway.Loaded;
        _position = _doorway.Tick(_position);
        if (!loaded && _doorway.Loaded)
        {
            (_entry, _tiles, _terrain, _background) = (_caveEntrance,
                new RoomTileState(_entranceCollision), _entranceTerrain, _entranceBackground);
            _pose.Reset(_doorwayFacing);
            _camera = RoomCamera.CenterAt(_position, _background.GetWidth(), _background.GetHeight());
        }
        else if (_doorway.Loaded)
            _pose.Tick(_doorway.BlocksControl ? (byte)(_doorwayFacing << 3) : (byte)0xff, scrolling: false);
        _camera = _camera.Follow(_position, _background.GetWidth(), _background.GetHeight());
        if (_doorway.Loaded)
            AdvanceKeese();
        QueueRedraw();
        if (_capture is null)
            return;
        _doorwayProof.Verify(_entry.Layout.Index, _position, _pose.Direction, _doorway.BlocksControl);
        if (!_doorwayProof.Complete)
            return;
        if (_inventory.B != InventoryItem.Sword || _inventory.Level(InventoryItem.Sword) != 1)
            throw new InvalidDataException("Re-entering the cave lost the equipped sword.");
        GD.Print("NATIVE_CAVE_ENTRY_OK room=0404 x=7800 y=9500 slot=B");
        if (_showcaseEntrance)
            SetPhysicsProcess(false);
    }

    private void AdvanceFade()
    {
        _fade.Tick();
        if (_capture is not null)
            _returnProof.VerifyFade(_fade, ++_fadeFrame);
        _fadeOverlay.Color = new Color(1, 1, 1, _fade.WhiteAmount / 31f);
        _fadeOverlay.Visible = !_fade.Complete;
        if (_fade.Landed && !_returned)
        {
            _returned = true;
            (_entry, _tiles, _terrain, _background, _position) = (_destination,
                new RoomTileState(_destinationCollision), _destinationTerrain, _destinationBackground, _landing.Position);
            _camera = RoomCamera.CenterAt(_position, _background.GetWidth(), _background.GetHeight());
            _pose.Reset(_landing.Facing);
        }
        QueueRedraw();
        if (!_fade.Complete || _capture is null)
            return;
        if (_position != new WalkingPosition(0x4800, 0x5800) || _pose.Direction != 2 || _entry.Layout.Index != 0xd4 ||
            _chest.GrantedTreasure != 5 || _chest.RoomFlags != 0x20)
            throw new InvalidDataException("The scripted sword return did not match the native position and inventory.");
        GD.Print($"NATIVE_SCRIPTED_RETURN_OK room={_entry.Layout.Index:x2} fade={_fadeFrame} flags={_chest.RoomFlags:x2}");
        if (_showcaseReturn)
            SetPhysicsProcess(false);
    }

    public override void _Draw()
    {
        var screen = new Rect2(0, 0, RoomBackground.Width, RoomBackground.Height);
        var camera = new Vector2(_camera.X, _camera.Y);
        DrawTextureRectRegion(_background, screen, new Rect2(camera, screen.Size));
        if (!_returned && _chest.Open)
            Clip(_open, new Vector2((_tile & 15) * 16, _tile & 0xf0) - camera);
        if (!_returned && _chest.Visible)
            Clip(_treasure, Pixel(_chest.TreasurePosition) + new Vector2(-12, 4));
        if (!_returned && _chest.PresentationAge is int age)
            Clip(_presentation[_returnProof.PoseAt(age)], Pixel(_position) + new Vector2(-32, -16));
        else if (_sword.Active)
            Clip(_swordPoses[_pose.Direction, _sword.Phase], Pixel(_position) - Vector2.One * LinkSwordArtwork.Anchor);
        else
            Clip(_link[_pose.Direction, _pose.Frame], Pixel(_position) - Vector2.One * (LinkWalkSprite.Size / 2));
        if (_doorway.Loaded)
            foreach (var actor in _entranceKeese.Actors)
                if (actor.Visible)
                    Clip(_keesePoses[actor.Pose], Pixel(actor.Position) - Vector2.One * (KeeseArtwork.Size / 2));
        if (_box.ImageIndex is { } index)
        {
            if (!_text.TryGetValue(index, out var panel))
                _text[index] = panel = Texture(_box.RenderRgb(index), NativeTextbox.Width, NativeTextbox.Height, Image.Format.Rgb8);
            DrawTexture(panel, new Vector2(_box.Left, _box.Top));
        }
        var location = _doorway.Loaded ? "Hero's Cave • Entrance room" : _returned ? "Holodrum • Cave exit" : _title;
        DrawString(ThemeDB.FallbackFont, new Vector2(0, -8), $"{_game} • {location}", fontSize: 12);
        var label = _doorway.Loaded ? "Four Keese • Wooden Sword on B" : _returned ? "Wooden Sword on B • X to swing" :
            _box.AwaitsInput ? "Z / X to continue" : _box.IsOpen || _chest.PresentationAge is not null ? " " :
            "Arrow keys / D-pad • Z to open the chest";
        DrawString(ThemeDB.FallbackFont, new Vector2(0, screen.Size.Y + 15), label, fontSize: 10);
        Vector2 Pixel(WalkingPosition p) => new Vector2(p.X >> 8, p.Y >> 8) - camera;
        void Clip(Texture2D t, Vector2 at)
        {
            var rect = new Rect2(at, t.GetSize()).Intersection(screen);
            if (rect.HasArea())
                DrawTextureRectRegion(t, rect, new Rect2(rect.Position - at, rect.Size));
        }
    }

    private static Texture2D Texture(ReadOnlySpan<byte> pixels, int width, int height, Image.Format format)
    {
        using var image = Image.CreateFromData(width, height, false, format, pixels.ToArray());
        return ImageTexture.CreateFromImage(image);
    }
}
