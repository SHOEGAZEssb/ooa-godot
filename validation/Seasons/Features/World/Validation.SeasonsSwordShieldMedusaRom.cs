namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsSwordShieldMedusaRom()
    {
        WithGameplayCheckpoint(OracleGame.Seasons,(root,batched)=>
        {
            var s=root._seasonsGameplay!;var app=new ApplicationValidationFixture(root);
            s.Save.SetRoomFlag(5,0x64,0x80,false);
            s.DebugTravel(5,0x64);s.Link.WarpTo(new(120,120));s.Link.BeginCutsceneControl();
            var world=s.Entities;world.DisableLinkCollisionsAndMenu();
            var native=SharedNativeEnemyReference(s.Rooms,s.Link,MedusaHeadCharacter.Id);
            native.LoadDungeon(8);native[0xcc49]=5;native[0xcc4c]=0x64;native[0xcd00]=1;
            native.ParseObjectAddress(0x7a2b);
            var seed=world.Random.CaptureState();native[0xff94]=seed.Rng1;native[0xff95]=seed.Rng2;
            native.SetNativeByte(s.Memory.FieldAddress("wNumEnemies"),1);
            var states=new HashSet<int>();
            for(int tick=0;tick<1500;tick++)
            {
                if(tick==6){s.Memory.SetField("wcc93",0);native[0xccad]=0;}
                native[0xffa8]=(byte)(-(int)world.ToScreen(Vector2.Zero).Y);
                native[0xffaa]=(byte)(-(int)world.ToScreen(Vector2.Zero).X);
                native[0xffae]=native[0xd00b]=(byte)s.Link.Position.Y;
                native[0xffaf]=native[0xd00d]=(byte)s.Link.Position.X;
                app.Step(1,Vector2.Zero,batched:batched);
                native.AdvanceEnemies(world.FrameCounter);native.AdvanceParts();
                var actual=world.EnemySlots.OccupiedSlots().Where(e=>e.Entity.Node is MedusaHeadCharacter).ToArray();
                var expected=Enumerable.Range(0,16).Where(i=>native[0xd080+i*256]!=0&&native[0xd081+i*256]==MedusaHeadCharacter.Id&&native[0xd082+i*256]!=0).ToArray();
                FailIf(actual.Length!=expected.Length,$"Medusa Head update {tick}: image count {actual.Length}/{expected.Length}.");
                foreach(var e in actual)
                {
                    var actor=(MedusaHeadCharacter)e.Entity.Node;int at=0xd080+256*e.Index;
                    Vector2 xy=new(native.Word(at+12)/256f,native.Word(at+10)/256f);
                    FailIf(actor.SubId!=native[at+2]||actor.State!=native[at+4]||actor.Substate!=native[at+5]||actor.Counter!=native[at+6]||
                        actor.Counter2!=native[at+7]||actor.Angle!=native[at+9]||actor.Position!=xy||actor.ZHigh!=unchecked((sbyte)native[at+15]),
                        $"Medusa update {tick}, sub {actor.SubId}/{native[at+2]}: state {actor.State}/{native[at+4]}, substate {actor.Substate}/{native[at+5]}, counters {actor.Counter},{actor.Counter2}/{native[at+6]},{native[at+7]}, angle {actor.Angle}/{native[at+9]}, XY {actor.Position}/{xy}, Z {actor.ZHigh}/{unchecked((sbyte)native[at+15])}.");
                    states.Add(actor.State);
                }
                var rng=world.Random.CaptureState();FailIf(rng.Rng1!=native[0xff94]||rng.Rng2!=native[0xff95],$"Medusa RNG differs at {tick}.");
            }
            FailIf(!states.Contains(10)||!states.Any(state=>state is 11 or 12),"Native Medusa entrance and active attack states must be reached.");
        });
    }
    [Godot.IgnoreMember]
    private void ValidateSeasonsMedusaStoneRom()
    {
        WithGameplayCheckpoint(OracleGame.Seasons,(root,batched)=>
        {
            var s=root._seasonsGameplay!;var app=new ApplicationValidationFixture(root);
            EnterSeasonsNpcRoom(s,0,0x93);
            s.Inventory.EquipA(0);s.Inventory.EquipB(0);
            app.Step(2,Vector2.Zero,batched:batched);
            var native=new BraceletRom(s.Room,s.Link.PrecisePosition,ObjectDirection.Down,0xff,game:OracleGame.Seasons);
            native.LoadSave(s.Save);native.InitializeWalkingAnimation();
            native[0xd01b]=8;native[0xd01c]=8; // normal Link OAM flags before checkLinkForceState
            native.SetNativeByte(s.Memory.FieldAddress("wScrollMode"),1);
            s.Memory.SetField("wLinkForceState",0x13);native.SetNativeByte(s.Memory.FieldAddress("wLinkForceState"),0x13);
            bool seen=false;
            for(int tick=0;tick<185;tick++)
            {
                app.Step(1,Vector2.Zero,batched:batched);
                native.UpdateLinkItems(s.FrameCounter,0);
                FailIf(s.Link.NativeDispatchState!=native[0xd004],$"Medusa stone update {tick}: Link state {s.Link.NativeDispatchState:x2}/{native[0xd004]:x2}.");
                if(native[0xd004]!=0x13){if(seen)break;continue;}
                seen=true;
                FailIf(s.Memory.ReadWramByte(0xd005)!=native[0xd005]||
                    s.Memory.ReadWramByte(0xd006)!=native[0xd006]||
                    s.Memory.ReadWramByte(0xd01b)!=native[0xd01b]||
                    s.Memory.ReadWramByte(0xd01c)!=native[0xd01c],
                    $"Medusa stone update {tick}: substate {s.Memory.ReadWramByte(0xd005)}/{native[0xd005]}, counter {s.Memory.ReadWramByte(0xd006)}/{native[0xd006]}, oam {s.Memory.ReadWramByte(0xd01b):x2}/{native[0xd01b]:x2}.");
            }
            FailIf(!seen||s.Link.StoneActive,"Link's real state13 must end after the original timeout.");
        });
    }
}
