using static Oracles.OracleGraphicsData;
using static Oracles.OracleTileRenderer;

namespace Oracles;

/// <summary>Presents file operations and text entry. The controller owns selection and persistence.</summary>
public partial class MainMenuScreen : Node2D
{

    internal string AssetRoot { get; set; } = string.Empty;
    internal OracleGame Game => OracleAssetPack.GameFor(AssetRoot);
    private Dictionary<string, IReadOnlyList<MenuOamPart>> _fileOam = null!;
    private int[,] _titleLogoSprites = TitleLogoSprites, _pressStartSprites = PressStartSprites;
    private Image? _dinSprites;
    private const int MapStride = 32;
    private static readonly int[,] TitleLogoSprites = {
        {0x48,0x90,0x62,0x06},{0x42,0x8e,0x68,0x06},{0x51,0x7a,0x56,0x04},
        {0x50,0x82,0x74,0x04},{0x58,0x7a,0x6a,0x07},{0x58,0x82,0x6c,0x07},
        {0x58,0x8a,0x6e,0x07},{0x54,0x8a,0x54,0x03},{0x54,0x82,0x52,0x03},
        {0x54,0x7a,0x50,0x03},{0x64,0x7a,0x70,0x03},{0x64,0x82,0x72,0x03},
        {0x64,0x8a,0x70,0x23},{0x40,0x86,0x66,0x06},{0x40,0x7f,0x64,0x06},
        {0x41,0x70,0x60,0x06},{0x55,0x76,0x5a,0x06},{0x44,0x68,0x5e,0x26}
    };
    private static readonly int[,] PressStartSprites = {
        {0x80,0x2c,0x38,0},{0x80,0x34,0x3a,0},{0x80,0x3c,0x3c,0},
        {0x80,0x44,0x3e,0},{0x80,0x4c,0x3e,0},{0x80,0x5c,0x3e,0},
        {0x80,0x64,0x40,0},{0x80,0x6c,0x42,0},{0x80,0x74,0x3a,0},
        {0x80,0x7c,0x40,0}
    };
    private readonly OracleSaveData?[] _slots = new OracleSaveData?[3];
    private Texture2D _title = null!;
    private Texture2D _fileMenu = null!;
    private Texture2D _copyMenu = null!;
    private Texture2D _eraseMenu = null!;
    private Texture2D _newFileMenu = null!;
    private Texture2D[] _nameEntryMenus = null!;
    private Texture2D? _kidNameEntryMenu;
    private bool _enteringKidName;
    private Texture2D _textSpeedMenu = null!;
    private Texture2D _font = null!;
    private Texture2D _fileFont = null!;
    private Texture2D _nameEntryFont = null!;
    private Texture2D _nameKeyboardGlyphFont = null!;
    private Texture2D[] _fileHudTileTextures = null!;
    private Texture2D[] _eraseHudTileTextures = null!;
    private int? _eraseHealth;
    private int _copySource = -1;
    private Image _hudTiles = null!;
    private Image _titleSprites = null!;
    private Image _fileSprites = null!;
    private Image _linkSprites = null!;
    private Image _nayruSprites = null!;
    private Color[,] _titleSpritePalette = null!;
    private Color[,] _fileSpritePalette = null!;
    private Color[,] _fileBgPalette = null!;
    private Color[,] _eraseBgPalette = null!;
    private ShaderMaterial _fadeMaterial = null!;
    private bool _titleBlink = true;
    private bool _actorFrame;
    private string _notice = "";
    private readonly char[] _enteredName = new char[5];
    private readonly char[] _enteredSecret = new char[20];
    private int _secretLength = 5;
    private int _nameEntryPosition;
    private int _nameLowerChoice;
    internal readonly record struct NameCursorPose(int Key, int LowerChoice, int TextPosition, string Text);
    private NameCursorPose? _displayedNameCursor;
    private ReadOnlySpan<char> EnteredText => EnteringSecret ? _enteredSecret.AsSpan(0, _secretLength) : _enteredName;
    internal NameCursorPose DisplayedNameCursor =>
        _displayedNameCursor ?? new(NameCursor, _nameLowerChoice, _nameEntryPosition, new string(EnteredText));
    private SecretEntryDatabase? _secretData;
    private Texture2D? _secretEntryMenu;
    private bool _secretError;
    internal bool EnteringSecret => CurrentPage == Page.SecretEntry;
    internal byte[] EnteredSecret
    {
        get
        {
            byte[] result = new byte[_secretLength];
            for (int index = 0; index < result.Length; index++)
            {
                char character = _enteredSecret[index];
                result[index] = character is ' ' or '\0' ? (byte)0xff :
                    (byte)Array.IndexOf(_secretData!.Glyphs, (byte)character);
            }
            return result;
        }
    }

    public Page CurrentPage { get; private set; }
    public int Cursor { get; private set; }
    public int Choice { get; private set; }
    public int SelectedSlot { get; private set; }
    public int TextSpeed { get; private set; }
    internal bool TextSpeedCursorVisible { get; private set; }
    public int NameCursor { get; private set; }
    internal int NameEntryPosition => _nameEntryPosition;
    internal string RawEnteredName => new(_enteredName);
    public string EnteredName => RawEnteredName.Replace('\0', ' ').TrimEnd(' ');
    public bool SaveErrorVisible { get; private set; }
    internal int WhiteFadeOffset { get; private set; }
    internal bool DisplayedActorFrame => _actorFrame;
    internal bool TitleBlinkVisible => _titleBlink;
    internal int? EraseHealth => _eraseHealth;

    internal bool DeferPreparation { get; set; }
    internal bool ResourcesPrepared { get; private set; }

    public override void _Ready()
    {
        if (!DeferPreparation)
            foreach (bool _ in PrepareResources()) { }
    }

