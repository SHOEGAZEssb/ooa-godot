using System.Threading.Tasks;

namespace Oracles;

public sealed partial class ValidationRoot
{
    private async Task ValidateScreenShaders()
    {
        await CheckShaders(this, batched: false);
        var seasons = StartSeasonsAfterImpa(batched: true);
        _scene.Hide();
        _scene.InterfaceLayer.Hide();
        try { await CheckShaders(seasons, batched: true); }
        finally
        {
            seasons.Free();
            _scene.Show();
            _scene.InterfaceLayer.Show();
            _scene.RoomCamera.MakeCurrent();
        }
    }

    private async Task CheckShaders(ValidationGameRoot root, bool batched)
    {
        var app = new ApplicationValidationFixture(root);
        var screen = root._scene.SaveQuitScreen;
        var game = root._saveData.Game;
        var sounds = root._sound.AttachPlayRequestAudit();
        int saves = root.SaveWriteRequests;
        string directory = OS.GetEnvironment("OOA_MENU_SCREENSHOT_OUTPUT");

        void Press(string action, Vector2 direction = default)
        {
            app.Step(3, direction, [action], [action], batched);
            app.Step(1, Vector2.Zero);
        }

        async Task Capture(string view)
        {
            if (string.IsNullOrEmpty(directory)) return;
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using Image image = GetViewport().GetTexture().GetImage();
            image.SavePng(System.IO.Path.Combine(directory, $"{game}-{view}-{root._presentationSettings.Shader}.png"));
        }

        // stage both save menus at the end of the opening fade. Compare
        // native cursor and sound dispatch up to the port-only fourth entry.
        var rom = new MenuRom(root._saveData, root._rooms.CurrentRoom);
        rom.OpenImmediately(3);
        root._inventoryMenu.OpenSaveImmediatelyForValidation();
        sounds.Clear();
        for (int frame = 1; frame <= 4; frame++)
        {
            bool down = frame is 1 or 3;
            int keys = down ? 0x80 : 0;
            rom.Update(keys, keys, frame);
            app.Step(1, down ? Vector2.Down : Vector2.Zero, pressed: down ? ["move_down"] : []);
            FailIf(screen.Cursor != rom[0xcbb5] || !sounds.Requests.SequenceEqual(rom.Sounds),
                $"{game} save menu cursor or sound differs from ROM on update {frame}.");
        }

        ScreenShader previous = ScreenShader.None;
        foreach (var (action, direction, expected) in new[]
        {
            ("move_right", Vector2.Right, ScreenShader.GameBoyColor),
            ("attack", Vector2.Zero, ScreenShader.Lcd),
            ("inventory", Vector2.Zero, ScreenShader.GameBoy),
            ("move_right", Vector2.Right, ScreenShader.None),
            ("move_left", Vector2.Left, ScreenShader.GameBoy),
            ("attack", Vector2.Zero, ScreenShader.None)
        })
        {
            if (!root._inventoryMenu.SaveMenuOpen)
                root._inventoryMenu.OpenSaveImmediatelyForValidation();
            for (int row = screen.Cursor; row < 3; row++) Press("move_down", Vector2.Down);
            Press("attack");
            for (int row = 0; row < 4; row++) Press("move_down", Vector2.Down);
            FailIf(!screen.OptionsOpen || screen.OptionsCursor != 3 || root._presentationSettings.Shader != previous,
                $"{game} must clamp at the fourth option and retain {previous}.");
            sounds.Clear();
            Press(action, direction);
            var layer = root.GetNode<CanvasLayer>("ScreenFilter");
            var material = (ShaderMaterial)layer.GetNode<ColorRect>("Panel").Material;
            FailIf(root._presentationSettings.Shader != expected || layer.Visible != (expected != ScreenShader.None) ||
                (layer.Visible && material.GetShaderParameter("mode").AsInt32() != (int)expected) ||
                !sounds.Requests.SequenceEqual([SoundId.SndSelectItem]) || !root._gameplayPause.IsLeased,
                $"{game} {action} must select {expected} once, preview it and retain the pause.");
            await Capture("options");
            Press("item");
            Press("item");
            app.Step(22, Vector2.Zero, batched: batched);
            FailIf(root._gameplayPause.IsLeased || root.SaveWriteRequests != saves ||
                layer.Visible != (expected != ScreenShader.None),
                $"{game} leaving Options must retain {expected} without a game save.");
            await Capture("game");
            previous = expected;
        }
    }
}
