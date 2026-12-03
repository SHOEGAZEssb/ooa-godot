namespace Oracle.Core;

/// <summary>Two native ordinary Stalfos poses and the measured body hit response.</summary>
public sealed record StalfosArtwork(BodyContact Contact, byte[][] Poses)
{
    public const int Size = 24;

    public static StalfosArtwork Read(Stream source)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(5).AsSpan().SequenceEqual("ORSA\x01"u8))
            throw new InvalidDataException("Invalid ordinary Stalfos art header.");
        var contact = new BodyContact(reader.ReadByte(), reader.ReadByte(), reader.ReadByte(), reader.ReadByte(), reader.ReadByte());
        var poses = new[] { reader.ReadBytes(Size * Size * 4), reader.ReadBytes(Size * Size * 4) };
        if (poses.Any(pose => pose.Length != Size * Size * 4) || source.ReadByte() != -1)
            throw new InvalidDataException("Incorrect ordinary Stalfos art length.");
        return new(contact, poses);
    }
}