    internal System.Collections.Generic.IEnumerable<bool> PrepareResources()
    {
        if (ResourcesPrepared) yield break;
        _fileOam = FileMenuPresentation.LoadOam(AssetRoot);
        if (Game == OracleGame.Seasons)
        {
            var titleOam = new Dictionary<string, IReadOnlyList<MenuOamPart>>(StringComparer.Ordinal);
            MenuPresentationTable.LoadOamLayouts(AssetRoot + "menu/title_oam.tsv", "Seasons title OAM", titleOam,
                new Dictionary<string,int> { ["logo"] = 18, ["press-start"] = 10 });
            int[,] Parts(IReadOnlyList<MenuOamPart> parts)
            {
                var result = new int[parts.Count,4];
                for (int i=0;i<parts.Count;i++) { result[i,0]=parts[i].Y;result[i,1]=parts[i].X;result[i,2]=parts[i].Tile;result[i,3]=parts[i].Attributes; }
                return result;
            }
            _titleLogoSprites = Parts(titleOam["logo"]); _pressStartSprites = Parts(titleOam["press-start"]);
            _dinSprites = LoadPng(AssetRoot + "gfx/spr_din_1.png");
        }
        _fadeMaterial = FrontendPaletteMaterial.Create();
        Material = _fadeMaterial;
        _titleSprites = LoadPng(AssetRoot + "menu/spr_titlescreen_sprites.png");
        yield return false;
        _fileSprites = LoadPng(AssetRoot + "menu/spr_fileselect_decorations.png");
        yield return false;
        _linkSprites = LoadPng(AssetRoot + "gfx/spr_link.png");
        yield return false;
        _nayruSprites = LoadPng(AssetRoot + "menu/spr_nayru_1.png");
        yield return false;
        _hudTiles = LoadPng(AssetRoot + "gfx/gfx_hud.png");
        yield return false;
        _titleSpritePalette = LoadPalette(AssetRoot + "menu/palette_title_sprites.bin");
        yield return false;
        _fileSpritePalette = LoadPalette(AssetRoot + "menu/palette_file_sprites.bin");
        yield return false;
        _fileBgPalette = LoadPalette(AssetRoot + "menu/palette_file_bg.bin");
        yield return false;
        _eraseBgPalette = LoadPalette(AssetRoot + "menu/palette_file_erase_bg.bin");
        yield return false;
        _font = BuildFontTexture(new Color(0x08 / 31.0f, 0x1f / 31.0f, 0x00));
        yield return false;
        // gfx_font is 1bpp with white glyph pixels and a black background.
        // File-menu palette 6 therefore displays names as white on black.
        _fileFont = BuildFontTexture(_fileBgPalette[6, 0]);
        yield return false;
        // the name buffer's expanded 2bpp tiles use color 3 for the yellow
        // field and color 0 for the glyph, opposite the filename strips.
        _nameEntryFont = BuildFontTexture(_fileBgPalette[5, 0]);
        yield return false;
        _nameKeyboardGlyphFont = BuildFontTexture(_fileSpritePalette[1, 2]);
        yield return false;
        _fileHudTileTextures = BuildHudTileTextures(_fileBgPalette);
        yield return false;
        _eraseHudTileTextures = BuildHudTileTextures(_eraseBgPalette);
        yield return false;
        _title = BuildTitleTexture();
        yield return false;
        _fileMenu = BuildFileMenuTexture();
        yield return false;
        _copyMenu = BuildCopyMenuTexture();
        yield return false;
        _eraseMenu = BuildEraseMenuTexture();
        yield return false;
        _newFileMenu = BuildNewFileMenuTexture();
        yield return false;
        _nameEntryMenus = new Texture2D[3];
        for (int slot = 0; slot < _nameEntryMenus.Length; slot++)
        {
            _nameEntryMenus[slot] = BuildNameEntryTexture(slot);
            yield return false;
        }
        _textSpeedMenu = BuildTextSpeedMenuTexture();
        yield return false;
        ResourcesPrepared = true;
    }

    public override void _Draw()
    {
        if (CurrentPage == Page.Title)
        {
            DrawTexture(_title, Vector2.Zero);
            DrawTitleLogoSprites();
            if (_titleBlink)
                DrawPressStartSprites();
            return;
        }

        Texture2D background = CurrentPage switch
        {
            Page.CopySource or Page.CopyDestination or Page.CopyConfirm => _copyMenu,
            Page.EraseSelect or Page.EraseConfirm => _eraseMenu,
            Page.NewFileOptions => _newFileMenu,
            Page.NameEntry => _enteringKidName ? _kidNameEntryMenu! : _nameEntryMenus[SelectedSlot],
            Page.SecretEntry => _secretEntryMenu!,
            Page.TextSpeed => _textSpeedMenu,
            _ => _fileMenu
        };
        DrawTexture(background, Vector2.Zero);
        switch (CurrentPage)
        {
            case Page.FileSelect: DrawFileSelect(showActorAndSummary: true); break;
            case Page.CopySource: DrawFileSelect(showActorAndSummary: false); break;
            case Page.CopyDestination: DrawFileSelect(showActorAndSummary: false); break;
            case Page.EraseSelect: DrawFileSelect(showActorAndSummary: true); break;
            case Page.NewFileOptions: DrawNewFileOptions(); break;
            case Page.NameEntry: DrawNameEntry(); break;
            case Page.SecretEntry: DrawNameEntry(); break;
            case Page.TextSpeed: DrawTextSpeed(); break;
            case Page.CopyConfirm: DrawConfirm(); break;
            case Page.EraseConfirm: DrawConfirm(); break;
            case Page.Notice: DrawNotice(); break;
        }
        // The file-select decoration OAM is emitted before cursor/actor sprites
        // in the ROM and therefore takes priority where they overlap.
        FileMenuPresentation.DrawDecorations(
            this, _fileSprites, _fileSpritePalette, _fileOam["decorations"]);
        if (SaveErrorVisible)
            DrawNotice();
        if (TextSpeedCursorVisible && CurrentPage is Page.FileSelect or Page.TextSpeed)
            DrawTextSpeedCursor();
    }


    public void SetSlots(OracleSaveData?[] slots)
    {
        Array.Copy(slots, _slots, _slots.Length);
        QueueRedraw();
    }

    public void ShowTitle() { CurrentPage = Page.Title; QueueRedraw(); }
    public void SetTitleBlink(bool visible) { _titleBlink = visible; QueueRedraw(); }
    public void SetActorFrame(bool secondFrame) { _actorFrame = secondFrame; QueueRedraw(); }
    public void SetWhiteFade(float progress) => SetWhiteFade(progress, publish: true);

    internal int DisplayedWhiteFadeOffset { get; private set; }

    internal void SetWhiteFade(float progress, bool publish)
    {
        WhiteFadeOffset = Math.Min(
            31,
            (int)MathF.Floor(
                Math.Clamp(progress, 0.0f, 1.0f) * 32.0f));
        if (publish)
            PublishWhiteFade();
    }

    internal void PublishWhiteFade()
    {
        DisplayedWhiteFadeOffset = WhiteFadeOffset;
        _fadeMaterial.SetShaderParameter("fade_offset", DisplayedWhiteFadeOffset);
        QueueRedraw();
    }
    public void ShowFileSelect() { Cursor = 0; Choice = 0; RestoreFileSelect(); }
    internal void RestoreFileSelect() { CurrentPage = Page.FileSelect; _eraseHealth = null; QueueRedraw(); }
    public void ShowNewFileOptions(int slot) { CurrentPage = Page.NewFileOptions; SelectedSlot = slot; Cursor = 0; QueueRedraw(); }
    public void ShowNameEntry(int slot) => ShowNameEntry(slot, string.Empty);

