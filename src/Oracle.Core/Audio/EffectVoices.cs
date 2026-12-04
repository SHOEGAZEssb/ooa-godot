namespace Oracle.Core;

/// <summary>Arbitrates native single-channel effects independently of PCM playback.</summary>
public sealed class EffectVoices
{
    private readonly record struct Owner(byte Priority, ulong ReleasedAt, long Stream);
    private readonly Owner?[] _channels = new Owner?[8];

    /// <summary>Check whether a cue can start and return the stream it would replace, if any.</summary>
    public bool CanStart(NativeSoundClip.Voice cue, ulong update, out long previous)
    {
        var current = _channels[cue.Channel];
        previous = current?.Stream ?? -1;
        return current is not { } owner || update >= owner.ReleasedAt || cue.Priority >= owner.Priority;
    }

    /// <summary>Claim a channel after the playback stream starts successfully.</summary>
    public void Start(NativeSoundClip.Voice cue, ulong update, long stream)
        => _channels[cue.Channel] = new Owner(cue.Priority, update + cue.HeldUpdates, stream);
}
