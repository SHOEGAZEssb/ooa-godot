namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateFakeResetMenuRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var app = new ApplicationValidationFixture(root);
                var engine = root._gameplaySession!;
                var menu = engine.Menus.FakeReset;
                var rom = new MenuRom(root._saveData, engine.Rooms.CurrentRoom);
                rom.EnableVramDmaTransfers();
                var sounds = engine.Sound.AttachPlayRequestAudit();
                rom.OpenFakeReset();
                FailIf(!menu.Open(), $"{game} MENU_FAKE_RESET ($09) refused the fixture.");
                int tick = 0;
                bool pixels = false;
                app.Step(206, Vector2.Zero, batched: batched, afterUpdate: () =>
                {
                    rom.AdvancePalette();
                    rom.Update(0, 0, ++tick);
                    var sprite = root._scene.InterfaceLayer.GetNodeOrNull<Sprite2D>("FakeReset");
                    FailIf(menu.IsActive != (rom[0xcbcb] == 9) || (sprite != null) != (rom[0xcbcc] is 1 or 2) ||
                        engine.Sound.Disabled != (rom[0xcbcc] == 1) ||
                        !sounds.Requests.SequenceEqual(rom.Sounds),
                        $"{game} $09 update {tick}, phase {engine.Menus.Lifecycle.CurrentPhase}/ROM {rom[0xcbcc]}, " +
                        $"hold {rom[0xcbb4]}, muted {engine.Sound.Disabled}, cues {string.Join(',',sounds.Requests)}/{string.Join(',',rom.Sounds)}.");
                    if (sprite == null || pixels || rom[0xc4ab] != 0) return;
                    using var image = sprite.Texture.GetImage();
                    for (int y = 0; y < 144; y++)
                    for (int x = 0; x < 160; x++)
                    {
                        int cell = 0x9800 + y / 8 * 32 + x / 8;
                        int flags = rom.MapGfx(1, cell), bank = (flags >> 3) & 1;
                        int row = (y & 7) ^ ((flags & 0x40) == 0 ? 0 : 7);
                        int bit = (x & 7) ^ ((flags & 0x20) == 0 ? 7 : 0);
                        int at = 0x9000 + (sbyte)rom.MapGfx(0, cell) * 16 + row * 2;
                        int shade = (rom.MapGfx(bank, at) >> bit & 1) | (rom.MapGfx(bank, at + 1) >> bit & 1) << 1;
                        int rgb = rom.HudColor(false, flags & 7, shade);
                        var expected = GbcRenderedColor(rgb & 31, rgb >> 5 & 31, rgb >> 10 & 31);
                        FailIf(image.GetPixel(x, y) != expected, $"{game} $09 pixel ({x},{y}) differs from ROM RGB ${rgb:x4}.");
                    }
                    pixels = true;
                });
                FailIf(!pixels || menu.IsActive || engine.Sound.MusicVolume != 3 || engine.Sound.Disabled,
                    $"{game} $09 did not restore gameplay and audio.");
                FailIf(!menu.Open(), $"{game} failed to reopen $09.");
                app.Step(50, Vector2.Zero, batched: batched);
                menu.Cancel();
                app.Step(2, Vector2.Zero);
                FailIf(engine.Menus.Pause.IsLeased || engine.Sound.Disabled, $"{game} cancelled $09 retained pause or mute.");
            });
    }
}
