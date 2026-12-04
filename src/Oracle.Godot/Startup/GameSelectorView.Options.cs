using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

internal sealed partial class GameSelectorView
{
    private Rect2 OptionsBoard()
    {
        var window = GetWindow().Size;
        var physical = Math.Min(window.X / Size.X, window.Y / Size.Y);
        var fit = Math.Min(Size.X / 160, Size.Y / 144);
        var wholePixels = Mathf.Floor(fit * physical);
        var scale = wholePixels >= 1 ? wholePixels / physical : fit;
        var size = new Vector2(160, 144) * scale;
        return new((Size - size) / 2, size);
    }

    private void BeginOptions(FrontendInput buttons)
    {
        (_optionRow, _slot, _previousOptions, _transferNotice) = (0, 0, buttons, null);
        RefreshSlot();
    }

    private void RefreshSlot()
    {
        try
        {
            var file = _files(_state.Selected).Read(_slot);
            _slotName = file?.Name ?? "EMPTY";
            _canExport = file is not null;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            _slotName = "ERROR";
            _canExport = false;
            GD.PushWarning(error.Message);
        }
    }

    private void ChangeSlot(int step)
    {
        _slot = (_slot + step + FileSelection.Slots) % FileSelection.Slots;
        PlaySound(confirm: false);
        RefreshSlot();
    }

    private void TickOptions(FrontendInput buttons)
    {
        var pressed = buttons & ~_previousOptions;
        _previousOptions = buttons;
        if (_pickingFile)
            return;
        if (_pending is not null)
        {
            var wasYes = _replaceYes;
            if ((pressed & FrontendInput.Left) != 0)
                _replaceYes = true;
            else if ((pressed & FrontendInput.Right) != 0)
                _replaceYes = false;
            if (wasYes != _replaceYes)
                PlaySound(confirm: false);
            if ((pressed & FrontendInput.B) != 0)
                FinishImport(confirm: false);
            else if ((pressed & (FrontendInput.Start | FrontendInput.A)) != 0)
                FinishImport(_replaceYes);
            return;
        }
        if (_transferNotice is not null)
        {
            if ((pressed & (FrontendInput.B | FrontendInput.A | FrontendInput.Start)) != 0)
            {
                PlaySound(confirm: true);
                _transferNotice = null;
            }
            return;
        }
        if ((pressed & FrontendInput.B) != 0)
        {
            PlaySound(confirm: true);
            _state.CloseOptions(buttons);
            return;
        }
        var previousRow = _optionRow;
        if ((pressed & FrontendInput.Up) != 0)
            _optionRow = (_optionRow + 3) & 3;
        else if ((pressed & FrontendInput.Down) != 0)
            _optionRow = (_optionRow + 1) & 3;
        if (previousRow != _optionRow)
            PlaySound(confirm: false);
        if (_optionRow == 0)
        {
            if ((pressed & FrontendInput.Left) != 0)
                ChangeSlot(-1);
            else if ((pressed & FrontendInput.Right) != 0)
                ChangeSlot(1);
        }
        if ((pressed & (FrontendInput.Start | FrontendInput.A)) != 0)
            ActivateOption(buttons);
    }

    private void ActivateOption(FrontendInput buttons)
    {
        if (_optionRow == 0)
            ChangeSlot(1);
        else
        {
            PlaySound(confirm: true);
            if (_optionRow == 3)
                _state.CloseOptions(buttons);
            else
                OpenTransferDialog(exporting: _optionRow == 2);
        }
    }

    private void OpenTransferDialog(bool exporting)
    {
        if (exporting && !_canExport)
        {
            _transferNotice = "No readable save\nto export.";
            return;
        }
        _exporting = exporting;
        _dialog.FileMode = exporting ? FileDialog.FileModeEnum.SaveFile : FileDialog.FileModeEnum.OpenFile;
        _dialog.Title = exporting ? "Export Save" : "Import Save";
        _dialog.CurrentFile = exporting
            ? $"oracle_{_state.Selected.ToString().ToLowerInvariant()}_slot_{_slot + 1}{StartupSaveDirectory.TransferExtension}"
            : string.Empty;
        _pickingFile = true;
        _dialog.PopupCenteredClamped(new Vector2I(640, 400));
    }

