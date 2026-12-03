namespace Oracle.Core;

/// <summary>Source-derived warning and victory text, and the script which selects them.</summary>
public sealed record EncounterDialogueRecipe(ushort LastEnemyText, ushort ClearedText, SceneProgram Program);
