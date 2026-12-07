namespace Oracles;

public sealed partial class ValidationRoot
{
    private void ValidateSharedPolsVoiceBombRom()
    {
        LoadValidationRoom(4, 0x65);
        _player.WarpTo(new(32, 32));
        StepGameplayUpdates(1, Vector2.Zero);
        Compare(_gameplaySession!.Rooms, _player, _entities);

        var root = StartSeasonsAfterImpa(false);
        try
        {
            var seasons = root._seasonsGameplay!;
            seasons.DebugTravel(4, 0x25);
            seasons.Link.WarpTo(new(32, 32));
            new ApplicationValidationFixture(root).Step(1, Vector2.Zero);
            Compare(seasons.Rooms, seasons.Link, seasons.Entities);
        }
        finally { root.Free(); }

        static void Compare(RoomSession rooms, Player link, RoomEntityManager entities)
        {
            var actor = entities.Entities<PolsVoiceCharacter>()[0];
            var native = SharedNativeEnemyReference(rooms, link, EnemyId.PolsVoice);
            const int slot = 0xd080;
            native[slot] = 3;
            native[slot + 1] = EnemyId.PolsVoice;
            native[slot + 11] = (byte)actor.Position.Y;
            native[slot + 13] = (byte)actor.Position.X;
            native.AdvanceEnemies(entities.FrameCounter);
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
