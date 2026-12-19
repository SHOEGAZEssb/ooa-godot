using static Oracles.OracleGraphicsData;
using static Oracles.OracleTileRenderer;

namespace Oracles;

internal enum SaveOption { Noclip, RoomId, Hud, Shader }
internal enum ScreenShader { None, GameBoyColor, Lcd, GameBoy }
internal readonly record struct SaveOptions(bool Noclip, bool Overlay, bool HudBottom, ScreenShader Shader);

/// <summary>Original save actions with an experimental Options entry outside game over.</summary>
public partial class SaveQuitScreen : Node2D
{
    [Export] public string AssetRoot { get; set; } = string.Empty;

    private const int SaveErrorZIndex = 1;
    // share only immutable artwork. Keep the shader row separate from the
    // eight combinations of boolean settings.
    private static readonly Dictionary<string, (Texture2D Standard, Texture2D GameOver, Texture2D[] Options, Texture2D[] ShaderRows)>
        SharedBackgrounds = new(StringComparer.Ordinal);
    static SaveQuitScreen() => OracleGraphicsCache.RegisterApplicationCache(SharedBackgrounds.Clear);
    private Texture2D _standardBackground = null!;
    private Texture2D _gameOverBackground = null!;
    private Texture2D _background = null!;
    private Image _fileSprites = null!;
    private Color[,] _spritePalette = null!;
    private IReadOnlyDictionary<string, IReadOnlyList<MenuOamPart>> _fileOam = null!;
    private Label _saveError = null!;
    private int _delayCounter;
    private Texture2D[] _optionsBackgrounds = null!;
    private Texture2D[] _shaderRows = null!;
    private ScreenShader _shader;

    public bool OptionsOpen { get; private set; }
    public int OptionsCursor { get; private set; }
    internal SaveOption SelectedOption => (SaveOption)OptionsCursor;

    public int Cursor { get; private set; }
    public bool IsGameOver { get; private set; }
    public bool SaveErrorVisible => _saveError.Visible;
    internal ulong BackgroundPixelHash =>
        OracleGraphicsCache.PixelHash(_background.GetImage());
    internal bool BackgroundIsOpaque
    {
        get
        {
            using Image image = _background.GetImage();
            for (int y = 0; y < image.GetHeight(); y++)
            for (int x = 0; x < image.GetWidth(); x++)
            {
                if (image.GetPixel(x, y).A < 0.99f)
                    return false;
            }
            return true;
        }
    }
    public int DelayCounter
    {
        get => _delayCounter;
        set
        {
            _delayCounter = Math.Max(0, value);
            QueueRedraw();
        }
    }

    private bool _resourcesPrepared;
    public override void _Ready()
    {
        foreach (bool _ in PrepareResources()) { }
    }

    internal System.Collections.Generic.IEnumerable<bool> PrepareResources()
    {
        if (_resourcesPrepared) yield break;
        _fileSprites = LoadPng(AssetRoot + "menu/spr_fileselect_decorations.png");
        _spritePalette = LoadPalette(AssetRoot + "menu/palette_file_sprites.bin");
        _fileOam = FileMenuPresentation.LoadOam(AssetRoot);
        if (SharedBackgrounds.TryGetValue(AssetRoot, out var shared))
        {
            _standardBackground = shared.Standard;
            _gameOverBackground = shared.GameOver;
            _optionsBackgrounds = shared.Options;
            _shaderRows = shared.ShaderRows;
        }
        else
        {
            var presentation = new NativeMenuPresentation(AssetRoot);
            using Texture2D template = presentation.BuildBackground(gameOver: false);
            yield return false;
            _gameOverBackground = presentation.BuildBackground(gameOver: true);
            yield return false;
            using (Image original = template.GetImage())
            {
                _optionsBackgrounds = new Texture2D[8];
                for (int i = 0; i < _optionsBackgrounds.Length; i++)
                {
                    _optionsBackgrounds[i] = presentation.BuildOptions(
                        original, (i & 1) != 0, (i & 2) != 0, (i & 4) != 0);
                    yield return false;
                }
                _shaderRows = Enum.GetValues<ScreenShader>()
                    .Select(shader => presentation.BuildShaderRow(original, shader)).ToArray();
                _standardBackground = presentation.BuildSave(original);
            }
            SharedBackgrounds[AssetRoot] = (_standardBackground, _gameOverBackground, _optionsBackgrounds, _shaderRows);
        }
        _background = _standardBackground;
        _saveError = new Label
        {
            Text = "SAVE FAILED\nCHECK STORAGE\nA/B: RETRY",
            Position = new Vector2(24, 43),
            Size = new Vector2(112, 58),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Visible = false,
            ZIndex = SaveErrorZIndex
        };
        AddChild(_saveError);
        _resourcesPrepared = true;
    }

    public void Open(bool gameOver = false)
    {
        IsGameOver = gameOver;
        OptionsOpen = false;
        _background = gameOver
            ? _gameOverBackground
            : _standardBackground;
        Cursor = 0;
        DelayCounter = 0;
        _saveError.Visible = false;
        Visible = true;
        QueueRedraw();
    }

    public void Close()
    {
        Visible = false;
        OptionsOpen = false;
        IsGameOver = false;
        _background = _standardBackground;
        DelayCounter = 0;
        _saveError.Visible = false;
    }

    public bool Move(int direction)
    {
        if (OptionsOpen)
        {
            int option = OptionsCursor + Math.Sign(direction);
            if (option is < 0 or > (int)SaveOption.Shader)
                return false;
            OptionsCursor = option;
            QueueRedraw();
            return true;
        }
        int next = Cursor + Math.Sign(direction);
        if (next < 0 || next > (IsGameOver ? 2 : 3))
            return false;
        Cursor = next;
        QueueRedraw();
        return true;
    }

    internal void OpenOptions()
    {
        OptionsOpen = true;
        OptionsCursor = 0;
        QueueRedraw();
    }

    internal void RefreshOptions(SaveOptions options)
    {
        Texture2D next = _optionsBackgrounds[(options.Noclip ? 1 : 0) | (options.Overlay ? 2 : 0) | (options.HudBottom ? 4 : 0)];
        if (_background == next && _shader == options.Shader)
            return;
        _background = next;
        _shader = options.Shader;
        QueueRedraw();
    }

    internal void CloseOptions()
    {
        OptionsOpen = false;
        _background = _standardBackground;
        QueueRedraw();
    }

    public void ShowSaveError()
    {
        _saveError.Visible = true;
        QueueRedraw();
    }

    public void ClearSaveError()
    {
        _saveError.Visible = false;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (!Visible)
            return;
        DrawTexture(_background, Vector2.Zero);
        if (OptionsOpen)
            DrawTexture(_shaderRows[(int)_shader], new Vector2(0, NativeMenuPresentation.ShaderRowTop));
        FileMenuPresentation.DrawDecorations(
            this, _fileSprites, _spritePalette, _fileOam["decorations"]);
        if (!SaveErrorVisible && (DelayCounter & 0x04) == 0)
        {
            MenuOamPart acorn =
                _fileOam["save-quit-acorn"][0];
            OracleTileRenderer.DrawOamTile(
                this,
                _fileSprites,
                0x20,
                acorn.Tile,
                acorn.Attributes & 0x07,
                FileMenuPresentation.OamScreenPosition(
                    acorn, yOffset: (OptionsOpen ? OptionsCursor : Cursor) * 24 - (IsGameOver ? 0 : 8)),
                (acorn.Attributes & 0x20) != 0,
                (acorn.Attributes & 0x40) != 0,
                _spritePalette,
                inverted: false);
        }
    }



}
