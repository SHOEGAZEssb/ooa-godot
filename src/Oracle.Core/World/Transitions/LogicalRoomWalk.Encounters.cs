namespace Oracle.Core;

public sealed partial class LogicalRoomWalk
{
    private readonly EncounterOpeningVisit _encounterOpening = new();
    private readonly EncounterSceneVisit _encounterScene = new();
    private readonly CardinalArcherGroup _encounterArchers = new();
    private Func<LayoutAddress, ScriptedEncounter?>? _findEncounter;
    private ActorMotion? _encounterMotion;
    private OracleRandom? _encounterRandom;
    private BodyContact? _encounterBody;
    private ItemDropRules? _encounterDropRules;
    private HashSet<byte> _storyFlags = [];
    private bool _encounterControlLock;
    private AxisWaypoint[]? _encounterPath;
    private ScriptedAxisWalk? _encounterWalking;

    public EncounterOpening? OpeningEncounter => _encounterOpening.Opening;
    public EncounterObserver? EncounterObserver => _encounterOpening.Observer;
    public IReadOnlyList<CardinalArcher> EncounterArchers => _encounterArchers.Actors;
    public IEnumerable<EnemyArrow> EncounterArrows => _encounterArchers.Arrows;
    public bool EncounterVictoryText => _encounterScene.IsVictoryLine;
    public ushort? EncounterText => OpeningEncounter?.Text ?? _encounterScene.Text;
    public bool EncounterTransitionsLocked => OpeningEncounter is not null || _encounterScene.DepartureLocksTransitions;
    private LinkRestrictions EncounterRestrictions => OpeningEncounter?.LocksMovement == true || _encounterControlLock
        ? LinkRestrictions.Movement | LinkRestrictions.Sword : LinkRestrictions.None;

    public bool HasStoryFlag(byte id) => _storyFlags.Contains(id);
    public ushort EncounterRandomState => _encounterRandom?.State ?? 0;

    public void EnableEncounterOpenings(Func<LayoutAddress, ScriptedEncounter?> lookup, ActorMotion motion,
        OracleRandom random, BodyContact body, ItemDropRules drops, IEnumerable<byte> storyFlags)
    {
        (_findEncounter, _encounterMotion, _encounterRandom, _encounterBody, _encounterDropRules) =
            (lookup, motion, random, body, drops);
        _storyFlags.UnionWith(storyFlags);
        EnterEncounter();
    }

    private void EnterEncounter()
    {
        _encounterOpening.ClearOpening();
        _encounterOpening.ClearObserver();
        _encounterScene.Clear();
        _encounterArchers.Clear();
        _encounterPath = null;
        _encounterWalking = null;
        _encounterControlLock = false;
        if (_findEncounter?.Invoke(Room.Address) is { } recipe &&
            recipe.Actors.All(actor => actor is { Enemy: 0x20, Subtype: 0 }))
            _encounterOpening.TryStart(recipe, HasStoryFlag);
    }

    public void CloseEncounterText()
    {
        if (OpeningEncounter?.Text is not null)
            OpeningEncounter.CloseText();
        else
            _encounterScene.CloseText();
    }

    private void TickEncounterOpening(EncounterOpening scene)
    {
        if (_encounterMotion is not { } motion)
            return;
        var update = _encounterOpening.Tick(Position, motion.ContactAngles);
        if (update.PublishPatch)
            _tiles.Replace(scene.Recipe.Tile, scene.Recipe.Replacement, scene.Recipe.Collision);
        if (update.FaceUp)
            (Facing, PoseAngle) = (0, 0xff);
        if (update.Replacement is { } actor)
            _encounterArchers.Actors = [.. EncounterArchers, new CardinalArcher(actor, motion, update.ReplacementSlot)];
        if (update.Handoff is { } recipe)
        {
            _encounterPath = recipe.Aftermath?.Path;
            _encounterScene.Start(recipe.Dialogue, recipe.Aftermath?.Program, recipe.Departure,
                ApplyEncounterEffect, AdvanceEncounterPath, _progress.ApplyLayoutSwap);
        }
    }

    private void TickEncounterCombat()
    {
        if (EncounterArchers.Count == 0 || _encounterMotion is not { } motion || _encounterRandom is not { } random)
            return;
        _encounterArchers.Tick(motion, random, Position, _tiles.Collisions);
        var blade = Sword.Active && _swordArtwork is { } sword ? sword.BladeAt(Position, Facing, Sword.Phase) : default;
        _encounterArchers.ResolveContacts(motion, _encounterBody, blade, Position, Vitality);
        foreach (var actor in EncounterArchers)
        {
            CountEnemyDefeat(actor.Defeat);
            actor.Defeat.ConsumeDropRoll(random, _encounterDropRules, actor.Placement.Enemy);
        }
    }

    private void TickEncounterActors()
    {
        var beforeParts = EncounterArchers.Count(actor => actor.Defeat.CountsAsEnemy);
        TickEncounterCombat();
        _encounterScene.TickDialogue(Position, beforeParts);
        if (OpeningEncounter is { } opening)
            TickEncounterOpening(opening);
        if (EncounterObserver is { } observer)
        {
            observer.Tick(beforeParts);
            Position = observer.Separate(Position);
        }
    }

    private void ApplyEncounterEffect(SceneEffect effect, byte value)
    {
        switch (effect)
        {
            case SceneEffect.SetControlLock:
                var locked = value != 0;
                if (locked && !_encounterControlLock)
                    Vitality.ProtectDuringSceneLock();
                _encounterControlLock = locked;
                ControlsLocked = locked;
                break;
            case SceneEffect.RestoreActorMovement:
                _encounterWalking = null;
                break;
            case SceneEffect.StartRoomTileSequence:
                if (!TryStartTileSequence())
                    throw new InvalidOperationException("The scripted room tile sequence could not start.");
                break;
            case SceneEffect.SetStoryFlag:
                _storyFlags.Add(value);
                break;
            // These are notifications for world-map and story presentation, not scene control.
            case SceneEffect.SetPastMapAdvice:
                EncounterMapAdvice = value;
                break;
            case SceneEffect.AdvancePastStoryStage:
                EncounterStoryAdvances++;
                break;
            default:
                throw new InvalidOperationException($"Unsupported encounter effect {effect}.");
        }
    }

    public byte EncounterMapAdvice { get; private set; }
    public int EncounterStoryAdvances { get; private set; }

    private bool AdvanceEncounterPath(byte index)
    {
        if (index != 0 || _encounterPath is not { } path)
            throw new InvalidOperationException("The encounter requested an unavailable movement preset.");
        _encounterWalking ??= new ScriptedAxisWalk(path);
        var facing = (byte)Facing;
        Position = _encounterWalking.Tick(Position, ref facing, out var angle);
        (Facing, PoseAngle) = (facing, angle);
        return _encounterWalking.Complete;
    }
}
