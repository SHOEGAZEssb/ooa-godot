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
                var seed=world.Spawn<EmberSeedEffect>(new EmberSeedSpawn(actor.Position,Vector2I.Down,mystery,rooms.ActiveGroup));
                var requests=new List<RoomEntitySpawn>();
                seed.UpdateFrame(requests);
                FailIf(seed.MysteryEffect!=1||seed.CollisionType!=ItemCollisionType.ScentSeed,
                    $"{game}: state-zero Mystery must select the original Scent collision column.");
                int collision=seed.CollisionType,damage=-unchecked((sbyte)mystery.Damage);
                var radius=new Vector2(mystery.CollisionRadiusX,mystery.CollisionRadiusY);
                native[0xcbca]=0;
                native.CheckDeclaredItemCollision(collision,damage,actor.Position,-2,(byte)mystery.CollisionRadiusX,itemId:ItemId.MysterySeed);
                var response=adapter.ApplySeedCollision(new Rect2(actor.Position-radius,radius*2),
                    actor.Position,mystery,collision,requests);
                FailIf(native[item+0x2a]==0 || actor.Health!=native[enemy+0x29] ||
                    actor.NativeHitPending!=((native[enemy+0x2a]&0x80)!=0) ||
                    !response.Contact || response.Effect!=SeedHitResult.ActivateRandomSeed,
                    $"{game}: original Scent damage must publish the enemy hit and preserve Mystery's selected-seed dispatch.");
                seed.QueueNativeCollision(response);seed.UpdateFrame(requests);
                var physical=world.InspectDynamicItemSlot(item>>8);
                FailIf(seed.SeedItem!=ItemId.ScentSeed||physical?.Id!=ItemId.ScentSeed,
                    $"{game}: Mystery must change the live item ID to Scent on the next eligible visit.");
                world.EnableLinkCollisionsAndMenu();link.EndCutsceneControl();
            });
    }
}
