namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedSwordEnemyEmberRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        foreach (int id in new[] { EnemyId.SwordShroudedStalfos, EnemyId.SwordMaskedMoblin })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                const int enemy = 0xd080;
                var session = root._gameplaySession!;
                var world = session.Entities;
                var rooms = session.Rooms;
                var link = root._scene.Player;
                var room = rooms.CurrentRoom;
                world.Clear(); root._scene.Dialogue.Close();
                var position = Enumerable.Range(2, 4)
                    .SelectMany(y => Enumerable.Range(2, 6).Select(x => new Vector2(x*16+8,y*16+8)))
                    .First(point => !room.IsSolid(point) && room.GetTerrainInfo(point).Hazard == HazardType.None);
                link.WarpTo(position + Vector2.Down*24);
                link.BeginCutsceneControl(); world.DisableLinkCollisionsAndMenu();
                FailIf(!world.TrySpawnDebugEnemy(id, 0, position, out string error), error);
                var actor = world.Entities<SwordEnemyCharacter>().Single();
                var adapter = world.EntityAdapters<SwordEnemyRoomEntity>().Single();
                var native = SharedNativeEnemyReference(rooms,link,id);
                var rng = world.Random.CaptureState();
                native[0xff94] = rng.Rng1;
                native[0xff95] = rng.Rng2;
                native[enemy] = 1; native[enemy+1] = (byte)id;
                native.Word(enemy+10,(int)position.Y*256);
                native.Word(enemy+12,(int)position.X*256);
                native[0xcd00] = 1;
                var app = new ApplicationValidationFixture(root);
                void Advance() => app.Step(1,Vector2.Zero,batched:batched,afterUpdate:() =>
                {
                    native.AdvanceEnemies(world.FrameCounter); native.AdvanceParts();
                });
                Advance();
                FailIf(actor.InitializationPending || native[enemy+4] == 0 ||
                    actor.Health != native[enemy+0x29], "Sword enemy must initialize before the real Ember contact.");
                FailIf(!new SeedSatchelDatabase(rooms.AssetRoot).TryGet(ItemId.EmberSeed,out var ember),
                    "Missing source Ember Seed.");
                int collision = ember.Collision & ObjectCollisionFlags.TypeMask;
                int damage = -unchecked((sbyte)ember.Damage);
                var radius = new Vector2(ember.CollisionRadiusX,ember.CollisionRadiusY);
                native[0xcbca] = 0;
                native.CheckDeclaredItemCollision(collision,damage,actor.Position,-2,
                    (byte)ember.CollisionRadiusX,itemId:ItemId.EmberSeed);
                var requests = new List<RoomEntitySpawn>();
                var response = adapter.ApplySeedCollision(new Rect2(actor.Position-radius,radius*2),
                    actor.Position,ember,collision,requests);
                FailIf(!response.Contact || !response.DisableCollision || response.Effect != SeedHitResult.Activate ||
                    requests.SingleOrDefault() is not BurningEnemySpawn,
                    $"{game} enemy ${id:x2}: original effect $34 must create its burning part.");
                foreach (var request in requests)
                    FailIf(!world.TryCreatePart(request),"Expected native flame part allocation.");
                const int flame = 0xd1c0;
                void Compare(int visit)
                {
                    FailIf(native[flame] == 0 || native[flame+1] != 0x12 ||
                        world.PartSlots.Resolve(1)?.Node is not BurningEnemyPart ||
                        actor.NativeHitPending != ((native[enemy+0x2a]&0x80)!=0) ||
                        actor.Health != native[enemy+0x29] ||
                        unchecked((byte)actor.InvincibilityCounter) != native[enemy+0x2b] ||
                        actor.StunCounter != native[enemy+0x2e] ||
                        actor.CollisionEnabled != ((native[enemy+0x24]&0x80)!=0) ||
                        actor.Position != new Vector2(native.Word(enemy+12),native.Word(enemy+10))/256 ||
                        (int)actor.State != native[enemy+4],
                        $"{game} enemy ${id:x2} Ember visit {visit}: pending {actor.NativeHitPending}/{native[enemy+0x2a]:x2}, HP {actor.Health}/{native[enemy+0x29]}, invincibility {actor.InvincibilityCounter}/{(sbyte)native[enemy+0x2b]}, stun {actor.StunCounter}/{native[enemy+0x2e]}, state {actor.State}/{native[enemy+4]}.");
                }
                Compare(0);
                FailIf(!actor.NativeHitPending || actor.Health != 0,
                    "Contact must publish the shared native hit latch before the flame gets an enemy visit.");
                native[0xcbca] = 1;
                Advance(); Compare(1);
                FailIf(actor.NativeHitPending || actor.Health != 1,
                    "The first enemy visit must consume JUST_HIT before the burning part borrows health.");
                Advance(); Compare(2);
                world.EnableLinkCollisionsAndMenu(); link.EndCutsceneControl();
            });
    }
}