    internal void ShowNameEntry(int slot, string initialName)
    {
        _enteringKidName = false;
        CurrentPage = Page.NameEntry;
        SelectedSlot = slot;
        Array.Clear(_enteredName);
        int length = Math.Min(initialName.Length, _enteredName.Length);
        for (int index = 0; index < length; index++)
            _enteredName[index] = initialName[index];
        _nameEntryPosition = Math.Min(length, _enteredName.Length - 1);
        _nameLowerChoice = 0;
        NameCursor = 0;
        _displayedNameCursor = null;
        QueueRedraw();
    }

    internal void PublishNameCursor()
    {
        if (CurrentPage is not (Page.NameEntry or Page.SecretEntry))
            return;
        // the name routine prepares the glyph tiles and OAM after input; VBlank publishes both.
        var oldText = _displayedNameCursor?.Text;
        var text = oldText is not null && EnteredText.SequenceEqual(oldText.AsSpan())
            ? oldText : new string(EnteredText);
        var cursor = new NameCursorPose(NameCursor, _nameLowerChoice, _nameEntryPosition, text);
        if (_displayedNameCursor == cursor)
            return;
        _displayedNameCursor = cursor;
        QueueRedraw();
    }
    internal void ShowKidNameEntry(string initialName)
    {
        ShowNameEntry(0, initialName);
        _enteringKidName = true;
        _nameEntryPosition = 0;
        _kidNameEntryMenu ??= BuildNameEntryTexture(-1);
    }
    internal void ShowSecretEntry(int length = 5, int slot = 0, bool retainInput = false)
    {
        if (length is not (5 or 15 or 20)) throw new ArgumentOutOfRangeException(nameof(length));
        ShowNameEntry(slot, string.Empty);
        // func_02_465c retains the file-menu buffer when its length is unchanged.
        if (!retainInput || _secretLength != length) Array.Clear(_enteredSecret);
        _secretLength = length;
        _secretData ??= new SecretEntryDatabase(AssetRoot);
        CurrentPage = Page.SecretEntry;
        ShowSecretError(false);
    }
    internal void ShowSecretError(bool error)
    {
        _secretError = error;
        _secretEntryMenu = BuildNameEntryTexture(0, secret: true, error: error);
        QueueRedraw();
    }
    internal bool SelectSecretLowerOption(int choice)
    {
        bool alreadySelected = NameCursor >= 0x50 && _nameLowerChoice == choice;
        NameCursor = choice == 2 ? 0x57 : 0x5a;
        _nameLowerChoice = choice;
        QueueRedraw();
        return alreadySelected;
    }
    internal bool SelectNameOkay()
    {
        bool alreadySelected = NameCursor >= 0x50 && _nameLowerChoice == 2;
        // textInput_start selects $5a; horizontal navigation to OK selects
        // $56 instead. Preserve that column when moving back into the grid.
        NameCursor = 0x5a;
        _nameLowerChoice = 2;
        QueueRedraw();
        return alreadySelected;
    }
    public void ShowTextSpeed(int slot, int speed, bool cursorVisible = true) { CurrentPage = Page.TextSpeed; SelectedSlot = slot; Cursor = slot; TextSpeed = Math.Clamp(speed, 0, 4); TextSpeedCursorVisible = cursorVisible; QueueRedraw(); }
    internal void SetTextSpeedCursorVisible(bool visible) { TextSpeedCursorVisible = visible; QueueRedraw(); }
    public void ShowCopySource() { CurrentPage = Page.CopySource; Cursor = 3; Choice = 0; QueueRedraw(); }
    public void ShowCopyDestination(int source) { CurrentPage = Page.CopyDestination; _copySource = source; Cursor = source == 0 ? 1 : 0; Choice = 0; QueueRedraw(); }
    public void ShowCopyConfirm(int destination) { CurrentPage = Page.CopyConfirm; SelectedSlot = destination; Choice = 0; QueueRedraw(); }
    public void ShowEraseSelect() { CurrentPage = Page.EraseSelect; Cursor = 3; Choice = 0; QueueRedraw(); }
    public void ShowEraseConfirm(int slot) { CurrentPage = Page.EraseConfirm; SelectedSlot = slot; Choice = 0; QueueRedraw(); }
    public void ShowNotice(string text) { CurrentPage = Page.Notice; _notice = text; QueueRedraw(); }
    public void ShowSaveError()
    {
        SaveErrorVisible = true;
        _notice = "SAVE FAILED\nCHECK STORAGE";
        QueueRedraw();
    }
    public void ClearSaveError() { SaveErrorVisible = false; QueueRedraw(); }
    public void SetCursor(int cursor) { Cursor = cursor; QueueRedraw(); }
    public void SetChoice(int choice) { Choice = choice; QueueRedraw(); }
    public void SetSelectedSlot(int slot) => SelectedSlot = slot;
    public void SetTextSpeed(int speed) { TextSpeed = speed; QueueRedraw(); }
    internal void SetEraseHealth(int quarters) { _eraseHealth = quarters; QueueRedraw(); }

    public void AppendNameCharacter(char character)
    {
        char[] buffer = EnteringSecret ? _enteredSecret : _enteredName;
        int length = EnteringSecret ? _secretLength : buffer.Length;
        buffer[_nameEntryPosition] = character;
        _nameEntryPosition = Math.Min(length - 1, _nameEntryPosition + 1);
        QueueRedraw();
    }

    public void DeleteNameCharacter()
    {
        (EnteringSecret ? _enteredSecret : _enteredName)[_nameEntryPosition] = ' ';
        _nameEntryPosition = Math.Max(0, _nameEntryPosition - 1);
        QueueRedraw();
    }

    public void MoveNameCursor(Vector2I direction)
    {
        if (direction.X != 0)
        {
            if (NameCursor < 0x50)
            {
                int row = NameCursor & 0xf0;
                int column = NameCursor & 0x0f;
                do column = (column + direction.X + 16) & 0x0f;
                while (column >= (EnteringSecret ? 13 : 12));
                NameCursor = row | column;
            }
            else
            {
                int count = EnteringSecret ? 4 : 3;
                _nameLowerChoice = (_nameLowerChoice + direction.X + count) % count;
                NameCursor = 0x50 + (EnteringSecret ? new[] { 0, 3, 5, 9 } : new[] { 0, 3, 6 })[_nameLowerChoice];
            }
        }
        else if (direction.Y != 0)
        {
            int column = NameCursor & 0x0f;
            int row = NameCursor & 0xf0;
            do row = (row + direction.Y * 0x10 + 0x80) & 0x70;
            while (row >= 0x60);
            NameCursor = row | column;
            if (row == 0x50)
            {
                _nameLowerChoice = EnteringSecret
                    ? column < 3 ? 0 : column < 5 ? 1 : column < 9 ? 2 : 3
                    : column < 3 ? 0 : column < 6 ? 1 : 2;
            }
        }
        QueueRedraw();
    }

