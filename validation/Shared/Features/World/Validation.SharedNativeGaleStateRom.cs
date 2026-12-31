namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedNativeGaleStateRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                bool ages=game==OracleGame.Ages;
                if (ages) root.LoadDebugRoom(0,0x98);
                else root._seasonsGameplay!.DebugTravel(0,0xc9);
                var session=root._gameplaySession!;
                var world=session.Entities;
                var rooms=session.Rooms;
                var link=root._scene.Player;
                var room=rooms.CurrentRoom;
                world.Clear(); root._scene.Dialogue.Close();
                world.DisableLinkCollisionsAndMenu(); link.BeginCutsceneControl();
                for(int y=0;y<room.HeightInTiles;y++)
                for(int x=0;x<room.WidthInTiles;x++)
                    room.SetPositionTileAndCollision(new(x*16+8,y*16+8),ages?(byte)0xa0:(byte)0x04,0,0);
                link.WarpTo(new(120,112)); link.Inventory.EquipA(0); link.Inventory.EquipB(0);
                var start=new Vector2(72,56);
                var rng=world.Random.CaptureState();
                FailIf(!world.TrySpawnDebugEnemy(EnemyId.Stalfos,0,start,out var error),error);
                var actor=world.Entities<StalfosCharacter>().Single();
                var adapter=world.EntityAdapters<StalfosRoomEntity>().Single();
                var native=SharedNativeEnemyReference(rooms,link,EnemyId.Stalfos);
                const int enemy=0xd080;
                native[enemy]=1;native[enemy+1]=EnemyId.Stalfos;
                native.Word(enemy+10,(int)(start.Y*256));native.Word(enemy+12,(int)(start.X*256));
                native[0xff94]=rng.Rng1;native[0xff95]=rng.Rng2;
                native[0xcd00]=1;
                var app=new ApplicationValidationFixture(root);
                void Advance() => app.Step(1,Vector2.Zero,batched:batched,afterUpdate:() =>
                {
                    native.AdvanceEnemies(world.FrameCounter);native.AdvanceParts();
                });
                Advance();Advance();
                FailIf(actor.Position!=new Vector2(native.Word(enemy+12),native.Word(enemy+10))/256 ||
                    actor.Health!=native[enemy+0x29],$"{game}: Stalfos must match before the Gale collision.");
                // Declare the same live fractional pre-contact position on
                // both engines. The original effect must preserve its low bytes.
                actor.Position=actor.Position.Floor()+new Vector2(78/256f,34/256f);
                native.Word(enemy+12,(int)(actor.Position.X*256));
                native.Word(enemy+10,(int)(actor.Position.Y*256));
                FailIf(!new SeedSatchelDatabase(rooms.AssetRoot).TryGet(ItemId.GaleSeed,out var gale),"Missing original Gale seed.");
                int collision=gale.Collision&ObjectCollisionFlags.TypeMask;
                int damage=-unchecked((sbyte)gale.Damage);
                var radius=new Vector2(gale.CollisionRadiusX,gale.CollisionRadiusY);
                Vector2 origin=actor.Position+new Vector2(2,-1);
                native[0xcbca]=0;
                native.CheckDeclaredItemCollision(collision,damage,origin,-2,(byte)gale.CollisionRadiusX,itemId:ItemId.GaleSeed);
                var requests=new List<RoomEntitySpawn>();
                var response=adapter.ApplySeedCollision(new Rect2(origin-radius,radius*2),origin,gale,collision,requests);
                FailIf(!response.Contact || !response.DisableCollision || !adapter.GaleCaught,
                    $"{game}: native effect $29 must transfer the enemy to its Gale controller.");
                void Compare(int visit)
                {
                    var motion=((INativeGaleMotionSource)adapter).NativeGaleMotion;
                    FailIf(motion is null,"Gale motion retired before the tested native flight boundary.");
                    var slot=TasObjectSlots.Capture(session,link,true).Slots["enemy"][0];
                    int Field(string name)=>Convert.ToInt32(slot.fields[name]);
                    FailIf(native[enemy]==0 || slot.occupied != true ||
                        motion!.PrecisePosition!=new Vector2(native.Word(enemy+12),native.Word(enemy+10))/256 ||
                        motion.Angle!=native[enemy+9] || motion.Counter!=native[enemy+7] ||
                        motion.ZFixed!=unchecked((short)native.Word(enemy+14)) ||
                        motion.SpeedZ!=unchecked((short)native.Word(enemy+0x14)) ||
                        Field("speed_z")!=unchecked((short)native.Word(enemy+0x14)) ||
                        actor.NativeHitPending!=((native[enemy+0x2a]&0x80)!=0) ||
                        Field("x_fixed")!=native.Word(enemy+12) || Field("y_fixed")!=native.Word(enemy+10) ||
                        Field("state")!=native[enemy+4] || Field("angle")!=native[enemy+9] ||
                        Field("counter2")!=native[enemy+7] || Field("speed")!=native[enemy+0x10] ||
                        Field("visible_flags")!=native[enemy+0x1a] ||
                        Field("z_fixed")!=unchecked((short)native.Word(enemy+14)) ||
                        Convert.ToBoolean(slot.fields["hit_pending"])!=((native[enemy+0x2a]&0x80)!=0),
                        $"{game} Gale visit {visit}: physical XY {motion.PrecisePosition}/{new Vector2(native.Word(enemy+12),native.Word(enemy+10))/256}, Z {motion.ZFixed}/{unchecked((short)native.Word(enemy+14))}, velocity {motion.SpeedZ}/{(short)native.Word(enemy+0x14)}, angle {motion.Angle}/{native[enemy+9]}, counter {motion.Counter}/{native[enemy+7]}, pending {actor.NativeHitPending}/{native[enemy+0x2a]:x2}.");
                }
                Compare(0);
                native[0xcbca]=1;
                for(int visit=1;visit<=32;visit++)
                {
                    Advance();Compare(visit);
                }
                world.EnableLinkCollisionsAndMenu();link.EndCutsceneControl();
            });
    }
}