    private void TransferSelected(string path)
    {
        _pickingFile = false;
        _previousOptions = SampleButtons();
        try
        {
            var files = _files(_state.Selected);
            if (_exporting)
            {
                files.Export(_slot, path);
                _transferNotice = "Save exported.";
                GD.Print($"ORACLE_SELECTOR_EXPORTED {_state.Selected} slot={_slot + 1}");
            }
            else
            {
                _pending = files.PrepareImport(_slot, path);
                _replaceYes = !_pending.ReplacesFile;
            }
        }
        catch (Exception error) when (IsTransferError(error))
        {
            _transferNotice = _exporting ? "Export failed.\nUse a rewrite\nsave file." : "Invalid save for\nthe selected\ngame.";
            GD.PushWarning(error.Message);
        }
    }

    private void FinishImport(bool confirm)
    {
        PlaySound(confirm: true);
        var pending = _pending;
        _pending = null;
        if (!confirm || pending is null)
            return;
        try
        {
            pending.Confirm();
            _transferNotice = "Save imported.";
            RefreshSlot();
            GD.Print($"ORACLE_SELECTOR_IMPORTED {_state.Selected} slot={_slot + 1}");
        }
        catch (Exception error) when (IsTransferError(error))
        {
            _transferNotice = "Import failed.\nThe slot was\nnot changed.";
            GD.PushWarning(error.Message);
        }
    }

    private static bool IsTransferError(Exception error) =>
        error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or InvalidOperationException;

    private void DrawOptions()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), Colors.Black);
        var board = OptionsBoard();
        DrawSetTransform(board.Position, scale: board.Size / new Vector2(160, 144));
        var art = SelectedArt;
        DrawTexture(art.Transfer, Vector2.Zero);
        DrawOptionText(_state.Selected == Game.Ages ? "AGES" : "SEASONS", 28);
        DrawOptionText($"{_slot + 1} {_slotName}", 48, color: new Color("#262016"));
        if (_pending is null && _transferNotice is null)
        {
            DrawOptionText("<", 48, 16);
            DrawOptionText(">", 48, 136);
            DrawTexture(art.Cursor.Normal, new Vector2(33, 48 + _optionRow * 24));
        }
        else
        {
            DrawRect(new Rect2(16, 44, 128, 96), new Color("#343025"));
            if (_pending is { } pending)
            {
                DrawOptionText($"Import {pending.File.Name}?", 48);
                DrawOptionText($"To file {_slot + 1}.", 64);
                if (pending.ReplacesFile)
                    DrawOptionText("Replace save?", 80);
                DrawOptionText("YES", 104, 56);
                DrawOptionText("NO", 104, 104);
                DrawTexture(art.Cursor.Normal, new Vector2(_replaceYes ? 40 : 88, 104));
            }
            else
            {
                var y = 48;
                foreach (var line in _transferNotice!.Split('\n'))
                {
                    DrawOptionText(line, y);
                    y += 16;
                }
                DrawOptionText("A/B:BACK", 104);
            }
        }
        DrawSetTransform(Vector2.Zero);
    }

    private void DrawOptionText(string text, int y, int? left = null, Color? color = null)
    {
        var x = left ?? (160 - text.Length * 8) / 2;
        foreach (var character in text)
        {
            var code = character < 128 ? character : '?';
            if (code != ' ')
                DrawTextureRectRegion(SelectedArt.Font, new Rect2(x, y, 8, 16),
                    new Rect2((code % 16) * 8, (code / 16) * 16, 8, 16), color ?? new Color("#f8e98b"));
            x += 8;
        }
    }
}
