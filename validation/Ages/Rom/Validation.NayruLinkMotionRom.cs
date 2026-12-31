
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateNayruLinkMotionRom()
    {
        CheckNayruLinkCoordinateHandoffs();
        CheckNayruGreetingAppearance();
        CheckNayruGreetingCountdown();
        CheckNayruLinkMotionCancellation();
        CheckNayruGhostFacing();
        CheckRalphSameFacing();
        CheckRalphLinkedSwordPhysicalOrder();
        CheckNayruPossessionMotion();
        CheckRalphPossessionMotion();
        CheckNayruPortalMotion();
        foreach(int kind in new[]{3,4})
        foreach(int hold in new[]{5,180})
        foreach(bool batched in new[]{false,true})
        foreach(bool wrap in new[]{false,true})
        {
            ReinitializeGameplayForValidation(); _saveData.SetGlobalFlag(GlobalFlag.IntroDone,false); LoadNayruIntroValidationRoom();
            var owner=_roomEvents.Get<NayruIntroEvent>();
            ((ICutsceneCommandHost)owner).RunNativeHandler("SetupNayruPossessionScene");
            // Native comparison below isolates Link's motion; no crowd
            // interactions are allocated in the oracle's physical pool.
            // Retain the script actors, but remove unrelated contact owners.
            foreach (string name in new[] {"Bear","Monkey","Rabbit","Boy","Bird"})
                owner.ActorRegistry[name].SetActive(false);
            F1Set(owner,"_nayruStage",NayruStage.Script);
            var database=new NayruIntroEventDatabase(); var commands=new List<CutsceneCommand>();
            var aftermath=database.Commands.OfType<CutsceneNativeBlockingCommand>().Single(command=>command.Handler=="LinkAftermathMotion");
            IEnumerable<CutsceneCommand> sourceCommands=kind==3
                ? database.Commands.OfType<CutsceneNativeBlockingCommand>().Where(command=>command.Handler=="VeranReaction")
                : new[]{aftermath};
            foreach(var command in sourceCommands) commands.Add(command with { Source=command.Source with { CommandIndex=commands.Count } });
            var source=commands[^1].Source;
            commands.Add(new CutsceneWaitCommand(source with { CommandIndex=commands.Count,Opcode="wait" },0xff));
            commands.Add(new CutsceneEndCommand(source with { CommandIndex=commands.Count,Opcode="scriptend" }));
            owner.CommandRunner.Start(commands);
            Vector2 initial=wrap ? new(4.25f,250.5f) : new(80.25f,40.5f);
            _player.WarpTo(initial); _player.BeginCutsceneControl(owner:owner);
            _player.RequestExternalNativeLinkId(owner, SpecialObjectId.LinkCutscene, kind);
            F1Set(_player,"_topDownMovementSpeedRaw",40); _player.SetNativeCutsceneAngle(16);
            _runtimeState.SetWramByte(AgesWramAddress.wWarpsDisabled,1);
            _runtimeState.SetWramByte(AgesWramAddress.wScrollMode,(byte)(wrap ? 0 : 1));
            var native=new SomariaRom(_saveData,_random.CaptureState(),_currentRoom,0,(int)initial.X,(int)initial.Y)
                { CompanionDispatchEnabled=true };
            native.InitializeLinkGameplay(); native[0xcc6e]=1; native[0xcd00]=(byte)(wrap ? 0 : 1);
            native[0xd001]=8; native[0xd002]=(byte)kind; native[0xd004]=1;
            native[0xd005]=(byte)(kind==3 ? 4 : 2); native[0xd006]=(byte)(kind==3 ? 0 : 80);
            native[0xd008]=2; native[0xd009]=16; native[0xd010]=40; native[0xcfd0]=(byte)(kind==3 ? 0x11 : 0x20);
            _runtimeState.SetWramByte(0xcfd0,native[0xcfd0]);
            native.Word(0xd00a,(int)(initial.Y*256)); native.Word(0xd00c,(int)(initial.X*256));
            var driver=SomariaPrivate<NayruLinkCutsceneMotion>(owner,"_linkMotion");
            if (kind==4) driver.StartAftermath();
            int updates=0,probeVisits=0,moves=0,runtimeCueStart=0;
            int? sampledNativeState = null, sampledNativeSubstate = null, sampledNativeCounter = null, sampledNativeAngle = null, sampledNativeSpeed = null;
            Vector2 sampledPosition=default; int sampledSpeed=0,sampledAngle=0,sampledCounter=-1,sampledSubstate=-1,sampledCues=0,sampledDirection=-1,sampledMode=-1;
            Dictionary<string,object>? sampledNormalFields = null;
            bool sampledControl=false; byte sampledMask=0,sampledMenu=0,sampledPhase=0; byte[] sampledBytes=new byte[4];
            var probe=new PartMovementScratchProbe(()=>
            {
                probeVisits++; sampledPosition=_player.PrecisePosition; sampledSpeed=_player.NativePlanarSpeed; sampledAngle=_player.NativePlanarAngle;
                sampledDirection=_player.FacingVector==Vector2I.Up?0:_player.FacingVector==Vector2I.Right?1:_player.FacingVector==Vector2I.Down?2:3;
                sampledMode=_runtimeState.ReadWramByte(0xd030);
                sampledControl=_player.CutsceneControlled; sampledMask=_runtimeState.ReadWramByte(AgesWramAddress.wDisabledObjects);
                sampledMenu=_runtimeState.ReadWramByte(AgesWramAddress.wMenuDisabled);
                sampledPhase=_runtimeState.ReadWramByte(0xcfd0);
                sampledCues=_sound.PlayRequestsFor(SoundId.SndUnknown5)-runtimeCueStart;
                sampledCounter=SomariaPrivate<int>(driver,"_counter"); sampledSubstate=SomariaPrivate<int>(driver,"_substate");
                sampledNativeState = _player.NativeDispatchState;
                sampledNativeSubstate = sampledNativeState is int state ? _player.NativeDispatchSubstate(state) : null;
                sampledNativeCounter = sampledNativeState is int counterState ? _player.NativeDispatchCounter1(counterState) : null;
                sampledNativeAngle = sampledNativeState is int angleState ? _player.NativeDispatchAngle(angleState) : null;
                sampledNativeSpeed = sampledNativeState is int speedState ? _player.NativeDispatchSpeed(speedState) : null;
                sampledNormalFields = kind == 4 && _player.NativeDispatchId == SpecialObjectId.Link && sampledNativeState == 1
                    ? TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["special"][0].fields
                    : null;

                for(int i=0;i<4;i++) sampledBytes[i]=_runtimeState.ReadWramByte(0xcec0+i);
            });
            _entities.EnemySlots.Bind(probe,15); _entities.AddEntity(probe);
            _sound.ClearPlayRequestAudit();
            void Seed() { for(int i=0;i<4;i++) { byte value=(byte)(0xa5+i); native[0xcec0+i]=value; _runtimeState.SetWramByte(0xcec0+i,value); } }
            void Step(int count)=>StepGameplayUpdates(count,Vector2.Zero,batched:batched,afterUpdate:()=>
            {
                int x=native.Word(0xd00c),y=native.Word(0xd00a),cueStart=native.Sounds.Count(sound=>sound==SoundId.SndUnknown5);
                native.UpdateGameplay(0,0,0xff,_entities.FrameCounter,afterLink:()=>
                {
                    bool cutscene=native[0xd001]==8;
                    if (kind == 4 && native[0xd001] == 0 && native[0xd004] == 1)
                    {
                        FailIf(sampledNormalFields is null, "Nayru native normal Link handoff must publish its actual state.");
                        foreach(var (field,offset) in new (string,int)[] { ("id",1),("state",4),("angle",9),("speed",16),("visible_flags",0x1a),("collision_type",0x24),("var33",0x33) })
                            FailIf(!sampledNormalFields!.TryGetValue(field,out var value) || Convert.ToInt32(value) != native[0xd000+offset],
                                $"Nayru normal Link handoff {field} differs at {updates+1}: {value}/{native[0xd000+offset]}.");
                    }
                    bool activeMotion = cutscene && native[0xd004] == 1 &&
                        (kind == 3 && native[0xd005] is >= 5 and <= 7 || kind == 4 && native[0xd005] is >= 2 and <= 5);
                    if (kind == 3 && cutscene && native[0xd005] is 8 or 9)
                        FailIf(sampledNativeState != native[0xd004] || sampledNativeSubstate != native[0xd005],
                            $"Nayru Link {kind},visit{updates+1}: actual post-reaction facing phase differs.");
                    if (activeMotion)
                    {
                        FailIf(sampledNativeState != native[0xd004] || sampledNativeSubstate != native[0xd005] ||
                            sampledNativeCounter != native[0xd006] ||
                            (kind == 3 || native[0xd005] >= 3) &&
                              (sampledNativeAngle != native[0xd009] || sampledNativeSpeed != native[0xd010]),
                            $"Nayru Link {kind},visit{updates+1}: published motion state, substate, counter or planar movement differs.");
                    }

                    FailIf(sampledPosition!=new Vector2(native.Word(0xd00c)/256f,native.Word(0xd00a)/256f) || sampledControl!=cutscene || (kind==4 || native[0xd005]<8) && sampledDirection!=native[0xd008] ||
                        !cutscene && sampledMode!=native[0xd030] ||
                        cutscene && (sampledSpeed!=native[0xd010] || sampledAngle!=native[0xd009] ||
                            sampledCounter!=native[0xd006] || sampledSubstate!=native[0xd005]) ||
                        sampledMask!=native[0xcc8a] || sampledMenu!=native[0xcc02] || sampledPhase!=native[0xcfd0] ||
                        sampledCues!=native.Sounds.Count(sound=>sound==SoundId.SndUnknown5)-cueStart ||
                        Enumerable.Range(0,4).Any(i=>sampledBytes[i]!=native[0xcec0+i]),
                        $"Nayru Link kind{kind},visit{updates+1},hold{hold},wrap{wrap}: native special-object motion differs before later consumers: XY{sampledPosition}/{native.Word(0xd00c)/256f},{native.Word(0xd00a)/256f}; regs{sampledSpeed:x2},{sampledAngle:x2}/${native[0xd010]:x2},${native[0xd009]:x2}; state{sampledSubstate}/{native[0xd005]}, counter{sampledCounter}/{native[0xd006]}; control{sampledControl}/{cutscene}, id${native[0xd001]:x2}, override${native[0xcc57]:x2}; mask${sampledMask:x2}/${native[0xcc8a]:x2}, menu${sampledMenu:x2}/${native[0xcc02]:x2}; cues{sampledCues}/{native.Sounds.Count(sound=>sound==SoundId.SndUnknown5)-cueStart}; scratch{string.Join(',',sampledBytes.Select(value=>value.ToString("x2")))}/{string.Join(',',Enumerable.Range(0,4).Select(i=>native[0xcec0+i].ToString("x2")))}.");
                });
                updates++; if(x!=native.Word(0xd00c)||y!=native.Word(0xd00a)) moves++;
                FailIf(probeVisits!=updates,"Each actual Link update must reach the validation observer before PARTs and interactions.");
                runtimeCueStart=_sound.PlayRequestsFor(SoundId.SndUnknown5); Seed();
            });
            Seed(); Step(kind==3 ? 4 : 84);
            _runtimeState.SetWramByte(AgesWramAddress.wDisabledObjects,2); native[0xcc8a]=2; Step(3);
            _runtimeState.SetWramByte(AgesWramAddress.wDisabledObjects,0); native[0xcc8a]=0;
            // the declared wrap stress disables the post-object boundary
            // pass with mode0. Test raw mode8 admission inside room bounds;
            // changing mode0 would introduce a separate boundary/clamp pass.
            if(!wrap)
            {
                _runtimeState.SetWramByte(AgesWramAddress.wScrollMode,8); native[0xcd00]=8; Step(3);
                _runtimeState.SetWramByte(AgesWramAddress.wScrollMode,1); native[0xcd00]=1;
            }
            _dialogue.ShowMessage("Native Link movement continues during text.",_player.Position.Y); native[0xcba0]=1;
            Step(hold); _dialogue.Close(); native[0xcba0]=0;
            for(int limit=0;updates<(kind==3 ? 45 : 155)&&limit<180;limit++) Step(1);
            FailIf(moves!=(kind==3 ? 28 : 62),"Native Link must perform21+7 reaction or47+15 aftermath steps through text and exact zero/wait boundaries.");
            if(kind==4 && hold==180)
            {
                object successor=new(); _player.BeginCutsceneControl(owner:successor); owner.Cancel();
                FailIf(!_player.IsCutsceneControlOwner(successor) || _runtimeState.ReadWramByte(AgesWramAddress.wDisabledObjects)!=0x81 ||
                    _runtimeState.ReadWramByte(AgesWramAddress.wMenuDisabled)!=0x81,
                    "Outgoing Nayru cancellation must retain its successor's control and current native masks.");
                _player.EndCutsceneControl(successor);
                _runtimeState.SetWramByte(AgesWramAddress.wDisabledObjects,0); _runtimeState.SetWramByte(AgesWramAddress.wMenuDisabled,0);
            }
            else
            {
                owner.Cancel(); owner.Cancel();
                FailIf(_player.CutsceneControlled || _runtimeState.ReadWramByte(AgesWramAddress.wDisabledObjects)!=0 ||
                    _runtimeState.ReadWramByte(AgesWramAddress.wMenuDisabled)!=0 || driver.ReactionStarted || driver.AftermathStarted,
                    "Nayru cancellation must retire native motion and release only its current control/masks.");
            }
            owner.Cancel(); _entities.Clear();
        }
    }

    private void CheckNayruGreetingCountdown()
    {
        foreach (bool batched in new[] { false, true })
        {
            ReinitializeGameplayForValidation();
            _saveData.SetGlobalFlag(GlobalFlag.IntroDone, false);
            LoadNayruIntroValidationRoom();
            var owner = _roomEvents.Get<NayruIntroEvent>();
            var host = (ICutsceneCommandHost)owner;
            host.RunNativeHandler("SetupNayruPossessionScene");
            F1Set(owner, "_nayruStage", NayruStage.Script);
            var source = new NayruIntroEventDatabase().Commands[0].Source;
            owner.CommandRunner.Start([new CutsceneWaitFramesCommand(source with { Opcode = "waitframes" }, 100),
                new CutsceneEndCommand(source with { CommandIndex = 1, Opcode = "scriptend" })]);
            Vector2 origin = new(0x78, 0x30);
            _player.WarpTo(origin);
            _player.BeginCutsceneControl(owner: owner);
            _player.RequestExternalNativeLinkId(owner, SpecialObjectId.LinkCutscene, 3);
            _player.SetNativeCutsceneAnimation(1);
            _runtimeState.SetWramByte(AgesWramAddress.wWarpsDisabled, 1);
            var native = new SomariaRom(_saveData, _random.CaptureState(), _currentRoom, 0, (int)origin.X, (int)origin.Y)
                { CompanionDispatchEnabled = true };
            native.InitializeLinkGameplay();
            native[0xcc6e] = 1;
            native[0xd001] = 8; native[0xd002] = 3; native[0xd004] = 1; native[0xd005] = 1;
            // Deliver the actual Ralph greeting signal to both source handlers.
            native[0xcfd0] = 0x0a;
            host.RunNativeHandler("SignalNayruGreeting");
            int visits = 0;
            StepGameplayUpdates(31, Vector2.Zero, batched: batched, afterUpdate: () =>
            {
                native.UpdateGameplay(0, 0, 0xff, _entities.FrameCounter, afterLink: () =>
                {
                    visits++;
                    var slot = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["special"][0];
                    if (native[0xd005] == 2)
                    {
                        foreach (var (field, expected) in new (string, int)[]
                        {
                            ("state", native[0xd004]), ("substate", native[0xd005]), ("counter1", native[0xd006])
                        })
                            FailIf(!slot.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != expected,
                                $"Nayru greeting visit {visits}: actual {field}={value}/{expected}.");
                        FailIf(slot.fields.ContainsKey("angle") || slot.fields.ContainsKey("speed"),
                            "Greeting countdown must not claim the retained motion registers.");
                    }
                    else
                        FailIf(native[0xd005] != 3 || native[0xd006] != 0 ||
                            !slot.fields.TryGetValue("state", out var state) || Convert.ToInt32(state) != 1 ||
                            !slot.fields.TryGetValue("substate", out var substate) || Convert.ToInt32(substate) != 3 ||
                            slot.fields.ContainsKey("counter1") || _runtimeState.ReadWramByte(0xd030) != native[0xd030],
                            "The terminal greeting visit must select the next animation without retaining an active countdown.");
                });
            });
            FailIf(visits != 31, "Greeting signal must execute 30 native countdown visits and its zero handoff.");
            host.RunNativeHandler("SignalImpaReveal");
            native[0xcfd0] = 0x0e;
            StepGameplayUpdates(1, Vector2.Zero, batched: batched, afterUpdate: () =>
                native.UpdateGameplay(0, 0, 0xff, _entities.FrameCounter, afterLink: () =>
                {
                    FailIf(native[0xd005] != 4 || _player.NativeDispatchState != native[0xd004] ||
                        _player.NativeDispatchSubstate(1) != native[0xd005] ||
                        _runtimeState.ReadWramByte(0xd030) != native[0xd030],
                        "Impa reveal must advance the actual Link phase to the native reaction wait.");
                }));
            owner.Cancel(); _entities.Clear();
        }
    }

    private void CheckNayruGhostFacing()
    {
        ReinitializeGameplayForValidation(); _saveData.SetGlobalFlag(GlobalFlag.IntroDone,false); LoadNayruIntroValidationRoom();
        var owner = _roomEvents.Get<NayruIntroEvent>();
        var source = new NayruIntroEventDatabase().Commands[0].Source;
        owner.CommandRunner.Start([new CutsceneWaitCommand(source with { Opcode = "wait" }, 0xff),
            new CutsceneEndCommand(source with { CommandIndex = 1, Opcode = "scriptend" })]);
        F1Set(owner,"_nayruStage",NayruStage.Script);
        F1Set(owner,"_nayruTrackLinkVeranFacing",true);
        F1Set(owner,"_nayruUpdateVeranFacingTarget",false);
        // This ROM fixture admits only Link and the synthetic cache writer.
        // The real crowd has its own contact visits, which must not move
        // Link's origin while testing this isolated native facing handler.
        foreach (var actor in owner.ActorRegistry.Values) actor.SetActive(false);
        Vector2 origin = new(0x59,0x3a);
        _player.WarpTo(origin); _player.BeginCutsceneControl(owner:owner);
        _player.Face(Vector2I.Down); _player.SetNativeCutsceneAnimation(2);
        _runtimeState.SetWramByte(AgesWramAddress.wWarpsDisabled,1);
        _runtimeState.SetWramByte(AgesWramAddress.wDisabledObjects,1);
        var native = new SomariaRom(_saveData,_random.CaptureState(),_currentRoom,0,(int)origin.X,(int)origin.Y)
            { CompanionDispatchEnabled = true };
        native.InitializeLinkGameplay(); native[0xcc6e]=1; native[0xcc8a]=1;
        native[0xd001]=8; native[0xd002]=3; native[0xd004]=1; native[0xd005]=8;
        native[0xd008]=2; native[0xd030]=2; native[0xcfd2]=0;
        native.Word(0xd00a,(int)(origin.Y*256)); native.Word(0xd00c,(int)(origin.X*256));
        Vector2I facing = default; int mode = -1;
        var probe = new PartMovementScratchProbe(() =>
        {
            facing = _player.FacingVector;
            mode = _runtimeState.ReadWramByte(0xd030);
        });
        _entities.EnemySlots.Bind(probe,15); _entities.AddEntity(probe);
        foreach (Vector2 target in new Vector2[]{new(72,77),new(76,79),new(77,81),new(111,35),origin,new(0xfb,0xf6)})
        {
            _runtimeState.SetWramByte(0xcfd5,(byte)target.Y); _runtimeState.SetWramByte(0xcfd6,(byte)target.X);
            native[0xcfd5]=(byte)target.Y; native[0xcfd6]=(byte)target.X;
            StepGameplayUpdates(8,Vector2.Zero,afterUpdate:() =>
            {
                native.UpdateGameplay(0,0,0xff,_entities.FrameCounter,afterLink:() =>
                {
                    Vector2I expected = native[0xd008] switch
                    { 0 => Vector2I.Up, 1 => Vector2I.Right, 2 => Vector2I.Down, _ => Vector2I.Left };
                    FailIf(facing!=expected || mode!=native[0xd030],
                        $"Ghost facing target {target}, frame {_entities.FrameCounter}: Link's earlier special-object visit must use the native quantized direction and animation ({facing}/{expected}, mode={mode}/{native[0xd030]}, Link={_player.Position}/{native[0xd00d]},{native[0xd00b]}, cache={_runtimeState.ReadWramByte(0xcfd6)},{_runtimeState.ReadWramByte(0xcfd5)}).");
                });
            });
        }
        owner.Cancel(); _entities.Clear();
    }


    private void CheckRalphLinkedSwordPhysicalOrder()
    {
        ReinitializeGameplayForValidation(); _saveData.SetGlobalFlag(GlobalFlag.IntroDone,false); LoadNayruIntroValidationRoom();
        var owner=_roomEvents.Get<NayruIntroEvent>();
        var ralph=owner.ActorRegistry["Ralph"];
        var adapter=_entities.EntityAdapters<DeferredCutsceneNpcRoomEntity>().Single(entity=>ReferenceEquals(entity.Node,ralph));
        for(int visit=0;visit<20&&adapter.NativeInitializationPending;visit++) StepGameplayUpdates(1,Vector2.Zero);
        FailIf(adapter.NativeInitializationPending,"Ralph must own initialized graphics before the linked-sword source test.");
        var source=new NayruIntroEventDatabase().Commands[0].Source;
        F1Set(owner,"_nayruStage",NayruStage.Script);
        owner.CommandRunner.Start([new CutsceneWaitFramesCommand(source,1000),new CutsceneEndCommand(source with {CommandIndex=1,Opcode="scriptend"})]);
        // The published scene frees audience pages below Ralph before the
        // source helper allocates its sword; reuse a genuine lower page.
        int parentIndex=_entities.InteractionSlot(ralph);
        var lower=_entities.EntityAdapters<DeferredCutsceneNpcRoomEntity>()
            .First(entity=>!ReferenceEquals(entity.Node,ralph)&&_entities.InteractionSlots.RequireIndex(entity)<parentIndex);
        _entities.RetireEntity(lower);
        ((ICutsceneCommandHost)owner).RunNativeHandler("SpawnRalphSword");
        var sword=_entities.EntityAdapters<LinkedSwordRoomEntity>().Single();
        int childIndex=_entities.InteractionSlots.RequireIndex(sword);
        FailIf(childIndex>=parentIndex,"Ralph's linked sword must occupy a real earlier interaction slot.");
        int parent=0xd040+parentIndex*256, child=0xd040+childIndex*256;
        var native=new SomariaRom(_saveData,_random.CaptureState(),_currentRoom,0,(int)_player.Position.X,(int)_player.Position.Y);
        native.InitializeLinkGameplay();native[parent]=1;native[parent+1]=0x37;
        native[parent+11]=(byte)ralph.Position.Y;native[parent+13]=(byte)ralph.Position.X;
        native.AdvanceInteractions();
        for(int i=0;i<childIndex;i++) native[0xd040+i*256]=1;
        native.CreateLinkedSwordAt(parent);
        for(int i=0;i<childIndex;i++) native[0xd040+i*256]=0;
        FailIf(native[child]!=1||native[child+1]!=0x5e,"Original helper must allocate the matching earlier physical slot.");
        owner.ActorRegistry.SetAnimation("Ralph",4);
        native.SetInteractionAnimationAt(parent,4);
        int changes=0,previous=-1;
        for(int visit=0;visit<90;visit++)
        {
            StepGameplayUpdates(1,Vector2.Zero);
            native.AdvanceInteractions();
            var physical=TasObjectSlots.Capture(_gameplaySession!,_player,true).Slots["interaction"][childIndex];
            FailIf(!physical.fields.TryGetValue("var37",out var selector)||Convert.ToInt32(selector)!=native[child+0x37]||
                ralph.CurrentAnimationParameter!=native[parent+0x21]||ralph.CurrentAnimationCounter!=native[parent+0x20],
                $"Ralph earlier sword visit {visit}: selector {selector}/{native[child+0x37]}, parent parameter {ralph.CurrentAnimationParameter}/{native[parent+0x21]}, counter {ralph.CurrentAnimationCounter}/{native[parent+0x20]}.");
            if (sword.Node.Visible)
                FailIf(!physical.fields.TryGetValue("oam_flags",out var palette) || Convert.ToInt32(palette)!=native[child+0x1c],
                    $"Ralph earlier sword visit {visit}: actual palette {palette}/{native[child+0x1c]}.");
            if(previous!=native[child+0x37]) changes++;
            previous=native[child+0x37];
        }
        FailIf(changes<2,"The original sword animation must exercise actual selector changes.");
        owner.Cancel();_entities.Clear();
    }

    private void CheckRalphSameFacing()
    {
        ReinitializeGameplayForValidation(); _saveData.SetGlobalFlag(GlobalFlag.IntroDone,false); LoadNayruIntroValidationRoom();
        var owner = _roomEvents.Get<NayruIntroEvent>();
        StepGameplayUpdates(1,Vector2.Zero);
        var ralph = owner.ActorRegistry["Ralph"];
        var source = new NayruIntroEventDatabase().Commands[0].Source;
        owner.CommandRunner.Start([new CutsceneWaitCommand(source with {Opcode="wait"},0xff),
            new CutsceneEndCommand(source with {CommandIndex=1,Opcode="scriptend"})]);
        F1Set(owner,"_nayruStage",NayruStage.Script);
        F1Set(owner,"_nayruTrackRalphVeranFacing",true);
        F1Set(owner,"_nayruUpdateVeranFacingTarget",false);
        Vector2 target = ralph.Position + Vector2.Down*24;
        _runtimeState.SetWramByte(0xcfd5,(byte)target.Y); _runtimeState.SetWramByte(0xcfd6,(byte)target.X);
        owner.ActorRegistry.SetAnimation("Ralph",2);
        ralph.AdvanceAnimationUpdates(8);
        ralph.SetAnimationRate(0);
        var native = new LinkCollisionRom(bankedStack:true,game:OracleGame.Ages);
        const int address=0xdf40;
        native[0xffae]=0x40; native[0xffaf]=0xdf;
        native[address+0x08]=2;
        native[address+0x0b]=(byte)ralph.Position.Y; native[address+0x0d]=(byte)ralph.Position.X;
        native[address+0x20]=(byte)ralph.CurrentAnimationCounter;
        native[0xcfd5]=(byte)target.Y; native[0xcfd6]=(byte)target.X;
        StepGameplayUpdates(16,Vector2.Zero,afterUpdate:() =>
        {
            native[0xcc00]=(byte)_entities.FrameCounter;
            native.Call(0x5613,bank:0x15,objectPage:0xdf,objectOffset:0x40);
            FailIf(native[address+0x08]!=2 || ralph.CurrentAnimationCounter!=native[address+0x20],
                "Ralph's unchanged direction must not restart his animation on the tracking cadence.");
        });
        owner.Cancel(); _entities.Clear();
    }


    private void CheckNayruPossessionMotion()
    {
        ReinitializeGameplayForValidation(); _saveData.SetGlobalFlag(GlobalFlag.IntroDone,false); LoadNayruIntroValidationRoom();
        var owner = _roomEvents.Get<NayruIntroEvent>();
        var context = (ICutsceneCommandHost)owner;
        context.RunNativeHandler("SetupNayruPossessionScene");
        context.RunNativeHandler("SpawnGhostVeran");
        var nayru=owner.ActorRegistry["Nayru"];
        var ralph=owner.ActorRegistry["Ralph"];
        nayru.Position=new Vector2(120,24); ralph.Position=new Vector2(136,80);
        var hold=new NayruIntroEventDatabase().Commands.OfType<CutsceneNativeBlockingCommand>()
            .Single(command=>command.Handler=="PossessionWhiteHold");
        F1Set(owner,"_nayruStage",NayruStage.Script);
        // Keep the parent scene alive for the full 300-visit source
        // comparison; an ordinary $ff wait would finish at visit256.
        owner.CommandRunner.Start([new CutsceneWaitFramesCommand(hold.Source with {CommandIndex=0,Opcode="waitframes"},1000),
            new CutsceneEndCommand(hold.Source with {CommandIndex=1,Opcode="scriptend"})]);
        var native=new SomariaRom(_saveData,_random.CaptureState(),_currentRoom,0,40,112);
        native.InitializeLinkGameplay(); native[0xcc6e]=1; native[0xcc8a]=1;
        int at=0xd040+_entities.InteractionSlot(nayru)*256;
        native[at]=1;native[at+1]=0x36;native.AdvanceInteractions();
        native[at+5]=1;native[at+0x39]=0x0f;native[at+0x3a]=0x0f;native[at+0x3b]=1;
        native.Word(at+10,24*256);native.Word(at+12,120*256);
        native[at+0x1c]=1;native[0xcfd0]=0x15;
        const int address=0x568f;
        var source=ValidationRom.LoadCleanUs().Span.Slice(0x0c*0x4000+address-0x4000,4);
        FailIf(!source.SequenceEqual(new byte[]{0xd5,0xd0,0xcf,0x15}),"Nayru recovery entry no longer checks actual phase $15.");
        native.Word(at+0x18,address);
        native[0xcc00]=(byte)_entities.FrameCounter; native.AdvanceInteractions();
        context.UpdateNativeHandler(hold.Handler,null,hold.Frames-1,hold.Frames,hold.Payload);
        SomariaPrivate<HashSet<string>>(owner,"_ghostReactionActors").Clear();
        _entities.UpdateNativeInteractionPass(_player, _entities.FrameCounter, lcdDisabled: true);
        var lane=SomariaPrivate<ActorOwnedCutsceneScript>(owner,"_nayruPossessionScript");
        int visits=0;
        StepGameplayUpdates(300,Vector2.Zero,afterUpdate:() =>
        {
            native[0xcc00]=(byte)_entities.FrameCounter; native.AdvanceInteractions();
            visits++;
            Vector2 expected=new(native.Word(at+12)/256f,native.Word(at+10)/256f);
            var palette=SomariaPrivate<NayruPossessionState>(owner,"_nayruPossessionState");
            bool paletteDiffers = native[0xcfd0]==0x16 &&
                (palette.PalettePhase!=native[at+0x38] || palette.PaletteCounter!=native[at+0x39] ||
                 palette.NormalPaletteFrames!=native[at+0x3a] || palette.PossessedPaletteFrames!=native[at+0x3b] ||
                 palette.PaletteHold!=native[at+0x3c] || palette.PaletteComplete!=(native[at+5]==2) ||
                 palette.PossessedPalette!=(native[at+0x1c]==6));
            FailIf(nayru.Position!=expected || lane.Counter1!=native[at+6] || lane.Counter2!=native[at+7] ||
                _runtimeState.ReadWramByte(0xcfd0)!=native[0xcfd0] || paletteDiffers,
                $"Nayru recovery visit {visits}: native script counters/coordinates/palette differ. port {nayru.Position} {lane.Counter1}/{lane.Counter2} phase{palette.PalettePhase}:{palette.PaletteCounter}/{palette.NormalPaletteFrames}/{palette.PossessedPaletteFrames}/{palette.PaletteHold}; ROM {expected} {native[at+6]}/{native[at+7]} phase{native[at+0x38]}:{native[at+0x39]}/{native[at+0x3a]}/{native[at+0x3b]}/{native[at+0x3c]}.");
        });
        owner.Cancel(); _entities.Clear();
    }


    private void CheckRalphPossessionMotion()
    {
        ReinitializeGameplayForValidation(); _saveData.SetGlobalFlag(GlobalFlag.IntroDone,false); LoadNayruIntroValidationRoom();
        var owner=_roomEvents.Get<NayruIntroEvent>();
        var context=(ICutsceneCommandHost)owner;
        // The placement registry is populated before physical initialization.
        // Wait for Ralph's actual deferred handler before seeding later script state.
        var adapter=_entities.EntityAdapters<DeferredCutsceneNpcRoomEntity>()
            .Single(entity=>ReferenceEquals(entity.Node,owner.ActorRegistry["Ralph"]));
        for(int i=0;i<20 && adapter.NativeInitializationPending;i++)
            StepGameplayUpdates(1,Vector2.Zero);
        FailIf(adapter.NativeInitializationPending,"Ralph's physical interaction must initialize before the isolated recovery test.");
        StepGameplayUpdates(1,Vector2.Zero);
        context.RunNativeHandler("SetupNayruPossessionScene");
        context.RunNativeHandler("SpawnGhostVeran");
        var ralph=owner.ActorRegistry["Ralph"];
        owner.ActorRegistry["Nayru"].Position=new Vector2(120,24);
        ralph.Position=new Vector2(136,79.5f);
        var hold=new NayruIntroEventDatabase().Commands.OfType<CutsceneNativeBlockingCommand>()
            .Single(command=>command.Handler=="PossessionWhiteHold");
        F1Set(owner,"_nayruStage",NayruStage.Script);
        _player.BeginCutsceneControl(owner:owner);
        _runtimeState.SetWramByte(AgesWramAddress.wDisabledObjects,1);
        _runtimeState.SetWramByte(AgesWramAddress.wMenuDisabled,1);
        owner.CommandRunner.Start([new CutsceneWaitFramesCommand(hold.Source with {CommandIndex=0,Opcode="waitframes"},1000),
            new CutsceneEndCommand(hold.Source with {CommandIndex=1,Opcode="scriptend"})]);
        var native=new SomariaRom(_saveData,_random.CaptureState(),_currentRoom,0,40,112);
        native.InitializeLinkGameplay();native[0xcc6e]=1;native[0xcc8a]=1;
        int at=0xd040+_entities.InteractionSlot(ralph)*256;
        native[at]=1;native[at+1]=0x37;native.AdvanceInteractions();
        native[at+5]=1;native[0xcfd0]=0x15;
        native.Word(at+10,(int)(ralph.Position.Y*256));native.Word(at+12,(int)(ralph.Position.X*256));
        const int address=0x582e;
        var source=ValidationRom.LoadCleanUs().Span.Slice(0x0c*0x4000+address-0x4000,2);
        FailIf(!source.SequenceEqual(new byte[]{0x8f,0x00}),"Ralph recovery entry no longer selects actual animation00.");
        native.Word(at+0x18,address);
        native[0xcc00]=(byte)_entities.FrameCounter; native.AdvanceInteractions();
        context.UpdateNativeHandler(hold.Handler,null,hold.Frames-1,hold.Frames,hold.Payload);
        // This fixture enters the recovery script after the earlier ghost
        // reaction has been consumed in the source physical slot.
        SomariaPrivate<HashSet<string>>(owner,"_ghostReactionActors").Remove("Ralph");
        var lane=SomariaPrivate<ActorOwnedCutsceneScript>(owner,"_ralphPossessionScript");
        // This fixture isolates the admitted native Ralph handler. The full
        // cold-boot TAS exercises object-pass admission and physical ordering.
        // Match the source's leading animation call, script, and speed tail.
        adapter.UpdateFrame(new RoomEntityFrame(_player,_entities.FrameCounter,false), []);
        for(int visits=1;visits<=300;visits++)
        {
            adapter.UpdateFrame(new RoomEntityFrame(_player,_entities.FrameCounter,false), []);
            native[0xcc00]=(byte)(_entities.FrameCounter+visits); native.AdvanceInteractions();
            Vector2 expected=new(native.Word(at+12)/256f,native.Word(at+10)/256f);
            FailIf(ralph.Position!=expected || lane.Counter1!=native[at+6] || lane.Counter2!=native[at+7] ||
                ralph.CurrentAnimationCounter!=native[at+0x20],
                $"Ralph recovery visit {visits}: native script counters/coordinates/animation differ. port {ralph.Position} {lane.Counter1}/{lane.Counter2}/{ralph.CurrentAnimationCounter}; ROM {expected} {native[at+6]}/{native[at+7]}/{native[at+0x20]}.");
        }
        owner.Cancel();_entities.Clear();
    }

    private void CheckNayruPortalMotion()
    {
        ReinitializeGameplayForValidation(); _saveData.SetGlobalFlag(GlobalFlag.IntroDone,false); LoadNayruIntroValidationRoom();
        var owner=_roomEvents.Get<NayruIntroEvent>();
        var actor=owner.ActorRegistry["Nayru"];
        Vector2 start=new(120.375f,40.5f);
        actor.Position=start;
        owner.ActorRegistry.SetAnimation("Nayru",2);
        actor.SetAnimationRate(0);
        var portalData = new NayruIntroEventDatabase().Event;
        var portalRom = ValidationRom.LoadCleanUs().Span;
        const int cliff = 8 * 0x4000 + 0x2b45, lightning = 3 * 0x4000 + 0x2454;
        FailIf(portalData.NayruLandingX != portalRom[cliff + 11] ||
            portalData.NayruLandingY != portalRom[cliff + 12] ||
            portalData.PortalLightningX != portalRom[lightning + 30] ||
            portalData.PortalLightningY != portalRom[lightning + 26],
            "Nayru portal cliff and lightning placement must use the native instruction operands.");
        var motion=new NayruPortalMotion(portalData);
        motion.Start();
        var native=new SomariaRom(_saveData,_random.CaptureState(),_currentRoom,0,40,112);
        native.InitializeLinkGameplay();native[0xcc6e]=1;native[0xcc8a]=1;
        const int at=0xd740;
        native[at]=1;native[at+1]=0x36;native.AdvanceInteractions();
        // Install the source animation $02 using the first instruction of
        // nayruScript00_part2, then seed the admitted substate-3 visit.
        const int address=0x56b5;
        var source=ValidationRom.LoadCleanUs().Span.Slice(0x0c*0x4000+address-0x4000,2);
        FailIf(!source.SequenceEqual(new byte[]{0x8f,0x02}),"Native Nayru travel must begin with animation $02.");
        native[at+5]=8;native.Word(at+0x18,address);
        native.AdvanceInteractions();
        native[at+5]=3;native[at+6]=0;
        native.Word(at+10,(int)(start.Y*256));native.Word(at+12,(int)(start.X*256));
        native.Word(at+14,0);native.Word(at+0x14,0);
        int soundStart=native.Sounds.Count;
        var sounds=new List<int>();
        bool landed=false;int visits=0;
        while(!landed && visits<300)
        {
            bool release=visits>=3;
            native[0xcfd0]=(byte)(release?0x1a:0x19);
            if(motion.Substate==4) actor.AdvanceAnimationUpdates(1);
            landed=motion.Advance(actor,release,index=>owner.ActorRegistry.SetAnimation("Nayru",index),sounds.Add);
            native[0xcc00]=(byte)++visits;native.AdvanceInteractions();
            var expected=new Vector2(native.Word(at+12)/256f,native.Word(at+10)/256f);
            FailIf(actor.Position!=expected||motion.Substate!=native[at+5]||motion.Counter1!=native[at+6]||
                motion.ZFixed!=(short)native.Word(at+14)||motion.SpeedZ!=(short)native.Word(at+0x14)||
                actor.CurrentAnimationCounter!=native[at+0x20]||actor.CurrentAnimationParameter!=native[at+0x21]||
                !sounds.SequenceEqual(native.Sounds.Skip(soundStart)),
                $"Nayru portal visit{visits}: state{motion.Substate}/{native[at+5]}, counter{motion.Counter1}/{native[at+6]}, XY{actor.Position}/{expected}, Z{motion.ZFixed}/{(short)native.Word(at+14)}, speed{motion.SpeedZ}/{(short)native.Word(at+0x14)}, animation{actor.CurrentAnimationCounter}/{native[at+0x20]}.");
        }
        FailIf(!landed||native[0xcfd0]!=0x1b||motion.Substate!=8||actor.Position!=new Vector2(40.375f,56.5f),
            "Native cliff landing must publish phase $1b, preserve both coordinate fractions and install the second script.");
        owner.Cancel();_entities.Clear();
    }

    private void CheckNayruGreetingAppearance()
    {
        ReinitializeGameplayForValidation(); _saveData.SetGlobalFlag(GlobalFlag.IntroDone,false); LoadNayruIntroValidationRoom();
        var owner=_roomEvents.Get<NayruIntroEvent>();
        var native=new SomariaRom(_saveData,_random.CaptureState(),_currentRoom,0,(int)_player.Position.X,(int)_player.Position.Y)
            { CompanionDispatchEnabled=true };
        native.InitializeLinkGameplay(); native[0xcc6e]=1;
        native[0xd001]=8; native[0xd002]=3; native[0xd004]=0; native[0xd005]=0; native[0xcfd0]=0;
        // Enter the actual bear-triggered subtype, not a staged state1 pose.
        typeof(NayruIntroEvent).GetMethod("BeginNayruTrigger",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!.Invoke(owner,null);
        StepGameplayUpdates(1,Vector2.Zero);
        native.UpdateGameplay(0,0,0xff,1);
        CheckNayruAppearanceFields(native,3);
        owner.Cancel(); _entities.Clear();
    }

    private void CheckNayruAppearanceFields(SomariaRom native,int kind)
    {
        var slot=TasObjectSlots.Capture(_gameplaySession!,_player,true).Slots["special"][0];
        foreach(var (name,offset) in new (string,int)[] { ("visible_flags",0x1a),("oam_flags_backup",0x1b),("oam_flags",0x1c) })
            FailIf(!slot.fields.TryGetValue(name,out var value) || Convert.ToInt32(value)!=native[0xd000+offset],
                $"Nayru Link subtype {kind}: actual source appearance {name} differs.");
    }

    private void CheckNayruLinkCoordinateHandoffs()
    {
        foreach(int kind in new[]{3,4})
        {
            ReinitializeGameplayForValidation(); _saveData.SetGlobalFlag(GlobalFlag.IntroDone,false); LoadNayruIntroValidationRoom();
            var owner=_roomEvents.Get<NayruIntroEvent>(); Vector2 initial=new(20.25f,70.5f);
            _player.WarpTo(initial); F1Set(_player,"_topDownMovementSpeedRaw",0x5a); _player.SetNativeCutsceneAngle(24);
            var native=new SomariaRom(_saveData,_random.CaptureState(),_currentRoom,0,20,70) { CompanionDispatchEnabled=true };
            native.InitializeLinkGameplay(); native[0xcc6e]=1;
            native[0xd001]=8; native[0xd002]=(byte)kind; native[0xd004]=(byte)(kind==3 ? 1 : 0);
            native[0xd005]=0; native[0xcfd0]=9; native[0xd009]=24; native[0xd010]=0x5a;
            native.Word(0xd00a,(int)(initial.Y*256)); native.Word(0xd00c,(int)(initial.X*256));
            // The aftermath is allocated after the vignette bank clear,
            // not by the normal Link state-zero handler.
            if (kind == 4)
            {
                native[0xd029] = 0;
                _player.ClearNativeLinkRegistersForRoomLoad();
                // The fixture declares incoming nonzero motion on the fresh
                // aftermath object, after the original bank-clear boundary.
                // Stage those same bytes after the real clear in the clone.
                F1Set(_player,"_topDownMovementSpeedRaw",0x5a);
                _player.SetNativeCutsceneAngle(24);
                // The original vignette retains the cutscene control owner
                // while the fresh Link special object is being allocated.
                _player.BeginCutsceneControl(owner: owner);
            }
            native.UpdateGameplay(0,0,0xff,1);
            if (kind==3) ((ICutsceneCommandHost)owner).RunNativeHandler("SetupNayruPossessionScene");
            else owner.BeginNayruAftermath();
            FailIf(_player.PrecisePosition!=new Vector2(native.Word(0xd00c)/256f,native.Word(0xd00a)/256f) ||
                _player.NativePlanarSpeed!=native[0xd010] || _player.NativePlanarAngle!=native[0xd009],
                $"linkCutscene{kind} coordinate-high handoff must preserve incoming low bytes and motion registers.");
            if (kind == 4)
            {
                StepGameplayUpdates(1, Vector2.Zero);
                CheckNayruAppearanceFields(native,4);
                FailIf(!_player.NativeObjectSlotAllocated || _player.NativeDamageAccumulator != native[0xd029] ||
                    _player.NativeDispatchId != native[0xd001] || _player.NativeDispatchSubId != native[0xd002] ||
                    _player.NativeDispatchState != native[0xd004] || _player.NativeDispatchSubstate(1) != native[0xd005],
                    "Aftermath cutscene state zero must not initialize normal Link's damage fraction.");
            }
            owner.Cancel(); _entities.Clear();
        }
    }

    private void CheckNayruLinkMotionCancellation()
    {
        foreach(int kind in new[]{3,4})
        foreach(bool batched in new[]{false,true})
        {
            ReinitializeGameplayForValidation(); _saveData.SetGlobalFlag(GlobalFlag.IntroDone,false); LoadNayruIntroValidationRoom();
            var owner=_roomEvents.Get<NayruIntroEvent>();
            ((ICutsceneCommandHost)owner).RunNativeHandler("SetupNayruPossessionScene");
            F1Set(owner,"_nayruStage",NayruStage.Script);
            var original=new NayruIntroEventDatabase().Commands.OfType<CutsceneNativeBlockingCommand>()
                .Single(command=>command.Handler==(kind==3 ? "VeranReaction" : "LinkAftermathMotion"));
            var command=original with { Source=original.Source with { CommandIndex=0 } };
            owner.CommandRunner.Start([command,new CutsceneWaitCommand(command.Source with { CommandIndex=1,Opcode="wait" },0xff),
                new CutsceneEndCommand(command.Source with { CommandIndex=2,Opcode="scriptend" })]);
            _player.WarpTo(new(80.25f,40.5f)); _player.BeginCutsceneControl(owner:owner);
            _runtimeState.SetWramByte(AgesWramAddress.wWarpsDisabled,1);
            if (kind==3) _runtimeState.SetWramByte(0xcfd0,0x11);
            else SomariaPrivate<NayruLinkCutsceneMotion>(owner,"_linkMotion").StartAftermath();
            StepGameplayUpdates(kind==3 ? 4 : 84,Vector2.Zero,batched:batched);
            var motion=SomariaPrivate<NayruLinkCutsceneMotion>(owner,"_linkMotion");
            FailIf(SomariaPrivate<int>(motion,"_counter")<=0,"Cancellation must reach a running native Link counter.");
            Vector2 before=_player.PrecisePosition; owner.Cancel();
            StepGameplayUpdates(2,Vector2.Zero,batched:batched);
            FailIf(owner.HasState || motion.ReactionStarted || motion.AftermathStarted || _player.CutsceneControlled ||
                _player.PrecisePosition!=before || SomariaPrivate<int>(motion,"_counter")!=0 ||
                _runtimeState.ReadWramByte(AgesWramAddress.wDisabledObjects)!=0 || _runtimeState.ReadWramByte(AgesWramAddress.wMenuDisabled)!=0 ||
                _saveData.HasGlobalFlag(GlobalFlag.IntroDone),
                "Cancelling active Nayru Link motion must retire its counter/control without moving or completing the story on later updates.");
            _entities.Clear();
        }
    }
}
