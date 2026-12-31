
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedGhiniPlacementRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, _) =>
            {
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                bool ages = game == OracleGame.Ages;
                var player = root._scene.Player;
                if (ages) root.LoadDebugRoom(4, 0x1e);
                else root._seasonsGameplay!.DebugTravel(0, 0xe0);
                var room = rooms.CurrentRoom;
                session.Entities.Clear();
                var seed = session.Entities.Random.CaptureState();
                session.Entities.LoadRoom(room.Group, room);
                var actor = session.Entities.EntityAdapters<GhiniRoomEntity>().First();
                int slot = session.Entities.EnemySlots.IndexOf(actor), address = 0xd080 + slot * 256;
                var native = SharedNativeEnemyReference(rooms, player, EnemyId.Ghini);
                if (ages) native[0xcc05] = 2;
                native[0xcd00] = 0;
                native[0xff94] = seed.Rng1; native[0xff95] = seed.Rng2;
                native.GeneratePlacementBuffer();
                native.ParseObjectAddress(ages ? 0x6737 : 0x6b2e);
                FailIf(native[address + 1] != EnemyId.Ghini ||
                    session.Entities.EnemySlots.ReadPublishedEnabled(actor) != native[address],
                    $"{game}: actual ordinary Ghini placement must publish native checked enabled byte.");
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedGhiniScrollAdmissionRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, _) =>
            {
                var session = root._gameplaySession!;
                var world = session.Entities;
                var player = root._scene.Player;
                foreach (int subId in new[] { 0, 1 })
                {
                    world.Clear();
                    player.WarpTo(new(120, 100));
                    var seed = world.Random.CaptureState();
                    FailIf(!world.TrySpawnDebugEnemy(EnemyId.Ghini, subId, new(64, 56), out string error), error);
                    var entity = world.EnemySlots.Resolve(0)!;
                    var actor = (GhiniCharacter)entity.Node;
                    var native = SharedNativeEnemyReference(session.Rooms, player, EnemyId.Ghini);
                    const int at = 0xd080;
                    native[at] = 1;
                    native[at + 1] = EnemyId.Ghini;
                    native[at + 2] = (byte)subId;
                    native[at + 0x0b] = 56;
                    native[at + 0x0d] = 64;
                    native[0xff94] = seed.Rng1;
                    native[0xff95] = seed.Rng2;
                    native[0xcd00] = 8; // native scrolling only admits state zero.
                    FailIf(!actor.InitializationPending || actor.Visible || actor.Health != native[at + 0x29] ||
                        world.Random.Calls != seed.Calls,
                        $"{game} Ghini ${subId:x2}: must remain an uninitialized physical allocation.");
                    var preloader = (IScreenTransitionPreloadRoomEntity)entity;
                    native.AdvanceEnemies(world.FrameCounter);
                    var presentation = preloader.PrepareForScreenTransition(new List<RoomEntitySpawn>());
                    var rng = world.Random.CaptureState();
                    FailIf(actor.InitializationPending || presentation != ScreenTransitionPresentation.Visible ||
                        actor.Visible != ((native[at + 0x1a] & 0x80) != 0) ||
                        actor.CollisionEnabled != ((native[at + 0x24] & 0x80) != 0) ||
                        actor.Health != native[at + 0x29] || actor.Counter != native[at + 6] ||
                        actor.Angle != native[at + 9] || actor.ZFixed != unchecked((short)native.Word(at + 14)) ||
                        actor.Speed != native[at + 16] || actor.NativeStandardRandom != native[at + 0x3d] ||
                        actor.Animation.NativeAnimationPointer != native.Word(at + 0x22) ||
                        rng.Rng1 != native[0xff94] || rng.Rng2 != native[0xff95],
                        $"{game} Ghini ${subId:x2}: scrolling state-zero presentation, properties or RNG differ.");
                    var physical = TasObjectSlots.Capture(session,player,true).Slots["enemy"][0].fields;
                    FailIf(!physical.TryGetValue("visible_flags",out var flags) || Convert.ToInt32(flags)!=native[at+0x1a],
                        $"{game} Ghini ${subId:x2}: source draw flags {flags}/{native[at+0x1a]}.");
                    preloader.PrepareForScreenTransition(new List<RoomEntitySpawn>());
                    FailIf(world.Random.Calls != rng.Calls,
                        $"{game} Ghini ${subId:x2}: repeated preload must not consume RNG.");

                    if (subId == 0)
                    {
                        // The normal and slow variants share the same native
                        // post-object item scan. JUST_HIT must remain visible
                        // until the next enemy dispatch, before recoil moves.
                        native[0xcd00] = 1;
                        native[0xcbca] = 0;
                        Vector2 origin = actor.Position + Vector2.Down * 6;
                        var bounds = new Rect2(origin - new Vector2(6, 6), new Vector2(12, 12));
                        native.CheckDeclaredItemCollision(ItemCollisionType.L1Sword, 1, origin, -2);
                        var spawns = new List<RoomEntitySpawn>();
                        var collision = (IMeleeItemCollisionRoomEntity)entity;
                        FailIf(!collision.ApplyMeleeItemCollision(ItemCollisionType.L1Sword, bounds, origin, 1, spawns),
                            $"{game}: normal Ghini must admit the original sword column.");
                        void CompareHit(int visit)
                        {
                            var slot = TasObjectSlots.Capture(session,player,true).Slots["enemy"][0];
                            FailIf(slot.fields["collision_type"] is not int collisionType || collisionType != native[at+0x24],
                                $"{game}: Ghini sword visit {visit} must preserve the native collision identity and bit7.");
                            FailIf(actor.Health != native[at + 0x29] ||
                                actor.NativeHitPending != ((native[at + 0x2a] & 0x80) != 0) ||
                                unchecked((byte)actor.InvincibilityCounter) != native[at + 0x2b] ||
                                actor.KnockbackCounter != native[at + 0x2d] ||
                                actor.Position != new Vector2(native.Word(at + 12), native.Word(at + 10)) / 256,
                                $"{game}: normal Ghini sword visit {visit} health, status or recoil coordinates differ.");
                        }
                        CompareHit(0);
                        for (int visit = 1; visit <= 3; visit++)
                        {
                            native.AdvanceEnemies(world.FrameCounter + visit);
                            ((IFixedRoomEntity)entity).UpdateFrame(new(player, world.FrameCounter + visit, false, null), spawns);
                            CompareHit(visit);
                        }
                    }
                }
            });
    }

    private static void CheckSharedGhini(FrontendValidationRoot root,bool batched)
    {
        var rooms=root._gameplaySession!.Rooms;
        var entities=root._gameplaySession!.Entities;
        var player=root._scene.Player;
        var memory=rooms.RuntimeState;
        var game=memory.Game;
        var app=new ApplicationValidationFixture(root);
        int originalGroup=rooms.ActiveGroup,originalRoom=rooms.CurrentRoom.Id;
        var originalRandom=entities.Random.CaptureState();
        void Load()
        {
            root._scene.Dialogue.Close();
            if(game==OracleGame.Ages)root.LoadDebugRoom(0,0x98);else root._seasonsGameplay!.DebugTravel(0,0xc9);
            entities.Clear();player.BeginCutsceneControl();entities.DisableLinkCollisionsAndMenu();
            player.Inventory.EquipA(0);player.Inventory.EquipB(0);player.Inventory.SetScriptedActiveRing(0xff);
            player.WarpTo(new(136,112));player.Face(Vector2I.Down);
        }
        try
        {
            foreach(int subid in new[]{0,1,2})
            {
                Load();
                var seed=entities.Random.CaptureState();
                var entry=new DebugObjectCatalog(rooms.AssetRoot).Enemies.Single(item=>item.Id==0x17 && item.SubId==subid);
                FailIf(!entry.Supported || new DebugObjectPreview(rooms.AssetRoot).GetTexture(entry,false) is null || entities.Random.Calls!=seed.Calls,
                    $"{game}: all three native Ghini variants require selected-pack previews without gameplay RNG or actor allocation.");
                FailIf(!entities.TrySpawnDebugEnemy(0x17,subid,new(64,56),out string error),error);
                var actor=subid==2?(EnemyCharacter)entities.Entities<TargetGhiniCharacter>().Single():entities.Entities<GhiniCharacter>().Single();
                var native=SharedNativeEnemyReference(rooms,player,0x17);
                native[0xff94]=seed.Rng1;native[0xff95]=seed.Rng2;
                native[0xd080]=1;native[0xd081]=0x17;native[0xd082]=(byte)subid;
                native.Word(0xd08c,64*256);native.Word(0xd08a,56*256);
                int updates=0;var visited=new System.Collections.Generic.HashSet<int>();
                bool capturedVelocity=false,capturedStun=false;
                void Step(int count)=>app.Step(count,Vector2.Zero,batched:batched,afterUpdate:()=>
                {
                    native.AdvanceEnemies(entities.FrameCounter);updates++;
                    int state,counter,angle,speed,z,speedZ,stun;
                    if(actor is TargetGhiniCharacter target)
                    {state=target.State;counter=target.Counter;angle=target.Angle;speed=target.Speed;z=target.ZFixed;speedZ=target.SpeedZ;stun=target.StunCounter;}
                    else
                    {
                        var ghini=(GhiniCharacter)actor;
                        state=ghini.State switch{GhiniState.Uninitialized=>0,GhiniState.Choosing=>8,GhiniState.Moving=>9,_=>(int)ghini.State};
                        counter=ghini.Counter;angle=ghini.Angle;speed=ghini.Speed;z=ghini.ZFixed;speedZ=ghini.SpeedZ;stun=ghini.StunCounter;
                    }
                    visited.Add(state);var rng=entities.Random.CaptureState();
                    FailIf(speedZ!=unchecked((short)native.Word(0xd094)) || stun!=native[0xd0ae],
                        $"{game}/Ghini$17:{subid:x2}/update{updates}: signed vertical speed {speedZ}/{(short)native.Word(0xd094)}, stun {stun}/{native[0xd0ae]}.");
                    if(state!=0)
                    {
                        if (!capturedVelocity || stun > 0 && !capturedStun)
                        {
                            capturedVelocity = true;
                            capturedStun |= stun > 0;
                            var slot = TasObjectSlots.Capture(root._gameplaySession!, player, true).Slots["enemy"][0];
                            FailIf(slot.fields["speed_z"] is not int velocity || velocity != unchecked((short)native.Word(0xd094)) ||
                                slot.fields["stun_counter"] is not int countdown || countdown != native[0xd0ae],
                                $"{game}/Ghini$17:{subid:x2}: live TAS signed vertical speed or stun differs.");
                        }
                        var record=actor is TargetGhiniCharacter targetActor?targetActor.Record:((GhiniCharacter)actor).Record;
                        FailIf(record.AssetRoot!=rooms.AssetRoot || record.RadiusY!=native[0xd0a6] || record.RadiusX!=native[0xd0a7] ||
                            record.RawDamage!=native[0xd0a8] || record.Palette!=(native[0xd09b]&7) ||
                            actor.NativeCollisionRadiusY!=native[0xd0a6] || actor.NativeCollisionRadiusX!=native[0xd0a7],
                            $"{game}/Ghini$17:${subid:x2}: native variant collision and selected palette properties differ.");
                        if (updates == 1)
                        {
                            var slot = TasObjectSlots.Capture(root._gameplaySession!, player, true).Slots["enemy"][0];
                            FailIf(slot.fields["collision_radius_y"] is not int radiusY || radiusY != native[0xd0a6] ||
                                slot.fields["collision_radius_x"] is not int radiusX || radiusX != native[0xd0a7] ||
                                slot.fields["collision_mode"] is not int collisionMode || collisionMode != native[0xd0a5] ||
                                slot.fields["collision_type"] is not int collisionType || collisionType != native[0xd0a4] ||
                                slot.fields["damage"] is not int damage || damage != native[0xd0a8] ||
                                slot.fields["var3d"] is not int seedValue || seedValue != native[0xd0bd] ||
                                slot.fields["var3e"] is not int reaction || reaction != native[0xd0be],
                                $"{game}/Ghini$17:${subid:x2}: live TAS collision radii differ.");
                        }
                    }
                    FailIf(state!=native[0xd084] || counter!=native[0xd086] || angle!=native[0xd089] || speed!=native[0xd090] ||
                        actor.Position!=new Vector2(native.Word(0xd08c)/256f,native.Word(0xd08a)/256f) || (ushort)z!=native.Word(0xd08e) ||
                        !actor.InitializationPending && actor.NativeStandardRandom != native[0xd0bd] ||
                        actor.Visible!=((native[0xd09a]&128)!=0) || actor.CollisionEnabled!=((native[0xd0a4]&128)!=0) ||
                        actor.AnimationParameter!=native[0xd0a1] || SomariaPrivate<int>(actor.Animation,"_frameCounter")!=native[0xd0a0] ||
                        rng.Rng1!=native[0xff94] || rng.Rng2!=native[0xff95] || rng.Calls-seed.Calls!=native.RandomCalls || entities.RoomEnemyCount!=0,
                        $"{game}/Ghini$17:${subid:x2}/batch{batched}/update{updates}: native state{state}/{native[0xd084]}, counter{counter}/{native[0xd086]}, angle{angle}/{native[0xd089]}, speed{speed}/{native[0xd090]}, XY{actor.Position}/{native.Word(0xd08c)/256f},{native.Word(0xd08a)/256f}, Z{z}/{(short)native.Word(0xd08e)}, visible{actor.Visible}/{(native[0xd09a]&128)!=0}, collision{actor.CollisionEnabled}/{(native[0xd0a4]&128)!=0}, anim{actor.AnimationParameter}/{native[0xd0a1]}, timer{SomariaPrivate<int>(actor.Animation,"_frameCounter")}/{native[0xd0a0]}, RNG{rng.Rng1:x2}{rng.Rng2:x2}/{native[0xff94]:x2}{native[0xff95]:x2}, calls{rng.Calls-seed.Calls}/{native.RandomCalls}, count{entities.RoomEnemyCount}.");
                });
                root._scene.Dialogue.ShowMessage("Ghini native initialization hold.",104);native[0xcba0]=1;Step(3);
                root._scene.Dialogue.Close();native[0xcba0]=0;Step(subid==1?1100:450);
                if(subid==1)FailIf(!new[]{8,9,10,11,12}.All(visited.Contains),$"{game}: slow Ghini must complete its native fade, wander, slow, rest and acceleration phases.");
                memory.SetField("wDisabledObjects",4);native[0xcc8a]=4;Step(3);
                memory.SetField("wDisabledObjects",0);native[0xcc8a]=0;Step(3);
                // Stage the same live stun register on both sides, then execute
                // actual enemyStandardUpdate rather than precomputing the bounce.
                actor.ApplyBoomerangStun(40);native[0xd0ae]=40;Step(3);
                FailIf(!capturedVelocity || !capturedStun,
                    $"{game}: Ghini velocity and active stun must both be sampled through TAS capture.");
            }
            foreach(int parentSubid in new[]{0,1,2})
            {
                Load();
                foreach(int subid in new[]{parentSubid,1,1,0})
                    FailIf(!entities.TryCreateEnemy(new GhiniSpawn(new(40+entities.RoomEnemyCount*24,56),subid,"CountedGhini","ghini.s:counted constructor proof")),
                        "Common Ghini checked constructor unexpectedly exhausted the enemy pool.");
                var seed=entities.Random.CaptureState();var native=SharedNativeEnemyReference(rooms,player,0x17);
                native[0xff94]=seed.Rng1;native[0xff95]=seed.Rng2;native[0xcdd1]=4;
                int slot=0;
                foreach(int subid in new[]{parentSubid,1,1,0})
                {
                    int at=0xd080+slot*256;native[at]=1;native[at+1]=0x17;native[at+2]=(byte)subid;
                    native.Word(at+0xc,(40+slot*24)*256);native.Word(at+0xa,56*256);slot++;
                }
                app.Step(2,Vector2.Zero,batched:batched,afterUpdate:()=>native.AdvanceEnemies(entities.FrameCounter));
                FailIf(entities.RoomEnemyCount!=4,"Native scripted/grave Ghini allocation must be counted, unlike standalone debug spawning.");
                ((EnemyCharacter)entities.EnemySlots.Resolve(0)!.Node).Health=0;native[0xd0a9]=0;
                app.Step(3,Vector2.Zero,batched:batched,afterUpdate:()=>
                {
                    native.AdvanceEnemies(entities.FrameCounter);native.AdvanceParts();
                    for(int index=0;index<4;index++)
                        FailIf((entities.EnemySlots.Resolve(index) is null)!=(native[0xd080+index*256]==0),
                            $"{game}: parent$17:${parentSubid:x2} death must kill all slow Ghinis and preserve the other normal Ghini in physical slot order.");
                    for (int index = 0; index < 16; index++)
                    {
                        int address = 0xd0c0 + index * 0x100;
                        bool nativePuff = native[address] != 0 && native[address + 1] == PartId.EnemyDestroyed;
                        var clonePuff = entities.PartSlots.Resolve(index)?.Node as EnemyDeathPuffEffect;
                        FailIf(nativePuff != (clonePuff is not null), $"{game}: Ghini death puff slot {index} differs.");
                        if (clonePuff is not null)
                            FailIf(clonePuff.Position != new Vector2(native.Word(address + 12), native.Word(address + 10)) / 256 ||
                                clonePuff.ZHigh != unchecked((sbyte)native[address + 15]),
                                $"{game}: Ghini puff must copy high XYZ, including negative Z.");
                    }
                    FailIf(entities.RoomEnemyCount!=native[0xcdd1],$"{game}: parent-death enemy count {entities.RoomEnemyCount}/{native[0xcdd1]} differs from native getFreeEnemySlot/decNumEnemies.");
                });
                bool killsChildren=parentSubid!=1;
                FailIf(entities.EnemySlots.Resolve(3) is null || (entities.EnemySlots.Resolve(1) is null)!=killsChildren ||
                    (entities.EnemySlots.Resolve(2) is null)!=killsChildren,
                    "Normal/target Ghini deaths kill their slow children; a slow Ghini dies alone, retaining the normal sibling.");
            }
        }
        finally
        {
            player.EndCutsceneControl();entities.EnableLinkCollisionsAndMenu();memory.SetField("wDisabledObjects",0);
            if(game==OracleGame.Ages)root.LoadDebugRoom(originalGroup,originalRoom);else root._seasonsGameplay!.DebugTravel(originalGroup,originalRoom);
            entities.Random.RestoreState(originalRandom);
        }
    }
}
