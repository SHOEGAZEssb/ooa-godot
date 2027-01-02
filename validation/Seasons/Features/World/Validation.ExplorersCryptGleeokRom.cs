namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsExplorersCryptGleeokRom()
    {
        WithGameplayCheckpoint(OracleGame.Seasons,(root,batched)=>
        {
            var s=root._seasonsGameplay!;
            var app=new ApplicationValidationFixture(root);
            s.DebugTravel(5,0x50);s.Link.WarpTo(new(120,144));s.Link.BeginCutsceneControl();
            var world=s.Entities;world.DisableLinkCollisionsAndMenu();
            var rom=SharedNativeEnemyReference(s.Rooms,s.Link,GleeokCharacter.Id);
            rom.LoadDungeon(7);rom[0xcc49]=5;rom[0xcc4c]=0x50;rom[0xcd00]=1;
            rom.ParseObjectAddress(0x7988);
            var seed=world.Random.CaptureState();rom[0xff94]=seed.Rng1;rom[0xff95]=seed.Rng2;
            rom.SetNativeByte(s.Memory.FieldAddress("wNumEnemies"),1);
            var headStates=new HashSet<int>();
            for(int tick=0;tick<480;tick++)
            {
                if(tick==6){s.Memory.SetField("wcc93",0);rom[0xccad]=0;}
                rom[0xffa8]=(byte)(-(int)world.ToScreen(Vector2.Zero).Y);
                rom[0xffaa]=(byte)(-(int)world.ToScreen(Vector2.Zero).X);
                rom[0xffae]=rom[0xd00b]=(byte)s.Link.Position.Y;
                rom[0xffaf]=rom[0xd00d]=(byte)s.Link.Position.X;
                app.Step(1,Vector2.Zero,batched:batched);
                rom.AdvanceEnemies(world.FrameCounter);rom.AdvanceParts();
                var actors=world.EnemySlots.OccupiedSlots().Where(e=>e.Entity.Node is GleeokCharacter).ToArray();
                var expected=Enumerable.Range(0,16).Where(i=>rom[0xd080+i*256]!=0&&rom[0xd081+i*256]==GleeokCharacter.Id&&rom[0xd082+i*256]!=0).ToArray();
                FailIf(actors.Length!=expected.Length,$"Gleeok update {tick}: native child count {actors.Length}/{expected.Length}.");
                foreach(var e in actors)
                {
                    int at=0xd080+e.Index*256;
                    var actor=(GleeokCharacter)e.Entity.Node;
                    Vector2 xy=new(rom.Word(at+12)/256f,rom.Word(at+10)/256f);
                    FailIf(actor.SubId!=rom[at+2]||actor.State!=rom[at+4]||actor.Counter!=rom[at+6]||
                        actor.Counter2!=rom[at+7]||actor.Position!=xy||actor.Health!=rom[at+0x29]||
                        actor.Mode!=rom[at+0x25]||actor.NativeCollisionEnabled!=((rom[at+0x24]&0x80)!=0)||
                        actor.Visible!=((rom[at+0x1a]&0x80)!=0),
                        $"Gleeok update {tick}, sub {actor.SubId}/{rom[at+2]}: state {actor.State}/{rom[at+4]}, counter {actor.Counter}/{rom[at+6]}, counter2 {actor.Counter2}/{rom[at+7]}, XY {actor.Position}/{xy}, angle {actor.Angle:x2}/{rom[at+9]:x2}, HP {actor.Health}/{rom[at+0x29]}, mode {actor.Mode:x2}/{rom[at+0x25]:x2}, collision {actor.NativeCollisionEnabled}/{(rom[at+0x24]&0x80)!=0}.");
                    if(actor.SubId is 2 or 3)headStates.Add(actor.State);
                }
                var rng=world.Random.CaptureState();
                FailIf(rng.Rng1!=rom[0xff94]||rng.Rng2!=rom[0xff95],$"Gleeok RNG diverged at {tick}.");
            }
            FailIf(!headStates.Contains(9)||!headStates.Contains(11),"The source boss must reach the independent head attack state.");
        });
    }
}
