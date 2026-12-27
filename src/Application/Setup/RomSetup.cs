using System.IO;
using System.Threading;
using System.Threading.Tasks;
using FileAccess = Godot.FileAccess;

namespace Oracles;

/// <summary>Checks local content before any game scene or sound engine enters the tree.</summary>
internal partial class RomSetup : ColorRect
{
    private const string Contract = "res://assets/offline.contract";
    private static readonly Color Mint = new("89e5c4");
    private static readonly Color Muted = new("afbbd2");
    private static readonly Color Warning = new("ffb29c");
    private readonly Dictionary<OracleGame, (Button Button, Label Status)> _rows = [];
    private readonly Dictionary<OracleGame, (string Path, byte[] Bytes)> _inputs = [];
    private CheckButton _copies = null!;
    private Button _import = null!;
    private Button _cancel = null!;
    private ProgressBar _progress = null!;
    private Label _message = null!;
    private ContentInstallation? _installation;
    private CancellationTokenSource? _work;
    private Vector2I _size;
    private Window.ContentScaleAspectEnum _aspect;

    public override void _Ready()
    {
        var options = new LaunchOptions();
        bool setup = options.Has("--setup");
        if (OS.HasFeature("editor") && !setup && (options.Has("--validate") ||
            FileAccess.FileExists(OracleAssetPack.CommonRoot + "generated_tables.manifest.tsv")))
        {
            OpenGame();
            return;
        }
        BuildScreen();
        try
        {
            if (!FileAccess.FileExists(Contract))
                throw new InvalidDataException("Missing offline import file. Reinstall the app or run tools/import_oracles.ps1 in a checkout.");
            var importer = new OfflineImport(FileAccess.GetFileAsBytes(Contract));
            _installation = new ContentInstallation(ProjectSettings.GlobalizePath("user://content"), importer);
            string? pack = _installation.FindVerified();
            if (pack is not null && !setup)
            {
                Mount(pack);
                return;
            }
            _copies.ButtonPressed = _installation.KeepsCopies;
            foreach (OracleGame game in _rows.Keys)
                if (_installation.Input(game) is string path) Select(game, path);
            if (!setup && _inputs.Count == _rows.Count) Import();
            else GD.Print("ROM setup ready.");
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            Message(ex.Message, Warning);
        }
    }

