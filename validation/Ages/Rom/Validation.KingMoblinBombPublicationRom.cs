
namespace Oracles;

public sealed partial class ValidationRoot
{
    private void CheckKingMoblinBombLinkLatchRom()
    {
        ReinitializeGameplayForValidation();LoadValidationRoom(2,0xaf);
        var parent=new KingMoblinBoss();
        parent.Initialize(_entities.Entities<KingMoblinBoss>().Single().World,new(80,32));
        _entities.Clear();
        // The source PART data contains signed damage units; Link's
        // actual linkApplyDamage subtracts one quarter per two units.
        var sourceRom = ValidationRom.LoadCleanUs().Span;
        foreach (int id in new[] { PartId.KingMoblinBomb, PartId.Bomb })
        {
            int raw = unchecked((sbyte)sourceRom[0xfe0cd + id*8 + 3]); // bank3f.partData
            FailIf(parent.Data.Actor(id).DamageQuarters != -raw/2,
                $"PART ${id:x2}: imported quarter-heart damage must equal the original signed damage byte {raw} divided by two.");
        }
        _inventory.SetScriptedEquippedItems(0,0);
        // The body-publication fixture independently proves this clear
        // keep-floor tile. Release the room's scripted intro locks before
        // testing the independent PART contact handler.
        _player.WarpTo(new(80,104));
        _player.EndCutsceneControl();
        _entities.EnableLinkCollisionsAndMenu();
        _entities.ReleaseNativeMinibossIntro();
        _runtimeState.SetField("wDisableLinkCollisionsAndMenu",0);
        _player.ClearInteractionKnockback(clearInvincibility:true);
        FailIf(_collision.Collides(_player.Position),"The large-bomb contact probe must occupy the verified clear keep floor.");
        FailIf(!_player.NativeObjectVulnerable,
            $"The large-bomb contact probe must admit vulnerable Link: collision {_player.PatchCollisionsEnabled}, cutscene {_player.CutsceneControlled}, pending {_player.NativeContactSignal}, menu {_runtimeState.ReadField("wMenuDisabled")}, room restriction {_entities.PlayerContactDisabled}.");
        var actor=new KingMoblinBomb(); actor.Initialize(parent,null);
        // State0 copies its parent's high position and then adds eight to Y.
        // Place the physical PART two pixels beside Link on that actual floor.
        actor.Position=new(82,96);
        var adapter=new KingMoblinBombRoomEntity(actor); F1Parts.Bind(adapter,0); _entities.AddEntity(adapter);
        var native=new SomariaRom(_saveData,_random.CaptureState(),_currentRoom,0,80,104);
        native.InitializeLinkGameplay();native[0xcd00]=0;native[0xcc08]=0xab;
        native[0xffb2]=80;native[0xffb3]=104;native[0xd0a9]=6;
        const int at=0xd0c0;
        native[at]=1;native[at+1]=0x3f;native[at+11]=96;native[at+13]=82;
        native.Word(at+0x16,0xd080);
        int frame=0;
        void Step()
        {
            actor.UpdateFrame(new(_player,frame,false));
            native.AdvanceParts(frame++);
            var captured=TasObjectSlots.Capture(_gameplaySession!,_player,true).Slots["part"][0];
            FailIf(actor.State!=native[at+4] || actor.Position!=new Vector2(native.Word(at+12),native.Word(at+10))/256,
                "The source-owned large bomb contact probe must match physical position and state.");
            if (actor.State==5)
                FailIf(!captured.fields.TryGetValue("var30",out var latch) || Convert.ToInt32(latch)!=native[at+0x30],
                    "The actual large bomb damage latch must equal the original source write.");
        }
        try
        {
            Step();
            // The real state0 installed the native health-dependent flash
            // limit. Stage only the final fuse flash to reach the explosion.
            F1Set(actor,"<Fuse>k__BackingField",0); F1Set(actor,"<Flashes>k__BackingField",actor.FlashLimit-1);
            native[at+6]=0; native[at+7]=(byte)(native[at+0x31]-1);
            for (int wait=0; wait<24 && native[at+0x30]==0;wait++) Step();
            FailIf(!actor.DamagedLink || native[at+0x30]!=1 || !_player.NativeContactSignal || native[0xd02a]!=1 ||
                _player.PendingContactDamageRaw!=unchecked((sbyte)native[0xd025]),
                $"The actual PART explosion must publish the first contact and its original Link damage byte: latch {actor.DamagedLink}/{native[at+0x30]}, pending {_player.NativeContactSignal}/{native[0xd02a]}, raw {_player.PendingContactDamageRaw}/{unchecked((sbyte)native[0xd025])}, stage {actor.State}.");
            // Declare a fresh vulnerable Link while the same active
            // explosion still overlaps. The source latch must prevent a
            // second contact independently of the invincibility gate.
            _player.ClearInteractionKnockback(clearInvincibility:true);
            F1Set(_player,"_nativeContactSignal",false); F1Set(_player,"_pendingContactDamageRaw",0);
            native[0xd02a]=0; native[0xd02b]=0; native[0xd02d]=0; native[0xd025]=0;
            FailIf(!_player.NativeObjectVulnerable,"The repeated overlap needs a newly vulnerable Link.");
            Step();
            FailIf(!actor.DamagedLink || native[at+0x30]!=1 || _player.NativeContactSignal || native[0xd02a]!=0,
                "The original per-explosion contact latch must prevent a second hit.");
        }
        finally{_entities.Clear();parent.Free();}
    }

