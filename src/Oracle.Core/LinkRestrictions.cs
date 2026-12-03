namespace Oracle.Core;

/// <summary>Control gates published by room actors for Link's next update.</summary>
[Flags]
public enum LinkRestrictions : byte
{
    None = 0,
    Movement = 1,
    Sword = 2,
}
