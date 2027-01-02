namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsTarmLikeLikeSpawnerRom()
    {
        WithGameplayCheckpoint(OracleGame.Seasons,(root,batched)=>
        {
            var s=root._seasonsGameplay!;
            var app=new ApplicationValidationFixture(root);
            s.DebugTravel(0,0x40);
            s.Link.WarpTo(new(80,64));
            s.Link.BeginCutsceneControl();s.Entities.DisableLinkCollisionsAndMenu();
            var world=s.Entities;
            var slot=world.EnemySlots.OccupiedSlots().Single(e=>e.Entity.Node is LikeLikeCharacter{IsSpawner:true});
            var spawner=(LikeLikeCharacter)slot.Entity.Node;
            var native=SharedNativeEnemyReference(s.Rooms,s.Link,EnemyId.LikeLike);
            native[0xcc49]=0;native[0xcc4c]=0x40;native[0xcd00]=1;
            int at=0xd080+slot.Index*256;
            native[at]=1;native[at+1]=EnemyId.LikeLike;native[at+2]=1;
            native[at+11]=(byte)spawner.Position.Y;native[at+13]=(byte)spawner.Position.X;
            var seed=world.Random.CaptureState();native[0xff94]=seed.Rng1;native[0xff95]=seed.Rng2;
            native.SetNativeByte(s.Memory.FieldAddress("wNumEnemies"),(byte)world.RoomEnemyCount);
            for(int tick=0;tick<330;tick++)
            {
                native[0xffae]=native[0xd00b]=(byte)s.Link.Position.Y;
                native[0xffaf]=native[0xd00d]=(byte)s.Link.Position.X;
                app.Step(1,Vector2.Zero,batched:batched);
                native.AdvanceEnemies(world.FrameCounter);
                var actual=world.EnemySlots.OccupiedSlots().Where(e=>e.Entity.Node is LikeLikeCharacter).ToArray();
                var expected=Enumerable.Range(0,16).Where(i=>native[0xd080+i*256]!=0&&native[0xd081+i*256]==EnemyId.LikeLike).ToArray();
                FailIf(actual.Length!=expected.Length||spawner.SpawnedChildren!=native[at+0x30],
                    $"Like-like update {tick}: slots {actual.Length}/{expected.Length}, child count {spawner.SpawnedChildren}/{native[at+0x30]}.");
                foreach(var e in actual)
                {
                    var actor=(LikeLikeCharacter)e.Entity.Node;
                    int address=0xd080+e.Index*256;
                    var xy=new Vector2(native.Word(address+12),native.Word(address+10))/256;
                    FailIf(actor.Record.SubId!=native[address+2]||actor.State!=native[address+4]||
                        actor.Counter1!=native[address+6]||actor.Position!=xy||
                        actor.Visible!=((native[address+0x1a]&0x80)!=0),
                        $"Like-like update {tick}, subid {actor.Record.SubId}: state {actor.State}/{native[address+4]}, counter {actor.Counter1}/{native[address+6]}, XY {actor.Position}/{xy}, visible {actor.Visible}/{(native[address+0x1a]&0x80)!=0}.");
                }
                var rng=world.Random.CaptureState();
                FailIf(rng.Rng1!=native[0xff94]||rng.Rng2!=native[0xff95],$"Like-like spawn RNG diverged at {tick}.");
            }
            FailIf(spawner.SpawnedChildren<2,"The original spawner must create multiple walking children.");
            s.DebugTravel(0,0x40);
            var incoming=world.EnemySlots.OccupiedSlots().Single(e=>e.Entity.Node is LikeLikeCharacter{IsSpawner:true});
            var presentation=((IScreenTransitionPreloadRoomEntity)incoming.Entity).PrepareForScreenTransition([]);
            FailIf(presentation!=ScreenTransitionPresentation.Hidden||incoming.Entity.Node.Visible,
                "The invisible source spawner must remain hidden during screen arrival.");
            var adapter=(LikeLikeRoomEntity)incoming.Entity;
            adapter.SetLinkSwordState(SwordActionState.Swing,1,0x0c);
            FailIf(adapter.ApplySwordHit(new Rect2(0,0,256,256),s.Link.Position,1,EnemyKnockbackStrength.Low,[]),
                "A non-colliding source spawner must never evaluate a weapon collision row.");
        });
    }
}