    [Godot.IgnoreMember]
    private void ValidateKingMoblinBombPublicationRom()
    {
        CheckKingMoblinBombLinkLatchRom();
        int settled=0,explodedInFlight=0;
        foreach(int form in new[]{0,1,2})
        foreach(int angle in form==0?Enumerable.Range(12,8):form==1?new[]{0,8,16,24}:new[]{0x0a,0x16})
        foreach(bool shortFuse in form==0?new[]{false,true}:new[]{false})
        foreach(bool fractional in new[]{false,true})
        foreach(bool batched in new[]{false,true})
        {
            ReinitializeGameplayForValidation();LoadValidationRoom(2,0xaf);
            var template=_entities.Entities<KingMoblinBoss>().Single();var parent=new KingMoblinBoss();
            parent.Initialize(template.World,new(80,32));_entities.Clear();
            _inventory.SetScriptedEquippedItems(0,0);_player.WarpTo(new(16,120));_player.BeginCutsceneControl();
            _entities.DisableLinkCollisionsAndMenu();_runtimeState.SetWramByte(AgesWramAddress.wWarpsDisabled,1);
            _runtimeState.SetWramByte(AgesWramAddress.wScrollMode,0);
            KingMoblinMinion? minion=null;
            if(form!=0)
            {
                minion=new KingMoblinMinion();minion.Initialize(parent,0);minion.Position=new(24,8);
                // the preceding held-bomb visit can observe this fractional
                // minion height on its jump, before the apex releases the bomb.
                F1Set(minion,"_z",form==1?-0x9a0:0);
            }
            var actor=new KingMoblinBomb();actor.Initialize(parent,minion);
            if(fractional)
            {
                actor.Position+=new Vector2(.25f,.5f);
                var motion=new CarriedObjectMotion(actor.Position){ZFixed=0x80};F1Set(actor,"_motion",motion);
            }
            var adapter=new KingMoblinBombRoomEntity(actor);F1Parts.Bind(adapter,0);_entities.AddEntity(adapter);
            var seed=_random.CaptureState();var native=new SomariaRom(_saveData,seed,_currentRoom,0,16,120);
            native.InitializeLinkGameplay();native[0xcd00]=0;native[0xd024]=0;native[0xcc08]=(byte)(form==0?0xab:0x78);
            // declared healthy stationary parent fields isolate the PART's
            // complete motion handler. Minion/King AI dispatch is separate.
            native[0xd0a9]=6;native[0xd18b]=8;native[0xd18d]=24;native.Word(0xd18e,form==1?-0x9a0:0);
            const int at=0xd0c0;native[at]=1;native[at+1]=(byte)(form==0?0x3f:0x47);
            native.Word(at+10,(int)(actor.Position.Y*256));native.Word(at+12,(int)(actor.Position.X*256));native.Word(at+14,fractional?0x80:0);
            native.Word(at+0x16,form==0?0xd080:0xd180);
            var observedCapture = new MovementScratchCapture(_runtimeState);int updates=0,moves=0;var sounds=_sound.AttachPlayRequestAudit();
            _entities.AddEntity(new PartMovementScratchProbe(observedCapture.Capture));
            void Seed(){for(int i=0;i<4;i++){byte value=(byte)(0xa5+i);_runtimeState.SetWramByte(0xcec0+i,value);native[0xcec0+i]=value;}}
            void Step(int count)=>StepGameplayUpdates(count,Vector2.Zero,batched:batched,afterUpdate:()=>
            {
                int oldState=native[at+4];bool alive=native[at]!=0;int oldX=native.Word(at+12),oldY=native.Word(at+10);
                native.AdvanceParts(_entities.FrameCounter);updates++;
                if(alive&&native[at]!=0&&(oldState==(form==0?3:2))&&(oldX!=native.Word(at+12)||oldY!=native.Word(at+10)))moves++;
                FailIf(actor.IsDead!=(native[at]==0)||!actor.IsDead&&(
                    actor.State!=native[at+4]||actor.Position!=new Vector2(native.Word(at+12)/256f,native.Word(at+10)/256f)||
                    (actor.ZFixed&65535)!=native.Word(at+14)||
                    (SomariaPrivate<CarriedObjectMotion>(actor,"_motion").SpeedZ&65535)!=native.Word(at+0x14)||
                    actor.AnimationParameter!=native[at+0x21]||SomariaPrivate<int>(actor.Animation,"_frameCounter")!=native[at+0x20]||
                    form==0&&(actor.Fuse!=native[at+6]||actor.Flashes!=native[at+7]))||
                    observedCapture.Samples!=1||Enumerable.Range(0,4).Any(i=>observedCapture.Bytes[i]!=native[0xcec0+i]),
                    $"King bomb${(form==0?0x3f:0x47):x2}/form{form}/angle${angle:x2}/fast{shortFuse}/fraction{fractional}/update{updates}: state{actor.State}/{native[at+4]}, XY{actor.Position}/{native.Word(at+12)/256f},{native.Word(at+10)/256f}, Z{actor.ZFixed}/{unchecked((short)native.Word(at+14))}, fuse{actor.Fuse}/{native[at+6]}, scratch[{string.Join(',',observedCapture.Bytes)}]/[{string.Join(',',Enumerable.Range(0,4).Select(i=>native[0xcec0+i]))}].");
                if (!actor.IsDead)
                {
                    var captured = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["part"][0];
                    FailIf(captured.occupied != true || captured.address != at ||
                        captured.owner != nameof(KingMoblinBombRoomEntity),
                        $"King bomb/form{form}/update{updates}: capture must identify the actual physical PART slot.");
                    foreach (var (field, offset) in new (string, int)[]
                    {
                        ("id", 1), ("subid", 2), ("state", 4), ("angle", 9),
                        ("speed", 0x10), ("visible_flags", 0x1a), ("oam_flags", 0x1c), ("anim_counter", 0x20),
                        ("anim_parameter", 0x21)
                    })
                        FailIf(!captured.fields.TryGetValue(field, out object? actual) ||
                            Convert.ToInt32(actual) != native[at + offset],
                            $"King bomb/form{form}/update{updates}: physical {field} differs, {actual}/{native[at + offset]}.");
                    FailIf(!captured.fields.TryGetValue("animation_pointer",out var cursor) ||
                        Convert.ToInt32(cursor)!=native.Word(at+0x22),
                        $"King bomb/form{form}/update{updates}: actual animation cursor must match the source frame continuation.");
                    FailIf(!captured.fields.TryGetValue("enabled", out var enabled) ||
                        Convert.ToInt32(enabled) != native[at],
                        $"King bomb/form{form}/update{updates}: actual PART allocation byte differs.");
                    void CheckField(string field, int expected)
                    {
                        FailIf(!captured.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != expected,
                            $"King bomb/form{form}/update{updates}: actual {field} differs, {value}/{expected}.");
                    }
                    if (form == 0 && actor.State is >= 1 and <= 4)
                        CheckField("var31", native[at + 0x31]);
                    if ((form == 0 && actor.State == 3) || (form != 0 && actor.State is 1 or 2))
                        CheckField("speed_z", unchecked((short)native.Word(at + 0x14)));
                    if (form == 0 && actor.State == 5)
                        CheckField("var30", native[at + 0x30]);
                    if (form != 0 && actor.State != 0)
                    {
                        CheckField("collision_type", native[at + 0x24]);
                        CheckField("collision_mode", native[at + 0x25]);
                    }
                    if ((form == 0 && actor.State == 5) || (form != 0 && actor.State == 3))
                        CheckField("damage", native[at + 0x28]);
                    if ((form == 0 && actor.State == 5 && actor.Radius != 0) || (form != 0 && actor.State == 3))
                    {
                        CheckField("collision_radius_y", native[at + 0x26]);
                        CheckField("collision_radius_x", native[at + 0x27]);
                    }
                    if (form == 0)
                        FailIf(Convert.ToInt32(captured.fields["counter1"]) != native[at+6] ||
                            Convert.ToInt32(captured.fields["counter2"]) != native[at+7],
                            $"King bomb/form{form}/update{updates}: fuse and flash registers differ.");
                    FailIf(Convert.ToInt32(captured.fields["x_fixed"]) != native.Word(at+12) ||
                        Convert.ToInt32(captured.fields["y_fixed"]) != native.Word(at+10) ||
                        Convert.ToInt32(captured.fields["z_fixed"]) != unchecked((short)native.Word(at+14)) ||
                        captured.fields["visible"] is not bool visible || visible != ((native[at+0x1a] & 0x80) != 0),
                        $"King bomb/form{form}/update{updates}: physical full XYZ or visible differs.");
                }
                FailIf(RandomDiffers(seed, native[0xff94], native[0xff95], native.RandomCalls)||!sounds.Requests.SequenceEqual(native.Sounds),
                    $"King bomb/form{form}/update{updates}: original initialization RNG or fuse/bounce/explosion cues differ [{string.Join(',',sounds.Requests)}]/[{string.Join(',',native.Sounds)}].");
                observedCapture.Samples=0;Seed();
            });
            try
            {
                Seed();Step(1);
                actor.Throw(angle,form==0?-0x180:form==2?-0x100:null,form==2?0x37:null,terrainEffects:form!=2);
                native[at+4]=(byte)(form==0?3:2);native[at+9]=(byte)angle;
                if(form!=1)native.Word(at+0x14,form==0?-0x180:-0x100);
                if(form==2){native[at+16]=0x37;native[at+0x1a]=0x81;}
                if(shortFuse)
                {
                    F1Set(actor,"<Fuse>k__BackingField",0);F1Set(actor,"<Flashes>k__BackingField",11);
                    native[at+6]=0;native[at+7]=11;
                }
                Step(1);
                _dialogue.ShowMessage("King bomb hold.",104);native[0xcba0]=1;Step(3);_dialogue.Close();native[0xcba0]=0;
                _runtimeState.SetWramByte(0xcc8a,8);native[0xcc8a]=8;Step(3);_runtimeState.SetWramByte(0xcc8a,0);native[0xcc8a]=0;
                _runtimeState.SetWramByte(0xcd00,8);native[0xcd00]=8;Step(3);_runtimeState.SetWramByte(0xcd00,0);native[0xcd00]=0;
                while(native[at]!=0&&updates<800)
                {
                    int oldState=native[at+4];Step(1);
                    if(form==0&&oldState==3&&native[at+4]==4)settled++;
                    if(form==0&&oldState==3&&native[at+4]==5)explodedInFlight++;
                }
                FailIf(!actor.IsDead||!shortFuse&&moves<8,"Both bomb handlers must complete their source motion, fuse/explosion and deletion paths.");
                Step(2);_entities.Clear();StepGameplayUpdates(2,Vector2.Zero);_entities.EnableLinkCollisionsAndMenu();_player.EndCutsceneControl();
            }
            finally{minion?.Free();parent.Free();}
        }
        FailIf(settled==0||explodedInFlight==0,"Large bombs must cover final no-motion landing and fuse expiry before motion.");
    }
}
