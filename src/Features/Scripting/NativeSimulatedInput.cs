
namespace Oracles;

// bank0.s:setSimulatedInputAddress/getSimulatedInput. The live union stays in
// WRAM; this owner retains only the immutable program and its cursor.
internal sealed class NativeSimulatedInput(OracleRuntimeState runtime, Action clearPegasus)
{
    internal const byte ReverseDirections = 2;
    internal const byte HoldLastKeyMask = 0x80;
    private IReadOnlyList<NativeSimulatedInputEntry>? _program;
    private int _index;
    private object? _owner;
    internal bool Enabled => runtime.ReadField("wUseSimulatedInput") != 0;
    private int Counter
    {
        get => runtime.ReadField("wSimulatedInputCounter") | (runtime.ReadField("wSimulatedInputCounter", 1) << 8);
        set
        {
            runtime.SetField("wSimulatedInputCounter", (byte)value);
            runtime.SetField("wSimulatedInputCounter", (byte)(value >> 8), 1);
        }
    }

    internal void Install(IReadOnlyList<NativeSimulatedInputEntry> program, object? owner = null)
    {
        _program = program;
        _owner = owner;
        _index = 0;
        Counter = 0;
        SetEnabled(1);
        clearPegasus();
    }
    internal void SetEnabled(int value)
    {
        runtime.SetField("wUseSimulatedInput", (byte)value);
        if (value == 0) _owner = null;
    }

    // Cancellation must not clear a successor's already-installed stream.
    internal void Cancel(object owner)
    {
        if (ReferenceEquals(_owner, owner)) SetEnabled(0);
    }
    internal int Sample(int paletteMode)
    {
        // the source returns A=palette mode without touching its counter.
        if (paletteMode != 0) return paletteMode;
        if ((runtime.ReadField("wUseSimulatedInput") & HoldLastKeyMask) == 0)
        {
            int remaining = Math.Max(0, Counter - 1);
            Counter = remaining;
            if (remaining == 0)
            {
                if (_program is null || _index >= _program.Count)
                    throw new NotSupportedException("bank0.s:getSimulatedInput ran beyond its imported native stream.");
                var entry = _program[_index++];
                Counter = entry.Frames;
                if ((entry.Frames & 0x8000) != 0) SetEnabled(0xff);
                else runtime.SetField("wSimulatedInputValue", entry.Keys);
            }
        }
        return runtime.ReadField("wSimulatedInputValue");
    }
}

internal readonly record struct NativeSimulatedInputEntry(int Frames,byte Keys);
