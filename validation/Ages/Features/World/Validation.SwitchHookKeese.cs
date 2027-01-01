
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSwitchHookKeese()
    {
        FailIf(ObjectCollisionDatabase.For(AgesGameContent.AssetRoot).Effect(EnemyCollisionMode.Keese, ItemCollisionType.SwitchHook) != 8,
            "Keese mode $1f must select hook damage effect $08.");
        void Step(int count = 1, Vector2 movement = default, bool fire = false) =>
            StepGameplayUpdates(count, movement, fire ? ["attack"] : [], fire ? ["attack"] : [], batched: true);
        _inventory.GiveTreasure(TreasureId.SwitchHook, 1);
        _inventory.EquipA(TreasureId.SwitchHook);
        foreach (bool batch in new[] { false, true })
        {
            LoadValidationRoom(4, 0x91);
            _player.WarpTo(new Vector2(120, 128));
            _player.SetBraceletLiftCollisionsDisabled(true);
            for (int i = 0; _player.Position.Y > 112 && i < 30; i++) Step(movement: Vector2.Up);
            FailIf(_player.Position.Y != 112 || _currentRoom.IsSolid(_player.Position),
                "Keese hook fixture must approach on the actual entrance floor.");
            Vector2 origin = _player.PrecisePosition;
            // native enemy $32:$00, placed on clear floor to isolate its collision
            // status from room-placement RNG and other moving targets.
            for (int repetition = 0; repetition < 2; repetition++)
            {
                FailIf(!_entities.TrySpawnEnemy(EnemyId.Keese, 0, new Vector2(120, 80), "Keese hook regression", out string error), error);
                var bat = _entities.Entities<KeeseCharacter>().Single();
                bat.InitializeStateZero();
                FailIf(bat.Health != 1 || bat.Record.CollisionRadiusX != 6 || bat.Record.CollisionRadiusY != 4,
                    "Native Keese enemyData $9d/$9f/$07/$00 must retain 1 HP and radii 6/4.");
                // Independently initialize the actual Keese handler and
                // run the original collision scan for the overlapping hook.
                // The clone below still receives normal gameplay input.
                EnemyStatusRom? native = null;
                if (!_skipRomValidation)
                {
                    native = new EnemyStatusRom(_currentRoom, _saveData, _random.Calls);
                    const int slot = 0xd080;
                    native[0xcc08] = ValidationRom.LoadCleanUs().Span[0xfdd4b + EnemyId.Keese * 4];
                    native[slot] = 1;
                    native[slot + 1] = EnemyId.Keese;
                    native[slot + 11] = 80;
                    native[slot + 13] = 120;
                    native.Update(0, _player.Position);
                    FailIf(native[slot + 0x29] != bat.Health ||
                        (native[slot + 0x24] & 0x80) == 0,
                        "Native Keese must be initialized and collidable before the hook scan.");
                    native.HitWithSword(ItemCollisionType.SwitchHook, 2);
                }
                Step(fire: true);
                var hook = _entities.SwitchHook!.Item!;
                for (int i = 0; bat.Health != 0 && i < 30; i++) Step();
                FailIf(bat.Health != 0 || bat.IsDead || !bat.PendingKnockbackDeath || bat.CollisionEnabled ||
                    bat.KnockbackCounter != 8 || bat.InvincibilityCounter != 16 || hook.State != 1 ||
                    _entities.SwitchHook.ExchangeActive,
                    "Keese hook collision must apply effect08 and defer recoil/death to the enemy handler.");
                if (native is not null)
                {
                    const int slot = 0xd080;
                    FailIf(bat.Health != native[slot + 0x29] ||
                        (bat.InvincibilityCounter & 0xff) != native[slot + 0x2b] ||
                        bat.KnockbackCounter != native[slot + 0x2d] ||
                        bat.NativeHitPending != ((native[slot + 0x2a] & 0x80) != 0) ||
                        native[0xd72a] != 1,
                        "Real Hook gameplay differs from the original Keese collisionEffect08 status and item reaction.");
                }
                Vector2 hit = bat.Position;
                int rest = bat.Counter1;
                Step();
                FailIf(bat.Position != hit || bat.Counter1 != rest || bat.KnockbackCounter != 8 ||
                    bat.InvincibilityCounter != 15 || hook.State != 2,
                    "ENEMYSTATUS_JUST_HIT must pause Keese motion/recoil and retract the hook next update.");
                if (batch) Step(7); else for (int i = 0; i < 7; i++) Step();
                FailIf(bat.IsDead || bat.KnockbackCounter != 1 || bat.Position != hit + Vector2.Up * 14,
                    "Keese must recoil at SPEED_200 for seven updates before its last movement.");
                Step();
                FailIf(bat.IsDead || bat.KnockbackCounter != 0 || bat.Position != hit + Vector2.Up * 16,
                    "Keese's eighth recoil update must precede its health-zero dispatch.");
                Step();
                FailIf(!bat.IsDead || _entities.Entities<EnemyDeathPuffEffect>().Count == 0 ||
                    _player.PrecisePosition != origin || _entities.SwitchHook.ExchangeActive,
                    "Keese must die through its native puff without exchanging Link.");
                for (int i = 0; !hook.Finished && i < 80; i++) Step();
                FailIf(!hook.Finished, "Keese hit did not release the parent for another hook action.");
                Step(40);
            }
        }
    }
}