    public void MoveNameEntryPosition(int delta)
    {
        _nameEntryPosition = Math.Clamp(_nameEntryPosition + delta, 0,
            EnteringSecret ? _secretLength - 1 : 4);
        QueueRedraw();
    }

    public int NameLowerChoice => _nameLowerChoice;

    public bool TryGetSelectedNameCharacter(out char character) =>
        TryGetNameCharacter(NameCursor, out character);

    private bool TryGetNameCharacter(int cursor, out char character)
    {
        character = ' ';
        if (cursor >= 0x50)
            return false;
        int row = cursor >> 4;
        int column = cursor & 0x0f;
        if (EnteringSecret)
        {
            character = _secretData!.KeyboardGlyph(row, column);
            return true;
        }
        int alphabetIndex = row * 6 + column % 6;
        if (alphabetIndex < 26)
            character = (char)((column < 6 ? 'A' : 'a') + alphabetIndex);
        return true;
    }

    internal Color FileNameStripColorForValidation => _fileMenu.GetImage().GetPixel(24, 48);
    internal Color FilePanelColorForValidation => _fileMenu.GetImage().GetPixel(80, 72);
    internal Color DeathTileBackgroundColorForValidation =>
        _fileHudTileTextures[0x10].GetImage().GetPixel(0, 0);
    internal Color EraseBackgroundAccentForValidation => _eraseBgPalette[6, 2];
    internal Color EraseFilePanelColorForValidation =>
        _eraseMenu.GetImage().GetPixel(80, 72);
    internal Color EraseDeathTileBackgroundColorForValidation =>
        _eraseHudTileTextures[0x10].GetImage().GetPixel(0, 0);
    internal Color CurrentDeathTileBackgroundColorForValidation =>
        CurrentHudTileTextures[0x10].GetImage().GetPixel(0, 0);
    internal Color NameEntryFieldColorForValidation =>
        _nameEntryMenus[0].GetImage().GetPixel(80, 8);
    internal Color NameEntryPanelColorForValidation =>
        _nameEntryMenus[0].GetImage().GetPixel(72, 8);
    internal bool NameEntryHighlightIsGlyphMaskForValidation
    {
        get
        {
            Image image = _nameKeyboardGlyphFont.GetImage();
            int opaque = 0;
            int transparent = 0;
            for (int y = 0; y < 16; y++)
            for (int x = 0; x < 8; x++)
            {
                Color pixel = image.GetPixel(8 + x, 64 + y); // ASCII 'A'
                if (pixel.A > 0.5f)
                {
                    opaque++;
                    Color expected = _fileSpritePalette[1, 2];
                    const float rgba8Tolerance = 1.0f / 255.0f + 0.0001f;
                    if (MathF.Abs(pixel.R - expected.R) > rgba8Tolerance ||
                        MathF.Abs(pixel.G - expected.G) > rgba8Tolerance ||
                        MathF.Abs(pixel.B - expected.B) > rgba8Tolerance)
                        return false;
                }
                else
                    transparent++;
            }
            return opaque > 0 && transparent > 0;
        }
    }
    internal static Vector2 TextSpeedCursorPositionForValidation(int speed, string assetRoot) =>
        FileMenuPresentation.OamScreenPosition(
            FileMenuPresentation.LoadOam(assetRoot)["text-speed-cursor"][0],
            xOffset: Math.Clamp(speed, 0, 4) * 16);
    internal static int InterleavedSourceTileForValidation(int tile, int columns) =>
        SourceTileIndex(tile, columns, interleaved: true);
    internal Color TitleLogoSpritePixelForValidation(int x, int y) =>
        OamListPixel(
            _titleSprites, 0x38, _titleSpritePalette, _titleLogoSprites, x, y);

    private void DrawFileSelect(bool showActorAndSummary)
    {
        DrawFileNames();
        if (showActorAndSummary && Cursor < 3 && _slots[Cursor] is OracleSaveData selected)
            DrawFileSummary(selected);
        if (showActorAndSummary)
            DrawSelectedFileActor();

        Vector2 cursor = Cursor < 3
            ? new Vector2(CurrentPage == Page.CopyDestination ? 80 : 8, 52 + Cursor * 24)
            : new Vector2(Choice == 0 ? 34 : 90, 122);
        DrawAcorn(cursor);
    }

    private void DrawFileNames()
    {
        for (int slot = 0; slot < 3; slot++)
        {
            if (_slots[slot] is not OracleSaveData save)
                continue;

            // saves created by development builds predating the menu have no
            // encoded name. Keep them visibly selectable without rewriting them.
            string name = save.LinkName.Length > 0 ? save.LinkName : "LINK";
            bool copySource = CurrentPage is Page.CopyDestination or Page.CopyConfirm && slot == _copySource;
            DrawText(name, new Vector2(24, 48 + slot * 24),
                copySource ? _nameKeyboardGlyphFont : _fileFont);
        }
    }

    private void DrawSelectedFileActor()
    {
        if (Cursor >= 3)
            return;

        OracleSaveData? save = _slots[Cursor];
        if (save is null)
        {
            DrawLinkPart(0x04, 0x58, 0x00);
            DrawLinkPart(0x06, 0x60, 0x00);
            return;
        }

        if ((save.ReadField("wFileIsHeroGame") & 1) != 0)
            foreach (MenuOamPart part in _fileOam["hero-file"])
                DrawFileOamPart(part, Vector2.Zero);

        // fileSelectDrawLink checks the linked flag before completion.
        if (save.IsCompleted && !save.IsLinkedGame)
        {
            DrawLinkPart(_actorFrame ? 0x02 : 0x00, 0x58, _actorFrame ? 0x20 : 0x00);
            DrawLinkPart(_actorFrame ? 0x00 : 0x02, 0x60, _actorFrame ? 0x20 : 0x00);
            if (Game == OracleGame.Seasons)
            {
                DrawOamTileFromSource(_dinSprites!, _actorFrame ? 2 : 0, 2, new(0x60,0x3e), _actorFrame, false, _fileSpritePalette);
                DrawOamTileFromSource(_dinSprites!, _actorFrame ? 0 : 2, 2, new(0x68,0x3e), _actorFrame, false, _fileSpritePalette);
                DrawOamTileFromSource(_dinSprites!, 4, 2, new((_actorFrame ? 0x6b : 0x6d)-8,0x2e), _actorFrame, false, _fileSpritePalette);
                return;
            }
            DrawNayruPart(_actorFrame ? 0x08 : 0x06, 0x68, _actorFrame ? 0x29 : 0x09);
            DrawNayruPart(_actorFrame ? 0x06 : 0x08, 0x70, _actorFrame ? 0x29 : 0x09);
            return;
        }

        if (save.IsLinkedGame)
        {
            DrawLinkPart(_actorFrame ? 0x18 : 0x12, 0x58, 0x20);
            DrawLinkPart(_actorFrame ? 0x16 : 0x10, 0x60, 0x20);
            DrawLinkPart(0x14, 0x64, 0x22);
            return;
        }

        DrawLinkPart(_actorFrame ? 0x02 : 0x00, 0x58, _actorFrame ? 0x20 : 0x00);
        DrawLinkPart(_actorFrame ? 0x00 : 0x02, 0x60, _actorFrame ? 0x20 : 0x00);
    }

