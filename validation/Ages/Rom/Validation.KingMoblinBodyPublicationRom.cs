
namespace Oracles;

public sealed partial class ValidationRoot
{
    private void CheckKingMoblinIntroMasksRom()
    {
        ReinitializeGameplayForValidation(); LoadValidationRoom(2, 0xaf);
        var owner = _entities.EntityAdapters<KingMoblinRoomEntity>().Single();
        F1Retain(owner);
        var boss = (KingMoblinBoss)owner.Node;
        F1Set(boss, "<State>k__BackingField", 8);
        _player.WarpTo(new(80, 88));
        _player.InitializeNativeLinkCollisionProperties();
        _player.ClearInteractionKnockback(clearInvincibility: true);
        _entities.EnableLinkCollisionsAndMenu();
        foreach (var field in new[] { "wDisabledObjects", "wMenuDisabled", "wDisableLinkCollisionsAndMenu" })
            _runtimeState.SetField(field, 0);
        FailIf(!_player.BombFairyVulnerable, "King Moblin opening fixture must admit the actual vulnerable grounded Link.");
        var native = F1Native(0x7f, 0, 8, boss.Position);
        native[0xd024] = 0x80;
        native[0xd0a4] = 0xff;
        native[0xd0a9] = (byte)boss.Health;
        native[0xd00d] = 80; native[0xd00f] = 0;
        int menu = _runtimeState.FieldAddress("wMenuDisabled"), objects = _runtimeState.FieldAddress("wDisabledObjects");
        native[menu] = native[objects] = 0;
        native[_runtimeState.FieldAddress("wDisableLinkCollisionsAndMenu")] = 0;
        owner.UpdateFrame(new(_player,_entities.FrameCounter,false), []);
        F1Enemy(native);
        FailIf(native[0xd084] != 9 || boss.State != 9 || native[menu] != 1 || native[objects] != 1 ||
            _runtimeState.ReadWramByte(menu) != native[menu] || _runtimeState.ReadWramByte(objects) != native[objects],
            "King Moblin's actual vulnerable state8 handler must select state9 and publish both physical gates.");
    }

    [Godot.IgnoreMember]
    private void ValidateAgesKingMoblinDeathMasksRom()
    {
        CheckKingMoblinIntroMasksRom();
        ReinitializeGameplayForValidation(); LoadValidationRoom(2, 0xaf);
        var owner = _entities.EntityAdapters<KingMoblinRoomEntity>().Single();
        F1Retain(owner);
        var boss = (KingMoblinBoss)owner.Node;
        F1Set(boss, "<State>k__BackingField", 11);
        boss.Visible = true;
        boss.ZIndex = ObjectDrawPriority.FixedLowPriorityZIndex;
        boss.Health = 1;
        var beforeHit = boss.Position;
        int previousSpeed = boss.Speed;
        boss.HitByBlast(boss.CollisionBounds);
        FailIf(boss.Health != 0 || !boss.NativeHitPending,
            "The actual lethal bomb must leave a pending source reaction.");
        _entities.EnableLinkCollisionsAndMenu();
        _runtimeState.SetField("wMenuDisabled", 0);
        _runtimeState.SetField("wDisabledObjects", 0);
        _runtimeState.SetField("wDisableLinkCollisionsAndMenu", 0);
        var native = F1Native(0x7f, 0, 11, boss.Position);
        native[0xd0a9] = 0; native[0xd024] = 0x80; native[0xd0a4] = 0xff; // initialized King Moblin's actual source collision admission.
        // The native PART $3f collision fixture independently proves
        // this post-hit handoff. Exercise the actual ENEMY dispatch now.
        native[0xd0aa] = 0x98; native[0xd0ab] = 30; native[0xd090] = (byte)previousSpeed;
        owner.UpdateFrame(new(_player,_entities.FrameCounter,false), []);
        F1Enemy(native);
        FailIf(native[0xd090] == previousSpeed || boss.Speed != previousSpeed ||
            boss.Position != beforeHit || native.Word(0xd08c) != (int)(beforeHit.X * 256) ||
            native.Word(0xd08a) != (int)(beforeHit.Y * 256),
            "The source lethal @speeds[255] read must not drive movement.");
        var pending = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["enemy"][0];
        FailIf(pending.fields.ContainsKey("speed"),
            "The unused out-of-bounds byte on lethal hit is not a gameplay speed.");
        // F1Enemy executes the direct dispatch; the actual global
        // updateEnemies wrapper clears the hit-pending bit afterward.
        native[0xd0aa] &= 0x7f;
        int menu = _runtimeState.FieldAddress("wMenuDisabled");
        int objects = _runtimeState.FieldAddress("wDisabledObjects");
        native[menu] = 0; native[objects] = 0;
        native[_runtimeState.FieldAddress("wDisableLinkCollisionsAndMenu")] = 0;
        owner.UpdateFrame(new(_player,_entities.FrameCounter,false), []);
        F1Enemy(native);
        FailIf(native[menu] != 1 || native[objects] != 1 || boss.State != native[0xd084] ||
            _runtimeState.ReadWramByte(menu) != native[menu] || _runtimeState.ReadWramByte(objects) != native[objects] ||
            boss.Speed != native[0xd090] || boss.Health != 1 ||
            ((ITasEnemySlotIdentity)owner).NativeCollisionTypeByte != native[0xd0a4] || boss.NativeCollisionEnabled,
            "King Moblin's lethal native handler must publish both mask bytes before the defeat warp.");
    }

