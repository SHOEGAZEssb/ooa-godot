namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsRootDungeonMinecartRom()
    {
        foreach(bool batched in new[]{false,true})
        {
            var root=StartSeasonsAfterImpa(batched);
            try
            {
                var s=root._seasonsGameplay!;var app=new ApplicationValidationFixture(root);
                // dungeon-entry/static initialization is verified separately.
                // Freeze hostiles while isolating this two-room vehicle handoff.
                StaticObjectState.LoadDungeon(s.Memory,1);s.DebugTravel(4,0x15);
                s.Memory.SetField("wDisabledObjects",4);s.Inventory.EquipA(0);s.Inventory.EquipB(0);
                s.Link.WarpTo(new(120,88));s.Link.Face(Vector2I.Up);app.Step(3,Vector2.Zero,batched:batched);
                var waiting=s.Entities.Entities<MinecartInteractionRoomEntity>().Single();
                FailIf(s.Entities.Entities<ZolCharacter>().Count!=4 || s.Entities.RoomEnemyCount!=4 ||
                    s.Entities.Entities<LightableTorchRoomEntity>().Count!=2 || s.Entities.Entities<MinibossPortal>().Count!=0 ||
                    waiting.Position!=new Vector2(120,40) || waiting.State!=1 || waiting.Direction!=0 ||
                    s.Room.Layout[0x07]!=0x7c || s.Collision.Collides(s.Link.Position),
                    "$4:15 must construct four Zols, two torches, closed north rail and its original stationary cart; the undefeated miniboss portal deletes.");
                int at=0xd040+s.Entities.InteractionSlots.RequireIndex(waiting)*0x100;
                var native=new BraceletRom(s.Room,s.Link.PrecisePosition,0,s.Inventory.ActiveRing,game:OracleGame.Seasons);
                native.LoadSave(s.Save);native.LoadDungeon(1);native.InitializeWalkingAnimation();
                native[0xd004]=0;native[0xd009]=unchecked((byte)s.Link.NativePlanarAngle);
                native[0xd010]=unchecked((byte)s.Link.NativePlanarSpeed);
                foreach(string field in new[]{"wActiveGroup","wActiveRoom","wScrollMode","wDisabledObjects","wLinkPushingDirection","wPushingAgainstTileCounter"})
                    native.SetNativeByte(s.Memory.FieldAddress(field),s.Memory.ReadField(field));
                native.SetNativeByte(s.Memory.FieldAddress("wActiveGroup"),4);
                native.SetNativeByte(s.Memory.FieldAddress("wActiveRoom"),0x15);
                native.SetNativeByte(at,1);native.SetNativeByte(at+1,0x16);
                native.SetNativeByte(at+0x0b,40);native.SetNativeByte(at+0x0d,120);
                native.SetNativeByte(at+0x16,0x80);native.SetNativeByte(at+0x17,0xcd);
                for(int offset=0;offset<128;offset++)native.SetNativeByte(0xcd80+offset,s.Memory.ReadWramByte(0xcd80+offset));
                native.AdvanceInteractions(s.Entities.FrameCounter);
                native.UpdateLinkItems(s.Entities.FrameCounter,0,interactions:true);
                native.ClearSounds();s.Sound.AttachPlayRequestAudit();s.Sound.ClearPlayRequestAudit();
                int update=0;bool compare=true,sawBoarding=false;
                void Step(int count,Vector2 input=default)=>app.Step(count,input,batched:batched,afterUpdate:()=>
                {
                    if(!compare)return;
                    native.UpdateLinkItems(s.Entities.FrameCounter,input==Vector2.Up?0x40:0,interactions:true);update++;
                    var captured = TasObjectSlots.Capture(root._gameplaySession!, s.Link, true).Slots["item"];
                    for (int page = 0xd7; page <= 0xdb; page++)
                        CompareMinecartCollisionTasSlot(captured[page - 0xd6], address => native[address], $"Seasons cart update {update}");
                    sawBoarding|=s.Link.MinecartJumpActive;
                    if (s.Link.MinecartJumpActive || s.Link.MinecartRideActive)
                        FailIf(s.Link.CaptureNativeItemChildPose().Angle != native[0xd009],
                            $"Seasons cart/update{update}: item child angle {s.Link.CaptureNativeItemChildPose().Angle:x2}/{native[0xd009]:x2}.");
                    if (s.Link.MinecartRideActive && native[0xd001] == SpecialObjectId.Link)
                        CompareNormalVehicleRiderGeometry(root._gameplaySession!, s.Link, address => native[address], $"Seasons cart/update{update}");
                    if (s.Link.MinecartRideActive && s.Link.NativeVehicleCollisionTypePublished)
                    {
                        var physical = TasObjectSlots.Capture(root._gameplaySession!, s.Link, true).Slots["special"][0];
                        FailIf(Convert.ToInt32(physical.fields["collision_type"]) != native[0xd024] ||
                            s.Link.KnockbackFrames != native[0xd02d],
                            $"Seasons cart/update{update}: true cart collision and recoil state differs.");
                        if (s.Link.NativeWallProbePublished)
                            FailIf(Convert.ToInt32(physical.fields["var33"]) != native[0xd033],
                                $"Seasons cart/update{update}: actual Link wall probe differs.");
                    }
                    if (s.Link.MinecartJumpActive)
                    {
                        byte nativeAir = native.ReadNativeByte(s.Memory.FieldAddress("wLinkInAir"));
                        FailIf(s.Memory.ReadField("wLinkInAir") != nativeAir,
                            $"Seasons cart/update{update}: minecart jump air flags {s.Memory.ReadField("wLinkInAir"):x2}/{nativeAir:x2}.");
                        if (nativeAir == 0x81)
                            FailIf(s.Link.LinkAnimationCounter != native[0xd020],
                                $"Seasons cart/update{update}: arming the hop must preserve Link's walk counter {s.Link.LinkAnimationCounter}/{native[0xd020]}.");
                    }
                    FailIf(s.Link.PrecisePosition!=new Vector2(native.Word(0xd00c)/256f,native.Word(0xd00a)/256f) ||
                        s.Link.ItemCreationZFixed!=unchecked((short)native.Word(0xd00e)),
                        $"Seasons cart/batch{batched}/update{update}: Link XYZ differs: {s.Link.PrecisePosition}/{s.Link.ItemCreationZFixed}; native{native.Word(0xd00c)/256f},{native.Word(0xd00a)/256f}/{unchecked((short)native.Word(0xd00e))}.");
                    foreach(int offset in new[]{0,1,4,8,9,0x0a,0x0b,0x0c,0x0d,0x0e,0x0f,0x10,0x20,0x21,0x22,0x23,0x30,0x31,0x32,0x35,0x36})
                        FailIf(s.Memory.ReadWramByte(0xd100+offset)!=native[0xd100+offset],
                            $"Seasons cart/update{update}: native D1 byte${offset:x2} differs: ${s.Memory.ReadWramByte(0xd100+offset):x2}/${native[0xd100+offset]:x2}.");
                    for(int offset=0;offset<128;offset++)FailIf(s.Memory.ReadWramByte(0xcd80+offset)!=native.ReadNativeByte(0xcd80+offset),
                        $"Seasons cart/update{update}: static byte${0xcd80+offset:x4} differs.");
                    FailIf(s.Sound.PlayRequestsFor(SoundId.SndMinecart)!=native.Sounds.Count(cue=>cue==SoundId.SndMinecart),
                        "Seasons mounted movement must consume the native sound countdown.");
                });
                for(int tick=0;tick<100&&!s.Link.MinecartRideActive;tick++)Step(1,Vector2.Up);
                FailIf(!s.Link.MinecartRideActive || !sawBoarding || s.Memory.ReadWramByte(0xcd80)!=0 ||
                    s.Entities.Entities<MinecartRoomEntity>().Count!=1 || s.Entities.EntityAdapters<MinecartCollisionRoomEntity>().Count()!=1,
                    "Pushing from the original platform must jump aboard D1, delete its static record and allocate independent ITEM$1d.");
                Step(8);
                FailIf(!s.Link.NativePlanarMotionPublished, "A stable minecart ride must retain the preceding authoritative Link motion bytes.");
                s.Memory.SetField("wScrollMode",8); native.SetNativeByte(s.Memory.FieldAddress("wScrollMode"),8);
                Step(1);
                var scrollBody = TasObjectSlots.Capture(root._gameplaySession!,s.Link,true).Slots["special"][0].fields;
                foreach (var (field,offset) in new (string,int)[] { ("visible_flags",0x1a),("collision_type",0x24),("var33",0x33) })
                    FailIf(!scrollBody.TryGetValue(field,out var value) || Convert.ToInt32(value)!=native[0xd000+offset],
                        $"Seasons mounted scroll source must retain {field}.");
                s.Memory.SetField("wScrollMode",1); native.SetNativeByte(s.Memory.FieldAddress("wScrollMode"),1);

                var body=s.Entities.Entities<MinecartRoomEntity>().Single();
                // declare a reversed native cart on the same original rail to
                // exercise platform return without a whole-dungeon cart route.
                ((INativeSpecialObjectRoomEntity)body).NativeSpecialObjectPosition=new(120,24);
                s.Memory.SetWramByte(0xd108,2);s.Memory.SetWramByte(0xd109,0x10);s.Memory.SetWramByte(0xd130,2);
                native.Word(0xd10a,24*256);native.Word(0xd10c,120*256);native[0xd108]=2;native[0xd109]=0x10;native[0xd130]=2;
                bool heldLanding = false;
                for (int tick = 0; tick < 100 && (s.Link.MinecartRideActive || s.Link.MinecartJumpActive); tick++)
                {
                    int air = native.ReadNativeByte(s.Memory.FieldAddress("wLinkInAir"));
                    bool lands = !heldLanding && (air & 0x80) != 0 && (short)native.Word(0xd014) > 0 &&
                        (short)native.Word(0xd00e) + (short)native.Word(0xd014) >= 0;
                    Step(1, lands ? Vector2.Up : Vector2.Zero);
                    if (lands)
                    {
                        heldLanding = true;
                        FailIf(s.Link.MinecartJumpActive || native.ReadNativeByte(s.Memory.FieldAddress("wLinkInAir")) != 0 ||
                            s.Link.LinkAnimationCounter != native[0xd020],
                            "Seasons must run Link's ground animation on the same visit as a minecart landing with Up held.");
                    }
                }
                FailIf(!heldLanding, "Seasons must exercise held input on the cart landing update.");
                Step(3);
                FailIf(s.Link.MinecartRideActive || s.Link.MinecartJumpActive || s.Memory.ReadWramByte(0xcd80)!=3 ||
                    s.Entities.Entities<MinecartInteractionRoomEntity>().Count!=1 || s.Entities.Entities<MinecartRoomEntity>().Count!=0 ||
                    s.Entities.EntityAdapters<MinecartCollisionRoomEntity>().Count()!=0 || s.Collision.Collides(s.Link.Position),
                    "Returning to platform$37 must restore one static INTERAC$16, retire D1/ITEM$1d and land Link on original floor.");
                compare=false;
                for(int tick=0;tick<120&&!s.Link.MinecartRideActive;tick++)Step(1,Vector2.Up);
                FailIf(!s.Link.MinecartRideActive,"The same cart must admit another real boarding action after dismount.");
                body=s.Entities.Entities<MinecartRoomEntity>().Single();
                var collision=s.Entities.EntityAdapters<MinecartCollisionRoomEntity>().Single();
                int collisionSlot=s.Entities.DynamicItemSlotOf(collision);
                for(int tick=0;tick<100&&!s.Scrolling;tick++)Step(1);
                FailIf(!s.Scrolling || s.RoomId!=0x0f || s.Entities.Entities<KeeseCharacter>().Count!=5,
                    "The ridden cart must open $4:15's north minecart door and follow the imported neighbor into $4:0f.");
                var incoming=s.Entities.Entities<KeeseCharacter>().ToArray();var positions=incoming.Select(enemy=>enemy.Position).ToArray();
                Step(8);
                FailIf(!s.Scrolling || !incoming.Select(enemy=>enemy.Position).SequenceEqual(positions),
                    "Destination Keese must remain frozen while the persistent cart and collision ITEM scroll.");
                for(int tick=0;tick<120&&s.Scrolling;tick++)Step(1);
                for(int tick=0;tick<90&&s.RoomId==0x0f&&s.Room.Layout[0xa7]!=0x7e;tick++)Step(1);
                FailIf(s.Scrolling || s.RoomId!=0x0f || !s.Link.MinecartRideActive ||
                    !ReferenceEquals(body,s.Entities.Entities<MinecartRoomEntity>().Single()) || collision.Finished ||
                    s.Entities.DynamicItemSlotOf(collision)!=collisionSlot || s.Room.Layout[0xa7]!=0x7e ||
                    s.Entities.Entities<DungeonSwitchRoomEntity>().Count!=1 || s.Entities.Entities<SwitchTileTogglerRoomEntity>().Count!=1,
                    $"Arrival must retain D1/ITEM, close the cleared entry rail and construct the switch/track consumer: room${s.RoomId:x2}, scroll{s.Scrolling}, ride{s.Link.MinecartRideActive}, same{ReferenceEquals(body,s.Entities.Entities<MinecartRoomEntity>().Single())}, item{collision.Finished}/{s.Entities.DynamicItemSlotOf(collision):x2}/{collisionSlot:x2}, door${s.Room.Layout[0xa7]:x2}, switch{s.Entities.Entities<DungeonSwitchRoomEntity>().Count}, rail{s.Entities.Entities<SwitchTileTogglerRoomEntity>().Count}, Link{s.Link.Position}, cart{body.Position}.");
            }
            finally {root.Free();}
        }
    }
}
