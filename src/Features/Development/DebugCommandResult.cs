namespace Oracles;

internal readonly record struct DebugCommandResult(string? RejectionReason)
{
    internal static DebugCommandResult Success => default;
    internal static DebugCommandResult Rejected(string reason) => new(reason);
}