    private void DrawLinkPart(int tile, int oamX, int flags) =>
        DrawOamTileFromSource(_linkSprites, 0x20 + tile, flags & 7,
            new Vector2(oamX - 8, 0x4e - 16),
            (flags & 0x20) != 0, (flags & 0x40) != 0, _fileSpritePalette);

    private void DrawNayruPart(int tile, int oamX, int flags) =>
        DrawOamTileFromSource(_nayruSprites, tile - 0x06, flags & 7,
            new Vector2(oamX - 8, 0x4e - 16),
            (flags & 0x20) != 0, (flags & 0x40) != 0, _fileSpritePalette);

    private void DrawFileSummary(OracleSaveData save)
    {
        int deaths = Math.Clamp(save.DeathCount, 0, 999);
        DrawHudTile(0x10 + deaths / 100, new Vector2(112, 72));
        DrawHudTile(0x10 + deaths / 10 % 10, new Vector2(120, 72));
        DrawHudTile(0x10 + deaths % 10, new Vector2(128, 72));

        int hearts = Math.Clamp(save.MaxHealthQuarters / 4, 0, 20);
        int heartsPerRow = save.MaxHealthQuarters >= 14 * 4 + 1 ? 8 : 7;
        int health = _eraseHealth ?? save.MaxHealthQuarters;
        for (int heart = 0; heart < hearts; heart++)
        {
            Vector2 position = new(
                80 + heart % heartsPerRow * 8,
                80 + heart / heartsPerRow * 8);
            int quarters = Math.Clamp(health - heart * 4, 0, 4);
            if (quarters is > 0 and < 4)
                // bank2.s:@partiallyFilledHeart uses HUD tiles $0c-$0e.
                DrawTexture(_eraseHudTileTextures[0x0b + quarters], position);
            else DrawHudTile(quarters == 4 ? 0x0f : 0x0b, position);
        }
    }

    private void DrawNewFileOptions()
    {
        DrawAcorn(new Vector2(32, 56 + Cursor * 24));
    }

    private void DrawEnteredNameText(string text)
    {
        if (EnteringSecret)
        {
            for (int index = 0; index < _secretLength; index += 5)
            {
                int group = index / 5;
                DrawText(text.Substring(index, 5).Replace('\0', ' '),
                    new Vector2(group % 2 == 0 ? 48 : 96, group / 2 * 16), _nameEntryFont);
            }
        }
        else DrawText(text.Replace('\0', ' '), new Vector2(80, 8), _nameEntryFont);
    }

    private void DrawNameEntry()
    {
        var cursor = DisplayedNameCursor;
        if (_secretError && EnteringSecret)
        {
            DrawEnteredNameText(cursor.Text);
            return;
        }

        if (cursor.Key < 0x50)
        {
            int row = cursor.Key >> 4;
            int column = cursor.Key & 0x0f;
            int mappedColumn = column + (EnteringSecret ? column >= 8 ? 1 : 0 : column >= 6 ? 2 : 0);
            Vector2 offset = new(mappedColumn * 8, row * 16);
            if (TryGetNameCharacter(cursor.Key, out char selectedCharacter) &&
                selectedCharacter != ' ')
            {
                var cursorParts = _fileOam["name-character-cursor"];
                // tile $2a is a solid sprite-palette-1 color-2 block with its
                // OBJ-priority bit set. The GBC hides it behind the keyboard's
                // nonzero black pixels, exposing blue only through the color-0
                // letter. Drawing that glyph in the sprite color reproduces
                // the hardware mask without covering the black background.
                DrawText(
                    selectedCharacter.ToString(),
                    FileMenuPresentation.OamScreenPosition(cursorParts[1]) +
                        offset,
                    _nameKeyboardGlyphFont);
            }
            DrawFileOamPart(
                _fileOam["name-character-cursor"][0],
                offset);
        }
        else
        {
            int xOffset = EnteringSecret ? _secretData!.LowerOffsets[cursor.LowerChoice] : new[] { 24, 48, 120 }[cursor.LowerChoice];
            foreach (MenuOamPart part in
                _fileOam["name-lower-option-cursor"])
            {
                DrawFileOamPart(part, new Vector2(xOffset, 0));
            }
        }

        DrawFileOamPart(
            _fileOam[EnteringSecret ? "secret-entry-cursor" : "name-entry-cursor"][0],
            EnteringSecret
                ? new Vector2((cursor.TextPosition % 10 + (cursor.TextPosition % 10 >= 5 ? 1 : 0)) * 8,
                    cursor.TextPosition >= 10 ? 16 : 0)
                : new Vector2(cursor.TextPosition * 8, 0));
        // the text cursor has OBJ-to-background priority set; typed glyphs cover it.
        DrawEnteredNameText(cursor.Text);
    }

    private void DrawTextSpeed()
    {
        DrawFileNames();
        if (_slots[SelectedSlot] is OracleSaveData selected)
            DrawFileSummary(selected);
        DrawSelectedFileActor();
        DrawAcorn(new Vector2(8, 52 + SelectedSlot * 24));
    }

    private void DrawTextSpeedCursor()
    {
        // bank2.s uses OAM tile $2e, palette 1 at ($31,$90), with a
        // 16-pixel X offset for each wTextSpeed value. The tile is the final
        // 8x16 cell in spr_fileselect_decorations loaded for this menu.
        DrawFileOamPart(
            _fileOam["text-speed-cursor"][0],
            new Vector2(Math.Clamp(TextSpeed, 0, 4) * 16, 0));
    }

