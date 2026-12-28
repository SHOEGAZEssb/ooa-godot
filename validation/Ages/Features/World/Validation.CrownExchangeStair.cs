
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateCrownExchangeStair()
    {
        foreach (bool batched in new[] { false, true })
        {
            ReinitializeGameplayForValidation();
            LoadValidationRoom(4, 0x9f);
            _player.ApplicationUpdateOwned = true;
            _inventory.GiveTreasure(TreasureId.SwitchHook, 1);
            _inventory.EquipA(TreasureId.SwitchHook);
            Vector2 stair = new(88, 88);
            FailIf(_currentRoom.GetMetatile(stair) != 0x44,
                "Exchange fixture requires Crown4:9f's unchanged stair $55.");
            Vector2 approach = Vector2.Zero;
            foreach (Vector2 offset in new[] { Vector2.Down, Vector2.Right, Vector2.Left, Vector2.Up })
            {
                bool open = true;
                for (int distance = 0; distance <= 32; distance++)
                    if (_collision.Collides(stair + offset * distance)) open = false;
                if (!open) continue;
                approach = offset;
                break;
            }
            FailIf(approach == Vector2.Zero, "Exchange must approach the stair through actual collision geometry.");
            _player.WarpTo(stair + approach * 32);
            _player.Face(new Vector2I((int)-approach.X, (int)-approach.Y));
            Application.StepLogicalUpdates(2, Vector2.Zero);
            var target = _entities.Entities<LikeLikeCharacter>()[0];
            target.BeginPegasusHit();
            Application.StepLogicalUpdates(16, Vector2.Zero, batched: batched);
            // stage this room's mobile enemy on the stair, after its stun's
            // invincibility expires. No tile or collision geometry is changed.
            target.Position = stair;
            FailIf(!_entities.SwitchHook!.CanLiftEnemy(stair), "The real stair must permit enemy exchange.");
            int sounds = _sound.PlayRequestsFor(SoundId.SndEnterCave);
            Application.StepLogicalUpdates(1, Vector2.Zero, ["attack"], ["attack"]);
            var hook = _entities.SwitchHook.Item!;
            for (int update = 0; hook.State != 3 && update < 40; update++)
                Application.StepLogicalUpdates(1, Vector2.Zero);
            FailIf(hook.State != 3 || !target.SwitchHookHeld,
                "Normal hook input must latch the room's Like Like on the stair.");
            Application.StepLogicalUpdates(18 + 16 + 1, Vector2.Zero, batched: batched);
            FailIf(hook.Substate != 3 || _player.Position != stair || IsTransitioning,
                "The swap must put raised Link over the stair without activating it.");
            for (int update = 0; update < 16; update++)
            {
                Application.StepLogicalUpdates(1, Vector2.Zero);
                FailIf(IsTransitioning || _sound.PlayRequestsFor(SoundId.SndEnterCave) != sounds,
                    "Neither lowering nor the final Z=0 write may bypass the retained Link air state.");
            }
            FailIf(!hook.Finished || !_player.TopDownAirborne || _player.TopDownAirZ != 0,
                "Hook completion must leave Z=0 with the source's retained air state.");
            Application.StepLogicalUpdates(1, Vector2.Zero);
            FailIf(_player.TopDownAirborne || !IsTransitioning ||
                _sound.PlayRequestsFor(SoundId.SndEnterCave) != sounds + 1,
                "The next Link dispatch clears air before func_60e9 and must activate the stair exactly once.");
        }
        ReinitializeGameplayForValidation();
    }
}
