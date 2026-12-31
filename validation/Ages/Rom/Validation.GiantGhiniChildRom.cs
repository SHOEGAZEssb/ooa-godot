
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateGiantGhiniChildRom()
    {
        foreach(int index in Enumerable.Range(0,3))
        foreach(bool intro in new[]{false,true})
        foreach(bool fractional in new[]{false,true})
        foreach(bool batched in new[]{false,true})
        foreach(bool lethal in new[]{false,true})
        {
            InitializeCompletedIntroRoom(4, 0x18);
            _inventory.SetScriptedEquippedItems(0,0);_player.WarpTo(new(120,88));_player.BeginCutsceneControl();
            _entities.DisableLinkCollisionsAndMenu();_runtimeState.SetWramByte(AgesWramAddress.wWarpsDisabled,1);
            _runtimeState.SetWramByte(AgesWramAddress.wScrollMode,0);
            var data=new DungeonBossDatabase(AgesGameContent.AssetRoot);var parent=new GiantGhiniBoss();
            parent.Initialize(data.Enemy(0x70),_currentRoom,new(120.25f,88.5f),_random,_sound.PlaySound,
                ()=>false,_entities,_entities.ToScreen,_entities.InitializeBossRoom);
            parent.Health = parent.Record.Health; F1Set(parent,"_z",-8f); parent.Animation.SetAnimation(0);
            F1Set(parent,"_initialized",true);F1Set(parent,"_state",intro?GiantGhiniBossBossState.IntroWait:GiantGhiniBossBossState.Moving);
            F1Set(parent,"_childrenAlive",1);
            var child=new GiantGhiniChild();child.Initialize(data.Enemy(0x3f),parent,_currentRoom,index,_random);
            // fresh native allocation copies only the parent's high XY bytes.
            // A separate declared retained-low variant checks every high-only write.
            if(fractional)child.Position=new(120.25f,88.5f);
            var adapter=new GiantGhiniChildRoomEntity(child,_sound.PlaySound);
            var before=new PartMovementScratchProbe(()=>
            {for(int i=0;i<4;i++)_runtimeState.SetWramByte(0xcec0+i,(byte)(0xa5+i));});
            _entities.EnemySlots.Bind(before,0);_entities.AddEntity(before);
            _entities.EnemySlots.Bind(adapter,1);_entities.AddEntity(adapter);
            var observedCapture = new MovementScratchCapture(_runtimeState);int updates=0;
            var after=new PartMovementScratchProbe(observedCapture.Capture);
            _entities.EnemySlots.Bind(after,15);_entities.AddEntity(after);
            var seed=_random.CaptureState();var native=new EnemyStatusRom(_currentRoom,_saveData,seed.Calls);
            native[0xff94]=seed.Rng1;native[0xff95]=seed.Rng2;native[0xcc08]=0xad;
            // declared healthy, stationary parent fields isolate the complete child
            // handler from body AI. Actual body/contact phase coverage is separate.
            native[0xd084]=(byte)(intro?8:9);native[0xd0a9]=17;native[0xd0b0]=1;
            const int at=0xd180;native[at]=1;native[at+1]=0x3f;native[at+2]=(byte)((intro?0x80:0)|3-index);
            native[at+0x17]=0xd0;native.Word(at+10,fractional?0x5880:0x5800);native.Word(at+12,fractional?0x7840:0x7800);
            int SourceState()=>child.InitializationPending?0:child.State switch
            {ChildState.Waiting=>8,ChildState.SpawnDelay=>9,ChildState.Charging=>10,ChildState.Attached=>11,_=>12};
            void Step(int count,int pressed=0)=>StepGameplayUpdates(count,Vector2.Zero,held:MenuRomActions(pressed),pressed:MenuRomActions(pressed),batched:batched,afterUpdate:()=>
            {
                byte[] expected=new byte[4];for(int i=0;i<4;i++)native[0xcec0+i]=(byte)(0xa5+i);
                native[0xccd8]=0;native[0xcc61]&=15;
                native[0xcc2a]=(byte)pressed;
                native.Update(_entities.FrameCounter,_player.Position,afterEnemies:()=>
                {for(int i=0;i<4;i++)expected[i]=native[0xcec0+i];});updates++;
                if (!child.IsDead && child.Visible)
                {
                    var physical = TasObjectSlots.Capture(_gameplaySession!,_player,true).Slots["enemy"][1];
                    FailIf(!physical.fields.TryGetValue("visible_flags", out var draw) || Convert.ToInt32(draw)!=native[at+0x1a],
                        $"Giant Ghini child update {updates}: actual draw flags {draw}/{native[at+0x1a]}.");
                }
                FailIf(child.IsDead!=(native[at]==0)||!child.IsDead&&(SourceState()!=native[at+4]||child.Position!=new Vector2(native.Word(at+12)/256f,native.Word(at+10)/256f)||
                    SomariaPrivate<int>(child,"_counter")!=native[at+6]||SomariaPrivate<int>(child,"_angle")!=native[at+9]||
                    child.Visible!=((native[at+0x1a]&128)!=0)||child.AnimationParameter!=native[at+0x21]||
                    SomariaPrivate<int>(child.Animation,"_frameCounter")!=native[at+0x20]||child.ZHigh!=unchecked((sbyte)native[at+15]))||
                    _entities.PlayerSwordDisabled!=((native[0xccd8]&32)!=0)||_entities.PlayerMovementDisabled!=((native[0xcc61]&32)!=0)||
                    SomariaPrivate<bool>(parent,"_childRequestsCharge")!=(native[0xd0b2]!=0)||observedCapture.Samples!=1||!observedCapture.Bytes.SequenceEqual(expected),
                    $"Giant Ghini child/index{index}/intro{intro}/fraction{fractional}/update{updates}: state{SourceState()}/{native[at+4]}, XY{child.Position}/{native.Word(at+12)/256f},{native.Word(at+10)/256f}, C1{SomariaPrivate<int>(child,"_counter")}/{native[at+6]}, angle{SomariaPrivate<int>(child,"_angle")}/{native[at+9]}, clock{SomariaPrivate<int>(child.Animation,"_frameCounter")}/{native[at+0x20]}, restrictions{_entities.PlayerSwordDisabled}/{_entities.PlayerMovementDisabled}, scratch[{string.Join(',',observedCapture.Bytes)}]/[{string.Join(',',expected)}].");
                FailIf(RandomDiffers(seed, native[0xff94], native[0xff95], native.RandomCalls),
                    $"Giant Ghini child/update{updates}: common RNG calls{_random.CaptureState().Calls-seed.Calls}/{native.RandomCalls}.");observedCapture.Samples=0;
            });
            try
            {
                _dialogue.ShowMessage("Giant child state0 hold.",104);native[0xcba0]=1;Step(3);_dialogue.Close();native[0xcba0]=0;
                Step(1);Step(2);
                if(intro)
                {
                    F1Set(parent,"_state",GiantGhiniBossBossState.IntroFlicker);
                    foreach(bool visible in new[]{true,false,true,false})
                    {
                        parent.Visible=visible;native[0xd09a]=visible?(byte)0x80:(byte)0;
                        Step(1);
                        FailIf(child.Visible!=visible,"Waiting Ghini children must copy their parent's native flicker.");
                    }
                    F1Set(parent,"_state",GiantGhiniBossBossState.Moving);native[0xd084]=9;Step(1);
                }
                else Step(28);
                FailIf(child.State!=ChildState.Charging,"The child must complete waiting/delay before charging.");
                Step(19);
                // exact common-nudge half turn, independently declared at its
                // caller boundary; movement still runs before target selection.
                _player.WarpTo(new(120,88));child.Position=new(120,80);native.Word(at+10,80*256);native.Word(at+12,120*256);
                F1Set(child,"_angle",0);F1Set(child,"_counter",1);native[at+9]=0;native[at+6]=1;Step(1);
                FailIf(SomariaPrivate<int>(child,"_angle")!=1,"The original half turn must increment the child angle.");
                _runtimeState.SetWramByte(0xcc8a,4);native[0xcc8a]=4;Step(3);_runtimeState.SetWramByte(0xcc8a,0);native[0xcc8a]=0;
                Step(8);
                if(lethal)
                {
                    // run native collision after an enemy visit; the next
                    // visit must continue state A before the eight recoil visits.
                    native.HitWithSword(ItemCollisionType.L1Sword,2,enemySlot:1);
                    var bounds = child.CollisionBounds;
                    var origin = new Vector2(child.Position.Floor().X - 1, child.Position.Floor().Y);
                    var spawns = new List<RoomEntitySpawn>();
                    bool accepted = batched
                        ? adapter.ApplyMeleeItemCollision(ItemCollisionType.L1Sword,bounds,origin,2,spawns)
                        : adapter.ApplySwordHit(bounds,origin,2,EnemyKnockbackStrength.Low,spawns);
                    FailIf(!accepted || !child.NativeHitPending || native[at+0x2a] != 0x84 ||
                        child.Health != native[at+0x29] || child.KnockbackCounter != native[at+0x2d] ||
                        child.KnockbackCounter != 8 || child.IsDead,
                        "Giant Ghini child: post-object sword must queue the native lethal hit and intact recoil counter.");
                    for(int i=0;i<10;i++)
                    {
                        Step(1);
                        if(!child.IsDead)
                            FailIf(child.KnockbackCounter != native[at+0x2d] ||
                                child.InvincibilityCounter != native[at+0x2b],
                                $"Giant Ghini child lethal hit visit {i}: native recoil/invincibility counters differ.");
                    }
                    FailIf(!child.IsDead || native[at]!=0 || parent.ChildrenAlive!=0,
                        "Giant Ghini child must retire after the last recoil update, exactly once.");
                    _entities.Clear();StepGameplayUpdates(2,Vector2.Zero);_entities.EnableLinkCollisionsAndMenu();_player.EndCutsceneControl();
                    continue;
                }
                // declare an admitted post-object Link hit. This checks the
                // next-handler boundary; it does not replace real collision coverage.
                _player.WarpTo(child.Position.Floor());child.HandleLinkContact(_player);native[at+0x2a]=0x80;
                FailIf(child.State!=ChildState.Charging||SomariaPrivate<bool>(parent,"_childRequestsCharge"),
                    "Contact must queue JUST_HIT without synchronously attaching or signalling the parent.");
                Step(1);FailIf(child.State!=ChildState.Attached||SomariaPrivate<int>(child,"_counter")!=119,
                    "The first attached handler must decrement120 immediately.");
                _dialogue.ShowMessage("Attached child hold.",104);native[0xcba0]=1;Step(2);_dialogue.Close();native[0xcba0]=0;
                Step(1);F1Set(child,"_counter",4);native[at+6]=4;Step(1,1);
                FailIf(SomariaPrivate<int>(child,"_counter")!=0,"DEC4 then a fresh key must subtract3 to zero without detaching.");
                Step(1);FailIf(SomariaPrivate<int>(child,"_counter")!=255,"The next attached counter visit must wrap zero to ff.");
                F1Set(child,"_counter",1);native[at+6]=1;Step(1);
                FailIf(child.State!=ChildState.Fading||SomariaPrivate<bool>(parent,"_childRequestsCharge"),"Detachment must clear the parent signal on its own child handler.");
                Step(59);Step(1);
                FailIf(!child.IsDead||native[at]!=0||parent.ChildrenAlive!=0,"The sixtieth fading visit must delete and decrement the parent exactly once.");
                _entities.Clear();StepGameplayUpdates(2,Vector2.Zero);_entities.EnableLinkCollisionsAndMenu();_player.EndCutsceneControl();
            }
            finally{parent.Free();}
        }
    }
}
