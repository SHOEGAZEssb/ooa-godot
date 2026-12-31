using System.Collections;

namespace Oracles;

/// <summary>
/// Owns the dynamic named actors used by the Nayru intro, including spawning,
/// required and reverse lookup, animation-template aliases, visibility, and
/// lifecycle cleanup across its temporary room loads.
/// </summary>
internal sealed class NayruActorRegistry : IReadOnlyDictionary<string, NpcCharacter>
{
    private readonly RoomSession _rooms;
    private readonly RoomEntityManager _entities;
    private readonly NayruIntroEventDatabase _database;
    private readonly Action<string, NpcCharacter> _nativeUpdate;
    private readonly Dictionary<string, NpcCharacter> _actors = new();
    private readonly Dictionary<NpcCharacter, string> _names = new();

    public NayruActorRegistry(
        RoomSession rooms,
        RoomEntityManager entities,
        NayruIntroEventDatabase database, Action<string, NpcCharacter> nativeUpdate)
    {
        _nativeUpdate = nativeUpdate;
        _rooms = rooms;
        _entities = entities;
        _database = database;
    }

    public NpcCharacter this[string name] => _actors.TryGetValue(name, out NpcCharacter? actor)
        ? actor
        : throw new InvalidOperationException(
            $"Nayru intro actor '{name}' is not registered in the current scene.");

    public IEnumerable<string> Keys => _actors.Keys;
    public IEnumerable<NpcCharacter> Values => _actors.Values;
    public int Count => _actors.Count;

    public bool ContainsKey(string name) => _actors.ContainsKey(name);

    public bool TryGetValue(string name, out NpcCharacter actor) =>
        _actors.TryGetValue(name, out actor!);

    public bool TryGetActive(string name, out NpcCharacter actor)
    {
        if (TryGetValue(name, out actor) && !actor.IsRetired && GodotObject.IsInstanceValid(actor) && actor.Active)
            return true;
        actor = null!;
        return false;
    }

    public string? NameOf(NpcCharacter actor) =>
        _names.TryGetValue(actor, out string? name) ? name : null;

    public NpcCharacter Spawn(
        string template,
        string name,
        Vector2? position = null,
        bool solid = false,
        Func<NpcCharacter, TasNpcSlotSnapshot>? diagnostics = null)
    {
        ActorRecord actor = _database.Actor(template);
        NpcCharacter npc = _entities.Spawn<NpcCharacter>(new CutsceneNpcSpawn(
            actor.ToNpcRecord(_rooms.ActiveGroup, _rooms.CurrentRoom.Id),
            $"NayruIntro_{name}", Solid: solid, Diagnostics: diagnostics,
            NativeUpdate: name is "GhostVeran" or "HumanVeran" or "Impa" ? actor => _nativeUpdate(name, actor) : null,
            AlwaysUpdate: name == "GhostVeran"));
        ApplyExtraGraphics(npc, actor);
        if (position.HasValue)
            npc.Position = position.Value;
        Register(name, npc);
        return npc;
    }

    internal IRoomEntity CreateIntroPlacement(NativeObjectInstruction instruction, Action<string, NpcCharacter> initialize, Action<string, NpcCharacter> update, Func<string, NpcCharacter, OracleObjectPosition> logicalPosition, Func<string, NpcCharacter, TasNpcSlotSnapshot?> diagnostics)
    {
        ActorRecord actor = _database.IntroPlacement(instruction);
        string name = actor.Name;
        int textId = name switch { "Bear" => 0x5702, "Monkey" => 0x5704, "Rabbit" => 0x5705,
            "Boy" => 0x2510, "Bird" => 0x3214, _ => 0 };
        NpcRecord record = actor.ToNpcRecord(_rooms.ActiveGroup, _rooms.CurrentRoom.Id);
        if (textId != 0) record = record with { TextId = textId, Message = _database.Text(textId).Message };
        var npc = NpcCharacter.CreateFromRecord(record, AgesGameContent.AssetRoot);
        npc.Name = $"NayruIntro_{name}";
        ApplyExtraGraphics(npc, actor);
        Register(name, npc);
        byte header = InteractionGraphicsHeaders.For(AgesGameContent.AssetRoot).Get(instruction.Id, instruction.SubId);
        return new DeferredCutsceneNpcRoomEntity(npc, _entities.RuntimeState, textId != 0, name is "Nayru" or "Ralph", header,
            actor.Animation(actor.InitialAnimation), initialized => initialize(name, initialized),
            updated => update(name, updated),
            // Ralph subid $00 retains objectSetVisiblec2 from state zero;
            // its script/body tail never recalculates relative priority.
            fixedVisibleFlags: name == "Ralph" ? 0xc2 : null, initialVisibleFlags: 0xc2,
            logicalPosition: actor => logicalPosition(name, actor),
            diagnostics: actor => diagnostics(name, actor), updateAtNativeVisit: true);
    }

