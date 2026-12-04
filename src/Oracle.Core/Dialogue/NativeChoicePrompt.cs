namespace Oracle.Core;

/// <summary>A native textbox introduction followed by the original two cursor positions.</summary>
public sealed class NativeChoicePrompt(NativeTextbox introduction, byte[] yes, byte[] no)
{
    private bool _accept = true;
    public NativeTextbox Introduction { get; } = introduction;
    public bool IsChoosing { get; private set; }
    public bool AcceptSelected => _accept;
    public int CloseFrames { get; private set; }
    public ReadOnlySpan<byte> SelectionRgb => _accept ? yes : no;

    public void Open()
    {
        _accept = true;
        IsChoosing = false;
        CloseFrames = 0;
        Introduction.Open();
    }

    /// <summary>Advance the text and return a choice once its native closing delay has elapsed.</summary>
    internal bool? Tick(byte pressed, int frame)
    {
        if (Introduction.IsOpen)
        {
            Introduction.Tick((pressed & 3) != 0, (pressed & 0xf0) != 0, frame);
            IsChoosing = !Introduction.IsOpen;
            return null;
        }
        if (CloseFrames != 0)
            return --CloseFrames == 0 ? _accept : null;
        if (!IsChoosing)
            return null;
        if ((pressed & (byte)ItemButtons.B) != 0)
        {
            _accept = false;
            Introduction.EmitSound(0x84);
        }
        else if ((pressed & (byte)ItemButtons.A) != 0)
        {
            IsChoosing = false;
            CloseFrames = 3;
            Introduction.EmitSound(0x56);
        }
        else if ((pressed & ((byte)DPad.Left | (byte)DPad.Right)) != 0)
        {
            _accept = !_accept;
            Introduction.EmitSound(0x84);
        }
        return null;
    }

    public static NativeChoicePrompt Read(NativeTextbox introduction, Stream source)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(5).AsSpan().SequenceEqual("ORCP\x01"u8))
            throw new InvalidDataException("Invalid native choice artwork.");
        const int size = NativeTextbox.Width * NativeTextbox.Height * 3;
        var yes = reader.ReadBytes(size);
        var no = reader.ReadBytes(size);
        if (yes.Length != size || no.Length != size || source.ReadByte() != -1)
            throw new InvalidDataException("Invalid native choice cursor frames.");
        return new(introduction, yes, no);
    }
}
