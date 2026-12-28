using System.Runtime.CompilerServices;
using System.Threading.Tasks;

namespace Oracles;

public sealed partial class ValidationRoot
{
    private readonly HashSet<Type> _roomEventCleanupOwners = new();
    private readonly HashSet<Type> _roomEventActiveCleanupOwners = new();
    private int _roomEventCleanupBoundaries;

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_eventsByType")]
    private static extern ref Dictionary<Type, IRoomEvent> RegisteredRoomEvents(RoomEventController controller);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_context")]
    private static extern ref RoomEventContext RegisteredRoomEventContext(RoomEventController controller);

    [Godot.IgnoreMember]
    private void ValidateRoomEventsBeforeReset()
    {
        if (_roomEvents is null || _entities is null || _entities.IsDisposed || !GodotObject.IsInstanceValid(_scene)) return;
        // a valid replacement scene can coexist with the old event controller during staged loading. Skip
        // cancellation audits against its disposed HUD and player.
        var context=RegisteredRoomEventContext(_roomEvents);
        if (context.Entities.IsDisposed) return;
        CancelAndCheckRoomEvents(RegisteredRoomEvents(_roomEvents).Values.ToArray(),
            context.Player,
            $"{_executingValidationName ?? "scenario setup"}, before session replacement");
    }

    private void CancelAndCheckRoomEvents(IRoomEvent[] events, Player player, string boundary)
    {
        foreach (IRoomEvent owner in events)
        {
            _roomEventCleanupOwners.Add(owner.GetType());
            if (owner.HasState) _roomEventActiveCleanupOwners.Add(owner.GetType());
            try { owner.Cancel(); }
            catch (Exception exception)
            {
                throw new InvalidOperationException($"{boundary}: {owner.GetType().Name}.Cancel failed.", exception);
            }
        }
        foreach (IRoomEvent owner in events)
            FailIf(HasRoomEventRestrictions(owner) || player.IsCutsceneControlOwner(owner),
                $"{boundary}: {owner.GetType().Name} retained state, restrictions or owned player control after cancellation.");
        // repeat cancellation after ownership changes, but never interrupt retired item nodes.
        object successor = new();
        // event registration precedes Player.Initialize during staged startup.
        bool initialized=player.World is not null;
        if(initialized)player.BeginCutsceneControl(interruptBracelet: false, owner: successor);
        try
        {
            foreach (IRoomEvent owner in events)
            {
                owner.Cancel();
                FailIf(HasRoomEventRestrictions(owner),
                    $"{boundary}: {owner.GetType().Name} retained restrictions after repeated cancellation.");
            }
            FailIf(initialized && !player.IsCutsceneControlOwner(successor),
                $"{boundary}: repeated cancellation released a successor's player control.");
        }
        finally { if(initialized)player.EndCutsceneControl(successor); }
        _roomEventCleanupBoundaries++;
    }

    // LibraryEvent publishes MenusDisabled through shared WRAM. Cancellation must preserve subsequent
    // writes by other owners.
    private static bool HasRoomEventRestrictions(IRoomEvent owner) =>
        owner.HasState || owner.BlocksGameplay || owner.OwnsGameLogic || owner.SkipsObjectUpdate ||
        owner.DisablesLink || owner.ObjectUpdateSuspended || owner.FreezesNonInteractionObjects ||
        owner.SuppressesStatusBar || owner.SuppressesNormalMenuDispatch ||
        owner.ScreenTransitionsDisabled || owner.AllScreenTransitionsDisabled;

    private void ReportRoomEventCleanup() => GD.Print(
        $"VALIDATION_EVENT_CLEANUP boundaries={_roomEventCleanupBoundaries} owners={_roomEventCleanupOwners.Count} active_owners={_roomEventActiveCleanupOwners.Count}");

    // every scenario tests the current registration, including future owners.
    // No second event inventory or catch-and-unlock recovery exists in runtime.
    private async Task ValidateScenarioRoomEventCleanup(string scenario)
    {
        if (_entities.IsDisposed || !GodotObject.IsInstanceValid(_scene)) return;
        // a few mask fixtures replace dispatch priority; typed registration
        // still retains every production owner and its original insertion order.
        IRoomEvent[] events = RegisteredRoomEvents(_roomEvents).Values.ToArray();
        FailIf(events.Length == 0 || events.Select(owner => owner.GetType()).Distinct().Count() != events.Length,
            $"{scenario}: room-event cleanup requires the complete unique runtime registration.");
        Node[] actors = _entities.EntityAdapters<IRoomEntity>().Select(entity => entity.PresentationNode).OfType<Node>().ToArray();
        var mode = _scene.ProcessMode;
        _scene.ProcessMode = ProcessModeEnum.Disabled;
        try
        {
            _entities.Clear();
            // ProcessFrame resumes before the deletion queue of that frame.
            // A second boundary observes the preceding frame's actual frees.
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            FailIf(actors.Any(GodotObject.IsInstanceValid),
                $"{scenario}: retired room entities survived Godot's deletion boundary.");
            CancelAndCheckRoomEvents(events, RegisteredRoomEventContext(_roomEvents).Player, $"{scenario}, after native disposal");
        }
        finally
        {
            if (GodotObject.IsInstanceValid(_scene)) _scene.ProcessMode = mode;
        }
    }
}
