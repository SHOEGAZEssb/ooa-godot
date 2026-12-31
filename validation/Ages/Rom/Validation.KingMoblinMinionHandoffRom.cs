
namespace Oracles;

public sealed partial class ValidationRoot
{
    private void CheckKingMoblinMinionAllocationRom(bool batched)
    {
        ReinitializeGameplayForValidation(); LoadValidationRoom(2, 0xaf);
        var parent = _entities.EntityAdapters<KingMoblinRoomEntity>().Single();
        F1Retain(parent);
        _player.WarpTo(new(24, 88));
        FailIf(_entities.EnemySlots.IndexOf(parent) != 0,
            "The original keep boss must occupy the first enemy page before it spawns its two helpers.");
        // The actual keep declaration is obj_SpecificEnemyA $00 $7f $00 $20 $50.
        // Parse the original stream independently, including its checked index.
        var placement = SharedNativeEnemyReference(_gameplaySession!.Rooms, _player, 0x7f);
        placement.ParseObjectStream([0xf7, 0, 0x7f, 0, 0x20, 0x50, 0xff]);
        FailIf(placement[0xd080] != 0x11 || _entities.EnemySlots.ReadPublishedEnabled(parent) != placement[0xd080],
            "King Moblin's actual room allocation must retain the checked placement index.");
        var native = F1Native(0x7f, 0, 0, parent.Node.Position);
        native[0xd080] = placement[0xd080];
        // Keep the minion's actual resident header beyond the boss's
        // four-header extra chain so both source allocations remain loaded.
        _entities.ObjectGraphics.ClearResidentHeaders();
        int headers = _runtimeState.FieldAddress("wLoadedObjectGfx");
        _runtimeState.SetWramByte(headers - 2, 0);
        native[headers - 2] = 0;
        for (int i = 0; i < 16; i++) native[headers + i] = 0;
        var graphics = EnemyDefinitionDatabase.For(AgesGameContent.AssetRoot);
        foreach (var (index, id) in new[] { (0, 0x7f), (5, 0x56) })
        {
            byte header = graphics.GraphicsHeader(id);
            _runtimeState.SetWramByte(headers + index * 2, header);
            _runtimeState.SetWramByte(headers + index * 2 + 1, 1);
            native[headers + index * 2] = header;
            native[headers + index * 2 + 1] = 1;
        }
        // Original boss dispatch allocates both distinct native child pages.
        // The same game's normal object pass performs the actual births.
        StepGameplayUpdates(1, Vector2.Zero, batched: batched);
        F1Enemy(native);
        var helpers = _entities.EntityAdapters<KingMoblinMinionRoomEntity>().OrderBy(x => _entities.EnemySlots.IndexOf(x)).ToArray();
        FailIf(helpers.Length != 2, "King Moblin must allocate both actual uncounted helpers.");
        for (int i = 0; i < 2; i++) F1Enemy(native, i + 1);
        var parentSlot = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["enemy"][0];
        foreach (var (field, offset) in new (string, int)[]
        {
            ("enabled", 0), ("var30", 0x30), ("var31", 0x31), ("visible_flags", 0x1a),
            ("collision_type", 0x24), ("collision_mode", 0x25), ("collision_radius_y", 0x26),
            ("collision_radius_x", 0x27), ("var2a", 0x2a)
        })
            FailIf(!parentSlot.fields.TryGetValue(field, out var page) || Convert.ToInt32(page) != native[0xd080 + offset],
                $"King Moblin must publish the actual allocated minion page in {field}.");
        void Compare()
        {
            var slots = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["enemy"];
            for (int i = 0; i < helpers.Length; i++)
            {
                int page = i + 1, at = 0xd080 + page * 256;
                var helper = (KingMoblinMinion)helpers[i].Node;
                FailIf(_entities.EnemySlots.IndexOf(helpers[i]) != page ||
                    helper.Position != new Vector2(native.Word(at + 12), native.Word(at + 10)) / 256,
                    "The two helpers must retain their source physical positions and allocation order.");
                var slot = slots[page];
                foreach (var (field, offset) in new (string, int)[]
                {
                    ("enabled", 0), ("id", 1), ("subid", 2), ("state", 4), ("counter1", 6),
                    ("direction", 8), ("health", 0x29), ("anim_counter", 0x20), ("anim_parameter", 0x21), ("visible_flags", 0x1a), ("oam_flags", 0x1c)
                })
                    FailIf(!slot.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != native[at + offset],
                        $"King Moblin helper {i} actual {field} differs: {value}/{native[at + offset]}.");
                FailIf(slot.fields["sprite_tile_offset"] is not int tileOffset || tileOffset != (native[at + 0x1d] & 31),
                    $"King Moblin helper {i} source-relative tile selection differs.");
                FailIf(!slot.fields.TryGetValue("animation_pointer", out var cursor) ||
                    Convert.ToInt32(cursor) != native.Word(at + 0x22),
                    $"King Moblin helper {i} must retain the actual source animation cursor.");
                FailIf(!slot.fields.TryGetValue("related_obj1", out var relation) ||
                    Convert.ToInt32(relation) != native.Word(at + 0x16),
                    "King Moblin helper must retain its actual parent effect relationship.");
                if (helper.State == 3)
                    FailIf(!slot.fields.TryGetValue("counter2", out var counter) || Convert.ToInt32(counter) != native[at + 7],
                        "King Moblin helper must publish the actual delayed bomb birth counter.");
            }
        }
        Compare();
        // Declare the original boss's state2 publication, independently
        // advance both owned native pages, and exercise the real delay.
        foreach (var helper in helpers) ((KingMoblinMinion)helper.Node).StartFight();
        native[0xd184] = native[0xd284] = 2;
        for (int visit = 0; visit < 5; visit++)
        {
            StepGameplayUpdates(1, Vector2.Zero, batched: batched);
            F1Enemy(native, 1); F1Enemy(native, 2);
            Compare();
        }
        // Stage only the source landing handler after the real allocations
        // and state0 speed initialization. Native state9 installs the escape
        // clocks; neither side injects a movement rate or direction.
        foreach (var adapter in helpers)
            F1Set((KingMoblinMinion)adapter.Node, "<State>k__BackingField", 9);
        native[0xd184] = native[0xd284] = 9;
        for (int visit = 0; visit < 20; visit++)
        {
            StepGameplayUpdates(1, Vector2.Zero, batched: batched);
            F1Enemy(native, 1); F1Enemy(native, 2);
            var slots = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["enemy"];
            FailIf(!slots[0].fields.TryGetValue("var33", out var signal) ||
                Convert.ToInt32(signal) != native[0xd0b3],
                "The retiring minion's actual parent escape latch must equal the ROM write.");
            for (int i = 0; i < helpers.Length; i++)
            {
                int page = i + 1, at = 0xd080 + page * 256;
                var helper = (KingMoblinMinion)helpers[i].Node;
                FailIf(helper.IsDead != (native[at] == 0),
                    $"King Moblin escape retirement differs at visit {visit}.");
                if (helper.IsDead) continue;
                FailIf(helper.State != native[at + 4] || helper.Position !=
                    new Vector2(native.Word(at + 12), native.Word(at + 10)) / 256,
                    $"King Moblin escape position/state differs at visit {visit}.");
                FailIf(slots[page].fields["sprite_tile_offset"] is not int tileOffset || tileOffset != (native[at + 0x1d] & 31),
                    $"King Moblin helper escape source-relative tile selection differs on visit {visit}.");
                FailIf(!slots[page].fields.TryGetValue("animation_pointer", out var cursor) ||
                    Convert.ToInt32(cursor) != native.Word(at + 0x22),
                    $"King Moblin helper animation cursor must advance during escape visit {visit}.");
                foreach (var (field, offset) in new (string, int)[] { ("speed", 0x10), ("angle", 9), ("counter1", 6), ("counter2", 7), ("visible_flags", 0x1a), ("oam_flags", 0x1c) })
                    FailIf(!slots[page].fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != native[at + offset],
                        $"King Moblin escape {field} at visit {visit}: {value}/{native[at + offset]}.");
            }
        }
        FailIf(!helpers.All(adapter => ((KingMoblinMinion)adapter.Node).IsDead),
            "Both helpers must retire after their source escape countdowns.");
    }

