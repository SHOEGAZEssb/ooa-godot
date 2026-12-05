using System.Numerics;

namespace Oracle.Core;

[Flags]
public enum FrontendInput : byte { None = 0, A = 1, B = 2, Select = 4, Start = 8, Right = 16, Left = 32, Up = 64, Down = 128 }
public enum FileSelectionScreen : byte { Files, NewFileOptions, Name, MessageSpeed, LaunchFade, CopySource, CopyTarget, CopyConfirm, EraseSelect, EraseConfirm, EraseDrain }
public enum FileMenuSound : byte { None = 0, Backspace = 0x50, Confirm = 0x56, Move = 0x84 }
public enum UnavailableFileAction : byte { None, Erase, Secrets, GameLink, UnreadableSlot, EmptyCopySource, CopySlotChanged, EraseSlotChanged }

/// <summary>New-file seed state, separate from a running room's mutable state.</summary>
public readonly record struct StartupFile(string Name, byte MessageSpeed)
{
    public const int NameCapacity = 5;

    public bool IsValid => Name is { Length: > 0 and <= NameCapacity } && Name.Any(value => value != ' ') &&
        Name.All(value => value is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or ' ') && MessageSpeed < 5;
}

/// <summary>A slot placement that cannot write until the player confirms.</summary>
public interface IPendingSlotWrite
{
    StartupFile File { get; }
    StartupFile? TargetFile { get; }
    bool ReplacesFile => TargetFile is not null;
    void Confirm();
}

public readonly record struct StartupFileSummary(StartupFile File, int HeartQuarters);

public interface IPendingSlotErase
{
    StartupFileSummary? Summary { get; }
    void Confirm();
}

public interface IStartupFiles
{
    StartupFile? Read(int slot);
    StartupFileSummary? Inspect(int slot);
    void Create(int slot, StartupFile file);
    void SetMessageSpeed(int slot, byte speed);
    IPendingSlotWrite PrepareCopy(int source, int destination);
    IPendingSlotErase PrepareErase(int slot);
}

/// <summary>Original US new-file navigation and first-launch choices, independent of graphics and saves.</summary>
public sealed partial class FileSelection
{
    private const byte Directions = 0xf0;
    private const int DefaultMessageSpeed = 2;
    private const int FirstRepeat = 40;
    private const int RepeatPeriod = 4;
    private const int LaunchFadeUpdates = 35;
    private readonly IStartupFiles _saves;
    private readonly StartupFile?[] _files = new StartupFile?[Slots];
    private readonly bool[] _unreadable = new bool[Slots];
    private readonly int[] _healthCapacity = new int[Slots];
    private readonly bool _supportsErase;

    public FileSelection(IStartupFiles saves, bool supportsErase = true)
    {
        (_saves, _supportsErase) = (saves, supportsErase);
        for (var slot = 0; slot < Slots; slot++)
            RefreshSlot(slot);
    }

    private void RefreshSlot(int slot)
    {
        try
        {
            var summary = _saves.Inspect(slot);
            _files[slot] = summary?.File;
            _healthCapacity[slot] = summary?.HeartQuarters ?? 0;
            _unreadable[slot] = false;
        }
        catch (Exception error) when (IsReadError(error))
        {
            _files[slot] = null;
            _healthCapacity[slot] = 0;
            _unreadable[slot] = true;
        }
    }

    private static bool IsReadError(Exception error)
        => error is IOException or InvalidDataException or UnauthorizedAccessException;
    private readonly char[] _name = [' ', ' ', ' ', ' ', ' '];
    private byte _previous;
    private int _heldDirectionUpdates;
    private FileSelectionScreen? _enterNext;
    private bool _saveNext;
    private int _fade;
    private int _portraitClock;
    private int _column;
    private int _row;
    private int _lower;
    public const int Slots = 3;
    public const int FileActions = 3;
    public const int NameOptionRow = 5;
    public FileSelectionScreen Screen { get; private set; }
    public int Selection { get; private set; }
    public int SelectedSlot { get; private set; }
    public int NameOffset { get; private set; }
    public int NameColumn => _column;
    public int NameRow => _row;
    public int LowerChoice => _lower;
    public int MessageSpeed { get; private set; } = DefaultMessageSpeed;
    public ReadOnlySpan<char> Name => _name;
    public StartupFile? LaunchRequested { get; private set; }
    public UnavailableFileAction UnavailableAction { get; private set; }
    public FileMenuSound Sound { get; private set; }
    public int FadeUpdate => _fade;