    [Godot.IgnoreMember]
    private void ValidateAgesKingMoblinExtraGraphicsRom()
    {
        ReinitializeGameplayForValidation(); LoadValidationRoom(2, 0xaf);
        var owner = _entities.EntityAdapters<KingMoblinRoomEntity>().Single();
        F1Retain(owner);
        var boss = (KingMoblinBoss)owner.Node;
        var native = F1Native(0x7f, 0, 0, boss.Position);
        native[0xcd00] = 8;
        _runtimeState.SetField("wScrollMode", 8);
        var graphics = (INativeObjectGraphicsInitialization)owner;
        FailIf(graphics.PendingGraphicsHeader != EnemyDefinitionDatabase.For(AgesGameContent.AssetRoot).GraphicsHeader(0x7f),
            "King Moblin state zero must request its imported native base graphics.");
        owner.UpdateFrame(new(_player,_entities.FrameCounter,false), []);
        F1Enemy(native);
        int address = _runtimeState.FieldAddress("wEnemyIDToLoadExtraGfx");
        FailIf(native[address] != 0x7f || _runtimeState.ReadWramByte(address) != native[address] ||
            _entities.ObjectGraphics.PendingExtraGraphicsWaits() != 4,
            "King Moblin state zero must publish the original $a9-$ac extra graphics request.");
        var minion = new KingMoblinMinion(); minion.Initialize(boss,0);
        var minionOwner = new KingMoblinMinionRoomEntity(minion);
        FailIf(((INativeObjectGraphicsInitialization)minionOwner).PendingGraphicsHeader !=
            EnemyDefinitionDatabase.For(AgesGameContent.AssetRoot).GraphicsHeader(0x56),
            "Each helper must request its own original enemy graphics on its state-zero visit.");
        minion.Free();
    }

