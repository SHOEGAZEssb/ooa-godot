namespace Oracle.Core;

/// <summary>Owns the scripted opening, combat replacements, and resulting observer for one room visit.</summary>
internal sealed class EncounterOpeningVisit
{
    private ScriptedEncounter? _recipe;

    internal EncounterOpening? Opening { get; private set; }
    internal EncounterObserver? Observer { get; private set; }

    internal bool TryStart(ScriptedEncounter? recipe, Func<byte, bool> hasStoryFlag)
    {
        if (Opening is not null ||
            recipe is not { Opening: { } opening, Actors: [var right, var left] } ||
            (recipe.Aftermath is { SavedFlag: not 0 } progress && hasStoryFlag(progress.SavedFlag)))
            return false;

        _recipe = recipe;
        Opening = new EncounterOpening(opening, right.Position, left.Position);
        return true;
    }

    internal OpeningUpdate Tick(WalkingPosition position, ReadOnlySpan<byte> contactAngles)
    {
        if (Opening is not { } opening || _recipe is not { } recipe)
            throw new InvalidOperationException("The scripted opening has not started.");

        var hadPatch = opening.PatchPublished;
        var wasApproaching = opening.ReadyToApproach;
        var converted = opening.Converted;
        opening.Tick(position, contactAngles);

        // The native interactions replace the left actor first, then the right.
        PositionedEnemyPlacement? replacement = opening.Converted == converted
            ? null : recipe.Actors[2 - opening.Converted];
        var handoff = replacement is not null && opening.Handoff ? recipe : null;
        if (handoff?.Observer is { } observer)
            Observer = new EncounterObserver(observer, opening.Recipe.Npc, opening.ObserverPoseAge);

        return new(!hadPatch && opening.PatchPublished, wasApproaching && opening.LocksMovement,
            opening.LocksMovement, replacement, (byte)opening.Converted, handoff);
    }

    internal bool ConsumeHandoff()
    {
        if (Opening?.Handoff != true)
            return false;
        ClearOpening();
        return true;
    }

    internal void ClearOpening()
    {
        Opening = null;
        _recipe = null;
    }

    internal void ClearObserver() => Observer = null;
}

internal readonly record struct OpeningUpdate(bool PublishPatch, bool FaceUp, bool LocksMovement,
    PositionedEnemyPlacement? Replacement, byte ReplacementSlot, ScriptedEncounter? Handoff);
