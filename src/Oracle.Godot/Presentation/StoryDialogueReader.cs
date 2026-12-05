using Oracle.Core;

namespace Oracle.Desktop;

/// <summary>Resolves native dialogue for a selected name and message speed.</summary>
internal sealed class StoryDialogueReader
{
    private readonly string _gameName;
    private readonly string _playerName;
    private readonly byte _speed;
    private readonly Func<string, string, Stream?> _open;
    private readonly Action<byte> _playSound;
    private readonly Action<string>? _reportVariant;
    private readonly DialogueFont? _font;

    internal StoryDialogueReader(Game game, string playerName, byte speed, Func<string, string, Stream?> open,
        Action<byte> playSound, Action<string>? reportVariant = null)
    {
        _gameName = game.ToString().ToLowerInvariant();
        (_playerName, _speed, _open, _playSound, _reportVariant) = (playerName, speed, open, playSound, reportVariant);
        using var font = open(_gameName, "ornf");
        _font = font is null ? null : DialogueFont.Read(font, game);
    }

    internal Stream? Open(string key)
    {
        if (_speed != 2 && _open($"{key}-speed-{_speed}", "ordg") is { } variant)
        {
            _reportVariant?.Invoke(key);
            return variant;
        }
        return _open(key, "ordg");
    }

    internal NativeTextbox? Read(ushort line) => ReadNamed(line) ?? ReadPlain(line);

    internal NativeTextbox? ReadNamed(ushort line)
    {
        using var source = line == 0 || _font is null ? null : Open($"{_gameName}-text-{line:x4}-name-{_playerName.Length}");
        return source is null ? null : NativeTextbox.Read(source, (byte)line, _font, _playerName, _playSound);
    }

    internal NativeTextbox? ReadPlain(ushort line)
    {
        using var source = line == 0 ? null : Open($"{_gameName}-text-{line:x4}");
        return source is null ? null : NativeTextbox.Read(source, (byte)line, playSound: _playSound);
    }
}
