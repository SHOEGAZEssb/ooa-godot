namespace Oracles;

public sealed partial class ValidationRoot
{
    private void ValidateSharedPolsVoiceBombRom()
    {
        LoadValidationRoom(4, 0x65);
        _player.WarpTo(new(32, 32));
        Compare(_gameplaySession!.Rooms, _player, _entities,
            () => StepGameplayUpdates(1, Vector2.Zero));

        var root = StartSeasonsAfterImpa(false);
        try
        {
            var seasons = root._seasonsGameplay!;
            seasons.DebugTravel(4, 0x25);
            seasons.Link.WarpTo(new(32, 32));
            Compare(seasons.Rooms, seasons.Link, seasons.Entities,
                () => new ApplicationValidationFixture(root).Step(1, Vector2.Zero));
        }
        finally { root.Free(); }

        static void Compare(RoomSession rooms, Player link, RoomEntityManager entities, Action advance)
        {
            var actor = entities.Entities<PolsVoiceCharacter>()[0];
            var native = SharedNativeEnemyReference(rooms, link, EnemyId.PolsVoice);
            const int slot = 0xd080;
            native[slot] = 3;
            native[slot + 1] = EnemyId.PolsVoice;
            native[slot + 11] = (byte)actor.Position.Y;
            native[slot + 13] = (byte)actor.Position.X;
            FailIf(actor.Health != native[slot + 0x29] || !actor.InitializationPending || actor.Visible,
                $"{rooms.SaveData.Game} Pols Voice allocation must not publish health or animation before state zero.");
            advance();
            native.AdvanceEnemies(entities.FrameCounter);
            FailIf(actor.Health != native[slot + 0x29] || actor.Health != 3 || actor.InitializationPending || !actor.Visible,
                $"{rooms.SaveData.Game} Pols Voice health must publish on the first enemy dispatch.");
            int column = rooms.SaveData.Game == OracleGame.Ages ? 0x18 : 0x17;
            native.CheckDeclaredItemCollision(column, 2, actor.Position, 0);
            entities.AddEntity(new BombCollisionValidationEntity(actor.Position) { CollisionEnabled = true });
            entities.ResolvePostObjectCollisions(link);
            FailIf(actor.Health != 1 || actor.Health != native[slot + 0x29] ||
                actor.NativeHitPending != ((native[slot + 0x2a] & 0x80) != 0) ||
                actor.InvincibilityCounter != native[slot + 0x2b] || actor.KnockbackCounter != native[slot + 0x2d],
                $"{rooms.SaveData.Game} Pols Voice bomb column ${column:x2}: health {actor.Health}/{native[slot + 0x29]}, hit {actor.NativeHitPending}/${native[slot + 0x2a]:x2}, invincibility {actor.InvincibilityCounter}/{native[slot + 0x2b]}, recoil {actor.KnockbackCounter}/{native[slot + 0x2d]}.");
        }
    }
}
