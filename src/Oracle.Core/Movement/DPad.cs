namespace Oracle.Core;

/// <summary>Held directional buttons in the native Game Boy input byte.</summary>
[Flags]
public enum DPad : byte
{
    None = 0,
    Right = 0x10,
    Left = 0x20,
    Up = 0x40,
    Down = 0x80,
}
