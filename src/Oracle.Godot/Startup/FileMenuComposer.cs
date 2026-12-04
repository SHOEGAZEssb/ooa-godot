using Godot;
using Oracle.Core;
using Source = Oracle.Desktop.FileMenuArt.Source;

namespace Oracle.Desktop;

/// <summary>Composes real menu artwork from the current input and file state.</summary>
internal sealed class FileMenuComposer(FileMenuArt art)
{
    internal byte[] Draw(FileSelection selection, IReadOnlyList<StartupFile?> files)
    {
        return selection.Screen switch
        {
            FileSelectionScreen.NewFileOptions => DrawOptions(selection.Selection),
            FileSelectionScreen.Name => DrawName(selection),
            _ => DrawFiles(selection, files)
        };
    }

    private byte[] DrawFiles(FileSelection selection, IReadOnlyList<StartupFile?> files)
    {
        var menu = art.Copy(Source.Files);
        var chosen = new Rect2I(8, 54, 7, 12);
        var hasSpeed = selection.Screen is FileSelectionScreen.MessageSpeed or FileSelectionScreen.LaunchFade;
        var index = hasSpeed ? selection.SelectedSlot : selection.Selection;
        var pointer = index < FileSelection.Slots
            ? new Vector2I(8, 54 + index * 24)
            : new Vector2I(24 + selection.LowerChoice * 56, 122);
        art.Patch(menu, Source.FilesDown, chosen, chosen.Position);
        for (var slot = 0; slot < files.Count; slot++)
            if (selection.UnreadableSlot(slot))
                DrawLetters(menu, "ERROR", new Vector2I(24, 54 + slot * 24), dark: false);
            else if (files[slot] is { } file)
                DrawLetters(menu, file.Name, new Vector2I(24, 54 + slot * 24), dark: false);
        if (index < files.Count && files[index] is not null)
        {
            var portrait = new Rect2I(73, 57, 78, 46);
            art.Patch(menu, Source.Filled, portrait, portrait.Position);
        }
        Stamp(menu, Source.Files, Source.FilesDown, chosen, pointer);
        if (hasSpeed)
        {
            var speedPanel = new Rect2I(9, 112, 142, 32);
            var defaultSpeedCursor = new Rect2I(76, 136, 4, 7);
            art.Patch(menu, Source.Speed, speedPanel, speedPanel.Position);
            art.Patch(menu, Source.SpeedRight, defaultSpeedCursor, defaultSpeedCursor.Position);
            Stamp(menu, Source.Speed, Source.SpeedRight, defaultSpeedCursor, new(44 + selection.MessageSpeed * 16, 136));
        }
        if (selection.Screen == FileSelectionScreen.LaunchFade)
        {
            // The console fades the menu to white before the new-game scene.
            var fade = Math.Min(4, selection.FadeUpdate / 8);
            for (var i = 0; i < menu.Length; i++)
                menu[i] = (byte)(menu[i] + (255 - menu[i]) * fade / 4);
        }
        return menu;
    }

    private byte[] DrawOptions(int index)
    {
        var menu = art.Copy(Source.New);
        var chosen = new Rect2I(32, 58, 8, 13);
        art.Patch(menu, Source.NewDown, chosen, chosen.Position);
        Stamp(menu, Source.New, Source.NewDown, chosen, new(32, 58 + index * 24));
        return menu;
    }

    private byte[] DrawName(FileSelection selection)
    {
        var menu = art.Copy(Source.Name);
        var chosen = new Rect2I(24, 46, 8, 12);
        var caret = new Rect2I(80, 24, 8, 2);
        art.Patch(menu, Source.NameRight, chosen, chosen.Position);
        art.Patch(menu, Source.NameOne, caret, caret.Position);
        var box = KeyboardCell(selection.NameColumn, selection.NameRow);
        if (selection.NameRow == FileSelection.NameOptionRow)
        {
            var x = selection.LowerChoice switch { 0 => 26, 1 => 50, _ => 121 };
            Highlight(menu, new(x, 128), selection.LowerChoice == 2 ? 12 : 8, 7);
            Underline(menu, x, 136, selection.LowerChoice == 2 ? 12 : 8);
        }
        else
        {
            Highlight(menu, box, 8, 9);
            Underline(menu, box.X, box.Y + 10, 8);
        }

        DrawLetters(menu, selection.Name, new(80, 14), dark: true);
        art.Patch(menu, Source.Name, caret, new(80 + selection.NameOffset * 8, 24));
        return menu;
    }

    private void Highlight(byte[] menu, Vector2I start, int width, int height)
    {
        for (var y = start.Y; y < start.Y + height; y++)
            for (var x = start.X; x < start.X + width; x++)
                if (menu[FileMenuArt.Offset(x, y)] != 0)
                    SetColor(menu, x, y, Source.Name, 27, 46);
    }

    private void Underline(byte[] menu, int x, int y, int width)
    {
        for (var row = 0; row < 2; row++)
            for (var col = 0; col < width; col++)
                SetColor(menu, x + col, y + row, Source.Name, 80, 24);
    }

    private void DrawLetters(byte[] menu, ReadOnlySpan<char> name, Vector2I position, bool dark)
    {
        for (var i = 0; i < name.Length; i++)
        {
            if (name[i] == ' ')
                continue;
            var lower = char.IsAsciiLetterLower(name[i]);
            var letter = name[i] - (lower ? 'a' : 'A');
            var column = letter % 6 + (lower ? 6 : 0);
            var source = KeyboardCell(column, letter / 6);
            var glyph = letter == 0 && !lower ? Source.NameRight : Source.Name;
            for (var y = 0; y < 9; y++)
                for (var x = 0; x < 8; x++)
                    if (art.Value(glyph, source.X + x, source.Y + y, 0) > 160)
                    {
                        if (dark)
                            SetColor(menu, position.X + i * 8 + x, position.Y + y, Source.NameOne, 83, 14);
                        else
                            art.CopyPixel(menu, glyph, source.X + x, source.Y + y, position.X + i * 8 + x, position.Y + y);
                    }
        }
    }

    private void SetColor(byte[] target, int x, int y, Source palette, int sx, int sy) =>
        art.CopyPixel(target, palette, sx, sy, x, y);

    private static Vector2I KeyboardCell(int column, int row) => new(24 + column * 8 + (column >= 6 ? 16 : 0), 46 + row * 16);

    private void Stamp(byte[] menu, Source sprite, Source underlying, Rect2I area, Vector2I at)
    {
        for (var y = 0; y < area.Size.Y; y++)
            for (var x = 0; x < area.Size.X; x++)
            {
                var sx = area.Position.X + x;
                var sy = area.Position.Y + y;
                if (art.IsDifferent(sprite, underlying, sx, sy))
                    art.CopyPixel(menu, sprite, sx, sy, at.X + x, at.Y + y);
            }
    }
}
