using Godot;
using Oracle.Core;
using Source = Oracle.Desktop.FileMenuArt.Source;

namespace Oracle.Desktop;

/// <summary>Composes real menu artwork from the current input and file state.</summary>
internal sealed class FileMenuComposer(FileMenuArt art)
{
    internal int PortraitPhase(FileSelection selection, IReadOnlyList<StartupFile?> files)
    {
        var index = MainSlot(selection);
        var main = selection.Screen is FileSelectionScreen.Files or FileSelectionScreen.MessageSpeed or FileSelectionScreen.LaunchFade;
        return art.SupportsPortraits && main && index < files.Count && files[index] is not null ? selection.PortraitPhase : 0;
    }

    private static int MainSlot(FileSelection selection) => selection.Screen is
        FileSelectionScreen.MessageSpeed or FileSelectionScreen.LaunchFade ? selection.SelectedSlot : selection.Selection;

    internal byte[] Draw(FileSelection selection, IReadOnlyList<StartupFile?> files)
    {
        return selection.Screen switch
        {
            FileSelectionScreen.NewFileOptions => DrawOptions(selection.Selection),
            FileSelectionScreen.Name => DrawName(selection),
            FileSelectionScreen.CopySource or FileSelectionScreen.CopyTarget or FileSelectionScreen.CopyConfirm => DrawCopy(selection, files),
            FileSelectionScreen.EraseSelect or FileSelectionScreen.EraseConfirm or FileSelectionScreen.EraseDrain => DrawErase(selection, files),
            _ => DrawFiles(selection, files)
        };
    }

    private byte[] DrawFiles(FileSelection selection, IReadOnlyList<StartupFile?> files)
    {
        var menu = art.Copy(Source.Files);
        var chosen = new Rect2I(8, 54, 7, 12);
        var hasSpeed = selection.Screen is FileSelectionScreen.MessageSpeed or FileSelectionScreen.LaunchFade;
        var index = MainSlot(selection);
        var pointer = index < FileSelection.Slots
            ? new Vector2I(8, 54 + index * 24)
            : new Vector2I(34 + selection.LowerChoice * 56, 122);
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
            art.DrawFilePortrait(menu, PortraitPhase(selection, files), actions: false);
        }
        if (index == FileSelection.FileActions)
        {
            art.DrawFilePortrait(menu, 0, actions: true);
            art.DrawButtonAcorn(menu, pointer);
        }
        else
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
            StartupClip.ApplyWhiteFadeRgb(menu, selection.LaunchWhiteOffset);
        return menu;
    }

    private byte[] DrawCopy(FileSelection selection, IReadOnlyList<StartupFile?> files)
    {
        var menu = art.Copy(Source.CopyQuit);
        var firstCursor = new Rect2I(8, 52, 8, 16);
        var quitCursor = new Vector2I(34, 122);
        art.Patch(menu, Source.CopyFirst, new Rect2I(quitCursor, firstCursor.Size), quitCursor);

        var source = selection.CopySourceSlot;
        for (var slot = 0; slot < files.Count; slot++)
        {
            var name = selection.UnreadableSlot(slot) ? "ERROR" : files[slot]?.Name;
            if (name is not null)
            {
                DrawLetters(menu, name, new Vector2I(24, 54 + slot * 24), dark: false);
                DrawLetters(menu, name, new Vector2I(96, 54 + slot * 24), dark: false);
            }
            if (source == slot)
                MarkSource(slot);
        }

        var cursor = selection.Selection;
        var target = cursor == FileSelection.FileActions
            ? quitCursor : new Vector2I(source is null ? 8 : 80, 52 + cursor * 24);
        if (cursor == FileSelection.FileActions)
            art.DrawButtonAcorn(menu, target);
        else
            Stamp(menu, Source.CopyFirst, Source.CopyQuit, firstCursor, target);
        if (selection.Screen == FileSelectionScreen.CopyConfirm)
            art.DrawButtonAcorn(menu, quitCursor + new Vector2I(56 * selection.LowerChoice, 0));
        return menu;

        void MarkSource(int slot)
        {
            // The original uses a blue sprite overlay to tint just the source glyphs.
            for (var y = 52 + slot * 24; y < 68 + slot * 24; y++)
            for (var x = 16; x < 64; x++)
            {
                var pixel = FileMenuArt.Offset(x, y);
                if (menu[pixel] < 128 || menu[pixel + 1] < 128 || menu[pixel + 2] < 128)
                    continue;
                menu[pixel] = 24;
                menu[pixel + 1] = 128;
                menu[pixel + 2] = 248;
            }
        }
    }

    private byte[] DrawErase(FileSelection selection, IReadOnlyList<StartupFile?> files)
    {
        var menu = art.Copy(Source.EraseQuit);
        var acorn = new Rect2I(8, 52, 8, 16);
        var quit = new Vector2I(34, 122);
        art.Patch(menu, Source.EraseFirst, new Rect2I(quit, acorn.Size), quit);
        for (var slot = 0; slot < files.Count; slot++)
        {
            var name = selection.UnreadableSlot(slot) ? "ERROR" : files[slot]?.Name;
            if (name is not null)
                DrawLetters(menu, name, new Vector2I(24, 54 + slot * 24), dark: false);
        }

        var index = selection.Selection;
        if (index == FileSelection.FileActions)
        {
            art.DrawButtonAcorn(menu, quit);
            return menu;
        }

        if (files[index] is not null)
        {
            var portrait = new Rect2I(73, 57, 78, 46);
            art.Patch(menu, Source.EraseOccupied, portrait, portrait.Position);
            var hearts = new Rect2I(80, 80, 64, 16);
            art.Patch(menu, Source.EraseFirst, hearts, hearts.Position);
            var capacity = selection.HeartCapacityAt(index);
            var remaining = selection.Screen == FileSelectionScreen.EraseDrain ? selection.EraseDisplayedQuarters : capacity;
            var columns = capacity > 56 ? 8 : 7;
            for (var heart = 0; heart < Math.Min(capacity / 4, columns * 2); heart++)
            {
                var quarters = Math.Clamp(remaining - heart * 4, 0, 4);
                art.Patch(menu, Source.EraseHearts, new Rect2I(quarters * 8, 0, 8, 8),
                    hearts.Position + new Vector2I((heart % columns) * 8, (heart / columns) * 8));
            }
        }
        Stamp(menu, Source.EraseFirst, Source.EraseQuit, acorn, new(8, 52 + index * 24));
        if (selection.Screen != FileSelectionScreen.EraseSelect)
            art.DrawButtonAcorn(menu, quit + new Vector2I(56 * selection.LowerChoice, 0));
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
