namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsSwordShieldAdditionalEnemiesRom()
    {
        WithGameplayCheckpoint(OracleGame.Seasons,root=>
        {
            var s=root._seasonsGameplay!;var world=s.Entities;
            foreach(var (room,id) in new[]{(0x5c,EnemyId.Podoboo),(0x5d,EnemyId.FlameTrap),(0x63,0x0f),
                (0x63,EnemyId.Wallmaster),(0x74,EnemyId.BallAndChainSoldier)})
            {
                s.DebugTravel(5,room);s.Link.WarpTo(new(120,120));world.DisableLinkCollisionsAndMenu();
                var native=SharedNativeEnemyReference(s.Rooms,s.Link,id);native.LoadDungeon(8);
                native[0xcd00]=0;native[0xcc49]=5;native[0xcc4c]=(byte)room;
                native.GeneratePlacementBuffer();native.ParseObjectAddress(NativeObjectStreamDatabase.For(s.Rooms.AssetRoot).Root(5,room));
                var selected=world.EnemySlots.OccupiedSlots().Where(e=>e.Entity is INativeEnemySlotIdentity { Source: { } identity }&&identity.Id==id).ToArray();
                FailIf(selected.Length==0,$"D8 ${room:x2}: original enemy ${id:x2} lacks a production owner.");
                foreach(var e in world.EntityAdapters<IRoomEntity>().Where(e=>selected.All(slot=>slot.Entity!=e)).ToArray())world.RetireEntity(e);
                for(int page=0;page<16;page++)
                {
                    int at=0xd080+page*256;bool expected=native[at]!=0&&native[at+1]==id;
                    FailIf(expected!=selected.Any(e=>e.Index==page),$"D8 ${room:x2}: original placement mask differs for ${id:x2} at ${at:x4}.");
                    if(!expected)native[at]=0;
                    native[0xd040+page*256]=0;native[0xd0c0+page*256]=0;
                }
                const byte rng1=0x39,rng2=0x87;
                world.Random.RestoreState(world.Random.CaptureState() with {Rng1=rng1,Rng2=rng2});
                native[0xff94]=rng1;native[0xff95]=rng2;native[0xcd00]=1;
                for(int tick=0;tick<280;tick++)
                {
                    int frame=world.IncrementNativeFrameCounter();
                    native.AdvanceEnemies(frame);native.AdvanceParts();native.AdvanceInteractions(frame);
                    using(var pass=world.RunObjectPass(FixedUpdateClock.UpdateDelta,s.Link))while(pass.MoveNext()){}
                    var actual=world.EnemySlots.OccupiedSlots().Where(e=>e.Entity is INativeEnemySlotIdentity { Source: { } identity }&&identity.Id==id).ToArray();
                    var expected=Enumerable.Range(0,16).Where(i=>native[0xd080+i*256]!=0&&native[0xd081+i*256]==id).ToArray();
                    FailIf(actual.Length!=expected.Length,$"D8 ${room:x2} ${id:x2} update{tick}: native count {actual.Length}/{expected.Length}.");
                    foreach(var e in actual)
                    {
                        int at=0xd080+e.Index*256;
                        var xy=new Vector2(native.Word(at+12)/256f,native.Word(at+10)/256f);
                        var (state,counter,angle)=e.Entity.Node switch
                        {
                            PodobooCharacter p=>(p.State,p.Record.SubId==0?p.Counter:-1,-1),
                            BladeTrapCharacter b=>((int)b.State,-1,b.Angle),
                            RollingSpikeCharacter r=>(r.NativeState,-1,-1),
                            WallmasterCharacter w=>((int)w.State,w.Counter,-1),
                            BallChainSoldierCharacter b=>(b.State,b.Counter1,b.Angle),
                            _=>throw new InvalidOperationException($"Missing source owner for ${id:x2}.")
                        };
                        // The native parameter spawner for the rolling spike does not track the moving segments' own xy until their initialization.
                        // The freshly allocated Wallmaster child has not copied Link XY yet.
                        // Its native slot may still contain the retired occupant's coordinates.
                        bool compareXY=e.Entity.Node is not RollingSpikeCharacter and not WallmasterCharacter { State: WallmasterState.Uninitialized or WallmasterState.SpawnReady };
                        FailIf(state!=native[at+4] || counter>=0&&counter!=native[at+6] || angle>=0&&angle!=native[at+9] ||
                            compareXY&&e.Entity.Node.Position!=xy,
                            $"D8 ${room:x2} ${id:x2} update {tick}, slot{e.Index}: state {state}/{native[at+4]}, counter {counter}/{native[at+6]}, angle {angle}/{native[at+9]}, XY {e.Entity.Node.Position}/{xy}.");
                    }
                    var rng=world.Random.CaptureState();FailIf(rng.Rng1!=native[0xff94]||rng.Rng2!=native[0xff95],$"D8 ${room:x2} ${id:x2} RNG at update{tick}.");
                }
            }
        });
    }
}
