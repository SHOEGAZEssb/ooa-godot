
namespace Oracles;

public sealed partial class ValidationRoot
{
    // real room approach/cart collision, compared with the clean-US broken-item
    // handler and original child dispatch from declared source parent poses.
    [Godot.IgnoreMember]
    private void ValidatePatchCreationPhaseRom()
    {
        var bytes=ValidationRom.LoadCleanUs().Span;
        FailIf(!bytes.Slice(0x0a*0x4000+0x3bf0,10).SequenceEqual(new byte[]{0x1e,0x44,0x1a,0xc7,0xfa,0x7b,0x11,0x7c,0x38,0x7c}),
            "Original Patch broken-item dispatch $0a:$7bf0 changed.");
        foreach(bool sword in new[]{false,true})
        foreach(bool batch in new[]{false,true})
        foreach(int free in new[]{0,1})
        {
            ReinitializeGameplayForValidation();_inventory.EquipA(0);_inventory.EquipB(0);
            _inventory.GiveTreasure(TreasureId.TuniNut,0);
            if(sword)_inventory.GiveTreasure(TreasureId.TradeItem,0x0b);
            _runtimeState.SetWramByte(0xcfd0,sword?(byte)1:(byte)0);
            _runtimeState.SetWramByte(0xcfd1,0);_runtimeState.SetWramByte(0xcfd2,1);
            _runtimeState.SetWramByte(0xcfd7,sword?(byte)0x13:(byte)0x12);
            LoadValidationRoom(5,0xe8);var patch=_roomEvents.Get<PatchEvent>();
            Action? shadow=null;
            void Step(int count=1)=>StepGameplayUpdates(count,Vector2.Zero,batched:batch,afterUpdate:()=>shadow?.Invoke());
            void PressA(){StepGameplayUpdates(1,Vector2.Zero,["attack"],["attack"],batch);Step();}
            void Until(Func<bool> condition,int limit,string context)
            {
                for(int i=0;i<limit&&!condition();i++)Step();
                FailIf(!condition(),$"Patch ROM {context}: state{patch.State},script{patch.ScriptIndex},text={_dialogue.CurrentMessage}.");
            }
            void Text(string text){Until(()=>_dialogue.IsOpen,400,text);FailIf(!_dialogue.CurrentMessage.Contains(text),$"Expected Patch text {text}.");}
            void Close()
            {
                for(int i=0;i<180&&_dialogue.IsOpen;i++){Step(30);PressA();}
                FailIf(_dialogue.IsOpen,"Patch ROM dialogue did not close through A input.");
            }
            void Talk(bool reposition=true)
            {
                var npc=_entities.Entities<NpcCharacter>().Single(n=>n.Record.Id==0x94&&n.Record.SubId==1&&n.Active);
                if(reposition)_player.WarpTo(npc.Position+new Vector2(0,48));
                _player.Face(Vector2I.Up);
                FailIf(_collision.Collides(_player.Position)||_entities.BlocksLink(_player.Position),"Patch approach must begin on actual open floor.");
                for(int i=0;i<80&&!npc.CanTalkTo(_player);i++)StepGameplayUpdates(1,Vector2.Up,["move_up"],i==0?["move_up"]:[],batch);
                Step();FailIf(!npc.CanTalkTo(_player),"Patch must be reachable through actual room collision.");PressA();
            }
            void StartGame(bool reposition=true)
            {
                Talk(reposition);Text("Welcome to");_dialogue.SubmitChoiceForValidation(0);Step(2);
                Text("Very well!");_dialogue.SubmitChoiceForValidation(0);Step(2);
                Text("Let the ceremony");Close();Until(()=>patch.State==2,30,"game start");
            }
            // The cart creates the shared switch-tile interaction on its
            // first physical visit, not as a pre-placed room controller.
            var initialCart = _entities.Entities<NpcCharacter>().Single(n => n.Record.Id == 0x94 && n.Record.SubId == 2);
            int cartAddress = 0xd040 + _entities.InteractionSlot(initialCart) * 256;
            int switchSlot = _entities.InteractionSlots.FindFree();
            FailIf(switchSlot < 2 || _entities.Entities<SwitchTileTogglerRoomEntity>().Any(),
                "Patch cart child was allocated before its state-zero visit.");
            var initialRom = new SomariaRom(_saveData, _random.CaptureState(), _currentRoom, 0,
                (int)_player.Position.X, (int)_player.Position.Y);
            foreach (var slot in _entities.InteractionSlots.OccupiedSlots())
                initialRom[0xd040 + slot.Index * 256] = 1;
            initialRom[cartAddress + 1] = 0x94; initialRom[cartAddress + 2] = 2;
            initialRom[cartAddress + 4] = 0;
            initialRom[0xffae] = 0x40; initialRom[0xffaf] = (byte)(cartAddress >> 8);
            byte[] initializeCart = [0x16, (byte)(cartAddress >> 8), 0xcd, 0x98, 0x7a, 0xc9];
            for (int i = 0; i < initializeCart.Length; i++) initialRom[0xc100 + i] = initializeCart[i];
            var initialNative = SomariaPrivate<FrontendRom>(initialRom, "_rom");
            initialNative.Call(0xc100, 0x0a);
            int childAddress = 0xd040 + switchSlot * 256;
            FailIf(initialRom[cartAddress + 4] != 1 || initialRom[childAddress] != 1 ||
                initialRom[childAddress + 1] != InteractionId.SwitchTileToggler,
                "Original cart must initialize and allocate $78 in the first free slot.");
            // The downstairs body independently initializes its own native
            // admission bit and graphics before running the minigame script.
            var initialPatch = _entities.Entities<NpcCharacter>().Single(n => n.Record.Id == 0x94 && n.Record.SubId == 1);
            int patchIndex = _entities.InteractionSlot(initialPatch), patchAt = 0xd040 + patchIndex * 256;
            initialRom[patchAt + 1] = 0x94; initialRom[patchAt + 2] = 1; initialRom[patchAt + 4] = 0;
            initialRom[patchAt + 0x0b] = (byte)initialPatch.Position.Y;
            initialRom[patchAt + 0x0d] = (byte)initialPatch.Position.X;
            initialRom[0xcfd2] = 1; initialRom[0xcfd3] = 0;
            initialRom[0xffae] = 0x40; initialRom[0xffaf] = (byte)(patchAt >> 8);
            byte[] initializePatch = [0x16, (byte)(patchAt >> 8), 0x1e, 0x44, 0xcd, 0x3c, 0x79, 0xc9];
            for (int i = 0; i < initializePatch.Length; i++) initialRom[0xc100 + i] = initializePatch[i];
            initialNative.Call(0xc100, 0x0a);
            FailIf(initialRom[patchAt] != 0x81 || initialRom[patchAt + 4] != 1,
                "Original Patch body must publish the always-update bit on its state-zero visit.");
            // The original cart's handler also loads its imported base graphics.
            // A cold clone must acquire these through the shared dispatcher.
            _entities.ObjectGraphics.ClearResidentHeaders();
            Step();
            var patchSlot = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["interaction"][patchIndex];
            foreach (var (field, offset) in new (string, int)[] { ("enabled",0), ("id",1), ("subid",2), ("state",4), ("visible_flags",0x1a) })
                FailIf(!patchSlot.fields.TryGetValue(field,out var value) || Convert.ToInt32(value) != initialRom[patchAt + offset],
                    $"Patch body source {field} differs from actual slot at initialization.");
            var toggle = _entities.Entities<SwitchTileTogglerRoomEntity>().Single();
            byte cartHeader = InteractionGraphicsHeaders.For(AgesGameContent.AssetRoot).Get(0x94, 2);
            byte patchHeader = InteractionGraphicsHeaders.For(AgesGameContent.AssetRoot).Get(0x94, 1);
            bool CloneResident(byte header) => Enumerable.Range(0, 8).Any(slot =>
                _runtimeState.ReadWramByte(0xcc08 + slot * 2) == header &&
                _runtimeState.ReadWramByte(0xcc09 + slot * 2) == 1);
            FailIf(!Enumerable.Range(0, 8).Any(slot => initialRom[0xcc08 + slot * 2] == cartHeader &&
                initialRom[0xcc09 + slot * 2] == 1) || !CloneResident(cartHeader) || !CloneResident(patchHeader),
                "Patch and cart must load their native graphics on the admitted interaction visits.");
            FailIf(_entities.InteractionSlots.RequireIndex(toggle) != switchSlot ||
                toggle.Record.SubId != initialRom[childAddress + 2] ||
                toggle.Record.Y != initialRom[childAddress + 0x0b] ||
                toggle.Record.X != initialRom[childAddress + 0x0d],
                "Patch dynamic switch slot or imported operands differ from the original.");
            Step();
            FailIf(toggle.NativeState != 1 || _entities.Entities<SwitchTileTogglerRoomEntity>().Count != 1,
                "Patch cart switch must initialize once through the shared interaction.");
            StartGame();
            var manager = _entities.EntityAdapters<PatchBeetleManagerRoomEntity>().Single();
            int managerIndex = _entities.InteractionSlots.RequireIndex(manager), managerAddress = 0xd040 + managerIndex*256;
            var managerRom = new SomariaRom(_saveData, _random.CaptureState(), _currentRoom, 0,
                (int)_player.Position.X, (int)_player.Position.Y);
            foreach (var occupied in _entities.InteractionSlots.OccupiedSlots())
                if (occupied.Index != managerIndex) managerRom[0xd040+occupied.Index*256] = 1;
            var managerCpu = SomariaPrivate<FrontendRom>(managerRom,"_rom");
            // actual objectCreateInteraction and parent-pointer writes in
            // patch_subid01 after the script ends, then actual manager state0.
            byte[] managerCreate = [0x16,(byte)(patchAt>>8),0x01,0x03,0x94,0xcd,0xc5,0x24,
                0x2e,0x56,0x3e,0x40,0x22,0x72,0xc9];
            for (int i=0;i<managerCreate.Length;i++) managerRom[0xc100+i]=managerCreate[i];
            managerCpu.Call(0xc100,0x0a);
            void CompareManager()
            {
                var physical = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["interaction"][managerIndex];
                foreach (var (field,offset) in new (string,int)[] { ("enabled",0), ("id",1), ("subid",2), ("state",4) })
                    FailIf(!physical.fields.TryGetValue(field,out var value) || Convert.ToInt32(value)!=managerRom[managerAddress+offset],
                        $"Patch manager actual {field} differs.");
                FailIf(!physical.fields.TryGetValue("related_obj1",out var parentPage) ||
                    Convert.ToInt32(parentPage) != managerRom.Word(managerAddress+0x16),
                    "Patch manager actual parent physical page differs.");
                if (manager.NativeState != 0)
                    FailIf(!physical.fields.TryGetValue("counter1",out var counter) || Convert.ToInt32(counter) != managerRom[managerAddress+6],
                        "Patch manager actual gameplay delay differs.");
            }
            if (manager.NativeState == 0) { CompareManager(); Step(); }
            byte[] managerVisit=[0x16,(byte)(managerAddress>>8),0xcd,0x4c,0x7b,0xc9];
            for(int i=0;i<managerVisit.Length;i++) managerRom[0xc100+i]=managerVisit[i];
            managerCpu.Call(0xc100,0x0a); CompareManager();
            // Execute the original four birth requests from patch_subid03@state1.
            // Occupied physical pages are explicit inputs to its allocator.
            var beetleRom = new SomariaRom(_saveData, _random.CaptureState(), _currentRoom, 0,
                (int)_player.Position.X, (int)_player.Position.Y);
            foreach (var occupied in _entities.InteractionSlots.OccupiedSlots())
                beetleRom[0xd040 + occupied.Index * 256] = 1;
            for (int page = 0; page < 16; page++)
                if (_entities.EnemySlots.IsReserved(page)) beetleRom[0xd080 + page * 256] = 1;
            var beetleCpu = SomariaPrivate<FrontendRom>(beetleRom, "_rom");
            foreach (byte packed in new byte[] { 0x44, 0x4a, 0x75, 0x78 })
            {
                byte[] beetleCaller = [0x0e, packed, 0xcd, 0x86, 0x7b, 0xc9]; // patch_subid03@spawnBeetle
                for (int i = 0; i < beetleCaller.Length; i++) beetleRom[0xc100 + i] = beetleCaller[i];
                beetleCpu.Call(0xc100, 0x0a);
            }
            Until(()=>_entities.Entities<HardhatBeetleCharacter>().Count==4,65,"initial beetles");
            var capturedBeetles = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["enemy"];
            foreach (var beetle in _entities.EntityAdapters<HardhatBeetleRoomEntity>())
            {
                int page = _entities.EnemySlots.IndexOf(beetle), at = 0xd080 + page * 256;
                FailIf(page < 0 || beetleRom[at] != 1 || beetleRom[at + 1] != 0x5f ||
                    !capturedBeetles[page].fields.TryGetValue("enabled", out var enabled) || Convert.ToInt32(enabled) != beetleRom[at],
                    "Patch beetle birth must publish its original physical enabled byte.");
            }
            _runtimeState.SetWramByte(AgesWramAddress.wDisabledObjects,4); // hold unrelated ENEMY AI; interactions keep their source category.
            _player.WarpTo(new(120,104));_player.SetScriptedPosition(_player.Position+new Vector2(0.25f,0.75f));
            FailIf(_collision.Collides(_player.Position),"Patch crash observer must occupy actual floor.");
            var broken=_entities.Entities<NpcCharacter>().Single(n=>n.Record.Id==0x94&&n.Record.SubId==(sword?5:4));
            var cart=_entities.Entities<NpcCharacter>().Single(n=>n.Record.Id==0x94&&n.Record.SubId==2);
            bool WillHit()
            {
                Vector2 next=patch.CartOwner!.CartPosition;
                next=OracleObjectMovement.Shared.ApplySpeed(ref next,patch.CartOwner!.CartSpeed,patch.CartOwner!.CartAngle);
                return Player.EnemyCollisionOverlaps(next,new Rect2(broken.Position-Vector2.One*6,Vector2.One*12));
            }
            Until(WillHit,1600,"actual cart collision boundary");
            FailIf(SomariaPrivate<int>(patch,"_brokenState")!=1||_runtimeState.ReadWramByte(0xcfd5)!=0||patch.Fading,
                "Broken item must still be active before actual cart collision.");
            var slots=_entities.InteractionSlots;
            while(14-slots.OccupiedSlots().Count()>free)_entities.Spawn<StationaryDebrisEffect>(new PuzzlePuffSpawn(new(24,104),SoundId.MusNone));
            var rom=new SomariaRom(_saveData,_random.CaptureState(),_currentRoom,0,(int)_player.Position.X,(int)_player.Position.Y);
            foreach(int slot in slots.OccupiedSlots().Select(slot => slot.Index)){int at=0xd040+slot*256;rom[at]=1;rom[at+1]=5;rom[at+2]=0x80;}
            int atBroken=0xd040+_entities.InteractionSlot(broken)*256;
            int atCart=0xd040+_entities.InteractionSlot(cart)*256;
            rom[atBroken]=1;rom[atBroken+1]=0x94;rom[atBroken+2]=sword?(byte)5:(byte)4;rom[atBroken+4]=1;
            rom[atBroken+11]=24;rom[atBroken+13]=120;rom[atBroken+0x26]=rom[atBroken+0x27]=6;
            rom.Word(atBroken+0x16,atCart);
            rom[atCart]=1;rom[atCart+1]=0x94;rom[atCart+2]=2;rom[atCart+0x26]=rom[atCart+0x27]=6;
            var cue=_sound.AttachPlayRequestAudit();var before=ValidationNodeLifetime.OrphanIds().ToHashSet();int rejected=0;
            try{Step();}catch(InvalidOperationException e)when(e.Message.Contains("native dynamic INTERACTION pool is full")){rejected++;}
            int orphaned=ValidationNodeLifetime.OrphanIds().Count(id=>!before.Contains(id));
            rom[atCart+11]=(byte)cart.Position.Y;rom[atCart+13]=(byte)cart.Position.X;
            rom[0xffae]=0x40;rom[0xffaf]=(byte)(atBroken>>8);
            byte[] caller=[0x16,(byte)(atBroken>>8),0xcd,0xf0,0x7b,0xc9];
            for(int i=0;i<caller.Length;i++)rom[0xc100+i]=caller[i];
            var native=SomariaPrivate<FrontendRom>(rom,"_rom");native.Call(0xc100,0x0a);
            int[] NativeExplosions()=>Enumerable.Range(2,14).Select(i=>0xd040+i*256).Where(a=>rom[a]!=0&&rom[a+1]==0x56).ToArray();
            FailIf(rejected!=0||orphaned!=0||_runtimeState.ReadWramByte(0xcfd5)!=1||rom[0xcfd5]!=1||
                SomariaPrivate<int>(patch,"_brokenState")!=(free==0?1:2)||rom[atBroken+4]!=(free==0?1:2)||
                _entities.Entities<InteractionExplosionEffect>().Count!=free||NativeExplosions().Length!=free,
                $"Patch hit sword={sword},batch={batch},free={free}: rejected{rejected},orphans{orphaned},state={SomariaPrivate<int>(patch,"_brokenState")}/{rom[atBroken+4]},failed={_runtimeState.ReadWramByte(0xcfd5)}/{rom[0xcfd5]}.");
            var brokenPhysical = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["interaction"][(atBroken-0xd040)/256];
            foreach (var (field,offset) in new (string,int)[] { ("enabled",0), ("id",1), ("subid",2), ("state",4) })
                FailIf(!brokenPhysical.fields.TryGetValue(field,out var value) || Convert.ToInt32(value) != rom[atBroken+offset],
                    $"Patch broken item native {field} differs.");
            FailIf(!brokenPhysical.fields.TryGetValue("related_obj1",out var relatedCart) || Convert.ToInt32(relatedCart) != rom.Word(atBroken+0x16),
                "Patch broken item actual cart slot differs.");
            FailIf(cue.Requests.Count(id=>id==SoundId.SndExplosion)!=free,"A later-slot explosion must cue on its creation update.");
            int nativeExpiry=-1,portExpiry=-1,relativeUpdate=0;
            if(free==1)
            {
                int explosion=NativeExplosions().Single();var effect=_entities.Entities<InteractionExplosionEffect>().Single();
                FailIf(rom[explosion+3]!=1||rom[explosion+11]!=24||rom[explosion+13]!=112||effect.Position!=new Vector2(112,24)||
                    effect.ZIndex!=ObjectDrawPriority.InFrontOfLinkZIndex,"Source admitted explosion must increment var03 and apply X-08.");
                FailIf(explosion<=atBroken,"Last-free source child must follow its producer in the ascending native walk.");
                void ChildPass()
                {
                    // supplied source parent/collision boundary; execute only
                    // the original later child, without uninitialized actor AI.
                    var held=Enumerable.Range(2,14).Select(i=>0xd040+i*256).Where(a=>a!=explosion)
                        .Select(a=>(Address:a,Enabled:rom[a])).ToArray();
                    foreach(var h in held)rom[h.Address]=0;
                    rom.AdvanceInteractions(_entities.FrameCounter);
                    foreach(var h in held)rom[h.Address]=h.Enabled;
                }
                ChildPass();
                FailIf(rom[explosion+4]!=1||effect.ElapsedUpdates!=1||rom.Sounds.Count(id=>id==SoundId.SndExplosion)!=1||
                    cue.Requests.Count(id=>id==SoundId.SndExplosion)!=1,
                    "The shared interaction walk must initialize/cue the later child on birth.");
                void CheckExplosion()
                {
                    if (rom[explosion] == 0) return;
                    int slot = (explosion - 0xd040) / 256;
                    var captured = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["interaction"][slot];
                    foreach(var (name,offset) in new (string,int)[] { ("enabled",0),("id",1),("subid",2),("var03",3),("state",4) })
                        FailIf(!captured.fields.TryGetValue(name,out var value) || Convert.ToInt32(value)!=rom[explosion+offset],
                            $"Patch explosion actual capture {name} differs.");
                    FailIf(Convert.ToInt32(captured.fields["x_fixed"]) != rom.Word(explosion+12) ||
                        Convert.ToInt32(captured.fields["y_fixed"]) != rom.Word(explosion+10),
                        "Patch explosion actual capture position differs.");
                    if (rom[explosion+4] == 1)
                        foreach (var (name,offset) in new (string,int)[] { ("visible_flags",0x1a),("anim_counter",0x20),("anim_parameter",0x21) })
                            FailIf(!captured.fields.TryGetValue(name,out var value) || Convert.ToInt32(value)!=rom[explosion+offset],
                                $"Patch explosion actual capture initialized {name} differs.");
                }
                CheckExplosion();
                shadow=()=>
                {
                    relativeUpdate++;ChildPass();
                    CheckExplosion();
                    if(nativeExpiry<0&&rom[explosion]==0)nativeExpiry=relativeUpdate;
                    if(portExpiry<0&&_entities.Entities<InteractionExplosionEffect>().Count==0)portExpiry=relativeUpdate;
                };
            }
            GD.Print($"ROM_PATCH_PHASE patch_hit sword={sword} batch={batch} free={free} rejected={rejected} orphaned={orphaned} broken_state={SomariaPrivate<int>(patch,"_brokenState")}/{rom[atBroken+4]} failed_flag=1/1 explosions={free}/{free}");
            Step();
            FailIf(cue.Requests.Count(id=>id==SoundId.SndExplosion)!=free,"An admitted effect must cue exactly once, including its next update.");
            FailIf(!patch.Fading||patch.State!=5||SomariaPrivate<int>(patch,"_brokenState")!=2,"Normal next update must begin US failure fade.");
            rom[0xc4ab]=1;native.Call(0xc100,0x0a);
            FailIf(rom[atBroken+4]!=2,"Original broken item must enter state2 when the palette fade starts.");
            Until(()=>patch.State==6&&!patch.Fading,130,"failure fade completion");
            FailIf(sword?_inventory.TradeItem!=0x0b:_inventory.TuniNutState!=0,"Actual failure flow must return the broken inventory state.");
            Until(()=>_dialogue.IsOpen,400,"failure script text");Close();Until(()=>!_player.CutsceneControlled,140,"failure control release");
            Step(40);
            FailIf(_entities.Entities<InteractionExplosionEffect>().Count!=0,"Failure explosion/fillers must expire without a late rejected retry.");
            if(free==1)
            {
                // interactionAnimation5a902: 4+4+3+7+8+8=34 animation
                // advances, then delete on the following source dispatch.
                FailIf(nativeExpiry!=35||portExpiry!=35,$"Patch effect must delete on source update35 after birth: {nativeExpiry}/{portExpiry}.");
                GD.Print($"ROM_PATCH_PHASE patch_phase sword={sword} batch={batch} source_birth_initialized=1 port_birth_initialized=1 birth_cues=1/1 next_cue=1 expiry={nativeExpiry}/{portExpiry}");
            }
            GD.Print($"ROM_PATCH_PHASE patch_completion sword={sword} batch={batch} free={free} restored_inventory=1 control_released=1 late_explosions=0");
            shadow=null;StartGame(reposition:false);
            Until(()=>_entities.Entities<HardhatBeetleCharacter>().Count==4,65,"repeated initial beetles");
            _runtimeState.SetWramByte(AgesWramAddress.wDisabledObjects,4);
            _player.WarpTo(new(120,104));
            broken=_entities.Entities<NpcCharacter>().Single(n=>n.Record.Id==0x94&&n.Record.SubId==(sword?5:4)&&n.Active);
            Until(WillHit,1600,"repeated actual cart collision");cue.Clear();Step();
            var repeatedEffect = _entities.Entities<InteractionExplosionEffect>().Single();
            int repeatedSetup = _entities.InteractionSlot(repeatedEffect) > _entities.InteractionSlot(broken) ? 1 : 0;
            FailIf(_runtimeState.ReadWramByte(0xcfd5)!=1||_entities.Entities<InteractionExplosionEffect>().Count!=1||
                repeatedEffect.ElapsedUpdates!=repeatedSetup||cue.Requests.Count(id=>id==SoundId.SndExplosion)!=repeatedSetup,
                "Repeated game after full failure cleanup must create a fresh explosion at its real cart hit.");
            Step();
            FailIf(repeatedEffect.ElapsedUpdates!=repeatedSetup+1 || cue.Requests.Count(id=>id==SoundId.SndExplosion)!=1,
                "A reused earlier interaction slot must wait until the next pass, then cue exactly once.");
            GD.Print($"ROM_PATCH_PHASE patch_repeat sword={sword} batch={batch} free={free} reachable_talk=1 repeated_cart_hit=1 fresh_explosion=1");
            _dialogue.Close();patch.Cancel();_entities.Clear();
            FailIf(slots.OccupiedSlots().Count()!=0,"Patch cancellation must release actor/effect slots.");
        }
        // The birth path must reject a full INTERACTION pool before it even
        // attempts ENEMY allocation. If only ENEMY is full, the puff survives.
        foreach (int freeInteractions in new[] { 0, 1, 4 })
        foreach (int freeEnemies in new[] { 0, 1, 4 })
        {
            ReinitializeGameplayForValidation();
            _runtimeState.SetWramByte(0xcfd2, 1);
            LoadValidationRoom(5, 0xe8);
            var patch = _roomEvents.Get<PatchEvent>();
            F1Set(patch, "_managerState", 2);
            F1Set(patch, "_managerCounter", 1);
            while (14 - _entities.InteractionSlots.OccupiedSlots().Count() > freeInteractions)
            {
                var filler = new StationaryDebrisEffect();
                filler.Initialize(_currentRoom.AssetRoot, new(24, 24), SoundId.MusNone);
                _entities.AddEntity(new InteractionSlotValidationEntity(filler, _ => { }));
            }
            for (int page = 0; page < 16 - freeEnemies; page++)
                FailIf(!_entities.EnemySlots.Reserve(page), "Patch fixture expected an initially empty enemy pool.");
            var rom = new SomariaRom(_saveData, _random.CaptureState(), _currentRoom, 0,
                (int)_player.Position.X, (int)_player.Position.Y);
            foreach (var occupied in _entities.InteractionSlots.OccupiedSlots())
                rom[0xd040 + occupied.Index * 256] = 1;
            for (int page = 0; page < 16 - freeEnemies; page++) rom[0xd080 + page * 256] = 1;
            var cpu = SomariaPrivate<FrontendRom>(rom, "_rom");
            foreach (byte packed in new byte[] { 0x44, 0x4a, 0x75, 0x78 })
            {
                byte[] caller = [0x0e, packed, 0xcd, 0x86, 0x7b, 0xc9];
                for (int i = 0; i < caller.Length; i++) rom[0xc100 + i] = caller[i];
                cpu.Call(0xc100, 0x0a);
            }
            patch.UpdateManager();
            int nativeBeetles = Enumerable.Range(0, 16).Count(page => rom[0xd080 + page * 256] != 0 && rom[0xd081 + page * 256] == 0x5f);
            int nativeInteractions = Enumerable.Range(2, 14).Count(page => rom[0xd040 + page * 256] != 0);
            FailIf(nativeBeetles != Math.Min(freeInteractions, freeEnemies) ||
                _entities.Entities<HardhatBeetleCharacter>().Count != nativeBeetles ||
                _entities.InteractionSlots.OccupiedSlots().Count() != nativeInteractions,
                $"Patch source allocation must honor both physical pools: free interactions {freeInteractions}, free enemies {freeEnemies}.");
            patch.Cancel();
            _entities.Clear();
        }
        // A newly allocated fall effect may reuse either side of the
        // manager's physical page. Independently execute the original
        // interaction walk in both orders, not a phase-less notification.
        foreach (int fallIndex in new[] { 3, 7 })
        {
            ReinitializeGameplayForValidation();
            _runtimeState.SetWramByte(0xcfd2, 1);
            LoadValidationRoom(5, 0xe8);
            var patch = _roomEvents.Get<PatchEvent>();
            _entities.Clear();
            F1Set(patch, "_patch", null!); // this isolated manager boundary cannot signal completion.
            _dialogue.Close();
            _runtimeState.SetField("wDisabledObjects", 0);
            _runtimeState.SetField("wScrollMode", 0);
            _runtimeState.SetWramByte(0xcfd5, 0);
            F1Set(patch, "_managerState", 3);
            F1Set(patch, "_managerCounter", 4);
            var manager = new PatchBeetleManagerRoomEntity(patch);
            const int managerIndex = 5, managerAt = 0xd040 + managerIndex * 256;
            _entities.InteractionSlots.Bind(manager, managerIndex);
            _entities.AddEntity(manager);
            var fall = _entities.Spawn<FallingDownHoleEffect>(new FallingDownHoleSpawn(new(72, 72),
                ObjectKind: ObjectFellInHoleKind.HarmlessHardhatBeetle));
            var fallOwner = _entities.EntityAdapters<FallingDownHoleRoomEntity>().Single();
            _entities.InteractionSlots.Release(fallOwner);
            _entities.InteractionSlots.Bind(fallOwner, fallIndex);
            int fallAt = 0xd040 + fallIndex * 256;
            var rom = new SomariaRom(_saveData, _random.CaptureState(), _currentRoom, 0,
                (int)_player.Position.X, (int)_player.Position.Y);
            rom[0xcc2d] = 5; rom[0xcc30] = 0xe8; rom[0xcc8a] = 0;
            rom[0xcfd5] = 0;
            for (int at = 0xcfd8; at < 0xcfe0; at++)
            { _runtimeState.SetWramByte(at, 0xff); rom[at] = 0xff; }
            rom[managerAt] = 1; rom[managerAt+1] = 0x94; rom[managerAt+2] = 3;
            rom[managerAt+4] = 2; rom[managerAt+6] = 4;
            rom[fallAt] = 1; rom[fallAt+1] = 0x0f; rom[fallAt+2] = 0;
            rom[fallAt+6] = 0x80; rom[fallAt+7] = 0x5f;
            rom[fallAt+0x0b] = 72; rom[fallAt+0x0d] = 72;
            for (int visit = 1; visit <= 2; visit++)
            {
                using (var pass = _entities.RunObjectPass(FixedUpdateClock.UpdateDelta, _player, interactionsOnly: true))
                    while (pass.MoveNext()) { }
                rom.AdvanceInteractions(_entities.FrameCounter);
                FailIf(!fall.Initialized || manager.NativeCounter != rom[managerAt+6] ||
                    manager.NativeCounter != (visit == 1 && fallIndex > managerIndex ? 4 : 3) ||
                    Enumerable.Range(0xcfd8, 8).Any(at => _runtimeState.ReadWramByte(at) != rom[at]),
                    $"Patch hole page {fallIndex}, manager page {managerIndex}, visit {visit}: " +
                    $"counter {manager.NativeCounter}/{rom[managerAt+6]}, buffer must follow actual physical order.");
            }
            patch.Cancel(); _entities.Clear();
        }
        CompareFixedPatchItemRom();
        ReinitializeGameplayForValidation();
    }