    internal IRoomEntity CreateVignettePlacement(NativeObjectInstruction instruction, string name,
        Action<NpcCharacter> initialize, Action<NpcCharacter> update,
        Func<NpcCharacter, TasNpcSlotSnapshot?> diagnostics, bool hidden = false, int initialAnimationUpdates = 0)
    {
        ActorRecord actor = _database.Actor(name);
        if (actor.Id != instruction.Id || actor.SubId != instruction.SubId ||
            actor.Y != instruction.Y || actor.X != instruction.X)
            throw new InvalidOperationException($"Vignette actor '{name}' does not match the imported source placement.");
        var npc = NpcCharacter.CreateFromRecord(actor.ToNpcRecord(_rooms.ActiveGroup, _rooms.CurrentRoom.Id),
            AgesGameContent.AssetRoot);
        npc.Name = $"NayruIntro_{name}";
        ApplyExtraGraphics(npc, actor);
        Register(name, npc);
        var header = InteractionGraphicsHeaders.For(AgesGameContent.AssetRoot).Get(instruction.Id, instruction.SubId);
        return new DeferredCutsceneNpcRoomEntity(npc, _entities.RuntimeState, false, false, header,
            actor.Animation(actor.InitialAnimation), initialize, update,
            fixedVisibleFlags: hidden ? 0x82 : 0xc2, diagnostics: diagnostics,
            initiallyHidden: hidden, initialAnimationUpdates: initialAnimationUpdates);
    }

    public void Register(string name, NpcCharacter actor)
    {
        if (_actors.TryGetValue(name, out NpcCharacter? previous))
            _names.Remove(previous);
        if (_names.TryGetValue(actor, out string? previousName) && previousName != name)
            _actors.Remove(previousName);
        _actors[name] = actor;
        _names[actor] = name;
    }

    public string AnimationSource(string name, int animation)
    {
        string template = name switch
        {
            "Impa" or "AftermathImpa" => "AftermathImpa",
            _ when name.StartsWith("VignetteMonkey", StringComparison.Ordinal) => "Monkey",
            _ => name
        };
        return _database.Actor(template).Animation(animation);
    }

    public void SetAnimation(string name, int animation)
    {
        if (!TryGetValue(name, out NpcCharacter actor) || !actor.Active)
            return;
        actor.SetScriptAnimation(AnimationSource(name, animation));
    }

    public void SetAnimationIfChanged(string name, int animation)
    {
        if (!TryGetValue(name, out NpcCharacter actor) || !actor.Active)
            return;
        string source = AnimationSource(name, animation);
        if (actor.CurrentScriptAnimationSource != source)
            actor.SetScriptAnimation(source);
    }

    public bool IsUsingAnimation(string name, int animation) =>
        TryGetValue(name, out NpcCharacter actor) &&
        actor.CurrentScriptAnimationSource == AnimationSource(name, animation);

    public void Hide(string name)
    {
        if (TryGetValue(name, out NpcCharacter actor))
            actor.SetActive(false);
    }

    public void Clear(bool deactivateActors)
    {
        if (deactivateActors)
        {
            foreach (NpcCharacter actor in _actors.Values)
            {
                if (!GodotObject.IsInstanceValid(actor)) continue;
                actor.SetScriptDrawOffset(Vector2.Zero);
                actor.SetActive(false);
            }
        }
        _actors.Clear();
        _names.Clear();
    }

    public IEnumerator<KeyValuePair<string, NpcCharacter>> GetEnumerator() =>
        _actors.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    private static void ApplyExtraGraphics(
        NpcCharacter npc,
        ActorRecord actor)
    {
        if (!string.IsNullOrEmpty(actor.ExtraSprite))
            npc.AppendScriptGraphics(actor.ExtraSprite);
    }
}