    private void DrawConfirm()
    {
        DrawFileNames();
        if (CurrentPage == Page.EraseConfirm)
        {
            DrawSelectedFileActor();
            if (_slots[SelectedSlot] is OracleSaveData selected)
                DrawFileSummary(selected);
        }
        DrawAcorn(new Vector2(CurrentPage == Page.CopyConfirm ? 80 : 8, 52 + SelectedSlot * 24));
        DrawAcorn(new Vector2(Choice == 0 ? 34 : 90, 122));
    }

    private void DrawNotice()
    {
        DrawRect(new Rect2(16, 38, 128, 68), _fileBgPalette[2, 3]);
        string[] lines = _notice.Split('\n');
        for (int index = 0; index < lines.Length; index++)
            DrawText(lines[index], new Vector2(24, 51 + index * 18));
        DrawText("A/B: BACK", new Vector2(44, 88));
    }

    private void DrawText(string text, Vector2 position, Texture2D? font = null)
    {
        font ??= _font;
        int length = Math.Min(text.Length, 18);
        for (int index = 0; index < length; index++)
        {
            int code = text[index] == '♥' ? '*' : text[index];
            if (code == ' ')
                continue;
            Rect2 source = new((code & 0x0f) * 8, (code >> 4) * 16, 8, 16);
            DrawTextureRectRegion(font,
                new Rect2(position + new Vector2(index * 8, 0), new Vector2(8, 16)), source);
        }
    }

    private void DrawHudTile(int tile, Vector2 position) =>
        DrawTexture(CurrentHudTileTextures[tile], position);

    private Texture2D[] CurrentHudTileTextures =>
        CurrentPage is Page.EraseSelect or Page.EraseConfirm
            ? _eraseHudTileTextures
            : _fileHudTileTextures;

    private Texture2D[] BuildHudTileTextures(Color[,] palette, Image? source = null)
    {
        source ??= _hudTiles;
        int columns = source.GetWidth() / 8;
        int count = columns * (source.GetHeight() / 8);
        var textures = new Texture2D[count];
        using Image colors = Image.CreateEmpty(4, 1, false, Image.Format.Rgba8);
        for (int shade = 0; shade < 4; shade++)
            colors.SetPalettePixel(shade, 0, palette[6, shade]);
        byte[] colorPixels = colors.GetData();
        byte[] pixels = source.GetData();
        for (int offset = 0; offset < pixels.Length; offset += 4)
            colorPixels.AsSpan((255 - pixels[offset] + 42) / 85 * 4, 4).CopyTo(pixels.AsSpan(offset, 4));
        using Image output = Image.CreateFromData(source.GetWidth(), source.GetHeight(), false, Image.Format.Rgba8, pixels);
        Texture2D atlas = ImageTexture.CreateFromImage(output);
        for (int tile = 0; tile < count; tile++)
        {
            textures[tile] = new AtlasTexture
            {
                Atlas = atlas,
                Region = new Rect2(tile % columns * 8, tile / columns * 8, 8, 8)
            };
        }
        return textures;
    }

    private void DrawTitleLogoSprites()
        => DrawOamList(
            _titleSprites, 0x38, _titleSpritePalette, _titleLogoSprites);

    private void DrawPressStartSprites()
        => DrawOamList(
            _titleSprites, 0x38, _titleSpritePalette, _pressStartSprites);

    private void DrawAcorn(Vector2 position) =>
        DrawFileOamPart(
            _fileOam["acorn-cursor"][0],
            position);

    private void DrawFileOamPart(MenuOamPart part, Vector2 offset)
    {
        DrawOamTile(
            _fileSprites,
            0x20,
            part.Tile,
            part.Attributes & 0x07,
            FileMenuPresentation.OamScreenPosition(part) + offset,
            (part.Attributes & 0x20) != 0,
            (part.Attributes & 0x40) != 0,
            _fileSpritePalette,
            inverted: false);
    }

    private void DrawOamList(Image source, int tileBase, Color[,] palette, int[,] sprites,
        bool inverted = true)
    {
        // lower OAM indices cover higher indices on the Game Boy. Godot gives
        // later canvas draws priority, so submit the source list in reverse.
        int count = sprites.GetLength(0);
        for (int drawIndex = 0; drawIndex < count; drawIndex++)
        {
            int index = OamDrawIndex(drawIndex, count);
            int flags = sprites[index, 3];
            DrawOamTile(source, tileBase, sprites[index, 2], flags & 7,
                new Vector2(sprites[index, 1] - 8, sprites[index, 0] - 16),
                (flags & 0x20) != 0, (flags & 0x40) != 0, palette, inverted);
        }
    }

    private void DrawOamTile(Image source, int tileBase, int tile, int paletteIndex,
        Vector2 position, bool flipX, bool flipY, Color[,] palette, bool inverted = true)
    {
        DrawOamTileFromSource(source, tile - tileBase, paletteIndex,
            position, flipX, flipY, palette, inverted);
    }

    private void DrawOamTileFromSource(Image source, int sourceTile, int paletteIndex,
        Vector2 position, bool flipX, bool flipY, Color[,] palette, bool inverted = true)
    {
        for (int y = 0; y < 16; y++)
        for (int x = 0; x < 8; x++)
        {
            if (!TryGetOamPixel(
                    source, sourceTile, paletteIndex, x, y, flipX, flipY,
                    palette, inverted, out Color pixel))
            {
                continue;
            }
            DrawRect(new Rect2(position + new Vector2(x, y), Vector2.One),
                pixel);
        }
    }

    private static int OamDrawIndex(int drawIndex, int count) =>
        count - 1 - drawIndex;

    private static Color OamListPixel(
        Image source,
        int tileBase,
        Color[,] palette,
        int[,] sprites,
        int screenX,
        int screenY,
        bool inverted = true)
    {
        Color result = Colors.Transparent;
        int count = sprites.GetLength(0);
        for (int drawIndex = 0; drawIndex < count; drawIndex++)
        {
            int index = OamDrawIndex(drawIndex, count);
            int localX = screenX - (sprites[index, 1] - 8);
            int localY = screenY - (sprites[index, 0] - 16);
            if (localX is < 0 or >= 8 || localY is < 0 or >= 16)
                continue;

            int flags = sprites[index, 3];
            if (TryGetOamPixel(
                    source, sprites[index, 2] - tileBase, flags & 7,
                    localX, localY, (flags & 0x20) != 0, (flags & 0x40) != 0,
                    palette, inverted, out Color pixel))
            {
                result = pixel;
            }
        }
        return result;
    }