    private void CompareFixedPatchItemRom()
    {
        foreach (bool sword in new[] { false, true })
        {
            ReinitializeGameplayForValidation();
            _runtimeState.SetWramByte(0xcfd2, 1);
            LoadValidationRoom(5, 0xe8);
            StepGameplayUpdates(2, Vector2.Zero);
            var patch = _roomEvents.Get<PatchEvent>();
            var parent = _entities.EntityAdapters<PatchRoomEntity>().Single(actor => actor.Npc.Record.SubId == 1);
            int parentIndex = _entities.InteractionSlots.RequireIndex(parent), parentAt = 0xd040 + parentIndex * 256;
            int childIndex = _entities.InteractionSlots.FindFree(), childAt = 0xd040 + childIndex * 256;
            FailIf(childIndex < 2, "Fixed Patch item fixture requires a free original interaction page.");
            var native = new SomariaRom(_saveData, _random.CaptureState(), _currentRoom, 0,
                (int)_player.Position.X, (int)_player.Position.Y);
            native.InitializeLinkGameplay();
            foreach (var occupied in _entities.InteractionSlots.OccupiedSlots())
                native[0xd040 + occupied.Index * 256] = 1;
            native[parentAt + 1] = 0x94; native[parentAt + 2] = 1;
            native[parentAt + 4] = 2; native[parentAt + 0x39] = 1;
            native[0xcfd0] = (byte)(sword ? 1 : 0); native[0xcfd1] = 1;
            native[0xd024] = 0x80; native[0xcc02] = native[0xcbca] = native[0xcdd5] = native[0xcc95] = native[0xcc5c] = 0;
            _runtimeState.SetWramByte(0xcfd0, (byte)(sword ? 1 : 0));
            _runtimeState.SetWramByte(0xcfd1, 1);
            F1Set(patch, "<State>k__BackingField", 2);
            F1Set(patch, "_wonSignal", 1);
            var cpu = SomariaPrivate<FrontendRom>(native, "_rom");
            byte[] call = [0x16, (byte)(parentAt >> 8), 0x1e, 0x44, 0xcd, 0xc0, 0x79, 0xc9];
            for (int i = 0; i < call.Length; i++) native[0xc100 + i] = call[i];
            cpu.Call(0xc100, 0x0a);
            patch.UpdateActorSlot(1);
            var item = _entities.EntityAdapters<PatchRoomEntity>().Single(actor => actor.Npc.Record.SubId == (sword ? 7 : 6));
            FailIf(_entities.InteractionSlots.RequireIndex(item) != childIndex || native[childAt] != 1,
                "The original successful Patch branch must allocate the repaired item at the first free page.");
            void Compare()
            {
                var physical = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["interaction"][childIndex];
                foreach (var (field, offset) in new (string, int)[] { ("enabled",0), ("id",1), ("subid",2), ("state",4) })
                    FailIf(!physical.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != native[childAt + offset],
                        $"Repaired Patch item {field} differs.");
                FailIf(!physical.fields.TryGetValue("related_obj1", out var parentValue) ||
                    Convert.ToInt32(parentValue) != native.Word(childAt + 0x16),
                    "Repaired Patch item actual parent page differs.");
                if (native[childAt + 4] == 1)
                    FailIf(!physical.fields.TryGetValue("counter1", out var counter) || Convert.ToInt32(counter) != native[childAt + 6],
                        "Repaired Patch item actual lifetime differs.");
            }
            Compare();
            call = [0x16, (byte)(childAt >> 8), 0x1e, 0x44, 0xcd, 0x40, 0x7c, 0xc9];
            for (int i = 0; i < call.Length; i++) native[0xc100 + i] = call[i];
            for (int visit = 0; visit < 64; visit++)
            {
                int won = visit >= 3 ? 1 : 0;
                native[0xcfd3] = (byte)won; _runtimeState.SetWramByte(0xcfd3, (byte)won);
                cpu.Call(0xc100, 0x0a);
                patch.UpdateActorSlot(sword ? 7 : 6);
                if (native[childAt] == 0)
                {
                    FailIf(item.Npc.Active, "Repaired Patch item did not retire on the original lifetime boundary.");
                    break;
                }
                Compare();
            }
            FailIf(native[childAt] != 0, "Original repaired Patch item must retire after the 60-visit countdown.");
            patch.Cancel();
        }
    }
}
