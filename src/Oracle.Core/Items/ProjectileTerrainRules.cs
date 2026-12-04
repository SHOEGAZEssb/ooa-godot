namespace Oracle.Core;

/// <summary>Original item passability by collision profile, angle, and metatile.</summary>
public sealed class ProjectileTerrainRules
{
    internal const int ProfileSize = 32 * 256 + 32;
    private readonly byte[] _data;
    private readonly int _offset;

    internal ProjectileTerrainRules(byte[] data, int offset)
        => (_data, _offset) = (data, offset);

    internal sbyte Elevation(byte profile, int angle, byte tile)
        => (sbyte)_data[_offset + profile * ProfileSize + angle * 256 + tile];
}
