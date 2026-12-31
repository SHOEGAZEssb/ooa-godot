namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedStalfosMysteryScentRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session=root._gameplaySession!;
                var world=session.Entities;
                var rooms=session.Rooms;
                var link=root._scene.Player;
                var room=rooms.CurrentRoom;
                world.Clear();root._scene.Dialogue.Close();
                var position=Enumerable.Range(2,4).SelectMany(y=>Enumerable.Range(2,6)
                    .Select(x=>new Vector2(x*16+8,y*16+8)))
                    .First(point=>!room.IsSolid(point)&&room.GetTerrainInfo(point).Hazard==HazardType.None);
                link.WarpTo(position+Vector2.Down*24);
                link.BeginCutsceneControl();world.DisableLinkCollisionsAndMenu();
                FailIf(!world.TrySpawnDebugEnemy(EnemyId.Stalfos,0,position,out var error),error);
                var actor=world.Entities<StalfosCharacter>().Single();
                var adapter=world.EntityAdapters<StalfosRoomEntity>().Single();
                var native=SharedNativeEnemyReference(rooms,link,EnemyId.Stalfos);
                const int enemy=0xd080,item=0xd700;
                native[enemy]=1;native[enemy+1]=EnemyId.Stalfos;
                native.Word(enemy+10,(int)position.Y*256);native.Word(enemy+12,(int)position.X*256);
                var rng=world.Random.CaptureState();
                native[0xff94]=rng.Rng1;native[0xff95]=rng.Rng2;native[0xcd00]=1;
                var app=new ApplicationValidationFixture(root);
                app.Step(2,Vector2.Zero,batched:batched,afterUpdate:()=>native.AdvanceEnemies(world.FrameCounter));
                FailIf(actor.Health!=native[enemy+0x29]||actor.State!=StalfosState.Walking,
                    $"{game}: shared Stalfos must initialize before seed contact.");
                FailIf(!new SeedSatchelDatabase(rooms.AssetRoot).TryGet(ItemId.MysterySeed,out var mystery),"Missing Mystery Seed.");
                // Set the source RNG to select Scent, just as the real item
                // state-zero visit does. No collision outcome is pre-applied.
                world.Random.RestoreState(world.Random.CaptureState() with { Rng1=1,Rng2=0 });
                var origin = position;
                native.InitializeSeedItem(ItemId.MysterySeed, origin, 2, 1, 0);
                var seed=world.Spawn<EmberSeedEffect>(new EmberSeedSpawn(origin,Vector2I.Down,mystery,rooms.ActiveGroup));
                var requests=new List<RoomEntitySpawn>();
                seed.UpdateFrame(requests);
                FailIf(native[item+3]!=1||seed.MysteryEffect!=native[item+3]||seed.CollisionType!=(native[item+0x24]&0x7f)||seed.PrecisePosition!=new Vector2(native.Word(item+12)/256f,native.Word(item+10)/256f),
                    $"{game}: state-zero Mystery must select original Scent: effect={seed.MysteryEffect}/{native[item+3]}, column={seed.CollisionType:x2}/{native[item+0x24]:x2}, XY={seed.PrecisePosition}/{native.Word(item+12)/256f},{native.Word(item+10)/256f}.");
                int collision=ItemCollisionType.ScentSeed;
                var radius=new Vector2(mystery.CollisionRadiusX,mystery.CollisionRadiusY);
                native[0xcbca]=0;
                native.CheckEnemyAndPartCollisions();
                var response=adapter.ApplySeedCollision(new Rect2(seed.Position-radius,radius*2),
                    seed.Position,mystery,collision,requests);
                FailIf(native[item+0x2a]==0 || actor.Health!=native[enemy+0x29] ||
                    actor.NativeHitPending!=((native[enemy+0x2a]&0x80)!=0) ||
                    !response.Contact || response.Effect!=SeedHitResult.ActivateRandomSeed,
                    $"{game}: original Scent damage must publish the enemy hit and preserve Mystery's selected-seed dispatch.");
                seed.QueueNativeCollision(response);seed.UpdateFrame(requests);
                native.AdvanceSeedItem();
                var physical=world.InspectDynamicItemSlot(item>>8);
                FailIf(native[item+1]!=ItemId.ScentSeed||seed.SeedItem!=native[item+1]||physical?.Id!=native[item+1]||seed.NativeState!=native[item+4]||seed.FlameCounter!=native[item+6]||seed.CollisionEnabled!=((native[item+0x24]&0x80)!=0),
                    $"{game}: Mystery must change physical ID to Scent: ID={seed.SeedItem:x2}/{native[item+1]:x2}, page ID={physical?.Id:x2}, state={seed.NativeState}/{native[item+4]}, counter={seed.FlameCounter}/{native[item+6]}, contact={seed.CollisionEnabled}/{native[item+0x24]:x2}.");
                world.EnableLinkCollisionsAndMenu();link.EndCutsceneControl();
            });
    }
}