    private void BuildScreen()
    {
        _copies = new CheckButton { Text = "Keep copies of both ROMs for future updates" };
        _import = new Button { Text = "Import both games", Disabled = true };
        _cancel = new Button { Text = "Quit" };
        _progress = new ProgressBar { Indeterminate = true, Visible = false, ShowPercentage = false };
        _message = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        Window window = GetWindow();
        _size = window.ContentScaleSize;
        _aspect = window.ContentScaleAspect;
        window.ContentScaleSize = new Vector2I(560, 500);
        window.ContentScaleAspect = Window.ContentScaleAspectEnum.Expand;
        var center = new CenterContainer();
        AddChild(center);
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var column = new VBoxContainer { CustomMinimumSize = new Vector2(480, 0) };
        center.AddChild(column);
        column.AddThemeConstantOverride("separation", 10);
        column.AddChild(Caption("O R A C L E S     /     LOCAL SETUP", 13, Mint));
        column.AddChild(Caption("Set up your games", 30, Colors.White));
        column.AddChild(Caption("Choose both US Game Boy Color ROMs. Import runs offline.", 15, Muted));
        AddPicker(OracleGame.Ages, new Color("99c8ff"));
        AddPicker(OracleGame.Seasons, new Color("ffa987"));
        column.AddChild(_copies);
        column.AddChild(Caption("Otherwise, only the file locations are saved for updates.", 14, Muted));
        column.AddChild(_progress);
        _message.CustomMinimumSize = new Vector2(0, 46);
        column.AddChild(_message);
        Message("Your saves stay in place.", Muted);
        var actions = new HBoxContainer();
        column.AddChild(actions);
        _cancel.CustomMinimumSize = new Vector2(106, 44);
        _cancel.Pressed += () =>
        {
            if (_work is null) GetTree().Quit();
            else _work.Cancel();
        };
        actions.AddChild(_cancel);
        _import.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _import.Pressed += Import;
        actions.AddChild(_import);
        _rows[OracleGame.Ages].Button.GrabFocus();

        void AddPicker(OracleGame game, Color accent)
        {
            var row = new HBoxContainer { CustomMinimumSize = new Vector2(0, 68) };
            column.AddChild(row);
            var details = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill,
                SizeFlagsVertical = SizeFlags.ShrinkCenter };
            row.AddChild(details);
            details.AddChild(Caption($"Oracle of {game}", 20, accent));
            Label status = Caption("No file selected", 14, Muted);
            status.ClipText = true;
            details.AddChild(status);
            var button = new Button { Text = "Choose file", CustomMinimumSize = new Vector2(128, 40),
                SizeFlagsVertical = SizeFlags.ShrinkCenter };
            row.AddChild(button);
            var dialog = new FileDialog
            {
                Title = $"Choose Oracle of {game}", UseNativeDialog = true,
                FileMode = FileDialog.FileModeEnum.OpenFile, Access = FileDialog.AccessEnum.Filesystem,
                Filters = ["*.gbc ; Game Boy Color ROM", "* ; All files"]
            };
            AddChild(dialog);
            button.Pressed += () => dialog.PopupCenteredRatio();
            dialog.FileSelected += path => Select(game, path);
            _rows.Add(game, (button, status));
        }
    }

    private static Label Caption(string text, int size, Color color)
    {
        var label = new Label { Text = text };
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color);
        return label;
    }

    private void Select(OracleGame game, string path)
    {
        Label status = _rows[game].Status;
        _inputs.Remove(game);
        try
        {
            using var file = FileAccess.Open(path, FileAccess.ModeFlags.Read) ??
                throw new IOException("File unavailable. Choose it again.");
            byte[] bytes = file.GetBuffer(OfflineImport.RomBytes + 1);
            OracleGame actual = OfflineImport.Identify(bytes);
            if (actual != game)
                throw new InvalidDataException(_inputs.ContainsKey(actual)
                    ? $"Duplicate {actual} ROM. Choose {game}." : $"This is the {actual} ROM. Choose {game}.");
            _inputs.Add(game, (path, bytes));
            status.Text = $"Verified  ·  {Path.GetFileName(path)}";
            status.AddThemeColorOverride("font_color", Mint);
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            status.Text = ex.Message;
            status.AddThemeColorOverride("font_color", Warning);
        }
        _import.Disabled = _inputs.Count != _rows.Count || _installation is null;
    }

    private async void Import()
    {
        if (_work is not null || _installation is null || _import.Disabled) return;
        using var work = new CancellationTokenSource();
        _work = work;
        Busy(true);
        Message("Preparing and checking both games…", Mint);
        var ages = _inputs[OracleGame.Ages];
        var seasons = _inputs[OracleGame.Seasons];
        bool keep = _copies.ButtonPressed;
        try
        {
            string path = await Task.Run(() => _installation.Install(ages.Path, ages.Bytes,
                seasons.Path, seasons.Bytes, keep, work.Token));
            if (IsInsideTree()) Mount(path);
        }
        catch (OperationCanceledException) when (work.IsCancellationRequested)
        {
            if (IsInsideTree()) Message("Import canceled. Your previous installation is unchanged.", Muted);
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            if (IsInsideTree()) Message(ex.Message, Warning);
        }
        finally
        {
            _work = null;
            if (IsInsideTree()) Busy(false);
        }
    }

    private void Busy(bool busy)
    {
        foreach (var row in _rows.Values) row.Button.Disabled = busy;
        _copies.Disabled = _import.Disabled = _progress.Visible = busy;
        _cancel.Text = busy ? "Cancel" : "Quit";
    }

    private static bool IsFileError(Exception ex) =>
        ex is IOException or InvalidDataException or UnauthorizedAccessException;

    private void Message(string text, Color color)
    {
        _message.Text = text;
        _message.AddThemeColorOverride("font_color", color);
    }

    private void Mount(string path)
    {
        if (!ProjectSettings.LoadResourcePack(path, replaceFiles: false))
            throw new IOException("Could not mount the verified game data. Restart and try again.");
        GD.Print("Verified local game data mounted.");
        GetWindow().ContentScaleSize = _size;
        GetWindow().ContentScaleAspect = _aspect;
        OpenGame();
    }

    private void OpenGame() =>
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile,
            Array.Exists(OS.GetCmdlineUserArgs(), arg => arg.StartsWith("--tas-live-native=", StringComparison.Ordinal) ||
                arg.StartsWith("--tas-live-stream=", StringComparison.Ordinal))
                ? "res://scenes/tas_live_playback.tscn" : "res://scenes/main.tscn");

    public override void _ExitTree() => _work?.Cancel();
}
