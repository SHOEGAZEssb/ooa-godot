namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsExplorersCryptPoeRom()
    {
        WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
        {
            var s=root._seasonsGameplay!;
            var app=new ApplicationValidationFixture(root);
            foreach (int kind in new[]{PoeSisterCharacter.FirstId,PoeSisterCharacter.SecondId,0})
            {
                bool paired=kind==0;
                s.Save.SetRoomFlag(5,0x42,OracleSaveData.RoomFlag80,false);
                if (paired) s.DebugTravel(5,0x42);
                else
                {
                    s.LoadRoom(0x42,0,spawn:false,group:5);
                    Vector2 position=kind==PoeSisterCharacter.FirstId?new(200,72):new(120,88);
                    var source=new EnemyCombatSourceDescriptor(s.Room.AssetRoot,kind,0,
                        ObjectCollisionDatabase.For(s.Room.AssetRoot).EnemyMode(kind),0,0,"scripts2.explorersCrypt_PoeSister");
                    FailIf(s.Entities.TryAllocateEnemy(_=>new PoeSisterRoomEntity(
                        new PoeSisterCharacter(s,s.Room,new LightableTorchState(),position,kind,0),source,s),nativeEnabled:1)==null,
                        "Original Poe allocation failed.");
                }
                s.Link.WarpTo(new(120,136));
                s.Link.BeginCutsceneControl();
                s.Entities.DisableLinkCollisionsAndMenu();
                var world=s.Entities;
                var slots=world.EnemySlots.OccupiedSlots().Where(e=>e.Entity.Node is PoeSisterCharacter).ToArray();
                FailIf(slots.Length!=(paired?2:1),"Expected original Poe slot allocation.");
                var native=SharedNativeEnemyReference(s.Rooms,s.Link,kind==0?PoeSisterCharacter.SecondId:kind);
                native.LoadDungeon(7);native[0xcc49]=5;native[0xcc4c]=0x42;native[0xcd00]=1;
                if (paired) native.ParseObjectAddress(0x78e6);
                else
                {
                    int at=0xd080+slots[0].Index*256;
                    native[at]=1;native[at+1]=(byte)kind;native[at+2]=0;
                    native[at+11]=(byte)(kind==PoeSisterCharacter.FirstId?72:88);native[at+13]=(byte)(kind==PoeSisterCharacter.FirstId?200:120);
                }
                var seed=world.Random.CaptureState();
                native[0xff94]=seed.Rng1;native[0xff95]=seed.Rng2;
                native.SetNativeByte(s.Memory.FieldAddress("wNumEnemies"),(byte)slots.Length);
                var states=new HashSet<int>();
                for(int tick=0;tick<(paired?500:180);tick++)
                {
                    if(tick==6){s.Memory.SetField("wcc93",0);native[0xccad]=0;}
                    native[0xffa8]=(byte)(-(int)world.ToScreen(Vector2.Zero).Y);
                    native[0xffaa]=(byte)(-(int)world.ToScreen(Vector2.Zero).X);
                    native[0xffae]=native[0xd00b]=(byte)s.Link.Position.Y;
                    native[0xffaf]=native[0xd00d]=(byte)s.Link.Position.X;
                    var before=slots.ToDictionary(pair=>pair.Index,pair=>{
                        int at=0xd080+pair.Index*256;
                        var actor=(PoeSisterCharacter)pair.Entity.Node;
                        return $"enabled {native[at]:x2}, hit {native[at+0x2a]:x2}/{actor.NativeHitPending}, knockback {native[at+0x2d]:x2}, stun {native[at+0x2e]:x2}, inv {native[at+0x2b]:x2}/{actor.InvincibilityCounter:x2}, text {native[0xcba0]:x2}/{s.Dialogue.IsOpen}, mask {native.ReadNativeByte(0xcca4):x2}, torches {native.ReadNativeByte(0xcca9):x2}, native phase {native[at+0x38]:x2}";});
                    app.Step(1,Vector2.Zero,batched:batched);
                    native.AdvanceEnemies(world.FrameCounter);native.AdvanceParts();native.AdvancePaletteThread();
                    foreach(var slot in slots)
                    {
                        int at=0xd080+slot.Index*256;
                        var actor=(PoeSisterCharacter)slot.Entity.Node;
                        Vector2 xy=new(native.Word(at+12)/256f,native.Word(at+10)/256f);
                        FailIf(actor.Id!=native[at+1]||actor.SubId!=native[at+2]||
                            actor.State!=native[at+4]||actor.Counter!=native[at+6]||
                            actor.Position!=xy||actor.Health!=native[at+0x29]||
                            actor.Mode!=native[at+0x25]||actor.NativeCollisionEnabled!=((native[at+0x24]&0x80)!=0)||
                            actor.Visible!=((native[at+0x1a]&0x80)!=0),
                            $"Poe {kind:x2} update {tick}, actor {actor.Id:x2}: state {actor.State}/{native[at+4]}, counter {actor.Counter}/{native[at+6]}, XY {actor.Position}/{xy}, health {actor.Health}/{native[at+0x29]}, mode {actor.Mode:x2}/{native[at+0x25]:x2}, collision {actor.NativeCollisionEnabled}/{(native[at+0x24]&0x80)!=0}, visible {actor.Visible}/{(native[at+0x1a]&0x80)!=0}.");
                        if(tick>0)
                            FailIf(SomariaPrivate<int>(actor,"_heightPhase")!=native[at+0x38],
                                $"Poe {kind:x2} actor {actor.Id:x2} phase at {tick}: {SomariaPrivate<int>(actor,"_heightPhase"):x2}/{native[at+0x38]:x2}, state {actor.State}, animation {actor.AnimationParameter:x2}/{native[at+0x21]:x2}, hit {actor.NativeHitPending}/{native[at+0x2a]:x2}, disabled {s.DisabledObjects:x2}/{native.ReadNativeByte(0xcca4):x2}; before: {before[slot.Index]}.");
                        if(tick>0)
                            FailIf(actor.ZHigh!=unchecked((sbyte)native[at+0x0f]),$"Poe {kind:x2} actor {actor.Id:x2} at {tick}, state {actor.State}, height {actor.ZHigh}/{unchecked((sbyte)native[at+0x0f])}, phase {SomariaPrivate<int>(actor,"_heightPhase"):x2}/{native[at+0x38]:x2}, hit {actor.NativeHitPending}/{native[at+0x2a]:x2}, native warp {native.ReadNativeByte(0xcc67):x2}.");
                        states.Add(actor.State);
                    }
                    var rng=world.Random.CaptureState();
                    FailIf(rng.Rng1!=native[0xff94]||rng.Rng2!=native[0xff95],
                        $"Poe {kind:x2} RNG at {tick}: {rng.Rng1:x2}{rng.Rng2:x2}/{native[0xff94]:x2}{native[0xff95]:x2}.");
                    if(s.Dialogue.IsOpen)
                    {
                        FailIf(native[0xcba0]==0, "Original Poe dialogue timing differs.");
                        s.Dialogue.Close();native[0xcba0]=0;
                    }
                }
                FailIf(!states.Contains(11)||!states.Contains(12)||!(states.Contains(13)||paired&&states.Contains(15)),
                    $"Poe {kind:x2} must reach native disappearance and reappearance states; observed {string.Join(",", states.Order())}.");
            }
        });
    }
}