    private void CheckKingMoblinRetainedBombAddressRom()
    {
        ReinitializeGameplayForValidation(); LoadValidationRoom(2, 0xaf);
        var owner = _entities.EntityAdapters<KingMoblinRoomEntity>().Single();
        F1Retain(owner);
        var boss = (KingMoblinBoss)owner.Node;
        F1Set(boss, "<State>k__BackingField", 0x0b);
        F1Set(boss, "<Counter>k__BackingField", 1);
        // Actual already-initialized boss state0 selects visible83.
        boss.Visible = true;
        boss.ZIndex = ObjectDrawPriority.FixedLowPriorityZIndex;
        boss.Health = 6;
        int bossSlot = _entities.EnemySlots.IndexOf(owner), at = 0xd080 + bossSlot * 256;
        var native = F1Native(0x7f, 0, 0x0b, boss.Position);
        FailIf(bossSlot != 0, "Boss producer fixture requires the original first enemy slot.");
        native[at + 7] = 1; native[at + 0x29] = 6;
        var spawns = new List<RoomEntitySpawn>();
        owner.UpdateFrame(new(_player,_entities.FrameCounter,false), spawns);
        F1Enemy(native);
        _entities.Spawn<KingMoblinBomb>(spawns.OfType<KingMoblinBombSpawn>().Single());
        var child = _entities.EntityAdapters<KingMoblinBombRoomEntity>().Single();
        int slot = _entities.PartSlots.RequireIndex(child), address = 0xd0c0 + slot*256;
        FailIf(native[address + 1] != PartId.KingMoblinBomb || native.Word(at+0x18) != address ||
            boss.State != native[at+4], "Actual stateB projectile allocation must write the same physical address.");
        void Compare()
        {
            var fields = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["enemy"][bossSlot].fields;
            FailIf(!fields.TryGetValue("related_obj2", out var observed) ||
                Convert.ToInt32(observed) != native.Word(at+0x18),
                "King Moblin must retain the actual allocated bomb address even after the child deletes itself.");
        }
        Compare();
        // Execute actual bank0.partDelete while the boss remains in the
        // source pickup state. It clears the child, not Enemy.relatedObj2.
        byte[] deleteCaller = [0x16,(byte)(address>>8),0xcd,0xa1,0x3e,0xc9];
        for (int i=0;i<deleteCaller.Length;i++) native[0xc100+i] = deleteCaller[i];
        SomariaPrivate<FrontendRom>(native,"_rom").Call(0xc100,0);
        _entities.RetireEntity(child);
        FailIf(native[address] != 0 || _entities.PartSlots.Resolve(slot) is not null,
            "The original partDelete must release the same physical child.");
        Compare();
    }