    private static bool TryGetOamPixel(
        Image source,
        int sourceTile,
        int paletteIndex,
        int x,
        int y,
        bool flipX,
        bool flipY,
        Color[,] palette,
        bool inverted,
        out Color result)
    {
        int columns = source.GetWidth() / 8;
        int cell = sourceTile / 2;
        int sourceY = flipY ? 15 - y : y;
        Color pixel = source.GetPixel(
            cell % columns * 8 + (flipX ? 7 - x : x),
            cell / columns * 16 + sourceY);
        int color = SpriteColorIndex(pixel, inverted);
        if (pixel.A < 0.1f || color == 0)
        {
            result = Colors.Transparent;
            return false;
        }
        result = palette[paletteIndex, color];
        return true;
    }

    internal static int SpriteColorIndexForValidation(Color pixel, bool inverted) =>
        SpriteColorIndex(pixel, inverted);

    private static int SpriteColorIndex(Color pixel, bool inverted)
    {
        int shade = Shade(pixel);
        return inverted ? 3 - shade : shade;
    }

    private static Texture2D BuildScreenTexture(byte[] map, byte[] flags, Color[,] palette,
        params (string Path, int Destination, int Bank, bool Interleaved)[] sources)
    {
        var tiles = new OracleVramTileMap();
        foreach ((string path, int destination, int bank, bool interleaved) in sources)
        {
            Image source = LoadPng(path);
            int firstTile = destination >= 0x9000
                ? (destination - 0x9000) / 16
                : 0x80 + (destination - 0x8800) / 16;
            int count = source.GetWidth() / 8 * (source.GetHeight() / 8);
            for (int tile = 0; tile < count; tile++)
            {
                int sourceTile = SourceTileIndex(tile, source.GetWidth() / 8, interleaved);
                tiles.MapTile(source, sourceTile, (firstTile + tile) & 0xff, bank);
            }
        }

        byte[] compactMap = new byte[20 * 18];
        byte[] compactFlags = new byte[20 * 18];
        for (int row = 0; row < 18; row++)
        for (int column = 0; column < 20; column++)
        {
            int offset = row * MapStride + column;
            compactMap[row * 20 + column] = map[offset];
            compactFlags[row * 20 + column] = flags[offset];
        }
        return OracleTileRenderer.BuildTileMapTexture(compactMap, compactFlags, tiles, palette, 20, 18,
            static (tile, attributes) =>
            {
                // UNCMP_GFXH_07 uploads $18 name/secret characters at bank-1 $8c00.
                // Untouched input and filename buffers contain shade-3 spaces.
                bool filename = (attributes & 15) == 14 && tile is >= 0xc0 and <= 0xe1;
                bool nameEntry = (attributes & 15) == 13 && tile is >= 0xc0 and <= 0xef;
                return filename || nameEntry ? 3 : 0;
            });
    }

    private static int SourceTileIndex(int tile, int columns, bool interleaved)
    {
        if (!interleaved)
            return tile;
        int cell = tile / 2;
        return (cell / columns * 2 + (tile & 1)) * columns + cell % columns;
    }

    private Texture2D BuildTitleTexture() => BuildScreenTexture(
        ReadBytes(AssetRoot + "menu/map_titlescreen.bin", 576),
        ReadBytes(AssetRoot + "menu/flags_titlescreen.bin", 576),
        LoadPalette(AssetRoot + "menu/palette_title_bg.bin"),
        (AssetRoot + "menu/gfx_titlescreen_1.png", 0x8800, 0, false),
        (AssetRoot + "menu/gfx_titlescreen_2.png", 0x8d00, 0, false),
        (AssetRoot + "menu/gfx_titlescreen_3.png", 0x9300, 0, false),
        (AssetRoot + "menu/gfx_titlescreen_4.png", 0x9400, 0, false),
        (AssetRoot + "menu/gfx_titlescreen_5.png", 0x8800, 1, false),
        (AssetRoot + "menu/gfx_titlescreen_6.png", 0x8cd0, 1, false));

    private Texture2D BuildFileMenuTexture()
    {
        (byte[] map, byte[] flags) = FileMenuPresentation.BuildLayout(
            "map_file_menu_middle.bin", "flags_file_menu_middle.bin",
            "map_file_menu_bottom.bin", "flags_file_menu_bottom.bin", assetRoot: AssetRoot);
        return BuildScreenTexture(map, flags, _fileBgPalette,
            (AssetRoot + "gfx/gfx_hud.png", 0x9000, 0, false),
            (AssetRoot + "gfx/gfx_hud.png", 0x9000, 1, false),
            (AssetRoot + "menu/gfx_messagespeed.png", 0x9200, 0, false),
            (AssetRoot + "menu/gfx_fileselect.png", 0x9200, 1, false),
            (AssetRoot + "menu/gfx_pickafile_2.png", 0x8800, 1, true),
            (AssetRoot + "menu/gfx_copy.png", 0x8a00, 1, true),
            (AssetRoot + "menu/gfx_erase.png", 0x8aa0, 1, true));
    }

    private Texture2D BuildCopyMenuTexture()
    {
        (byte[] map, byte[] flags) = FileMenuPresentation.BuildLayout(
            "map_file_menu_copy.bin", "flags_file_menu_copy.bin",
            "map_file_menu_bottom.bin", "flags_file_menu_bottom.bin", assetRoot: AssetRoot);
        return BuildScreenTexture(map, flags, _fileBgPalette,
            (AssetRoot + "gfx/gfx_hud.png", 0x9000, 0, false),
            (AssetRoot + "gfx/gfx_hud.png", 0x9000, 1, false),
            (AssetRoot + "menu/gfx_messagespeed.png", 0x9200, 0, false),
            (AssetRoot + "menu/gfx_fileselect.png", 0x9200, 1, false),
            (AssetRoot + "menu/gfx_copywhatwhere.png", 0x8800, 1, true),
            (AssetRoot + "menu/gfx_quit_2.png", 0x8a00, 1, true),
            (AssetRoot + "menu/gfx_copy.png", 0x8aa0, 1, true));
    }

    private Texture2D BuildEraseMenuTexture()
    {
        (byte[] map, byte[] flags) = FileMenuPresentation.BuildLayout(
            "map_file_menu_middle.bin", "flags_file_menu_middle.bin",
            "map_file_menu_bottom.bin", "flags_file_menu_bottom.bin", assetRoot: AssetRoot);
        return BuildScreenTexture(map, flags, _eraseBgPalette,
            (AssetRoot + "gfx/gfx_hud.png", 0x9000, 0, false),
            (AssetRoot + "gfx/gfx_hud.png", 0x9000, 1, false),
            (AssetRoot + "menu/gfx_messagespeed.png", 0x9200, 0, false),
            (AssetRoot + "menu/gfx_fileselect.png", 0x9200, 1, false),
            (AssetRoot + "menu/gfx_pickafile.png", 0x8800, 1, true),
            (AssetRoot + "menu/gfx_quit_2.png", 0x8a00, 1, true),
            (AssetRoot + "menu/gfx_erase.png", 0x8aa0, 1, true));
    }