    /// <summary>The native file-menu portrait flips after sixteen updates without restarting on selection.</summary>
    public int PortraitPhase => _portraitClock >> 4;

    /// <summary>The native palette is visible two updates after the launch press.</summary>
    public int LaunchWhiteOffset => Math.Clamp(_fade - 2, 0, 31);
    public StartupFile? FileAt(int slot) => _files[slot];
    public bool UnreadableSlot(int slot) => _unreadable[slot];
    public int HeartCapacityAt(int slot) => _healthCapacity[slot];

    public void RejectLaunch()
    {
        _unreadable[SelectedSlot] = true;
        _files[SelectedSlot] = null;
        LaunchRequested = null;
        Screen = FileSelectionScreen.Files;
        Selection = SelectedSlot;
    }

    public void Tick(FrontendInput buttons)
    {
        _portraitClock = (_portraitClock + 1) & 31;
        UnavailableAction = UnavailableFileAction.None;
        Sound = FileMenuSound.None;
        CopiedSlots = null;
        ErasedSlot = null;
        var held = (byte)buttons;
        var pressed = (FrontendInput)(held & ~_previous);
        var sharedDirection = (held & _previous & Directions) != 0;
        _previous = held;
        if (_enterNext is { } next)
        {
            _enterNext = null;
            Screen = next;
            _heldDirectionUpdates = 0;
            if (next is FileSelectionScreen.Files or FileSelectionScreen.NewFileOptions)
                (Selection, _lower) = (0, 0);
            if (next == FileSelectionScreen.Name)
            {
                Array.Fill(_name, ' ');
                (_column, _row, _lower, NameOffset) = (0, 0, 0, 0);
            }
            return;
        }
        if (_saveNext)
        {
            _saveNext = false;
            var name = new string(_name).TrimEnd();
            if (name.Length != 0)
            {
                var file = new StartupFile(name, DefaultMessageSpeed);
                _saves.Create(SelectedSlot, file);
                RefreshSlot(SelectedSlot);
            }
            _enterNext = FileSelectionScreen.Files;
            return;
        }

        switch (Screen)
        {
            case FileSelectionScreen.Files:
                if ((pressed & FrontendInput.Up) != 0)
                    SetFileSelection((Selection + 3) & 3);
                else if ((pressed & FrontendInput.Down) != 0)
                    SetFileSelection((Selection + 1) & 3);
                else if (Selection == FileActions)
                {
                    if ((pressed & FrontendInput.Left) != 0)
                        SetLowerAction(0);
                    else if ((pressed & FrontendInput.Right) != 0)
                        SetLowerAction(1);
                    else if (Confirm(pressed))
                    {
                        Sound = FileMenuSound.Confirm;
                        if (_lower == 0)
                            OpenCopy();
                        else if (_supportsErase)
                            OpenErase();
                        else
                            UnavailableAction = UnavailableFileAction.Erase;
                    }
                }
                else if (Confirm(pressed))
                {
                    Sound = FileMenuSound.Confirm;
                    SelectedSlot = Selection;
                    if (_unreadable[SelectedSlot])
                        UnavailableAction = UnavailableFileAction.UnreadableSlot;
                    else if (_files[SelectedSlot] is { } file)
                    {
                        MessageSpeed = file.MessageSpeed;
                        Screen = FileSelectionScreen.MessageSpeed;
                    }
                    else
                        _enterNext = FileSelectionScreen.NewFileOptions;
                }
                break;
            case FileSelectionScreen.CopySource:
            case FileSelectionScreen.CopyTarget:
            case FileSelectionScreen.CopyConfirm:
                TickCopy(pressed);
                break;
            case FileSelectionScreen.EraseSelect:
            case FileSelectionScreen.EraseConfirm:
            case FileSelectionScreen.EraseDrain:
                TickErase(pressed);
                break;
            case FileSelectionScreen.NewFileOptions:
                if ((pressed & FrontendInput.Down) != 0)
                    SetFileSelection((Selection + 1) % Slots);
                else if ((pressed & FrontendInput.Up) != 0)
                    SetFileSelection((Selection + 2) % Slots);
                else if ((pressed & (FrontendInput.B | FrontendInput.Select)) != 0)
                    _enterNext = FileSelectionScreen.Files;
                else if (Confirm(pressed))
                {
                    Sound = FileMenuSound.Confirm;
                    if (Selection == 0)
                        _enterNext = FileSelectionScreen.Name;
                    else
                        UnavailableAction = Selection == 1 ? UnavailableFileAction.Secrets : UnavailableFileAction.GameLink;
                }
                break;
            case FileSelectionScreen.Name:
                _heldDirectionUpdates = sharedDirection ? _heldDirectionUpdates + 1 : 0;
                var repeated = _heldDirectionUpdates >= FirstRepeat && _heldDirectionUpdates % RepeatPeriod == 0;
                EditName(repeated ? buttons : pressed);
                break;
            case FileSelectionScreen.MessageSpeed:
                if ((pressed & (FrontendInput.B | FrontendInput.Select)) != 0)
                    Screen = FileSelectionScreen.Files;
                else if ((pressed & FrontendInput.Right) != 0)
                    SetMessageSpeed(Math.Min(4, MessageSpeed + 1));
                else if ((pressed & FrontendInput.Left) != 0)
                    SetMessageSpeed(Math.Max(0, MessageSpeed - 1));
                else if (Confirm(pressed))
                {
                    try
                    {
                        _saves.SetMessageSpeed(SelectedSlot, (byte)MessageSpeed);
                        _files[SelectedSlot] = _saves.Read(SelectedSlot)
                            ?? throw new InvalidDataException("This slot no longer has a save.");
                        Screen = FileSelectionScreen.LaunchFade;
                        Sound = FileMenuSound.Confirm;
                        _fade = 0;
                    }
                    catch (Exception error) when (IsReadError(error) || error is InvalidOperationException)
                    {
                        RejectLaunch();
                        UnavailableAction = UnavailableFileAction.UnreadableSlot;
                    }
                }
                break;
            case FileSelectionScreen.LaunchFade:
                if (_fade < LaunchFadeUpdates)
                {
                    _fade++;
                    if (_fade == LaunchFadeUpdates)
                        LaunchRequested = _files[SelectedSlot];
                }
                break;
        }
    }

