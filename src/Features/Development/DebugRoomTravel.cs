namespace Oracles;

// Map travel stages the destination terrain before touching the current room or live WRAM.
internal sealed class DebugRoomTravel(GameplaySession session, GameplaySceneGraph scene, RoomCollision collision)
{
    private RoomSession Rooms => session.Rooms;
    private RoomEntityManager Entities => session.Entities;
    private IRoomContent? _preview;

    internal static Vector2? FindLanding(OracleRoomData room, RoomCollision collision, Vector2 preferred, bool preservePosition = false)
    {
        bool Walkable(Vector2 p) => p.X >= 5 && p.Y >= 2 && p.X + 5 < room.Width && p.Y + 5 < room.Height &&
            !collision.Collides(p);
        if (preservePosition && Walkable(preferred)) return preferred;
        Vector2? best = null;
        float nearest = float.PositiveInfinity;
        for (int y = 8; y < room.Height; y += 16)
        for (int x = 8; x < room.Width; x += 16)
        {
            Vector2 point = new(x, y);
            float distance = preferred.DistanceSquaredTo(point);
            if (distance >= nearest || !Walkable(point)) continue;
            best = point;
            nearest = distance;
        }
        return best;
    }

    private static Vector2 Center(OracleRoomData room) => new(room.Width / 2, room.Height / 2);
    internal static Vector2 RequireLanding(OracleRoomData room, RoomCollision collision) =>
        FindLanding(room, collision, Center(room)) ??
        throw new NotSupportedException($"Debug room ${room.Group:x2}:${room.Id:x2} has no walkable Link position.");

    internal DebugCommandResult TryTravel(int group, int room, bool refreshCompanion = false)
    {
        if (!Rooms.HasRoom(group, room))
            return DebugCommandResult.Rejected($"{Rooms.AssetRoot}: debug destination ${group:x2}:${room:x2} is not imported.");
        var memory = new OracleRuntimeState(Rooms.SaveData.Game);
        var sourceMemory = Rooms.RuntimeState.CaptureState();
        memory.RestoreState(sourceMemory);
        _preview ??= Rooms.Content.CreateDebugPreview();
        int targetGroup = _preview.DebugRoomGroup(group, room);
        var saved = Rooms.SaveData.Copy();
        var admission = _preview.PrepareDebugDestination(targetGroup, room, saved, memory);
        if (admission.RejectionReason is not null) return admission;
        memory.ClearRoomReloadGlobals();
        var target = _preview.LoadRoom(targetGroup, room, saved, memory, Rooms.AnimationTick(), Rooms.ToggleState);
        Vector2 oldPosition = scene.Player.PrecisePosition;
        Vector2 preferred = refreshCompanion ? oldPosition : Center(target);
        var terrain = new RoomCollision(() => target, (_, _) => false, memory, _ => false, true);
        if (FindLanding(target, terrain, preferred, refreshCompanion) is null)
            return DebugCommandResult.Rejected($"Debug room ${targetGroup:x2}:${room:x2} has no walkable terrain for Link.");

        int oldGroup = Rooms.ActiveGroup, oldRoom = Rooms.CurrentRoom.Id;
        var oldFacing = scene.Player.FacingVector;
        var random = Entities.Random.CaptureState();
        RoomEntityManagerState? previousEntities = Entities.CanCaptureDebugState ? Entities.CaptureDebugState() : null;
        bool arrived = false;
        try
        {
            if (refreshCompanion)
            {
                foreach (int id in new[] { SpecialObjectId.Ricky, SpecialObjectId.Dimitri, SpecialObjectId.Moosh })
                    CompanionRuntimeState.Clear(Rooms.RuntimeState, id);
                CompanionRuntimeState.ForgetRemembered(Rooms.RuntimeState);
            }
            admission = TryLoad(targetGroup, room, countAsEntry: !refreshCompanion);
            if (admission.RejectionReason is not null) return admission;
            if (FindLanding(Rooms.CurrentRoom, collision, preferred, refreshCompanion) is not { } landing)
                return DebugCommandResult.Rejected($"Debug room ${targetGroup:x2}:${room:x2} has no unoccupied landing for Link.");
            scene.Player.WarpTo(landing);
            scene.Player.Face(refreshCompanion ? oldFacing : Vector2I.Down);
            session.Transitions.ResetCamera();
            arrived = true;
            return DebugCommandResult.Success;
        }
        finally
        {
            if (!arrived) RestoreSource();
        }

        void RestoreSource()
        {
            Rooms.SaveData.RestoreFrom(saved);
            Rooms.RuntimeState.RestoreState(sourceMemory);
            var original = Rooms.Load(oldGroup, oldRoom, countAsEntry: false);
            Rooms.RuntimeState.RestoreState(sourceMemory);
            if (previousEntities is { } beforeParse) Entities.RestoreDebugStateBeforeRoomParse(beforeParse);
            Publish(original);
            Rooms.SaveData.RestoreFrom(saved);
            Rooms.RuntimeState.RestoreState(sourceMemory);
            if (previousEntities is { } afterParse)
            {
                Entities.RestoreDebugStateAfterRoomParse(afterParse);
                session.RestoreDebugPlayerBindings();
            }
            Entities.Random.RestoreState(random);
            scene.Player.WarpTo(oldPosition);
            scene.Player.Face(oldFacing);
            session.Transitions.ResetCamera();
        }
    }

    internal void FromMap(int group, int room) => HandleTravelCommand(group, room, refreshCompanion: false);

    internal void RefreshCompanion()
    {
        if (Rooms.CurrentRoom.IsCompanionRegion)
            HandleTravelCommand(Rooms.ActiveGroup, Rooms.CurrentRoom.Id, refreshCompanion: true);
    }

    private void HandleTravelCommand(int group, int room, bool refreshCompanion)
    {
        try
        {
            if (TryTravel(group, room, refreshCompanion).RejectionReason is not { } reason) return;
            GD.Print(reason);
        }
        catch (Exception exception) when (exception is NotSupportedException or ArgumentException)
        {
            GD.PushWarning($"Debug travel to ${group:x2}:${room:x2} failed: {exception}");
        }
        session.Sound.PlaySound(SoundId.SndError);
    }

    internal void Load(int group, int room, bool countAsEntry = true)
    {
        if (TryLoad(group, room, countAsEntry).RejectionReason is { } reason)
            throw new NotSupportedException(reason);
    }

    private DebugCommandResult TryLoad(int group, int room, bool countAsEntry)
    {
        if (!Rooms.HasRoom(group, room))
            return DebugCommandResult.Rejected($"{Rooms.AssetRoot}: debug destination ${group:x2}:${room:x2} is not imported.");
        group = Rooms.Content.DebugRoomGroup(group, room);
        var admission = Rooms.Content.PrepareDebugDestination(group, room, Rooms.SaveData, Rooms.RuntimeState);
        if (admission.RejectionReason is not null) return admission;
        scene.Dialogue.Close();
        session.Transitions.ClearDeactivatedWarp();
        if (countAsEntry) Entities.ClearRecentEnemyDefeats();
        Publish(Rooms.Load(group, room, countAsEntry));
        return DebugCommandResult.Success;
    }

    private void Publish(OracleRoomData loaded)
    {
        scene.RoomView.SetRoom(loaded);
        Entities.LoadRoom(Rooms.ActiveGroup, loaded);
        scene.RoomView.UpdateUnderwaterWave(loaded, Entities.FrameCounter);
        scene.Hud.Refresh();
        session.Transitions.ResetCamera();
    }
}
