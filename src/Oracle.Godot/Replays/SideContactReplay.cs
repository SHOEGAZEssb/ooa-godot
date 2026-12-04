using Oracle.Core;

namespace Oracle.Desktop;

/// <summary>Playable diagnostics: use normal inputs to meet a Keese in the native side corridor.</summary>
internal static class SideContactReplay
{
    internal static readonly LayoutAddress Room = new(5, 0x25);
    internal const byte SpawnTile = 0x9c;
    internal const ushort Seed = 0xc27e;
    internal const int SwordTick = 93;

    internal static DPad Input(int tick) => tick switch
    {
        >= 41 and <= 55 => DPad.Up,
        >= 58 and <= 101 => DPad.Down,
        _ => DPad.None,
    };
}