    [Godot.IgnoreMember]
    private void ValidateKingMoblinMinionHandoffRom()
    {
        foreach (bool batched in new[] { false, true }) CheckKingMoblinMinionAllocationRom(batched);
        foreach(bool batched in new[]{false,true})
        foreach(bool scent in new[]{false,true})
        foreach(bool lateTarget in new[]{false,true})
        foreach(int gate in new[]{0,1,2,3})
        {
            ReinitializeGameplayForValidation();LoadValidationRoom(2,0xaf);
            var parent=new KingMoblinBoss();parent.Initialize(_entities.Entities<KingMoblinBoss>().Single().World,new(80,32));_entities.Clear();
            _inventory.GiveTreasure(TreasureId.SeedSatchel,1);_inventory.GiveTreasure(TreasureId.ScentSeeds,0x20);
            _inventory.SelectSatchelSeeds(1);_inventory.EquipA(TreasureId.SeedSatchel);_inventory.EquipB(0);
            _player.WarpTo(new(80,104));_player.Face(Vector2I.Right);
            FailIf(_collision.Collides(_player.Position),"King minion handoff must begin on the keep's actual clear floor.");
            _runtimeState.SetWramByte(AgesWramAddress.wWarpsDisabled,1);_runtimeState.SetWramByte(AgesWramAddress.wScrollMode,0);
            var seed=_random.CaptureState();var native=new SomariaRom(_saveData,seed,_currentRoom,1,80,104)
                {HostileEnemiesEnabled=true,HostilePartsEnabled=true,PostObjectCollisionsEnabled=false};
            native.InitializeLinkGameplay();native[0xcd00]=0;native[AgesWramAddress.wWarpsDisabled]=1;
            void PrepareStep(bool press=false)=>StepGameplayUpdates(1,Vector2.Zero,press?["attack"]:[],press?["attack"]:[],batched,()=>
            {native.UpdateGameplay(press?1:0,press?1:0,255,_entities.FrameCounter);});
            if(scent)
            {
                PrepareStep(true);
                for(int wait=0;(_entities.ActiveScentSeedTarget() is null||_player.IsUsingSeedSatchel)&&wait<50;wait++)PrepareStep();
                FailIf(_entities.ActiveScentSeedTarget() is not { } target||native[0xccd9]==0||target!=new Vector2(native[0xffb3],native[0xffb2]),
                    "Actual Satchel/ITEM updates must publish matching Scent targets before the minion exists.");
            }
            else PrepareStep();
            _player.WarpTo(new(16,120));native.Word(0xd00a,120*256);native.Word(0xd00c,16*256);
            _runtimeState.SetWramByte(0xcc8a,1);native[0xcc8a]=1; // declared stationary Link; other object categories remain live.
            var minion=new KingMoblinMinion();minion.Initialize(parent,0);minion.Position=new(24,8);minion.Visible=true;
            // This fixture enters after state0; stage its actual initialized draw bucket.
            minion.ZIndex=ObjectDrawPriority.BehindLinkZIndex;
            F1Set(minion,"<State>k__BackingField",4);F1Set(minion,"_counter",1);F1Set(minion,"_direction",3);minion.Animation.SetAnimation(2);
            var minionAdapter=new KingMoblinMinionRoomEntity(minion);_entities.EnemySlots.Bind(minionAdapter,1);_entities.AddEntity(minionAdapter);
            var bomb=new KingMoblinBomb();bomb.Initialize(parent,minion);var bombAdapter=new KingMoblinBombRoomEntity(bomb);F1Parts.Bind(bombAdapter,0);_entities.AddEntity(bombAdapter);
            const int enemy=0xd180,at=0xd0c0;
            native[0xd0a9]=6;native[enemy]=1;native[enemy+1]=0x56;native[enemy+4]=4;native[enemy+6]=1;native[enemy+8]=3;
            native[enemy+11]=8;native[enemy+13]=24;native[enemy+0x29]=1;native[enemy+0x1a]=0xc2;
            native.Word(enemy+0x16,0xd080);native.Word(enemy+0x18,at);native.SetEnemyAnimation(1,2);
            native[0xcc08]=0x90;native[0xcc0a]=0x78;native[at]=1;native[at+1]=0x47;native[at+11]=8;native[at+13]=24;native.Word(at+0x16,enemy);
            var observedCapture = new MovementScratchCapture(_runtimeState);int updates=0,beforeState=0,beforeZ=0,flight=0;
            var startRandom=_random.CaptureState();int nativeRandom=native.RandomCalls,nativeSounds=native.Sounds.Count;var sounds=_sound.AttachPlayRequestAudit();
            var stage=new PartMovementScratchProbe(()=>
            {
                for(int i=0;i<4;i++)_runtimeState.SetWramByte(0xcec0+i,(byte)(0xa5+i));
                // declared earlier-ENEMY writer after the shared target sample;
                // it tests target lifetime, not a naturally placed keep actor.
                if(lateTarget&&minion.State==5&&SomariaPrivate<int>(minion,"_speedZ")==-0x20)
                    _player.SetScriptedCoordinateHigh(horizontal:true,136);
            });
            _entities.EnemySlots.Bind(stage,0);_entities.AddEntity(stage);
            var enemyProbe=new PartMovementScratchProbe(()=>{beforeState=bomb.State;beforeZ=bomb.ZFixed;});
            _entities.EnemySlots.Bind(enemyProbe,15);_entities.AddEntity(enemyProbe);
            _entities.AddEntity(new PartMovementScratchProbe(observedCapture.Capture));
            void Step(int count)=>StepGameplayUpdates(count,Vector2.Zero,batched:batched,afterUpdate:()=>
            {
                for(int i=0;i<4;i++)native[0xcec0+i]=(byte)(0xa5+i);
                int expectedState=0,expectedZ=0;
                native.UpdateGameplay(0,0,255,_entities.FrameCounter,beforeParts:()=>
                {expectedState=native[at+4];expectedZ=unchecked((short)native.Word(at+14));},beforeEnemies:()=>
                {
                    if(lateTarget&&native[enemy+4]==5&&native.Word(enemy+0x14)==0xffe0)native[0xd00d]=136;
                });updates++;
                if(bomb.State==2)flight++;
                var motion=SomariaPrivate<CarriedObjectMotion>(bomb,"_motion");
                var capturedSlots = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots;
                var slot = capturedSlots["enemy"][1];
                FailIf(!capturedSlots["part"][0].fields.TryGetValue("related_obj1",out var parentPage) ||
                    Convert.ToInt32(parentPage) != native.Word(at + 0x16),
                    "The small bomb must publish its actual physically allocated minion parent page.");
                foreach (var (field, offset) in new (string, int)[]
                {
                    ("enabled", 0), ("id", 1), ("subid", 2), ("state", 4), ("direction", 8),
                    ("anim_counter", 0x20), ("anim_parameter", 0x21), ("visible_flags", 0x1a)
                })
                    FailIf(!slot.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != native[enemy + offset],
                        $"King Moblin minion actual {field} differs: {value}/{native[enemy + offset]}.");
                if (minion.State is 4 or 6)
                    FailIf(!slot.fields.TryGetValue("counter1", out var count) || Convert.ToInt32(count) != native[enemy + 6],
                        "King Moblin minion must publish the actual active cooldown.");
                if (minion.State == 5)
                    FailIf(!slot.fields.TryGetValue("speed_z", out var velocity) ||
                        Convert.ToInt32(velocity) != unchecked((short)native.Word(enemy + 0x14)),
                        "King Moblin minion must publish the actual launch/landing velocity.");
                if (minion.State is 4 or 5)
                    FailIf(!slot.fields.TryGetValue("related_obj2", out var heldPart) ||
                        Convert.ToInt32(heldPart) != native.Word(enemy + 0x18),
                        "King Moblin minion must publish the actual held bomb relationship.");
                FailIf(minion.State!=native[enemy+4]||(minion.ZFixed&65535)!=native.Word(enemy+14)||
                    SomariaPrivate<int>(minion,"_counter")!=native[enemy+6]||
                    SomariaPrivate<int>(minion.Animation,"_frameCounter")!=native[enemy+0x20]||
                    beforeState!=expectedState||beforeZ!=expectedZ||bomb.State!=native[at+4]||
                    bomb.Position!=new Vector2(native.Word(at+12)/256f,native.Word(at+10)/256f)||
                    (bomb.ZFixed&65535)!=native.Word(at+14)||(motion.SpeedZ&65535)!=native.Word(at+0x14)||
                    SomariaPrivate<int>(bomb,"_angle")!=native[at+9]||observedCapture.Samples!=1||
                    Enumerable.Range(0,4).Any(i=>observedCapture.Bytes[i]!=native[0xcec0+i]),
                    $"King minion/Scent{scent}/late{lateTarget}/gate{gate}/update{updates}: minion{minion.State}/{native[enemy+4]}, Z{minion.ZFixed}/{unchecked((short)native.Word(enemy+14))}, bomb{bomb.State}/{native[at+4]}, Z{bomb.ZFixed}/{unchecked((short)native.Word(at+14))}, angle{SomariaPrivate<int>(bomb,"_angle")}/{native[at+9]}, beforePART{beforeState}/{expectedState}, scratch[{string.Join(',',observedCapture.Bytes)}]/[{string.Join(',',Enumerable.Range(0,4).Select(i=>native[0xcec0+i]))}].");
                FailIf(RandomDiffers(startRandom, native[0xff94], native[0xff95], native.RandomCalls - nativeRandom)||!sounds.Requests.SequenceEqual(native.Sounds.Skip(nativeSounds)),
                    "King minion handoff must retain shared item/AI RNG and ordered cues.");observedCapture.Samples=0;
            });
            try
            {
                Step(5);
                if(gate==1){_runtimeState.SetWramByte(0xcc8a,5);native[0xcc8a]=5;Step(4);}
                if(gate==2){_runtimeState.SetWramByte(0xcc8a,9);native[0xcc8a]=9;Step(9);}
                if(gate==3){_dialogue.ShowMessage("Minion handoff hold.",104);native[0xcba0]=1;Step(4);_dialogue.Close();native[0xcba0]=0;}
                _runtimeState.SetWramByte(0xcc8a,1);native[0xcc8a]=1;Step(16);
                FailIf(bomb.State!=2||flight<5,"The actual ENEMY jump must release its held PART at the source apex and retain independent flight.");
                _entities.Clear();_runtimeState.SetWramByte(0xcc8a,0);StepGameplayUpdates(2,Vector2.Zero);
            }
            finally{parent.Free();}
        }
    }
}
