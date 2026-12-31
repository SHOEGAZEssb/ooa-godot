
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateGalleryControllerPhasesRom()
    {
        foreach(bool batched in new[]{false,true})
        {
            ReinitializeGameplayForValidation();LoadValidationRoom(2,0xe9);
            _roomEvents.Get<ShootingGalleryEvent>().Cancel();_entities.Clear();
            _player.WarpTo(new(80,104));_player.BeginCutsceneControl();_inventory.SetScriptedEquippedItems(0,0);
            var session=new ShootingGallerySession();
            var controller=_entities.Spawn<ShootingGalleryGameController>(new ShootingGalleryGameControllerSpawn(session));
            var native=new SomariaRom(_saveData,_random.CaptureState(),_currentRoom,0,80,104);
            native[0xcd00]=0;
            const int parent=0xd240,child=0xd0c0;
            native[parent]=1;native[parent+1]=0x30;native[parent+2]=3;
            native[parent+11]=(byte)controller.Position.Y;native[parent+13]=(byte)controller.Position.X;
            int visit=0;
            StepGameplayUpdates(260,Vector2.Zero,batched:batched,afterUpdate:()=>
            {
                native.AdvanceParts(_entities.FrameCounter);native.AdvanceInteractions(_entities.FrameCounter);visit++;
                var rng=_random.CaptureState();
                FailIf(controller.State!=native[parent+4]||controller.Counter!=native[parent+6]||
                    session.Round!=native[parent+0x3f]||rng.Rng1!=native[0xff94]||rng.Rng2!=native[0xff95],
                    $"Gallery controller visit{visit}: first physical state0 and state1→2 fallthrough counters/RNG differ.");
                var captured = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["interaction"][2];
                FailIf(captured.occupied != true ||
                    !captured.fields.TryGetValue("enabled", out var enabled) || Convert.ToInt32(enabled) != native[parent] ||
                    !captured.fields.TryGetValue("var3f", out var round) || Convert.ToInt32(round) != native[parent+0x3f],
                    $"Gallery controller visit{visit}: actual allocated slot and round register differ.");
                bool nativeBall=native[child]!=0&&native[child+1]==0x38;
                var ball=_entities.Entities<ShootingGalleryBall>().SingleOrDefault();
                FailIf(nativeBall!=(ball is not null)||ball is not null&&ball.NativeState!=native[child+4],
                    $"Gallery controller visit{visit}: native birth/initialization phase differs.");
            });
            FailIf(session.Round!=1||controller.State!=5,"Controller phase regression must reach the first real pitch.");
            _entities.Clear();
        }
    }

    [Godot.IgnoreMember]
    private void ValidateGalleryResultCounterRom()
    {
        foreach(bool batched in new[]{false,true})
        foreach(int round in new[]{1,10})
        {
            ReinitializeGameplayForValidation();LoadValidationRoom(2,0xe9);
            var gallery=_roomEvents.Get<ShootingGalleryEvent>();gallery.Cancel();_entities.Clear();
            _player.WarpTo(new(80,104));_runtimeState.SetWramByte(0xcd00,0);
            var session=new ShootingGallerySession{ResultContext=gallery.Context};
            var controller=_entities.Spawn<ShootingGalleryGameController>(new ShootingGalleryGameControllerSpawn(session));
            F1Set(controller,"_state",5);session.Round=round;session.BeginBall();session.FinishBall(false);
            var native=new SomariaRom(_saveData,_random.CaptureState(),_currentRoom,0,80,104);
            native[0xcd00]=0;native[0xccd6]=0x80;native[0xcfd6]=0;native[0xcc8a]=0;
            const int parent=0xd240;
            native[parent]=1;native[parent+1]=0x30;native[parent+2]=3;native[parent+4]=5;native[parent+0x3f]=(byte)round;
            native[parent+11]=(byte)controller.Position.Y;native[parent+13]=(byte)controller.Position.X;
            int visits=0;
            StepGameplayUpdates(40,Vector2.Zero,batched:batched,afterUpdate:()=>
            {
                native.AdvanceInteractions(_entities.FrameCounter);visits++;
                FailIf(controller.State!=native[parent+4]||controller.Counter!=native[parent+6]||
                    _runtimeState.ReadWramByte(0xcc8a)!=native[0xcc8a]||
                    _runtimeState.ReadWramByte(0xcc02)!=native[0xcc02]||
                    _dialogue.IsOpen!=(native[0xcba0]!=0)||_dialogue.IsOpen!=(visits==40),
                    $"Gallery result visit{visits}: slot counter, immediate input mask or native textbox opening differs.");
            });
            _dialogue.Close();native[0xcba0]=0;
            for(int wait=0;wait<20&&!_dialogue.IsOpen;wait++)
            {
                StepGameplayUpdates(1,Vector2.Zero,batched:batched);
                native.AdvanceInteractions(_entities.FrameCounter);
                FailIf(_dialogue.IsOpen!=(native[0xcba0]!=0)||controller.Counter!=native[parent+6],
                    "Gallery result wait for total-points textbox must match native counter1.");
            }
            FailIf(!_dialogue.IsOpen,"Gallery result did not reach total-points textbox.");
            _dialogue.Close();native[0xcba0]=0;
            StepGameplayUpdates(1,Vector2.Zero,batched:batched);native.AdvanceInteractions(_entities.FrameCounter);
            FailIf(native[parent]==0||controller.Finished||native[parent+4]!=6||controller.State!=6||
                native[0xcc8a]!=0||_runtimeState.ReadWramByte(0xcc8a)!=0,
                "Native enableallobjects yields before scriptend, retaining the controller slot for one more visit.");
            StepGameplayUpdates(1,Vector2.Zero,batched:batched);native.AdvanceInteractions(_entities.FrameCounter);
            FailIf(controller.Finished!=(native[parent]==0)||controller.Finished!=(round==10)||
                round==1&&(controller.State!=native[parent+4]||controller.Counter!=native[parent+6])||
                round==10&&(!session.GameComplete||_runtimeState.ReadWramByte(0xcfc0)!=native[0xcfc0]),
                "Gallery scriptend must resume the next round or publish final completion on the exact next visit.");
            controller.CancelResult();_dialogue.Close();_entities.Clear();
        }
    }

    [Godot.IgnoreMember]
    private void ValidateGalleryBallBirthRom()
    {
        foreach(bool batched in new[]{false,true})
        {
            ReinitializeGameplayForValidation();LoadValidationRoom(0,0x33);_entities.Clear();
            _inventory.SetScriptedEquippedItems(0,0);_player.WarpTo(new(24,104));_player.BeginCutsceneControl();
            var session=new ShootingGallerySession();
            var controller=_entities.Spawn<ShootingGalleryGameController>(new ShootingGalleryGameControllerSpawn(session));
            F1Set(controller,"_state",4);F1Set(controller,"_counter",1);
            var native=new SomariaRom(_saveData,_random.CaptureState(),_currentRoom,0,24,104);
            native[0xcd00]=0;
            const int parent=0xd240,child=0xd0c0;
            native[parent]=1;native[parent+1]=0x30;native[parent+2]=3;native[parent+4]=4;native[parent+6]=1;
            native[parent+11]=(byte)controller.Position.Y;native[parent+13]=(byte)controller.Position.X;
            int visit=0;
            StepGameplayUpdates(2,Vector2.Zero,batched:batched,afterUpdate:()=>
            {
                native.AdvanceParts(_entities.FrameCounter);native.AdvanceInteractions(_entities.FrameCounter);visit++;
                var ball=_entities.Entities<ShootingGalleryBall>().Single();
                var actual = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["part"][0];
                FailIf(!actual.fields.TryGetValue("enabled", out var enabled) || Convert.ToInt32(enabled) != native[child],
                    $"Gallery birth visit{visit}: actual allocated PART byte differs.");
                var rng=_random.CaptureState();
                FailIf(native[child]!=1||native[child+1]!=0x38||controller.State!=native[parent+4]||
                    ball.NativeState!=native[child+4]||ball.NativeAngle!=native[child+9]||ball.Speed!=native[child+0x10]||
                    ball.PrecisePosition!=new Vector2(native.Word(child+12)/256f,native.Word(child+10)/256f)||
                    rng.Rng1!=native[0xff94]||rng.Rng2!=native[0xff95]||ball.ElapsedUpdates!=visit-1,
                    $"Gallery birth visit{visit}: PART born after its pass must wait before state-zero RNG and movement fields.");
            });
        }
    }

    [Godot.IgnoreMember]
    private void ValidateGalleryIncomingPublicationRom()
    {
        var speeds=new HashSet<int>();
        foreach(int seedByte in new[]{0,1,2,3,4,5,6,7,8,9,10,11,12,13,14,15})
        foreach(bool batched in new[]{false,true})
        {
            ReinitializeGameplayForValidation();LoadValidationRoom(2,0xe9);
            _roomEvents.Get<ShootingGalleryEvent>().Cancel();_entities.Clear();
            _inventory.SetScriptedEquippedItems(0,0);_player.WarpTo(new(24,104));_player.BeginCutsceneControl();
            _runtimeState.SetWramByte(AgesWramAddress.wWarpsDisabled,1);_runtimeState.SetWramByte(0xcd00,0);
            var seed=_random.CaptureState() with {Rng1=(byte)seedByte};_random.RestoreState(seed);
            var session=new ShootingGallerySession();session.BeginBall();
            var sounds=_sound.AttachPlayRequestAudit();sounds.Clear();
            var ball=_entities.Spawn<ShootingGalleryBall>(new ShootingGalleryBallSpawn(session,new(80,8)));
            var adapter=_entities.EntityAdapters<ShootingGalleryBallRoomEntity>().Single();
            int at=0xd0c0+F1Parts.RequireIndex(adapter)*256;
            var native=new SomariaRom(_saveData,seed,_currentRoom,0,24,104);
            native[0xcd00]=0;native[at]=1;native[at+1]=0x38;native[at+11]=8;native[at+13]=80;
            var observedCapture = new MovementScratchCapture(_runtimeState);int updates=0,moves=0;
            _entities.AddEntity(new PartMovementScratchProbe(observedCapture.Capture));
            void Seed(){for(int i=0;i<4;i++){byte value=(byte)(0xa5+i);native[0xcec0+i]=value;_runtimeState.SetWramByte(0xcec0+i,value);}}
            void Step(int count)=>StepGameplayUpdates(count,Vector2.Zero,batched:batched,afterUpdate:()=>
            {
                int oldY=native.Word(at+10);bool live=native[at]!=0;
                native.AdvanceParts(_entities.FrameCounter);updates++;
                if(updates==1)speeds.Add(ball.Speed);
                if (native[at] != 0)
                {
                    var fields = TasObjectSlots.Capture(_gameplaySession!,_player,true).Slots["part"][(at-0xd0c0)/256].fields;
                    FailIf(!fields.TryGetValue("visible_flags",out var flags) || Convert.ToInt32(flags)!=native[at+0x1a],
                        $"Gallery ball actual visibility flags {flags}/{native[at+0x1a]}.");
                    if (ball.NativeState != 0)
                        FailIf(!fields.TryGetValue("oam_flags",out var palette) || Convert.ToInt32(palette)!=native[at+0x1c],
                            $"Gallery ball actual renderer palette {palette}/{native[at+0x1c]}.");
                }
                if(live&&native[at]!=0&&oldY!=native.Word(at+10))moves++;
                FailIf(ball.Finished!=(native[at]==0)||!ball.Finished&&(
                    SomariaPrivate<Vector2>(ball,"_precisePosition")!=new Vector2(native.Word(at+12)/256f,native.Word(at+10)/256f)||
                    (int)ball.State!=native[at+4]||ball.Speed!=native[at+16])||observedCapture.Samples!=1||
                    Enumerable.Range(0,4).Any(i=>observedCapture.Bytes[i]!=native[0xcec0+i]),
                    $"Gallery PART$38 seed${seedByte:x2}/update{updates}: original incoming motion/admission/publication differs (XY={SomariaPrivate<Vector2>(ball,"_precisePosition")}/{native.Word(at+12)/256f},{native.Word(at+10)/256f}, scratch=[{string.Join(',',observedCapture.Bytes)}]).");
                var rng=_random.CaptureState();
                FailIf(rng.Rng1!=native[0xff94]||rng.Rng2!=native[0xff95]||!sounds.Requests.SequenceEqual(native.Sounds),
                    "Gallery ball must retain original RNG consumption and source sound order through initialized/frozen/terminal updates.");
                observedCapture.Samples=0;Seed();
            });
            int initialHold=seedByte&3;
            if(initialHold==1){_dialogue.ShowMessage("Gallery state0 hold.",_player.Position.Y);native[0xcba0]=1;}
            else if(initialHold==2){_runtimeState.SetWramByte(0xcc8a,8);native[0xcc8a]=8;}
            else if(initialHold==3){_runtimeState.SetWramByte(0xcd00,8);native[0xcd00]=8;}
            Seed();Step(1);
            if(initialHold==1){_dialogue.Close();native[0xcba0]=0;}
            _runtimeState.SetWramByte(0xcc8a,0);native[0xcc8a]=0;
            _runtimeState.SetWramByte(0xcd00,0);native[0xcd00]=0;
            Step(3);
            _dialogue.ShowMessage("Gallery part hold.",_player.Position.Y);native[0xcba0]=1;Step(3);_dialogue.Close();native[0xcba0]=0;
            _runtimeState.SetWramByte(0xcc8a,8);native[0xcc8a]=8;Step(3);_runtimeState.SetWramByte(0xcc8a,0);native[0xcc8a]=0;
            _runtimeState.SetWramByte(0xcd00,8);native[0xcd00]=8;Step(3);_runtimeState.SetWramByte(0xcd00,0);native[0xcd00]=0;
            while(native[at]!=0&&updates<150)Step(1);
            FailIf(updates>=150||moves<20||!session.BallFinished,
                "Gallery incoming ball must retain setup/RNG admission and complete its original collision/boundary path.");
            _entities.Clear();_player.EndCutsceneControl();
        }
        FailIf(!speeds.SetEquals(new[]{0x3c,0x64}),"The original sixteen-index RNG speed table must exercise both gallery pitch speeds.");
    }
}
