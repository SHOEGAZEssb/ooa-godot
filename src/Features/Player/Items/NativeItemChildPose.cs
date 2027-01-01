namespace Oracles;

// itemCreateChildWithID copies all eight direction, angle and XYZ bytes
// from the live Link object. Retain the fractions at allocation; later
// item handlers may overwrite only the high bytes.
internal readonly record struct NativeItemChildPose(Vector2 Position, Vector2I Facing, int Angle, int ZFixed)
{
    internal int Direction => OracleObjectMath.StrictCardinalDirectionIndex(Facing);

    internal void WriteTo(OracleRuntimeState memory, int address)
    {
        var xy = OracleObjectPosition.FromPixels(Position);
        memory.SetWramByte(address + 8, (byte)Direction);
        memory.SetWramByte(address + 9, unchecked((byte)Angle));
        void Word(int offset, int value)
        {
            memory.SetWramByte(address + offset, unchecked((byte)value));
            memory.SetWramByte(address + offset + 1, unchecked((byte)(value >> 8)));
        }
        Word(0x0a, xy.YFixed);
        Word(0x0c, xy.XFixed);
        Word(0x0e, ZFixed);
    }
}
