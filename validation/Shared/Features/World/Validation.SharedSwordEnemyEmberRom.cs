namespace Oracles;

public sealed partial class ValidationRoot
{
    private static void CompareSwordEnemyPhysicalFields(GameplaySession session, Player link, int physicalSlot,
        SwordEnemyCharacter actor, Func<int, byte> read, int address)
    {
        var fields = TasObjectSlots.Capture(session, link, true).Slots["enemy"][physicalSlot].fields;
        void Compare(string name, int expected)
        {
            FailIf(!fields.TryGetValue(name, out var value) || Convert.ToInt32(value) != expected,
                $"Sword enemy state {actor.State}: physical {name} {value}/{expected} differs.");
        }
        Compare("state", read(address + 4));
        if (actor.InitializationPending) return;
        Compare("z_fixed", unchecked((short)(read(address + 14) | read(address + 15) << 8)));
        if (actor.State is SwordEnemyState.Wandering or SwordEnemyState.PreparingChase or SwordEnemyState.Chasing)
            Compare("counter1", read(address + 6));
        if (actor.State == SwordEnemyState.Wandering) Compare("counter2", read(address + 7));
        if (actor.State is SwordEnemyState.FollowingScentSeed or SwordEnemyState.Wandering or SwordEnemyState.Chasing)
            Compare("speed", read(address + 0x10));
        if (actor.State is SwordEnemyState.FollowingScentSeed or SwordEnemyState.Wandering or SwordEnemyState.PreparingChase or SwordEnemyState.Chasing)
            Compare("angle", read(address + 9));
        if (actor.State == SwordEnemyState.SwitchHook) Compare("substate", read(address + 5));
    }

    [Godot.IgnoreMember]
    private void ValidateSharedSwordEnemyEmberRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        foreach (int id in new[] { EnemyId.SwordShroudedStalfos, EnemyId.SwordMaskedMoblin })
        foreach (bool scroll in new[] { false, true })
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
                if (scroll)
                {
                    native.BeginScroll();
                    var spawns = new List<RoomEntitySpawn>();
                    adapter.PrepareForScreenTransition(link, spawns);
                    foreach (var request in spawns)
                        FailIf(!world.TryCreatePart(request), "Expected sword part from incoming state-zero visit.");
                    native.AdvanceEnemies(world.FrameCounter);
                }
                else Advance();
                CompareSwordEnemyPhysicalFields(session, link, 0, actor, address => native[address], enemy);
                var physical = TasObjectSlots.Capture(session, link, true).Slots["enemy"][0];
                FailIf(physical.fields["collision_mode"] is not int mode || mode != native[enemy + 0x25],
                    $"{game} enemy ${id:x2} scroll={scroll}: TAS collision mode {actor.CollisionMode:x2}/{native[enemy + 0x25]:x2} must match native state zero.");
                FailIf(actor.InitializationPending || native[enemy+4] == 0 ||
                    actor.Health != native[enemy+0x29], "Sword enemy must initialize before the real Ember contact.");
                if (scroll) { world.EnableLinkCollisionsAndMenu(); link.EndCutsceneControl(); return; }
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
                    CompareSwordEnemyPhysicalFields(session, link, 0, actor, address => native[address], enemy);
                    var fields = TasObjectSlots.Capture(session, link, true).Slots["enemy"][0].fields;
                    FailIf(fields["stun_counter"] is not int stun || stun != native[enemy + 0x2e],
                        $"{game} enemy ${id:x2} Ember visit {visit}: strict TAS stun byte differs.");
                    FailIf(native[flame] == 0 || native[flame+1] != 0x12 ||
                        world.PartSlots.Resolve(1)?.Node is not BurningEnemyPart ||
                        actor.NativeHitPending != ((native[enemy+0x2a]&0x80)!=0) ||
                        actor.Health != native[enemy+0x29] ||
                        unchecked((byte)actor.InvincibilityCounter) != native[enemy+0x2b] ||
                        actor.StunCounter != native[enemy+0x2e] ||
                        actor.CollisionEnabled != ((native[enemy+0x24]&0x80)!=0) ||
                        actor.NativeCollisionEnabled != ((native[enemy+0x24]&0x80)!=0) ||
                        !fields.TryGetValue("collision_type", out var rawCollision) ||
                        Convert.ToInt32(rawCollision) != native[enemy+0x24] ||
                        actor.CollisionMode != native[enemy+0x25] ||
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
