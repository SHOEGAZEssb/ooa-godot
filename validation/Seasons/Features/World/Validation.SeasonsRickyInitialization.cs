
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsRickyInitializationCheckpoint() => WithGameplayCheckpoint(OracleGame.Seasons, CheckSeasonsRickyInitialization);

    private static void CheckSeasonsRickyInitialization(FrontendValidationRoot root,bool batched)
    {
        var rooms=root._gameplaySession!.Rooms;var save=rooms.SaveData;
        var memory=rooms.RuntimeState;var entities=root._seasonsGameplay!.Entities;
        var player=root._scene.Player;var inventory=player.Inventory;var app=new ApplicationValidationFixture(root);
        int oldGroup=rooms.ActiveGroup,oldRoom=rooms.CurrentRoom.Id,oldAnimal=inventory.AnimalCompanion;
        int oldA=inventory.EquippedA,oldB=inventory.EquippedB;
        byte oldFlags=save.ReadField("wRickyState");
        void Clear()
        {
            entities.Clear();player.ClearNativeItemParents();CompanionRuntimeState.ForgetRemembered(memory);
            for(int at=0xd100;at<0xd140;at++)memory.SetWramByte(at,0);
            memory.SetField("wLinkObjectIndex",0xd0);memory.SetField("wDisabledObjects",0);memory.SetField("wMenuDisabled",0);
            memory.SetField("wDisableScreenTransitions",0);memory.SetField("wWarpsDisabled",0);memory.SetField("wDisableWarpTiles",0);
        }
        void CheckInteractionOverlap(Vector2 linkPosition)
        {
            // from north of Ricky, his waiting state selects bucket 0, the
            // same fixed priority as INTERAC_PUFF ($05) in breakTileDebris.s.
            Vector2 overlap = linkPosition + Vector2.Down * 16;
            player.WarpTo(linkPosition);
            save.WriteField("wRickyState", 0x80);
            // allocate the puff first so creation order alone would put Ricky in front.
            var puff = entities.Spawn<StationaryDebrisEffect>(new PuzzlePuffSpawn(overlap, SoundId.MusNone));
            entities.Spawn(new RickyCompanionSpawn(overlap, ObjectDirection.Down, 0, rooms.CurrentRoom.Id));
            app.Step(3, Vector2.Zero, batched: batched);

            var ricky = entities.Entities<RickyCompanionRoomEntity>().Single();
            FailIf(!puff.IsVisibleInTree() || !ricky.IsVisibleInTree() || puff.Position != overlap ||
                ricky.GlobalPosition != puff.GlobalPosition || ricky.GetParent() != puff.GetParent(),
                "Seasons $0:97 must have visible, overlapping Ricky and INTERAC_PUFF siblings.");
            FailIf((memory.ReadWramByte(0xd11a) & 3) != 0 ||
                puff.ZIndex != ObjectDrawPriority.FixedHighPriorityZIndex || ricky.ZIndex != puff.ZIndex,
                $"Seasons $0:97 expected a bucket-0 tie: Ricky visible=${memory.ReadWramByte(0xd11a):x2}, Ricky/puff Z={ricky.ZIndex}/{puff.ZIndex}.");
            FailIf(puff.GetIndex() <= ricky.GetIndex(),
                "Seasons $0:97 INTERAC_PUFF must draw in front of Ricky when their sprites overlap at equal priority.");
        }
        try
        {
            Clear();root._seasonsGameplay.DebugTravel(0,0x97);Clear();
            var room=rooms.CurrentRoom;
            Vector2 point=(from y in Enumerable.Range(1,room.HeightInTiles-2)
                from x in Enumerable.Range(1,room.WidthInTiles-2)
                let p=new Vector2(x*16+8,y*16+8)
                where Enumerable.Range(-6,31).All(dy=>Enumerable.Range(-6,13).All(dx=>
                    !room.IsSolid(p+new Vector2(dx,dy))&&room.GetTerrainInfo(p+new Vector2(dx,dy)).Hazard==HazardType.None))
                select p).First();
            CheckInteractionOverlap(point);
            foreach(var (flags,assigned) in new (int,bool)[]{(0x80,true),(0x80,false),(0,true),(0,false),(0x20,true),(0x40,true),(0x60,false)})
            {
                Clear();save.WriteField("wRickyState",(byte)flags);inventory.AssignAnimalCompanion(assigned?0x0b:0x0d);
                inventory.EquipA(0);inventory.EquipB(0);
                player.WarpTo(point+new Vector2(0,24));player.Face(Vector2I.Up);player.ResetEnemyInvincibility();
                entities.Spawn(new RickyCompanionSpawn(point,2,0,room.Id));
                var native=new BraceletRom(room,player.PrecisePosition,0,0xff,game:OracleGame.Seasons);
                native.LoadSave(save);native.InitializeWalkingAnimation();
                native[0xd01a] = 0xc1; // ordinary Link after linkState0.
                for(int at=0xd100;at<0xd140;at++)native[at]=memory.ReadWramByte(at);
                var sounds=root._sound.AttachPlayRequestAudit();int updates=0;
                void Write(int address,byte value){memory.SetWramByte(address,value);native[address]=value;}
                void Step(int count=1, bool walkNorth=false)=>app.Step(count,walkNorth ? Vector2.Up : Vector2.Zero,batched:batched,afterUpdate:()=>
                {
                    native.UpdateLinkItems(entities.FrameCounter,walkNorth ? 0x40 : 0);
                    string context=$"Seasons Ricky/flags${flags:x2}/assigned{assigned}/batch{batched}/update{++updates}";
                    if (entities.Entities<RickyCompanionRoomEntity>().SingleOrDefault() is { } ricky)
                        CompareCompanionDrawOrder(ricky, player, native[0xd11a], native[0xd01a], context);
                    for(int at=0xd100;at<0xd140;at++)
                        FailIf(memory.ReadWramByte(at)!=native[at],context+$": byte${at:x4} runtime${memory.ReadWramByte(at):x2}/native${native[at]:x2}.");
                    FailIf(memory.ReadField("wDisabledObjects")!=native[0xcc8a] || memory.ReadField("wMenuDisabled")!=native[0xcc02],
                        context+": native input masks differ.");
                    FailIf(player.CompanionRideActive!=(native[0xcc2c]==0xd1) ||
                        player.Position!=new Vector2(native[0xd00d],native[0xd00b]),context+": Link handoff differs.");
                    FailIf(!sounds.Requests.SequenceEqual(native.Sounds),context+": ordered cues differ.");
                });
                Step();
                bool ordinary=(flags&0x80)!=0;
                FailIf(memory.ReadWramByte(0xd104)!=(ordinary?1:0x0a),
                    "Seasons rickyState0 must ignore Ages quest bits $20/$40 and animal assignment.");
                Step(48);
                if (ordinary)
                {
                    for (int i = 0; i < 32 && native[0xd104] == 1; i++)
                        Step(walkNorth: true);
                    FailIf(native[0xd104] != 3 || player.Position.Y <= point.Y,
                        "Seasons Link must start the ordinary pouch jump from south of Ricky.");
                    Step(35);
                    FailIf(!player.CompanionRideActive, "The south-side pouch jump must finish in Ricky's riding state.");
                    continue;
                }
                // isolate the special-object update from the North Horon interaction.
                Write(0xd103,1);Step(44);
                FailIf(!player.CompanionRideActive || player.CompanionJumpActive ||
                    entities.Entities<RickyCompanionRoomEntity>().Count!=1,
                    "Seasons Ricky must finish native force mounting in the same D1 slot and shared body.");
            }
        }
        finally
        {
            Clear();save.WriteField("wRickyState",oldFlags);inventory.AssignAnimalCompanion(oldAnimal);
            inventory.EquipA(oldA);inventory.EquipB(oldB);
            root._seasonsGameplay.DebugTravel(oldGroup,oldRoom);entities.Clear();
        }
    }
}
