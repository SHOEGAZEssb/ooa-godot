namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedRopeSeedStatusRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        foreach (int subId in new[] { 0,1 })
        foreach (bool emberHit in new[] { true,false })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                bool ages = game == OracleGame.Ages;
                if (ages) root.LoadDebugRoom(0,0x98);
                else root._seasonsGameplay!.DebugTravel(0,0xc9);
                var session = root._gameplaySession!;
                var world = session.Entities;
                var rooms = session.Rooms;
                var link = root._scene.Player;
                var room = rooms.CurrentRoom;
                world.Clear(); root._scene.Dialogue.Close();
                world.DisableLinkCollisionsAndMenu(); link.BeginCutsceneControl();
                for (int y=0;y<room.HeightInTiles;y++)
                for (int x=0;x<room.WidthInTiles;x++)
                    room.SetPositionTileAndCollision(new(x*16+8,y*16+8),ages?(byte)0xa0:(byte)0x04,0,0);
                link.WarpTo(new(136,112)); link.Face(Vector2I.Down);
                link.Inventory.EquipA(0); link.Inventory.EquipB(0);
                var origin = new Vector2(64,56);
                var rng = world.Random.CaptureState();
                FailIf(!world.TrySpawnDebugEnemy(EnemyId.Rope,subId,origin,out var error),error);
                var actor = world.Entities<RopeCharacter>().Single();
                var adapter = world.EntityAdapters<RopeRoomEntity>().Single();
                var native = SharedNativeEnemyReference(rooms,link,EnemyId.Rope);
                const int enemy=0xd080, flame=0xd0c0;
                native[enemy]=1; native[enemy+1]=EnemyId.Rope; native[enemy+2]=(byte)subId;
                native.Word(enemy+10,(int)origin.Y*256); native.Word(enemy+12,(int)origin.X*256);
                native[0xff94]=rng.Rng1; native[0xff95]=rng.Rng2;
                native[ages?0xffaa:0xffa8]=0xf0;
                native[0xcd00]=1;
                var app = new ApplicationValidationFixture(root);
                void Advance() => app.Step(1,Vector2.Zero,batched:batched,afterUpdate:() =>
                {
                    native.AdvanceEnemies(world.FrameCounter); native.AdvanceParts();
                });
                for (int visit=0;visit<240 && (!actor.CollisionEnabled || actor.ZFixed !=0);visit++)
                    Advance();
                FailIf(!actor.CollisionEnabled || actor.ZFixed!=0 || native[enemy+0x24]<0x80 ||
                    native.Word(enemy+14)!=0 || actor.Health!=native[enemy+0x29],
                    $"{game} Rope ${subId:x2}: the original must reach a grounded collidable state.");
                int seedId = emberHit?ItemId.EmberSeed:ItemId.PegasusSeed;
                FailIf(!new SeedSatchelDatabase(rooms.AssetRoot).TryGet(seedId,out var seed),
                    "Missing original seed.");
                int collision = seed.Collision & ObjectCollisionFlags.TypeMask;
                int damage = -unchecked((sbyte)seed.Damage);
                var radius = new Vector2(seed.CollisionRadiusX,seed.CollisionRadiusY);
                native[0xcbca]=0;
                native.CheckDeclaredItemCollision(collision,damage,actor.Position,-2,(byte)seed.CollisionRadiusX,(byte)seedId);
                var requests=new List<RoomEntitySpawn>();
                var response=adapter.ApplySeedCollision(new Rect2(actor.Position-radius,radius*2),
                    actor.Position,seed,collision,requests);
                FailIf(!response.Contact || !response.DisableCollision || response.Effect!=SeedHitResult.Activate ||
                    requests.Count!=(emberHit?1:0) || emberHit && requests[0] is not BurningEnemySpawn,
                    $"{game}: shared Rope must consume the native seed and allocate a flame only for Ember.");
                foreach (var request in requests) FailIf(!world.TryCreatePart(request),"Expected native flame slot.");
                string context=$"{game} Rope ${subId:x2} seed ${seedId:x2}";
                void Compare(int visit)
                {
                    bool alive=native[enemy]!=0;
                    FailIf(alive!=(world.EnemySlots.Resolve(0) is RopeRoomEntity) ||
                        (native[flame]!=0 && native[flame+1]==0x12)!=world.Entities<BurningEnemyPart>().Any(),
                        $"{context}: visit {visit} physical enemy/flame lifetime differs.");
                    if (!alive) return;
                    if (actor.NativeVerticalSpeedApplicable)
                    {
                        var fields = TasObjectSlots.Capture(session, link, true).Slots["enemy"][0].fields;
                        FailIf(fields["speed_z"] is not int velocity || velocity != unchecked((short)native.Word(enemy+0x14)),
                            $"{context}: visit {visit} actual stun vertical velocity differs.");
                    }
                    FailIf(actor.Health!=native[enemy+0x29] || actor.NativeHitPending!=((native[enemy+0x2a]&0x80)!=0) ||
                        unchecked((byte)actor.InvincibilityCounter)!=native[enemy+0x2b] ||
                        actor.StunCounter!=native[enemy+0x2e] ||
                        actor.CollisionEnabled!=((native[enemy+0x24]&0x80)!=0) ||
                        actor.ZFixed!=unchecked((short)native.Word(enemy+14)) ||
                        actor.Position!=new Vector2(native.Word(enemy+12),native.Word(enemy+10))/256,
                        $"{context}: visit {visit} HP {actor.Health}/{native[enemy+0x29]}, hit {actor.NativeHitPending}/{native[enemy+0x2a]:x2}, invincibility {actor.InvincibilityCounter}/{(sbyte)native[enemy+0x2b]}, stun {actor.StunCounter}/{native[enemy+0x2e]}, position {actor.Position}/{new Vector2(native.Word(enemy+12),native.Word(enemy+10))/256}.");
                }
                Compare(0);
                native[0xcbca]=1;
                for (int visit=1;visit<=(emberHit?64:20);visit++)
                {
                    Advance(); Compare(visit);
                }
                world.EnableLinkCollisionsAndMenu(); link.EndCutsceneControl();
            });
    }
}
