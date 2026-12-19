namespace Oracles;

public partial class GameRoot
{
    internal FrontendIntroController? _frontendIntro;
    internal FrontendIntroScreen? _frontendIntroScreen;

    private void QueueFrontendPresentation(OracleGame game)
    {
        _bootTasks.Enqueue(() =>
        {
            _frontendIntroScreen = new FrontendIntroScreen
                { Name = "FrontendIntro", AssetRoot = OracleAssetPack.ForGame(game), ZIndex = ScreenDrawPriority.FrontendZIndex, Visible = false, DeferPreparation = true };
            AddChild(_frontendIntroScreen);
            return _frontendIntroScreen.PrepareResources().GetEnumerator();
        });
    }

    internal void StartFrontend(bool startAtTitle)
    {
        string assetRoot = OracleAssetPack.ForGame(_selectedGame);
        _mainMenu = null;
        _frontendIntroScreen = new FrontendIntroScreen
        {
            Name = "FrontendIntro",
            AssetRoot = assetRoot,
            ZIndex = ScreenDrawPriority.FrontendZIndex
        };
        _mainMenuScreen = new MainMenuScreen
        {
            AssetRoot = assetRoot,
            Name = "MainMenu",
            ZIndex = ScreenDrawPriority.FrontendZIndex,
            Visible = false
        };
        AddChild(_frontendIntroScreen);
        AddChild(_mainMenuScreen);
        StartFrontendController(startAtTitle);
    }

    private void StartFrontendController(bool startAtTitle)
    {
        ApplyScreenShader();
        _frontendIntro = new FrontendIntroController(
            _frontendIntroScreen!,
            _mainMenuScreen!,
            _random,
            _sound.RestartSound,
            _sound.PlaySound,
            OpenFileSelectFromFrontend,
            startAtTitle);
    }

    private void OpenFileSelectFromFrontend()
    {
        _frontendIntroScreen?.QueueFree();
        _frontendIntroScreen = null;
        _frontendIntro = null;
        _mainMenu = new MainMenuController(
            _mainMenuScreen ?? throw new InvalidOperationException(
                "The frontend lost its shared main-menu screen."),
            StartSelectedFile,
            load: LoadFileSlot,
            save: StoreFileSlot,
            erase: EraseFileSlot,
            playSound: _sound.PlaySound);
    }
}
