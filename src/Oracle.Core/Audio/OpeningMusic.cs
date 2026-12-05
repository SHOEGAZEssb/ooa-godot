namespace Oracle.Core;

/// <summary>Music interactions admitted from native objects during a fresh opening.</summary>
internal sealed class OpeningMusic(RoomObjectCatalog objects, byte mode, Func<LayoutAddress, byte> roomFlags)
{
    private byte _interaction;
    private bool _carnivalStarted;

    internal void Leave() => _interaction = 0;

    internal void Enter(LayoutAddress room)
    {
        _interaction = 0;
        foreach (var actor in objects.Select(room.Group, room.Index, mode))
        {
            if (actor.Subtype != 0)
                continue;
            if (objects.Game == Game.Ages &&
                (actor is { Kind: RoomObjectKind.Interaction, Id: 0x2f } ||
                 actor is { Kind: RoomObjectKind.PositionedInteraction, Id: 0x31 } && (roomFlags(room) & 0x40) == 0))
            {
                _interaction = actor.Id;
                return;
            }

            // The native Carnival emitter checks the completion flag of the adjacent dance scene.
            if (objects.Game == Game.Seasons && actor is { Kind: RoomObjectKind.Interaction, Id: 0x85 } &&
                (roomFlags(new(room.Group, 0x98)) & 0x40) == 0)
            {
                _interaction = actor.Id;
                return;
            }
        }
    }

    internal void Tick(RoomAudio audio, int x)
    {
        switch (_interaction)
        {
            case 0x31: // Impa's introductory performance
                audio.Submit(0x0f);
                _interaction = 0;
                break;
            case 0x2f: // Direct entry can arrive without a scroll cue.
                if (audio.Music != 0x08)
                    audio.Submit(0x08);
                audio.SetMusicVolume(2);
                _interaction = 0;
                break;
            case 0x85: // Carnival volume follows Link while the emitter remains active
                // A fresh prologue can hand us the already-playing Carnival score.
                if (!_carnivalStarted && audio.Music != 0x08)
                    audio.Submit(0x08);
                _carnivalStarted = true;
                audio.SetMusicVolume(x < 0x70 ? (byte)1 : (byte)2);
                break;
        }
    }
}
