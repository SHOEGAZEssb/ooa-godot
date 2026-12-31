
namespace Oracles;

public sealed partial class ValidationRoot
{
    private void CheckArmosPhysicalAllocationRom()
    {
        ReinitializeGameplayForValidation(); LoadValidationRoom(4, 0x80);
        var owner = _entities.EntityAdapters<ArmosWarriorRoomEntity>().Single();
        F1Retain(owner);
        var placement = SharedNativeEnemyReference(_gameplaySession!.Rooms, _player, 0x73);
        placement.ParseObjectStream([0xf7, 0, 0x73, 0, 0x58, 0x78, 0xff]);
        FailIf(_entities.EnemySlots.IndexOf(owner) != 0 ||
            _entities.EnemySlots.ReadPublishedEnabled(owner) != placement[0xd080],
            "Armos spawner must retain its actual counted placement byte.");
        var pendingSlot = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["enemy"][0];
        if (((ArmosWarriorActor)owner.Node).InitializationPending)
            FailIf(!pendingSlot.fields.TryGetValue("health", out var pendingHealth) ||
                Convert.ToInt32(pendingHealth) != placement[0xd0a9],
                "Armos spawner's allocated health is not yet the imported initialized health.");
        var native = F1Native(0x73, 0, 0, owner.Node.Position);
        native[0xd080] = placement[0xd080];
        native[0xcd00] = 8; _runtimeState.SetField("wScrollMode", 8);
        owner.PrepareForScreenTransition([]);
        F1Enemy(native);
        native[0xcd00] = 0; _runtimeState.SetField("wScrollMode", 0);
        List<RoomEntitySpawn> births = [];
        owner.UpdateFrame(new(_player, _entities.FrameCounter, false, null), births);
        F1Enemy(native);
        FailIf(births.Count != 3 || native[0xd080] != 0,
            "The original Armos spawner must allocate three children and retire itself.");
        foreach (var birth in births)
            FailIf(!_entities.TryCreateEnemy(birth), "Armos source allocation lost a checked free slot.");
        _entities.RetireEntity(owner);
        var captured = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["enemy"];
        for (int slot = 1; slot <= 3; slot++)
        {
            int at = 0xd080 + slot * 256;
            foreach (var (field, offset) in new (string, int)[] { ("enabled", 0), ("id", 1), ("subid", 2) })
                FailIf(!captured[slot].fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != native[at + offset],
                    $"Armos child {slot}: actual physical {field} {value}/{native[at + offset]} differs.");
        }
    }

