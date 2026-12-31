namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateAgesKingMoblinBraceletThrowRom()
    {
        foreach (bool batched in new[] { false, true })
        foreach (bool explodeInFlight in new[] { false, true })
        {
            ReinitializeGameplayForValidation();
            LoadValidationRoom(2, 0xaf);
            var template = _entities.Entities<KingMoblinBoss>().Single();
            var parent = new KingMoblinBoss();
            parent.Initialize(template.World, new(80, 32));
            _entities.Clear();
            _player.WarpTo(new(80, 89)); _player.Face(Vector2I.Up);
            _inventory.EquipA(0); _inventory.EquipB(0);
            var actor = new KingMoblinBomb();
            actor.Initialize(parent, null);
            var adapter = new KingMoblinBombRoomEntity(actor);
            F1Parts.Bind(adapter, 0); _entities.AddEntity(adapter);
            // Declare the original stationary, lit large bomb before pickup.
            F1Set(actor, "<State>k__BackingField", 4);
            F1Set(actor, "<Fuse>k__BackingField", 120);
            // A previous boss throw left a nonzero PART angle; only the
            // reserved ITEM's admitted state-zero visit may overwrite it.
            F1Set(actor, "_angle", ObjectAngle.Down);
            actor.Position = new(80, 83.625f);
            FailIf(!_entities.TryUseBracelet(_player, Vector2I.Zero), "Grounded King Moblin bomb must be liftable.");
            // The held PART retains its fractional Y; ITEM C starts cleared.
            F1Set(actor, "_motion", new CarriedObjectMotion(actor.Position) { ZFixed = -14 * 256 });
            Vector2 start = actor.Position;
            var native = new BraceletRom(_currentRoom, _player.PrecisePosition, ObjectDirection.Up, 0xff);
            native.LoadSave(_saveData);
            native[0xcd00] = 1;
            const int part = 0xd0c0, child = 0xdc00;
            native[part] = 3; native[part+1] = 0x3f;
            FailIf(F1Parts.ReadPublishedEnabled(adapter) != native[part],
                "The actual bracelet grab must publish the original retained PART enabled byte.");
            native[part+4] = 2; native[part+5] = 2;
            native[part+6] = 120; native[part+9] = ObjectAngle.Down; native[part+0x1a] = 0xc1;
            native.Word(part+10,(int)(start.Y*256)); native.Word(part+12,(int)(start.X*256));
            native.Word(part+14,-14*256);
            native.Word(part+0x16,0xd080); native[0xd0a9] = 6;
            // Declared parent release handoff; the native ITEM state-zero visit
            // chooses initial velocity and offset, then executes the same bounce handler.
            native[child]=1; native[child+1]=ItemId.Bracelet;
            native[child+9]=ObjectAngle.Up; native[child+0x38]=0;
            native.Word(child+0x18,part);
            native.Word(child+10,(int)start.Y*256); native.Word(child+12,(int)start.X*256);
            native.Word(child+14,-14*256);
            // itemCreateChildWithID zeroes low coordinate bytes.
            native[child+10]=native[child+12]=0;
            FailIf(!_entities.TryUseBracelet(_player,Vector2I.Up), "Held bomb did not release its real reserved child.");
            FailIf(actor.NativeAngle != native[part+9], "Release alone must retain the previous PART angle until the ITEM visit.");
            _player.BeginCutsceneControl();
            var motion=actor.ReservedThrow!;
            int visits=0;
            while(native[child]!=0 && visits++<100)
            {
                if (explodeInFlight && visits == 5)
                {
                    // The lit fuse expires during the PART visit, after ITEM C.
                    F1Set(actor, "<Fuse>k__BackingField", 0);
                    F1Set(actor, "<Flashes>k__BackingField", 9);
                    F1Set(actor, "_flashLimit", 10);
                    actor.Animation.SetParameter(1);
                    native[part+6]=0; native[part+7]=9; native[part+0x21]=1; native[part+0x32]=10;
                }
                StepGameplayUpdates(1,Vector2.Zero,batched:batched,afterUpdate:() =>
                {
                    native[0xcc00]=(byte)_entities.FrameCounter;
                    native.Update(updateParts:true);
                    FailIf(F1Parts.ReadPublishedEnabled(adapter) != native[part],
                        $"King Moblin release visit {visits}: original PART retention differs.");
                    FailIf(actor.NativeAngle != native[part+9],
                        $"King Moblin release visit {visits}: related PART angle {actor.NativeAngle}/{native[part+9]}.");
                    FailIf(motion.Active!=(native[child]!=0) || actor.State!=native[part+4] ||
                        actor.Position!=new Vector2(native.Word(part+12),native.Word(part+10))/256 ||
                        actor.ZFixed!=unchecked((short)native.Word(part+14)),
                        $"King Moblin release visit {visits}: related PART state/XYZ {actor.State}/{native[part+4]}, {actor.Position}/{new Vector2(native.Word(part+12),native.Word(part+10))/256}, Z {actor.ZFixed}/{unchecked((short)native.Word(part+14))}, active {motion.Active}/{native[child]!=0}.");
                    if (explodeInFlight && visits == 5)
                        FailIf(actor.State != 5 || !motion.Active, "Exploding PART keeps ITEM C until the next original item visit.");
                    if(motion.Active)
                        FailIf(motion.Position!=new Vector2(native.Word(child+12),native.Word(child+10))/256 ||
                            motion.ZFixed!=unchecked((short)native.Word(child+14)) ||
                            motion.SpeedZ!=unchecked((short)native.Word(child+0x14)) ||
                            motion.Angle!=native[child+9] || motion.Speed!=native[child+0x10],
                            $"King Moblin release visit {visits}: ITEM C motion {motion.Position}/{new Vector2(native.Word(child+12),native.Word(child+10))/256}, Z {motion.ZFixed}/{unchecked((short)native.Word(child+14))}, speed {motion.Speed}/{native[child+0x10]}, velocity {motion.SpeedZ}/{unchecked((short)native.Word(child+0x14))}.");
                });
            }
            FailIf(motion.Active || (explodeInFlight ? actor.State != 5 || visits != 6 : actor.State != 4 || visits < 30),
                "Thrown bomb must retire its reserved child on the original bounce or post-explosion visit.");
            _entities.Clear(); parent.Free(); _player.EndCutsceneControl();
        }
    }
}
