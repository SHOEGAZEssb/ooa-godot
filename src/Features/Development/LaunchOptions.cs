using System.Globalization;

namespace Oracles;

/// <summary>Parses Godot user arguments. Explicit game or hexadecimal room selection bypasses the main menu.</summary>
public sealed class LaunchOptions
{
    private readonly string[] _arguments;
    public LaunchOptions() : this(OS.GetCmdlineUserArgs()) { }
    internal LaunchOptions(string[] arguments) => _arguments = arguments;
    internal OracleGame DirectGame => _arguments.FirstOrDefault(arg => arg.StartsWith("--game=", StringComparison.OrdinalIgnoreCase))?.ToLowerInvariant() switch
    {
        null or "--game=ages" => OracleGame.Ages,
        "--game=seasons" => OracleGame.Seasons,
        var option => throw new ArgumentException($"Unknown {option}. Use --game=ages or --game=seasons.")
    };

    public int StartingGroup => ParseHex("--group=", GetDefaultGroup(), 0, 7);
    public int StartingRoom => ParseHex("--room=", GetDefaultRoom(), 0, 0xff);
    public bool HasWorldOverride => HasArgument("--group=") || HasArgument("--room=");
    internal bool DirectLaunchRequested => HasWorldOverride || Has("--skip-menu") || HasArgument("--game=");
    public bool ShowMainMenu => !HasValidationFlag() && !DirectLaunchRequested;
    /// <summary>Matches a complete argument case-insensitively.</summary>
    public bool Has(string flag) => Array.Exists(
        _arguments, argument => argument.Equals(flag, StringComparison.OrdinalIgnoreCase));

    private int GetDefaultGroup()
    {
        // keep room-only development commands and validation
        // in overworld group 0. The development launch starts at Ancient
        // Tomb's entrance, room $5:$aa.
        return DirectGame == OracleGame.Seasons || HasValidationFlag() || HasArgument("--room=") ? 0 : 5;
    }

    private int GetDefaultRoom()
    {
        // preserve the historical room $11 fallback when a group or a
        // validation was explicitly requested without a room.
        return DirectGame == OracleGame.Seasons ? 0xb6 : HasValidationFlag() || HasArgument("--group=") ? 0x11 : 0xaa;
    }

    private bool HasValidationFlag() => Has("--validate");

    private bool HasArgument(string prefix) => Array.Exists(
        _arguments,
        argument => argument.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));

    private int ParseHex(string prefix, int fallback, int minimum, int maximum)
    {
        foreach (string argument in _arguments)
        {
            if (!argument.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                continue;
            string value = argument[prefix.Length..].Replace("0x", "", StringComparison.OrdinalIgnoreCase);
            if (int.TryParse(value, NumberStyles.HexNumber, null, out int parsed) &&
                parsed >= minimum && parsed <= maximum)
                return parsed;
        }
        return fallback;
    }
}
