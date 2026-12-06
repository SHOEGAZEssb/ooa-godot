namespace Oracles;

public sealed partial class ValidationRoot
{
    private void ValidateSeasonsBoxingRewardRom()
    {
        var root=StartSeasonsAfterImpa(false);
        try
        {
            var s=root._seasonsGameplay!;
            var app=new ApplicationValidationFixture(root);
            void Step(Vector2 input=default,bool attack=false) => app.Step(1,input,
                attack ? ["attack"] : [],attack ? ["attack"] : []);
            void Enter()
            {
                EnterSeasonsNpcRoom(s,1,0xb4);
                app.Step(5,Vector2.Zero);
                s.Link.WarpTo(new(80,79)); s.Link.Face(Vector2I.Up); Step(attack:true);
            }
            void Text(int expected,int? choice=null)
            {
                for(int i=0;i<800 && !s.Dialogue.IsOpen;i++) Step();
                FailIf(!s.Dialogue.IsOpen || s.Dialogue.SourceTextId!=expected,
                    $"Blaino expected TX_{expected:x4}, saw {s.Dialogue.SourceTextId:x4}, state={s.Memory.ReadWramByte(0xcced)}.");
                if(choice.HasValue) s.Dialogue.SubmitChoiceForValidation(choice.Value); else s.Dialogue.Close();
                Step();
            }
            void Start(bool repeat=false)
            {
                Enter(); Text(repeat ? 0x230a : 0x2300,0);
                Text(s.Save.HasGlobalFlag(0x1a) ? 0x230d : 0x2303,0);
                Text(0x2305);
                for(int i=0;i<6 && s.Memory.ReadField("wInBoxingMatch")==0;i++) Step();
                FailIf(s.Memory.ReadField("wInBoxingMatch")!=1 || s.Inventory.EquippedA!=0 || s.Inventory.EquippedB!=0,
                    "The opening bell must admit bare-handed Punch on both buttons.");
            }
            s.Inventory.AddRupees(-s.Inventory.Rupees);
            Enter(); Text(0x2300,0); Text(0x2304);
            s.Inventory.AddRupees(100);
            int initialHealth = s.Inventory.HealthQuarters;
            Start();
            FailIf(s.Inventory.Rupees!=90,"Blaino's ordinary entrance fee is 10 Rupees.");
            var native=new BraceletRom(s.Room,s.Link.Position,3,0xff,game:OracleGame.Seasons);
            native.LoadSave(s.Save);
            native[0xd140]=1; native[0xd141]=0x5a; native[0xd144]=2;
            native[0xd156]=0x80; native[0xd157]=0xd2;
            foreach(var scenario in new[]{(0x22,0x16,0x7d,0x61,0),(0x21,0x40,0x50,0x40,1),(0x50,0x40,0x50,0x62,2)})
            {
                native[0xd144]=2; native[0xd28d]=(byte)scenario.Item1; native[0xd28b]=(byte)scenario.Item2;
                native[0xd00d]=(byte)scenario.Item3; native[0xd00b]=(byte)scenario.Item4;
                native.AdvanceInteractions(0);
                FailIf(native.ReadNativeByte(0xccec)!=scenario.Item5,"Seasons ROM boxing ring edge result differs.");
            }
            WinRound();
            Text(0x2306);
            for(int i=0;i<120 && !s.Dialogue.IsOpen;i++) Step();
            FailIf(!s.Dialogue.IsOpen || !s.Inventory.HasTreasure(0x48),"The first ring-out must grant Ricky's Gloves through giveitem.");
            s.Dialogue.Close(); app.Step(100,Vector2.Zero);
            FailIf(!s.Save.HasRoomFlag(1,0xb4,0x40),"First victory must persist the boxing room flag.");
            Start(true);
            WinRound();
            Text(0x230b);
            app.Step(12, Vector2.Zero);
            FailIf(s.Inventory.Rupees != 110, "A repeat victory must credit the native 30-Rupee purse after the 10-Rupee entry.");
            Start(true);
            for (int i = 0; i < 300 && s.Memory.ReadField("wInBoxingMatch") != 0; i++) Step(Vector2.Right);
            FailIf(s.Memory.ReadWramByte(0xccec) != 2, "Walking Link out of the ring must select the losing script.");
            Text(0x2308, 0);
            Text(0x2303, 0);
            Text(0x2305);
            s.Inventory.GiveTreasure(TreasureId.Sword,1); s.Inventory.EquipA(TreasureId.Sword); Step();
            Text(0x2309,0);
            FailIf(!s.Save.HasGlobalFlag(0x1a),"Equipping an item in a match must record cheating.");
            Text(0x230d,0); Text(0x2305);
            FailIf(s.Inventory.HealthQuarters != initialHealth, "Glove knockback must preserve Link's health throughout every round.");
            FailIf(s.Inventory.Rupees!=70,"A rematch after cheating must charge the 20-Rupee price.");

            void WinRound()
            {
                var fighter=s.Entities.EntityAdapters<SeasonsBlainoEnemy>().Single();
                var glove=s.Entities.EntityAdapters<SeasonsBlainoGlove>().Single();
                var reference=SharedNativeEnemyReference(s.Rooms,s.Link,0x54);
                int body=0xd080+fighter.Slot*256;
                reference[body]=1; reference[body+1]=0x54;
                reference[body+0x0b]=0x40; reference[body+0x0d]=0x40;
                reference.SetNativeByte(0xcced,1);
                reference.AdvanceEnemies(s.Entities.FrameCounter);
                int hand=0xd080+glove.Slot*256;
                FailIf(reference[hand+1]!=0x5f,"ENEMY $54 must allocate its guard in the next original enemy slot.");
                foreach(var (actor,at) in new (SeasonsBoxingEnemy,int)[]{(fighter,body),(glove,hand)})
                    foreach(int offset in Enumerable.Range(3,0x15).Concat(Enumerable.Range(0x24,0x12)))
                        reference[at+offset]=(byte)actor.Read(offset);
                var rng=s.Random.CaptureState();
                reference[0xff94]=rng.Rng1; reference[0xff95]=rng.Rng2;
                reference.SetNativeByte(0xcced,2);
                bool sawGuard=false,sawRecoil=false;
                for(int i=0;i<4500 && s.Memory.ReadField("wInBoxingMatch")!=0;i++)
                {
                    Vector2 delta=fighter.Position-s.Link.Position;
                    Vector2 toward = new(Math.Sign(delta.X),0);
                    Vector2 input = Math.Abs(delta.Y)>5 ? new(0,Math.Sign(delta.Y)) :
                        Math.Abs(delta.X)>18 || s.Link.FacingVector!=(Vector2I)toward ? toward : Vector2.Zero;
                    Step(input,Math.Abs(delta.X)<=23 && Math.Abs(delta.Y)<=10 && (i%2)==0);
                    // Before the first contact each engine independently advances the body, guard and RNG.
                    if (i<8)
                    {
                        reference.Word(0xd00a,(int)(s.Link.PrecisePosition.Y*256)); reference.Word(0xd00c,(int)(s.Link.PrecisePosition.X*256));
                        reference[0xffae]=reference[0xffb0]=(byte)s.Link.Position.Y;
                        reference[0xffaf]=reference[0xffb1]=(byte)s.Link.Position.X;
                        reference.AdvanceEnemies(s.Entities.FrameCounter);
                        foreach(var (actor,at) in new (SeasonsBoxingEnemy,int)[]{(fighter,body),(glove,hand)})
                        foreach(int off in new[]{4,5,6,7,9,10,11,12,13,14,15,0x10,0x25,0x30,0x31})
                            FailIf(actor.Read(off)!=reference[at+off],$"Blaino frame {i}, slot {actor.Slot}, byte ${off:x2}: {actor.Read(off):x2}/{reference[at+off]:x2}.");
                    }
                    sawGuard|=glove.Read(4)==2; sawRecoil|=fighter.Read(4)==15;
                }
                FailIf(s.Memory.ReadWramByte(0xccec)!=1 || !sawGuard || !sawRecoil,
                    $"Ordinary punches must open the guard and drive Blaino out, result={s.Memory.ReadWramByte(0xccec)}, guard={sawGuard}, recoil={sawRecoil}, positions={s.Link.Position}/{fighter.Position}, state={fighter.Read(4)}, mask={s.DisabledObjects}.");
            }
        }
        finally {root.Free();}
    }
}