    [Godot.IgnoreMember]
    private void ValidateKingMoblinBodyPublicationRom()
    {
        CheckKingMoblinRetainedBombAddressRom();
        int landings=0, births=0, throws=0;
        foreach(int scenario in new[]{8,0,1,2,3,4,5,6,7})
        foreach(bool fractional in new[]{false,true})
        foreach(bool batched in new[]{false,true})
        {
            ReinitializeGameplayForValidation();LoadValidationRoom(2,0xaf);
            var world=_entities.Entities<KingMoblinBoss>().Single().World;_entities.Clear();
            _inventory.SetScriptedEquippedItems(0,0);_player.WarpTo(new(80,104));
            FailIf(_collision.Collides(_player.Position),"King body comparison must hold Link on the keep's actual clear floor.");
            // the original category mask holds initialized PARTs while the
            // ENEMY body can publish pickup/raise/throw writes into them.
            _runtimeState.SetWramByte(0xcc8a,9);_runtimeState.SetWramByte(AgesWramAddress.wWarpsDisabled,1);
            _runtimeState.SetWramByte(AgesWramAddress.wScrollMode,0);
            int state=scenario<3?16:scenario<5?17:scenario==5?12:scenario<8?13:18;
            int angle=scenario is 1 or 4?24:scenario==8?0:8;
            int speed=scenario==8?0x78:0x1e,counter=state is 12 or 13?1:0;
            int target=scenario==4?64:100;
            Vector2 initial=new(scenario switch{0=>60,1=>100,3=>60,4=>110,_=>80},32);
            if(fractional)initial+=new Vector2(.25f,.5f);
            var actor=new KingMoblinBoss();actor.Initialize(world,initial);actor.Visible=true;
            // This fixture enters after state0's native visible83 write.
            actor.ZIndex=ObjectDrawPriority.FixedLowPriorityZIndex;
            F1Set(actor,"<State>k__BackingField",state);F1Set(actor,"<Counter>k__BackingField",counter);
            F1Set(actor,"<Speed>k__BackingField",speed);F1Set(actor,"_angle",angle);F1Set(actor,"_targetX",target);
            if(scenario==8){actor.Health=1;F1Set(actor,"_deathSequence",true);}
            int animation=state==16||state==17?(angle==24?3:1):state==12?4:state==13?2:6;
            actor.Animation.SetAnimation(animation);
            var adapter=new KingMoblinRoomEntity(actor);_entities.EnemySlots.Bind(adapter,1);_entities.AddEntity(adapter);
            var seed=_random.CaptureState();var native=new SomariaRom(_saveData,seed,_currentRoom,0,80,104)
                {HostileEnemiesEnabled=true,HostilePartsEnabled=true,PostObjectCollisionsEnabled=false};
            native.InitializeLinkGameplay();native[0xcd00]=0;native[0xcc8a]=9;native[AgesWramAddress.wWarpsDisabled]=1;
            var rom=ValidationRom.LoadCleanUs().Span;native[0xcc08]=rom[0xfdd4b+0x7f*4];native[0xcc0a]=0xab;
            const int at=0xd180,part=0xd0c0;
            native[at]=1;native[at+1]=0x7f;native[at+4]=(byte)state;native[at+7]=(byte)counter;
            native[at+0x1a]=0x83;
            // Source $7f data row d0/36 and extraEnemyData $36: initialized
            // collision type, mode and hitbox; the staged death route has
            // already cleared the admission bit.
            native[at+0x24]=(byte)(scenario==8?0x7f:0xff);native[at+0x25]=0x50;
            native[at+0x26]=0x0a;native[at+0x27]=0x0c;
            native[at+9]=(byte)angle;native[at+16]=(byte)speed;native[at+0x29]=(byte)(scenario==8?1:6);native[at+0x32]=(byte)target;
            native.Word(at+10,(int)(initial.Y*256));native.Word(at+12,(int)(initial.X*256));native.SetEnemyAnimation(1,animation);
            if(scenario is >=3 and <8)
            {
                var bomb=new KingMoblinBomb();bomb.Initialize(actor,null);bomb.Position=new(target+.75f,40.25f);
                F1Set(bomb,"<State>k__BackingField",scenario<5?4:1);F1Set(bomb,"_speed",0x55);
                // This deliberately staged child has already executed
                // PART $3f state0's visiblec2 initialization.
                bomb.Visible=true;bomb.ZIndex=ObjectDrawPriority.BehindLinkZIndex;F1Set(bomb,"_terrainEffects",true);
                F1Set(bomb,"_motion",new CarriedObjectMotion(bomb.Position){ZFixed=0x80});
                var child=new KingMoblinBombRoomEntity(bomb);F1Parts.Bind(child,0);_entities.AddEntity(child);
                native[part]=1;native[part+1]=0x3f;native[part+4]=(byte)bomb.State;native[part+16]=0x55;native[part+9]=(byte)actor.Angle;
                native[part+0x1a]=0xc2;
                native.Word(part+10,(int)(bomb.Position.Y*256));native.Word(part+12,(int)(bomb.Position.X*256));native.Word(part+14,0x80);
                native.Word(at+0x18,part);native.Word(part+0x16,at);
            }
            var observedCapture = new MovementScratchCapture(_runtimeState);int updates=0;bool lateWritten=false;
            var stage=new PartMovementScratchProbe(()=>
            {
                for(int i=0;i<4;i++)_runtimeState.SetWramByte(0xcec0+i,(byte)(0xa5+i));
                if(scenario==7&&!lateWritten){lateWritten=true;_player.SetScriptedCoordinateHigh(horizontal:true,136);}
            });_entities.EnemySlots.Bind(stage,0);_entities.AddEntity(stage);
            var after=new PartMovementScratchProbe(observedCapture.Capture);
            _entities.EnemySlots.Bind(after,15);_entities.AddEntity(after);
            var sounds=_sound.AttachPlayRequestAudit();
            void Step(int count)=>StepGameplayUpdates(count,Vector2.Zero,batched:batched,afterUpdate:()=>
            {
                for(int i=0;i<4;i++)native[0xcec0+i]=(byte)(0xa5+i);
                int priorState=native[at+4];byte[] expected=new byte[4];
                native.UpdateGameplay(0,0,255,_entities.FrameCounter,beforeParts:()=>
                {for(int i=0;i<4;i++)expected[i]=native[0xcec0+i];},beforeEnemies:()=>
                {if(scenario==7&&updates==0)native[0xd00d]=136;});
                native.AdvanceNativePostObjectCamera();updates++;
                if(priorState==19&&native[at+4]==20)landings++;
                if(priorState==11&&native[at+4]==12)births++;
                if(priorState==13&&native[at+4]==14)throws++;
                FailIf(actor.NativeHitPending!=((native[at+0x2a]&0x80)!=0) || actor.HitStatus!=native[at+0x2a] ||
                    actor.Health!=native[at+0x29] || actor.InvincibilityCounter!=native[at+0x2b],
                    $"Ages King Moblin update {updates}: pending={actor.NativeHitPending}, var2a=${actor.HitStatus:x2}/ROM ${native[at+0x2a]:x2}, HP {actor.Health}/{native[at+0x29]}, invincibility {actor.InvincibilityCounter}/{native[at+0x2b]}.");
                var capturedSlots = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots;
                var bodySlot = capturedSlots["enemy"][1];
                void CheckField(string field, int expected)
                {
                    FailIf(!bodySlot.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != expected,
                        $"King Moblin body actual {field} at update {updates}: {value}/{expected}.");
                }
                CheckField("state", native[at + 4]);
                CheckField("visible_flags", native[at + 0x1a]);
                CheckField("collision_type", native[at + 0x24]);
                CheckField("collision_mode", native[at + 0x25]);
                CheckField("collision_radius_y", native[at + 0x26]);
                CheckField("collision_radius_x", native[at + 0x27]);
                CheckField("var2a", native[at + 0x2a]);
                CheckField("angle", native[at + 9]);
                if (actor.Health != 0) CheckField("speed", native[at + 0x10]);
                else FailIf(bodySlot.fields.ContainsKey("speed"),
                    "The lethal hit's unused out-of-bounds speed must not be published.");
                CheckField("z_fixed", unchecked((short)native.Word(at + 0x0e)));
                CheckField("anim_counter", native[at + 0x20]);
                CheckField("animation_pointer", native.Word(at + 0x22));
                CheckField("anim_parameter", native[at + 0x21]);
                if (actor.State is 9 or 0x14) CheckField("counter1", native[at + 6]);
                if (actor.State is 0x0b or 0x0c or 0x0d or 0x0e or 0x15) CheckField("counter2", native[at + 7]);
                if (actor.State == 0x13) CheckField("speed_z", unchecked((short)native.Word(at + 0x14)));
                if (actor.State == 0x11) CheckField("var32", native[at + 0x32]);
                int expectedCounter=native[at+(native[at+4]==20?6:7)];
                FailIf(actor.Position!=new Vector2(native.Word(at+12)/256f,native.Word(at+10)/256f)||
                    actor.State!=native[at+4]||actor.Counter!=expectedCounter||actor.Speed!=native[at+16]||
                    SomariaPrivate<int>(actor,"_angle")!=native[at+9]||(SomariaPrivate<int>(actor,"_z")&65535)!=native.Word(at+14)||
                    (SomariaPrivate<int>(actor,"_speedZ")&65535)!=native.Word(at+0x14)||
                    SomariaPrivate<int>(actor.Animation,"_frameCounter")!=native[at+0x20]||actor.AnimationParameter!=native[at+0x21]||
                    observedCapture.Samples!=1||!observedCapture.Bytes.SequenceEqual(expected),
                    $"King body/scenario{scenario}/fraction{fractional}/update{updates}: state{actor.State}/{native[at+4]}, C{actor.Counter}/{expectedCounter}, XY{actor.Position}/{native.Word(at+12)/256f},{native.Word(at+10)/256f}, Z{SomariaPrivate<int>(actor,"_z")}/{unchecked((short)native.Word(at+14))}, scratch[{string.Join(',',observedCapture.Bytes)}]/[{string.Join(',',expected)}].");
                if(actor.Bomb is { } bomb)
                {
                    if (actor.State is 0x0c or 0x0d or 0x0e or 0x0f or 0x11)
                        CheckField("related_obj2", native.Word(at + 0x18));
                    FailIf(!capturedSlots["part"][0].fields.TryGetValue("related_obj1",out var parentPage) ||
                        Convert.ToInt32(parentPage) != native.Word(part + 0x16),
                        "The large bomb must publish its actual physically allocated parent page.");
                    var motion=SomariaPrivate<CarriedObjectMotion>(bomb,"_motion");
                    FailIf(native[part]==0||bomb.State!=native[part+4]||
                        bomb.Position!=new Vector2(native.Word(part+12)/256f,native.Word(part+10)/256f)||
                        (bomb.ZFixed&65535)!=native.Word(part+14)||SomariaPrivate<int>(bomb,"_angle")!=native[part+9]||
                        (motion.SpeedZ&65535)!=native.Word(part+0x14),
                        $"King body/scenario{scenario}/fraction{fractional}/update{updates}: related bomb state{bomb.State}/{native[part+4]}, XY{bomb.Position}/{native.Word(part+12)/256f},{native.Word(part+10)/256f}, Z{bomb.ZFixed}/{unchecked((short)native.Word(part+14))}, angle{SomariaPrivate<int>(bomb,"_angle")}/{native[part+9]}.");
                }
                else FailIf(native[part]!=0,"The source-born King bomb must appear in the actual PART pass.");
                FailIf(RandomDiffers(seed, native[0xff94], native[0xff95], native.RandomCalls)||
                    !sounds.Requests.SequenceEqual(native.Sounds)||_entities.ScreenShakeCounter!=native[0xcd18]||_entities.HorizontalScreenShakeCounter!=native[0xcd19],
                    $"King body/scenario{scenario}/update{updates}: source birth/shake RNG or ordered cues differ.");observedCapture.Samples=0;
            });
            Step(1);
            _dialogue.ShowMessage("King body hold.",104);native[0xcba0]=1;Step(3);_dialogue.Close();native[0xcba0]=0;
            _runtimeState.SetWramByte(0xcc8a,13);native[0xcc8a]=13;Step(3);_runtimeState.SetWramByte(0xcc8a,9);native[0xcc8a]=9;
            _runtimeState.SetWramByte(0xcd00,8);native[0xcd00]=8;Step(3);_runtimeState.SetWramByte(0xcd00,0);native[0xcd00]=0;
            int terminal=scenario<3?12:scenario<8?15:20;
            while(native[at+4]!=terminal&&updates<220)Step(1);
            FailIf(native[at+4]!=terminal,"King body must complete its source recenter/birth, pickup/throw or full ascent/bounce route.");
            if(scenario==0)
            {
                // release the newly spawned PART $3f and shorten its fuse during pickup.
                // The staged initialized source properties above already
                // admit this real related bomb; no synthetic collision ID.
                _runtimeState.SetWramByte(0xcc8a,1);native[0xcc8a]=1;
                Step(1);
                F1Set(actor.Bomb!,"<Fuse>k__BackingField",0);F1Set(actor.Bomb!,"<Flashes>k__BackingField",11);
                native[part+6]=0;native[part+7]=11;
                for(int i=0;i<30 && native[at+0x29]==6;i++) Step(1);
                FailIf(native[at+0x2a]!=0x98 || native[at+0x29]!=5 || native[at+0x2b]!=30,
                    $"Ages PART $3f missed the king at pickup, var2a=${native[at+0x2a]:x2}.");
                if(fractional)
                {
                    _runtimeState.SetWramByte(0xcc8a,13);native[0xcc8a]=13;Step(2);
                    FailIf(native[at+0x2a]!=0x98,"Frozen king lost the pending bomb hit.");
                    _runtimeState.SetWramByte(0xcc8a,1);native[0xcc8a]=1;
                }
                Step(1);
                FailIf((native[at+0x2a]&0x80)!=0 || native[at+0x2b]!=29,
                    "Ages king did not consume the bomb hit on the following enemy update.");
            }
            Step(2);_entities.Clear();_runtimeState.SetWramByte(0xcc8a,0);StepGameplayUpdates(2,Vector2.Zero);
        }
        FailIf(landings!=4||births!=12||throws!=20,"King body comparisons must observe each source handoff through both host schedules and retained low bytes.");
    }
}
