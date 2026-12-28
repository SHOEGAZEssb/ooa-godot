
namespace Oracles;

public sealed partial class ValidationRoot
{
    // linkState02 substate2 reloads counter1=4 while the previous
    // updateCameraPosition published scroll bit7. Only then can it count down.
    private void CheckCameraGatedRespawn(Action step, int health, string label)
    {
        int cameraVisits = 0;
        while ((_runtimeState.ReadField("wScrollMode") & 0x80) != 0)
        {
            FailIf(++cameraVisits > 128, $"{label}: camera never aligned.");
            step();
            FailIf(_player.Visible || _player.HealthQuarters != health || _player.FloorDoorRespawnCounter != 4,
                $"{label}: active camera must reload counter4 and keep Link hidden without damage.");
        }
        int wait = cameraVisits == 0 ? 2 : 4;
        FailIf(_player.FloorDoorRespawnCounter != wait, $"{label}: wrong native invisible wait counter.");
        for (int remaining = wait - 1; remaining > 0; remaining--)
        {
            step();
            FailIf(_player.Visible || _player.HealthQuarters != health || _player.FloorDoorRespawnCounter != remaining,
                $"{label}: invisible counter must decrement without revealing or damaging Link.");
        }
        step();
        FailIf(!_player.Visible || _player.HealthQuarters != health - 2,
            $"{label}: zero counter must reveal Link and subtract two quarters.");
    }

    [Godot.IgnoreMember]
    private void ValidateFloorDoorRespawnState()
    {
        foreach (bool batched in new[] { false, true })
        {
            ReinitializeGameplayForValidation();
            LoadValidationRoom(4, 0x9b);
            _entities.Clear();
            _player.ApplicationUpdateOwned = true;
            void Step(int count = 1, Vector2 movement = default) =>
                StepGameplayUpdates(count, movement, batched: batched);
            for (int repeat = 0; repeat < 2; repeat++)
            {
                _player.WarpTo(new(136, 136));
                _player.SetLocalRespawnPosition(new(136, 136));
                Step(16, Vector2.Up);
                FailIf(_collision.Collides(_player.Position) || _player.Position == _player.LocalRespawnPosition,
                    "Respawn fixture must leave the Crown4:9b anchor through clear floor.");
                Vector2 before = _player.Position;
                int health = _player.HealthQuarters;
                // State01 consumes force-state before $81, and state02 has
                // no $81 gate. Repeat while the real controller owns that mask.
                if (repeat == 1) _entities.LockSmogLinkAndMenu();
                _player.RequestForcedRespawn();
                FailIf(_player.Position != before || !_player.Visible || !_player.NativeNormalStateForInteraction,
                    "respawnLink only publishes a force-state request; Link must remain normal on the request update.");
                Step();
                FailIf(_player.Position != before || !_player.Visible || _player.NativeNormalStateForInteraction,
                    "The first Link update must consume state02 without moving or hiding Link.");
                Step();
                FailIf(_player.Position != new Vector2(136, 136) || _player.Visible ||
                    _player.FloorDoorRespawnCounter != 2 || _player.NativeNormalStateForInteraction,
                    "The following state02 dispatch must initialize the local respawn and counter02.");
                CheckCameraGatedRespawn(() => Step(), health, "Floor-door respawn");
                FailIf(_player.NativeNormalStateForInteraction,
                    "The zero wait update must retain state02 during recovery.");
                Step(15, Vector2.Left);
                FailIf(_player.Position != new Vector2(136, 136) || _player.NativeNormalStateForInteraction,
                    "State02 must suppress movement through recovery update15.");
                Step(movement: Vector2.Left);
                FailIf(_player.Position != new Vector2(136, 136) || !_player.NativeNormalStateForInteraction ||
                    _player.IsFloorDoorRespawning,
                    "Recovery update16 must restore normal state without executing movement.");
                Step();
                FailIf(!_player.NativeNormalStateForInteraction, "Completed floor-door recovery must remain normal.");
                _player.Heal(2);
            }
            _entities.Clear();
            _player.RequestForcedRespawn();
            _player.WarpTo(new(136, 136));
            Step();
            FailIf(_player.IsFloorDoorRespawning || !_player.Visible || !_player.NativeNormalStateForInteraction,
                "An explicit warp must cancel the pending floor-door respawn.");
            // linkState01 tests the palette before checkLinkForceState, but text/$81 after it.
            _player.RequestForcedRespawn();_runtimeState.SetField("wPaletteThread_mode",1);
            Step(3);
            FailIf(_runtimeState.ReadField("wLinkForceState")!=2 || !_player.NativeNormalStateForInteraction || !_player.Visible,
                "A palette hold must retain the native state02 request without initializing its presentation.");
            _runtimeState.SetField("wPaletteThread_mode",0);
            Step();
            FailIf(_runtimeState.ReadField("wLinkForceState")!=0 || _player.NativeNormalStateForInteraction || !_player.Visible,
                "Releasing the palette must consume the shared request on exactly the next eligible update.");
            _player.WarpTo(new(136,136));Step();
        }
        foreach (bool batched in new[] { false, true })
        foreach (bool shield in new[] { false, true })
        {
            ReinitializeGameplayForValidation();
            LoadValidationRoom(4, 0x9b);
            _entities.Clear();
            _player.ApplicationUpdateOwned = true;
            _inventory.GiveTreasure(shield ? TreasureId.Shield : TreasureId.Sword, 1);
            _inventory.EquipA(shield ? TreasureId.Shield : TreasureId.Sword);
            _inventory.EquipB(TreasureId.None);
            for (int repeat = 0; repeat < 2; repeat++)
            {
                _player.WarpTo(new(136, 136));
                // State02 publishes held keys$ff through its completion visit.
                // Give the next normal visit a release before requesting a fresh A edge.
                StepGameplayUpdates(1, Vector2.Zero, batched: batched);
                StepGameplayUpdates(1, Vector2.Zero, ["attack"], ["attack"]);
                FailIf(shield ? !_player.IsUsingShield : !_player.IsAttacking,
                    "The respawn item fixture must create its parent through normal button input.");
                int swordFrame = _player.SwordStateFrame;
                _player.RequestForcedRespawn();
                FailIf(shield ? !_player.IsUsingShield : !_player.IsAttacking,
                    "A respawn request must retain existing item parents.");
                // release the button: checkUseItems is skipped on consumption,
                // so even the held shield must retain its preceding value.
                StepGameplayUpdates(1, Vector2.Zero);
                FailIf(shield ? !_player.IsUsingShield :
                    !_player.IsAttacking || _player.SwordStateFrame != swordFrame,
                    "Consuming state02 must preserve shield state and freeze the sword parent until initialization.");
                StepGameplayUpdates(1, Vector2.Zero);
                FailIf(_player.IsUsingShield || _player.IsAttacking,
                    "State02 initialization must cancel shield and sword parents together.");
                CheckCameraGatedRespawn(() => StepGameplayUpdates(1, Vector2.Zero, batched: batched),
                    _player.HealthQuarters, "Respawn item cancellation");
                StepGameplayUpdates(16, Vector2.Zero, batched: batched);
                FailIf(!_player.NativeNormalStateForInteraction || _player.IsUsingShield || _player.IsAttacking,
                    "Recovery must finish without recreating a released item parent.");
                _player.Heal(2);
            }
        }
    }
}
