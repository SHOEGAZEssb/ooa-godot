using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;

namespace Oracles;

public sealed partial class ValidationRoot
{
    private bool _profileValidationMemory;
    private int _validationMemoryResetCount;

    private void TraceValidationMemory()
    {
        using Process process = Process.GetCurrentProcess();
        GCMemoryInfo gc = GC.GetGCMemoryInfo();
        GD.Print(FormattableString.Invariant(
            $"VALIDATION_MEMORY reset={_validationMemoryResetCount} private_bytes={process.PrivateMemorySize64} managed_bytes={GC.GetTotalMemory(false)} gc_committed_bytes={gc.TotalCommittedBytes} gen0={GC.CollectionCount(0)} gen1={GC.CollectionCount(1)} gen2={GC.CollectionCount(2)}"));
    }

    private async Task ValidateApplicationSessionLifetime()
    {
        // keep only weak observations here. The worker must own the cached scene wrappers
        // across collections, while its instantiated sessions must still be collectible.
        var templates = _scriptResources is null ? [] : new[]
        {
            "res://scenes/launcher/boot_loading.tscn", "res://scenes/launcher/game_select.tscn",
            AgesGameplaySceneResource.ScenePath, "res://scenes/seasons/gameplay.tscn", "res://scenes/seasons/din_opening.tscn"
        }.Select(path => (Path: path, Scene: new WeakReference<PackedScene>(GD.Load<PackedScene>(path)))).ToArray();
        var liveOrphan = new Node();
        ulong liveOrphanId = liveOrphan.GetInstanceId();
        try
        {
            FailIf(!ValidationNodeLifetime.OrphanIds().Contains(liveOrphanId),
                "Orphan snapshots must preserve the full 64-bit native instance ID.");
            var released = new WeakReference<RoomEventController>[64];
            var npcRecords = NpcDatabase.For(AgesGameContent.AssetRoot).AllRecords.ToArray();
            var enemyRecords = EnemyDatabase.For(AgesGameContent.AssetRoot).GetRoomObjects(4, 0x13).ToArray();
            var treasureRecords = TreasureDatabase.For(AgesGameContent.AssetRoot).Objects.ToArray();
            for (int index = 0; index < released.Length; index++)
                released[index] = ReplaceSessionForLifetimeValidation();
            FailIf(!npcRecords.SequenceEqual(NpcDatabase.For(AgesGameContent.AssetRoot).AllRecords) ||
                !enemyRecords.SequenceEqual(EnemyDatabase.For(AgesGameContent.AssetRoot).GetRoomObjects(4, 0x13)) ||
                !treasureRecords.SequenceEqual(TreasureDatabase.For(AgesGameContent.AssetRoot).Objects),
                "Session replacement mutated shared NPC, enemy or treasure source records.");
            CollectReleasedSessions();
            int beforeFrames = released.Count(reference => reference.TryGetTarget(out _));
            GD.Print($"VALIDATION_SESSION_LIFETIME phase=after-gc retained={beforeFrames}");
            TraceValidationMemory();

            ProcessModeEnum mode = _scene.ProcessMode;
            _scene.ProcessMode = ProcessModeEnum.Disabled;
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            CollectReleasedSessions();
            int afterFrames = released.Count(reference => reference.TryGetTarget(out _));
            foreach (var template in templates)
                FailIf(!template.Scene.TryGetTarget(out var scene) || !GodotObject.IsInstanceValid(scene) ||
                    !ReferenceEquals(scene, GD.Load<PackedScene>(template.Path)),
                    $"Validation worker lost the cached PackedScene wrapper for {template.Path} during session resets.");
            GD.Print($"VALIDATION_SESSION_LIFETIME phase=after-engine-frames retained={afterFrames}");
            TraceValidationMemory();
            _scene.ProcessMode = mode;
            FailIf(!GodotObject.IsInstanceIdValid(liveOrphanId),
                "Session cleanup destroyed an orphan fixture that was not queued for deletion.");
            // one active native invocation can retain its session until the
            // next engine frame. Discarded sessions must not accumulate.
            FailIf(beforeFrames > 1 || afterFrames != 0,
                "Synchronous validation resets accumulated discarded application sessions.");
        }
        finally
        {
            if (GodotObject.IsInstanceValid(liveOrphan)) liveOrphan.Free();
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private WeakReference<RoomEventController> ReplaceSessionForLifetimeValidation()
    {
        // exercise real retirement: removed room actors are unparented and
        // queued, so freeing the scene root alone cannot destroy them.
        LoadValidationRoom(4, 0x13);
        _entities.Clear();
        var released = new WeakReference<RoomEventController>(_roomEvents);
        var previousRooms = _rooms;
        var previousRuntime = _runtimeState;
        var previousInventory = _inventory;
        var previousSave = _saveData;
        var previousRandom = _random;
        var previousEntities = _entities;
        var resources = previousEntities.AgesFactory.Resources;
        ReinitializeGameplayForValidation();
        FailIf(ReferenceEquals(previousRooms, _rooms) ||
            ReferenceEquals(previousRooms.World, _rooms.World) ||
            ReferenceEquals(previousRuntime, _runtimeState) ||
            ReferenceEquals(previousInventory, _inventory) ||
            ReferenceEquals(previousSave, _saveData) ||
            ReferenceEquals(previousRandom, _random) ||
            ReferenceEquals(previousEntities, _entities),
            "Session replacement reused live rooms, world, runtime, inventory, save, RNG or entities.");
        var factory = _entities.AgesFactory;
        FailIf(ReferenceEquals(resources, factory.Resources) ||
            !ReferenceEquals(resources.DungeonBosses, factory.Resources.DungeonBosses) ||
            !ReferenceEquals(resources.LynnaShop, factory.Resources.LynnaShop) ||
            !ReferenceEquals(resources.Moosh, factory.Resources.Moosh) ||
            !ReferenceEquals(resources.Ricky, factory.Resources.Ricky) ||
            !ReferenceEquals(previousRooms.KeyDoors, _rooms.KeyDoors),
            "Fresh sessions must own separate catalogs while retaining immutable room and entity definitions.");
        FailIf(!ReferenceEquals(_treasures, TreasureDatabase.For(AgesGameContent.AssetRoot)) ||
            !ReferenceEquals(SomariaPrivate<EnemyDatabase>(factory, "enemies"), EnemyDatabase.For(AgesGameContent.AssetRoot)) ||
            !ReferenceEquals(SomariaPrivate<NpcDatabase>(_entities.FamilyStateResolver, "_npcs"), NpcDatabase.For(AgesGameContent.AssetRoot)),
            "Session replacement rebuilt read-only NPC, enemy or treasure source tables.");
        return released;
    }

    private static void CollectReleasedSessions()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }
}