    private Texture2D BuildNewFileMenuTexture()
    {
        (byte[] map, byte[] flags) = FileMenuPresentation.BuildLayout(
            "map_save_menu_middle.bin", "flags_save_menu_middle.bin",
            "map_save_menu_bottom.bin", "flags_save_menu_bottom.bin", bottomLength: 128, assetRoot: AssetRoot);
        return BuildScreenTexture(map, flags, _fileBgPalette,
            (AssetRoot + "gfx/gfx_hud.png", 0x9000, 0, false),
            (AssetRoot + "gfx/gfx_hud.png", 0x9000, 1, false),
            (AssetRoot + "menu/gfx_messagespeed.png", 0x9200, 0, false),
            (AssetRoot + "menu/gfx_fileselect.png", 0x9200, 1, false),
            (AssetRoot + "menu/gfx_newfilescreen.png", 0x8800, 1, true));
    }

    private Texture2D BuildNameEntryTexture(int slot, bool secret = false, bool error = false)
    {
        byte[] map = new byte[576];
        byte[] flags = new byte[576];
        string prefix = secret ? "secret" : "name";
        Overlay(map, ReadBytes(AssetRoot + $"menu/map_{prefix}_entry_top.bin", 160), 0);
        Overlay(flags, ReadBytes(AssetRoot + $"menu/flags_{prefix}_entry_top.bin", 160), 0);
        Overlay(map, ReadBytes(AssetRoot + $"menu/map_{prefix}_entry_middle.bin", 320), 0xa0);
        Overlay(flags, ReadBytes(AssetRoot + $"menu/flags_{prefix}_entry_middle.bin", 320), 0xa0);
        Overlay(map, ReadBytes(AssetRoot + $"menu/map_{prefix}_entry_bottom.bin", 128),
            0x1e0, 96);
        Overlay(flags, ReadBytes(AssetRoot + $"menu/flags_{prefix}_entry_bottom.bin", 128),
            0x1e0, 96);

        // label_02_038 writes hActiveFileSlot+$20 into this tile before the
        // $9c00 tilemap upload, producing the original FILE 1/2/3 digit.
        if (!secret && slot >= 0) map[0x49] = (byte)(0x20 + slot);
        if (error)
        {
            Overlay(map, ReadBytes(AssetRoot + "menu/map_secret_entry_error.bin", 64), 0x140);
            Overlay(flags, ReadBytes(AssetRoot + "menu/flags_secret_entry_error.bin", 64), 0x140);
        }

        Texture2D baseTexture = BuildScreenTexture(map, flags, _fileBgPalette,
            (AssetRoot + "gfx/gfx_hud.png", 0x9000, 0, false),
            (AssetRoot + "gfx/gfx_hud.png", 0x9000, 1, false),
            (secret ? AssetRoot + "menu/gfx_secret_thatswrong.png" : AssetRoot + "menu/gfx_name.png", 0x8800, 1, true),
            (AssetRoot + "menu/gfx_fileselect.png", 0x9200, 1, false));

        // UNCMP_GFXH_0b expands characters $40-$7a from the 1bpp font into
        // paired 2bpp tiles at bank-0 $8800. Reproduce that VRAM layout so
        // the imported name-entry map supplies all five keyboard rows.
        Image output = baseTexture.GetImage();
        Image font = LoadPng(AssetRoot + "gfx/gfx_font.png");
        for (int row = 0; row < 18; row++)
        for (int column = 0; column < 20; column++)
        {
            int offset = row * MapStride + column;
            byte attributes = flags[offset];
            byte tile = map[offset];
            if ((attributes & 0x08) != 0 || tile < 0x80)
                continue;
            int sourceTile = 128 + SourceTileIndex(tile - 0x80, 16, interleaved: true);
            if (secret)
                sourceTile = SourceTileIndex(_secretData!.Glyphs[(tile - 0x80) / 2] * 2 + (tile & 1), 16, interleaved: true);
            DrawBackgroundTile(output, font, sourceTile, attributes, _fileBgPalette,
                column * 8, row * 8);
        }
        return ImageTexture.CreateFromImage(output);
    }

    private Texture2D BuildTextSpeedMenuTexture()
    {
        (byte[] map, byte[] flags) = FileMenuPresentation.BuildLayout(
            "map_file_menu_middle.bin", "flags_file_menu_middle.bin",
            "map_file_menu_bottom.bin", "flags_file_menu_bottom.bin", assetRoot: AssetRoot);
        Overlay(map, ReadBytes(
            AssetRoot + "menu/map_file_menu_message_speed.bin", 128), 0x1c0);
        Overlay(flags, ReadBytes(
            AssetRoot + "menu/flags_file_menu_message_speed.bin", 128), 0x1c0);
        return BuildScreenTexture(map, flags, _fileBgPalette,
            (AssetRoot + "gfx/gfx_hud.png", 0x9000, 0, false),
            (AssetRoot + "gfx/gfx_hud.png", 0x9000, 1, false),
            (AssetRoot + "menu/gfx_messagespeed.png", 0x9200, 0, false),
            (AssetRoot + "menu/gfx_fileselect.png", 0x9200, 1, false),
            (AssetRoot + "menu/gfx_pickafile_2.png", 0x8800, 1, true),
            (AssetRoot + "menu/gfx_copy.png", 0x8a00, 1, true),
            (AssetRoot + "menu/gfx_erase.png", 0x8aa0, 1, true));
    }

    private Texture2D BuildFontTexture(Color color)
    {
        Image source = LoadPng(AssetRoot + "gfx/gfx_font.png");
        using Image colors = Image.CreateEmpty(2, 1, false, Image.Format.Rgba8);
        colors.SetPixel(0, 0, Colors.Transparent);
        colors.SetPalettePixel(1, 0, color);
        byte[] palette = colors.GetData();
        byte[] pixels = source.GetData();
        for (int offset = 0; offset < pixels.Length; offset += 4)
            palette.AsSpan(pixels[offset] > 127 ? 4 : 0, 4).CopyTo(pixels.AsSpan(offset, 4));
        using Image output = Image.CreateFromData(source.GetWidth(), source.GetHeight(), false, Image.Format.Rgba8, pixels);
        return ImageTexture.CreateFromImage(output);
    }

}

/// <summary>Selects a file-menu presentation independently of the controller's input and fade state.</summary>
public enum Page
{
    Title,
    FileSelect,
    NewFileOptions,
    NameEntry,
    SecretEntry,
    TextSpeed,
    CopySource,
    CopyDestination,
    CopyConfirm,
    EraseSelect,
    EraseConfirm,
    Notice
}