    [Godot.IgnoreMember]
    private void ValidateArmosBodyPublicationRom()
    {
        CheckArmosPhysicalAllocationRom();
        var cases=new System.Collections.Generic.List<(int,int,int,int,Vector2,int)>
        { (9,1,16,0x14,new(120,88),1), (9,3,16,0x14,new(120,255),3) };
        foreach(int state in new[]{11,12})
        foreach(Vector2 point in new[]{new Vector2(120,88),new Vector2(120,47),new Vector2(120,128),new Vector2(192,88),new Vector2(47,88)})
            cases.Add((state,3,8,state==12?0x78:0x28,point,3));
        foreach(int angle in new[]{0,8,16,24})
        {
            cases.Add((15,0,angle,0x50,new(120,88),100));
            cases.Add((16,0,angle,0x28,new(0,88),48));
        }
        foreach(var spec in cases)
        foreach(bool fractional in new[]{false,true})
        foreach(bool batched in new[]{false,true})
        {
            InitializeCompletedIntroRoom(4, 0x80, clearEntities: false);
            var spawner=_entities.Entities<ArmosWarriorActor>().Single();
            var body=spawner.CreateChild(1);var shield=spawner.CreateChild(2);var sword=spawner.CreateChild(3);
            _entities.Clear();AddChild(shield);AddChild(sword);
            body.InitializeState();shield.InitializeState();sword.InitializeState();
            F1Set(body,"_controlsDisabled",false);F1Set(shield,"<ShieldHits>k__BackingField",spec.Item1==12?2:3);sword.Position=new(120,56);
            _inventory.SetScriptedEquippedItems(0,0);_player.WarpTo(new(24,152));_player.BeginCutsceneControl(owner:body);
            _runtimeState.SetWramByte(AgesWramAddress.wWarpsDisabled,1);
            var before=new PartMovementScratchProbe(()=>
            {for(int i=0;i<4;i++)_runtimeState.SetWramByte(0xcec0+i,(byte)(0xa5+i));});
            _entities.EnemySlots.Bind(before,0);_entities.AddEntity(before);
            var adapter=new ArmosWarriorRoomEntity(body);_entities.EnemySlots.Bind(adapter,1);_entities.AddEntity(adapter);
            var observedCapture = new MovementScratchCapture(_runtimeState);int updates=0;
            var after=new PartMovementScratchProbe(observedCapture.Capture);
            _entities.EnemySlots.Bind(after,15);_entities.AddEntity(after);
            var native=new EnemyStatusRom(_currentRoom,_saveData,_random.Calls);
            var seed=_random.CaptureState();native[0xff94]=seed.Rng1;native[0xff95]=seed.Rng2;
            native[0xcc08]=0xb4;native[0xcc0a]=0xb5;native[0xcc0c]=0xb6;
            const int at=0xd180;native[at]=1;native[at+1]=0x73;native[at+2]=1;native[at+11]=88;native[at+13]=120;
            native.Update(_entities.FrameCounter,_player.Position);
            native[at+0x31]=0xd2;native[at+0x32]=0xd3;native[0xd2b2]=(byte)(spec.Item1==12?2:3);native[0xd38b]=56;native[0xd38d]=120;
            Vector2 initial=spec.Item5+(fractional?new Vector2(.25f,.5f):Vector2.Zero);body.Position=initial;
            F1Set(body,"<State>k__BackingField",spec.Item1);F1Set(body,"<Substate>k__BackingField",spec.Item1==9?4:0);
            F1Set(body,"<Counter>k__BackingField",spec.Item2);F1Set(body,"<Angle>k__BackingField",spec.Item3);
            F1Set(body,"<Speed>k__BackingField",spec.Item4);F1Set(body,"<Turn>k__BackingField",8);
            F1Set(body,"_zFixed",spec.Item1==16?-0x280:0);F1Set(body,"_speedZ",spec.Item1==16?-0x180:0);
            native[at+4]=(byte)spec.Item1;native[at+5]=(byte)(spec.Item1==9?4:0);native[at+6]=(byte)spec.Item2;
            native[at+9]=(byte)spec.Item3;native[at+16]=(byte)spec.Item4;native[at+0x30]=8;
            native.Word(at+10,(int)(initial.Y*256));native.Word(at+12,(int)(initial.X*256));
            native.Word(at+14,spec.Item1==16?-0x280:0);native.Word(at+20,spec.Item1==16?-0x180:0);
            void Step(int count)=>StepGameplayUpdates(count,Vector2.Zero,batched:batched,afterUpdate:()=>
            {
                byte[] expected=new byte[4];for(int i=0;i<4;i++)native[0xcec0+i]=(byte)(0xa5+i);
                native.Update(_entities.FrameCounter,_player.Position,afterEnemies:()=>
                {for(int i=0;i<4;i++)expected[i]=native[0xcec0+i];});updates++;
                var captured = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["enemy"][1];
                var expectedFields = new System.Collections.Generic.Dictionary<string, int>
                {
                    ["id"] = native[at+1], ["subid"] = native[at+2], ["state"] = native[at+4],
                    ["x_fixed"] = native.Word(at+12), ["y_fixed"] = native.Word(at+10),
                    ["z_fixed"] = unchecked((short)native.Word(at+14)), ["speed"] = native[at+16],
                    ["hit_pending"] = (native[at+0x2a] & 0x80) != 0 ? 1 : 0
                };
                if (body.State == 9) expectedFields["substate"] = native[at+5];
                if (body.State == 9 && body.Substate != 0 || body.State is 11 or 12 or 13 or 14)
                    expectedFields["counter1"] = native[at+6];
                if (body.State == 9 && body.Substate == 4 || body.State is 10 or 11 or 12 or 15 or 16)
                    expectedFields["angle"] = native[at+9];
                if (body.State is 10 or 11 or 12) expectedFields["var30"] = native[at+0x30];
                if (body.State == 16 || body.State == 9 && body.Substate == 0)
                    expectedFields["speed_z"] = unchecked((short)native.Word(at+20));
                foreach (var (field, value) in expectedFields)
                    FailIf(!captured.fields.TryGetValue(field, out var actual) || Convert.ToInt32(actual) != value,
                        $"Armos physical body field {field} differs at update {updates}.");
                FailIf(body.Position!=new Vector2(native.Word(at+12)/256f,native.Word(at+10)/256f)||body.State!=native[at+4]||
                    body.Substate!=native[at+5]||body.Counter!=native[at+6]||body.Angle!=native[at+9]||body.Speed!=native[at+16]||
                    (ushort)body.ZFixed!=native.Word(at+14)||(ushort)SomariaPrivate<int>(body,"_speedZ")!=native.Word(at+20)||
                    observedCapture.Samples!=1||!observedCapture.Bytes.SequenceEqual(expected),
                    $"Armos$73:$01 state${spec.Item1:x2}/angle${spec.Item3:x2}/fraction{fractional}/update{updates}: original body movement/counter/air/scratch differs.");
                observedCapture.Samples=0;
            });
            _dialogue.ShowMessage("Armos body hold.",104);native[0xcba0]=1;Step(3);_dialogue.Close();native[0xcba0]=0;
            _runtimeState.SetWramByte(0xcc8a,4);native[0xcc8a]=4;Step(3);_runtimeState.SetWramByte(0xcc8a,0);native[0xcc8a]=0;
            int first=Math.Min(2,spec.Item6);
            body.MarkContact(); native[at+0x2a] = 0x80;
            var hit = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["enemy"][1];
            FailIf(!hit.fields.TryGetValue("hit_pending", out var pending) || !Convert.ToBoolean(pending),
                "Armos body contact must publish its actual pending hit before the next native dispatch.");
            Step(first);
            _dialogue.ShowMessage("Armos active motion hold.",104);native[0xcba0]=1;Step(3);_dialogue.Close();native[0xcba0]=0;
            Step(spec.Item6-first);Step(2);
            FailIf(spec.Item1 is 15 or 16 && (body.State!=14||body.ZFixed!=0||body.Counter>=60),
                "Armos charge/recoil must land, enter the source wait and retain its post-completion no-motion updates.");
            if (spec.Item1 == 11 && spec.Item5 == new Vector2(120,88) && !fractional && !batched)
            {
                // Both overlap cases use the real collision handler. The
                // native scan rejects protected Link before writing var2a.
                _player.EndCutsceneControl(body);
                _player.WarpTo(body.Position.Floor()+Vector2.Right);
                _player.ClearInteractionKnockback(clearInvincibility:true);
                _entities.EnableLinkCollisionsAndMenu();
                _runtimeState.SetField("wMenuDisabled",0);
                body.ConsumeNativeHitStatus();
                // This movement matrix bypasses the state8 shadow admission
                // visit, which publishes visible82 before normal combat.
                // Seed that source-owned presentation on both real bodies.
                body.Visible = true;
                native[at+0x1a] = 0x82;
                F1Set(body,"<CollisionMode>k__BackingField",EnemyCollisionMode.ArmosWarriorProtected);
                native[at+0x24]=(byte)(0x80|body.Record.Id);
                native[at+0x25]=EnemyCollisionMode.ArmosWarriorProtected;
                native[at+0x2a]=0;
                native[0xd00b]=(byte)_player.Position.Y;
                native[0xd00d]=(byte)_player.Position.X;
                native[0xd004]=1; native[0xd024]=0x80; native[0xd029]=1;
                native[0xd026]=native[0xd027]=6;
                native[0xd02a]=native[0xd02d]=0;
                native[_runtimeState.FieldAddress("wDisableLinkCollisionsAndMenu")]=0;
                native[_runtimeState.FieldAddress("wMenuDisabled")]=0;
                foreach (int protection in new[] {8,0})
                {
                    F1Set(_player,"_enemyInvincibilityFrames",(float)protection);
                    native[0xd02b]=(byte)protection;
                    native.ResolveLinkCollisions();
                    adapter.HandleLinkContact(_player);
                    var slot = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["enemy"][1];
                    bool expected=(native[at+0x2a]&0x80)!=0;
                    FailIf(expected!=(protection==0) || body.NativeHitPending!=expected ||
                        !slot.fields.TryGetValue("hit_pending",out var latch) || Convert.ToBoolean(latch)!=expected,
                        $"Armos contact with Link invincibility {protection}: native hit {expected}, clone latch {body.NativeHitPending}, " +
                        $"collision {body.CollisionEnabled}, Link gate {_player.PatchCollisionsEnabled}, " +
                        $"overlap {_player.OverlapsEnemyCollision(body.CollisionBounds)}, native var2a {native[at+0x2a]:x2}, " +
                        $"native Link invincibility {native[0xd02b]}, clone {_player.InvincibilityFrames}.");
                }
                // Restore an independent, already-admitted death fixture.
                body.ConsumeNativeHitStatus();
                _player.ClearInteractionKnockback(clearInvincibility:true);
                _player.WarpTo(new(24,152));
                _player.BeginCutsceneControl(owner:body);
            }
            // The common boss death handler toggles bit7 of the previous
            // visibility, not counter parity. Stage a lethal body with the
            // original collisionType still present and retain its physical slot.
            if (spec.Item1 == 11 && !fractional && !batched)
            {
                body.Health = 0; body.Visible = true;
                native[at+0x29] = 0; native[at+0x1a] = 0x82;
                native[at+0x24] = 0xf3; native[at+0x2a] = 0;
                for (int tick = 0; tick < 119; tick++)
                    StepGameplayUpdates(1, Vector2.Zero, batched: false, afterUpdate: () =>
                    {
                        native.Update(_entities.FrameCounter, _player.Position);
                        var captured = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["enemy"][1];
                        FailIf(body.Visible != ((native[at+0x1a] & 0x80) != 0) ||
                            body.Counter != native[at+6] || !captured.fields.TryGetValue("visible", out var visible) ||
                            Convert.ToBoolean(visible) != body.Visible,
                            $"Armos death flicker must toggle the retained visible bit, update {tick+1}.");
                    });
            }
            _entities.Clear();shield.Free();sword.Free();_player.EndCutsceneControl(body);
        }
    }
}
