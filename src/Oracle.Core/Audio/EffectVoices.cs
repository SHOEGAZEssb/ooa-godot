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

    /// <summary>Whether the sound driver still reserves this hardware voice on the given update.</summary>
    public bool IsHeld(int channel, ulong update)
        => _channels[channel] is { } owner && update < owner.ReleasedAt;

    /// <summary>Clear the driver's effect voice owners and stop their streams.</summary>
    public void Reset(Action<long> stop)
    {
        foreach (var channel in _channels)
            if (channel is { } owner)
                stop(owner.Stream);
        Array.Clear(_channels);
    }

    /// <summary>Claim a channel after the playback stream starts successfully.</summary>
    public void Start(NativeSoundClip.Voice cue, ulong update, long stream)
        => _channels[cue.Channel] = new Owner(cue.Priority, update + cue.HeldUpdates, stream);
}
