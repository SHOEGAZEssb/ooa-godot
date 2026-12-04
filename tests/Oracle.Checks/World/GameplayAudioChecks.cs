using System.Security.Cryptography;
using Oracle.Core;

internal static class GameplayAudioChecks
{
    internal static void Verify(string directory)
    {
        foreach (var game in new[] { Game.Ages, Game.Seasons })
        {
            var name = game.ToString().ToLowerInvariant();
            var bytes = File.ReadAllBytes(Path.Combine(directory, name + "-room-music.ormu"));
            var expected = game == Game.Ages
                ? "92e54115bb72aa21616e5576e173147adc9575dffcd9ecf2bf6a3847f2012eae"
                : "dbf29d64fff1976ce9369364695b621b285fb75017a0adbde65498aae68a5df0";
            Check(Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant() == expected, "native assignment bytes");
            var catalog = RoomMusicCatalog.Read(new MemoryStream(bytes), game);
            var (outside, same, cave) = game == Game.Ages
                ? (new LayoutAddress(0, 0x37), new LayoutAddress(0, 0x52), new LayoutAddress(5, 0xb8))
                : (new LayoutAddress(0, 0x2e), new LayoutAddress(0, 0x38), new LayoutAddress(5, 0xbc));
            Check(catalog.ForRoom(outside) == 3 && catalog.ForRoom(same) == 3 && catalog.ForRoom(cave) == 0x36, "native room examples");
            var soundtrack = new RoomAudio();
            soundtrack.Enable(catalog, outside);
            Check(soundtrack is { Music: 3, MusicRevision: 1 }, "outdoor music");
            soundtrack.EnterRoom(same);
            Check(soundtrack is { Music: 3, MusicRevision: 1 }, "matching track keeps playing across rooms");
            soundtrack.EnterRoom(cave);
            Check(soundtrack is { Music: 0x36, MusicRevision: 2 }, "cave music change");
            soundtrack.Submit(0x4d);
            soundtrack.Submit(0x4d);
            soundtrack.Submit(0x6c);
            Check(soundtrack.Effects.SequenceEqual(new byte[] { 0x4d, 0x6c }), "native command order and one hit per clip");
            soundtrack.Submit(3);
            soundtrack.BeginUpdate();
            soundtrack.EnterRoom(cave);
            Check(soundtrack is { Music: 3, MusicRevision: 3, Effects.Count: 0 }, "scripted music persists inside this room");
            soundtrack.EnterRoom(outside);
            Check(soundtrack is { Music: 3, MusicRevision: 3 }, "matching destination does not restart a scripted track");

            foreach (var id in bytes.AsSpan(6).ToArray().Where(command => command != 0).Distinct()
                .Concat(new byte[] { 0x4c, 0x4d, 0x4f, 0x53, 0x6b, 0x6c, 0x71, 0x74, 0x87, 0xa3 }))
            {
                using var sound = File.OpenRead(Path.Combine(directory, $"{name}-sound-{id:x2}.orau"));
                var clip = NativeSoundClip.Read(sound, game, id);
                Check(clip.Loops == (id < NativeSoundClip.FirstEffect) && clip.Samples > 0 &&
                    clip.Pcm.AsSpan().ContainsAnyExcept((byte)0), $"native PCM ${id:x2}");
                if (id == 3)
                    Check(clip.LoopStart == 210672 && clip.Samples == 1474704, "overworld loop");
                if (id == 0x36)
                    Check(clip.LoopStart == 549 && clip.Samples == 553563, "cave loop");
            }

            void Check(bool success, string detail)
            {
                if (!success)
                    throw new InvalidDataException($"Native {game} gameplay audio mismatch: {detail}.");
            }
        }
    }
}
