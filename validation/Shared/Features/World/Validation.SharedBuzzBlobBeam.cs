namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedBuzzBlobBeamRom()
    {
        LoadValidationRoom(0, 0x43);
        Compare(_gameplaySession!.Rooms, _player, _entities, () => StepGameplayUpdates(1, Vector2.Zero));

        var root = StartSeasonsAfterImpa(false);
        try
        {
            var session = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            session.LoadRoom(0x58, season: 1);
            Compare(session.Rooms, session.Link, session.Entities, () => app.Step(1, Vector2.Zero));
        }
        finally { root.Free(); }

        static void Compare(RoomSession rooms, Player link, RoomEntityManager entities, Action step)
        {
            link.WarpTo(new(32, 32));
            step();
            var blob = entities.Entities<BuzzBlobCharacter>().Single();
            var rom = SharedNativeEnemyReference(rooms, link, EnemyId.Buzzblob);
            const int slot = 0xd080;
            rom[slot] = 3;
            rom[slot + 1] = EnemyId.Buzzblob;
            rom[slot + 11] = (byte)blob.Position.Y;
            rom[slot + 13] = (byte)blob.Position.X;
            rom.AdvanceEnemies(entities.FrameCounter);
            rom.CheckDeclaredItemCollision(0x19, 2, blob.Position, 0);

            var beam = new SwordBeamDatabase(rooms.AssetRoot + "metadata/sword_beam.tsv").Get(ObjectDirection.Up);
            var projectile = entities.Spawn<SwordBeamEffect>(new SwordBeamSpawn(blob.Position - new Vector2(beam.OffsetX, beam.OffsetY), ObjectDirection.Up));
            step();
            FailIf(!projectile.PendingNativeCollision || blob.Health != 0 || blob.Health != rom[slot + 0x29] || blob.KnockbackCounter != rom[slot + 0x2d] ||
                link.ElectricShockActive, $"{rooms.SaveData.Game}: sword beam $19 at {projectile.Position} vs Buzz Blob at {blob.Position}, health {blob.Health}/{rom[slot + 0x29]}, recoil {blob.KnockbackCounter}/{rom[slot + 0x2d]}, shock {link.ElectricShockActive}.");
            step();
            FailIf(link.ElectricShockActive, $"{rooms.SaveData.Game}: the beam must not queue a shock for the next update.");
        }
    }
}
