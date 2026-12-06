
namespace Oracles;

/// <summary>
/// One interaction actor and its pending A-button byte. The host decides when
/// to consume that byte and owns talk lifecycle, input control, and updates.
/// </summary>
internal sealed class ScriptActorBinding<TActor>(string name) where TActor : NpcCharacter
{
    public TActor? Actor { get; private set; }
    public bool ButtonSensitive => Actor?.ScriptButtonSensitive == true;
    private int ButtonByte
    {
        get => Actor?.PressedAButton ?? 0;
        set { if (Actor is { } actor) actor.PressedAButton = value; }
    }
    public bool ButtonPending => ButtonByte != 0;
    internal bool ButtonSelected => (ButtonByte & 1) != 0;
    public bool Matches(CutsceneActorId actor) => actor.Value == name;

    public void Bind(TActor actor)
    {
        Clear();
        if (actor.IsRetired)
            throw new InvalidOperationException($"Cannot bind retired actor '{name}' (${actor.Record.Id:x2}:${actor.Record.SubId:x2}).");
        Actor = actor;
        actor.Retired += OnActorRetired;
        actor.SetScriptButtonSensitive(false);
    }

    private void OnActorRetired(NpcCharacter actor) => Clear();

    public TActor Require(string actor) => actor == name && Actor is not null
        ? Actor
        : throw new InvalidOperationException($"No active '{name}' binding for command actor '{actor}'.");

    public void EnableButton() => Require(name).SetScriptButtonSensitive(true);

    internal bool TryRegisterButton(string actor, bool replace)
    {
        return Require(actor).RegisterScriptButton(replace);
    }

    public void SetText(string actor, int id, string message)
    {
        TActor npc = Require(actor);
        npc.SetDialogue(id, message, npc.Record.CanFace);
    }

    public bool QueueButton(NpcCharacter actor)
    {
        if (!ButtonSensitive || ButtonSelected || !ReferenceEquals(actor, Actor))
            return false;
        ButtonByte |= 1;
        return true;
    }

    public bool ConsumeButton()
    {
        bool pressed = ButtonPending;
        ClearPendingButton();
        return pressed;
    }

    public bool ConsumeButton(Player player)
    {
        if (!ConsumeButton()) return false;
        player.ApplyInteractionInvincibility(0x80);
        return true;
    }

    public void ClearPendingButton() => ButtonByte = 0;
    // Some native handlers overwrite pressedAButton before dispatching the
    // script, including before the script installs A-list sensitivity.
    public void SetNativeButton(bool pressed) => ButtonByte = pressed ? 1 : 0;

    public void Clear()
    {
        if (Actor is { } actor)
        {
            actor.Retired -= OnActorRetired;
            actor.SetScriptButtonSensitive(false);
        }
        ClearPendingButton();
        Actor = null;
    }
}