    private void SetFileSelection(int selection)
    {
        Selection = selection;
        Sound = FileMenuSound.Move;
    }

    private void SetLowerAction(int choice)
    {
        if (_lower != choice)
            Sound = FileMenuSound.Move;
        _lower = choice;
    }

    private void SetMessageSpeed(int speed)
    {
        if (MessageSpeed != speed)
            Sound = FileMenuSound.Move;
        MessageSpeed = speed;
    }

    private void EditName(FrontendInput input)
    {
        if (input == FrontendInput.None)
            return;
        // The text input handler dispatches the highest button bit.
        var button = (FrontendInput)(1 << BitOperations.Log2((uint)input));
        Sound = button switch
        {
            FrontendInput.B => FileMenuSound.Backspace,
            FrontendInput.A or FrontendInput.Select or FrontendInput.Start => FileMenuSound.Confirm,
            _ => FileMenuSound.Move,
        };
        switch (button)
        {
            case FrontendInput.Up:
            case FrontendInput.Down:
            case FrontendInput.Select:
                _row = (_row + (button == FrontendInput.Down ? 1 : 5)) % 6;
                if (_row == NameOptionRow)
                    _lower = _column < 3 ? 0 : _column < 6 ? 1 : 2;
                break;
            case FrontendInput.Left:
            case FrontendInput.Right:
                var step = button == FrontendInput.Left ? -1 : 1;
                if (_row == NameOptionRow)
                {
                    _lower = (_lower + step + 3) % 3;
                    _column = _lower * 3;
                }
                else
                    _column = (_column + step + 12) % 12;
                break;
            case FrontendInput.Start:
                EndName();
                break;
            case FrontendInput.B:
                _name[NameOffset] = ' ';
                NameOffset = Math.Max(0, NameOffset - 1);
                break;
            case FrontendInput.A:
                if (_row == NameOptionRow)
                {
                    if (_lower == 2)
                        EndName();
                    else
                        NameOffset = Math.Clamp(NameOffset + (_lower == 0 ? -1 : 1), 0, StartupFile.NameCapacity - 1);
                    break;
                }
                var letter = _row * 6 + _column % 6;
                _name[NameOffset] = letter < 26 ? (char)((_column < 6 ? 'A' : 'a') + letter) : ' ';
                NameOffset = Math.Min(StartupFile.NameCapacity - 1, NameOffset + 1);
                break;
        }
    }

    private void EndName()
    {
        if (_row == NameOptionRow && _lower == 2)
            _saveNext = true;
        (_row, _lower, _column) = (NameOptionRow, 2, 10);
    }

    private static bool Confirm(FrontendInput input) => (input & (FrontendInput.A | FrontendInput.Start)) != 0;
}
