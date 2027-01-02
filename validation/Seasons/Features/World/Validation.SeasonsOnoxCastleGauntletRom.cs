namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsOnoxCastleGauntletRom()
    {
        var root=StartSeasonsAfterImpa(false);
        try
        {
            var s=root._seasonsGameplay!;
            var app=new ApplicationValidationFixture(root);
            foreach(int room in new[]{0x90,0x92,0x93,0x94,0x95,0x96,0x97,0x98})
            {
                s.Inventory.RefillHealth();s.DebugTravel(5,room);
                FailIf(s.Rooms.CurrentDungeonIndex!=9,$"Onox Castle ${room:x2}: incorrect dungeon mapping.");
                app.Step(12,Vector2.Zero);
                if(room==0x94)
                    FailIf(s.Entities.Entities<FloormasterCharacter>().Single().ChildSubId!=3,"Onox Castle native fast Floormaster spawns child subid $03.");
                if(room==0x92)
                    FailIf(s.Entities.Entities<ItemDropProducer>().Count!=14,"Onox supply room must allocate its fourteen original drop producers.");
                if(room is 0x96 or 0x98)
                    FailIf(s.Entities.Entities<FlyingTileSpawnerRoomEntity>().Single().NativeSubId!=(room==0x96?2:3),"Onox Castle flying-tile layout mismatch.");
            }
            // Exercise the real $20 scripts in their actual rooms, comparing
            // the room flags after the source's checknoenemies condition.
            foreach(int room in new[]{0x93,0x94,0x95,0x97})
            {
                for(int r=0x93;r<=0x95;r++)
                {
                    s.Save.SetRoomFlag(5,r,0x40,room==0x97);
                    s.Save.SetRoomFlag(5,r,OracleSaveData.RoomFlagItem);
                }
                s.DebugTravel(5,room);
                s.Memory.SetField("wDisabledObjects",4);
                var script=s.Entities.InteractionSlots.OccupiedSlots().Single(slot=>slot.Entity is SeasonsDungeonScriptRoomEntity);
                int at=0xd040+script.Index*256;
                var native=new BraceletRom(s.Room,s.Link.Position,0,0xff,game:OracleGame.Seasons);
                native.LoadDungeon(9);native.LoadSave(s.Save);
                native[0xcc49]=5;native[0xcc4c]=(byte)room;native[0xcd00]=1;
                foreach(int offset in new[]{0,1,2,11,13})native[at+offset]=s.Memory.ReadWramByte(at+offset);
                if(room!=0x97)FailIf(s.Entities.RoomEnemyCount==0,$"Onox gauntlet ${room:x2}: no counted enemies.");
                for(int tick=0;tick<24;tick++)
                {
                    if(tick==4)s.Entities.SetNativeRoomEnemyCount(0);
                    native.SetNativeByte(s.Memory.FieldAddress("wNumEnemies"),(byte)s.Entities.RoomEnemyCount);
                    native.AdvanceInteractions(s.FrameCounter);app.Step(1,Vector2.Zero);
                    for(int r=0x93;r<=0x95;r++)
                        FailIf(s.Save.GetRoomFlags(5,r)!=native[0xca00+r],$"Onox script ${room:x2} tick {tick}: room ${r:x2} flags {s.Save.GetRoomFlags(5,r):x2}/{native[0xca00+r]:x2}.");
                }
                if(room==0x97)
                    FailIf(Enumerable.Range(0x93,3).Any(r=>s.Save.HasRoomFlag(5,r,0x40)||!s.Save.HasRoomFlag(5,r,OracleSaveData.RoomFlagItem)),"The entrance must reset exactly the three clear flags.");
                else
                    FailIf(!s.Save.HasRoomFlag(5,room,0x40),$"Onox gauntlet ${room:x2} did not set its clear flag.");
                s.Memory.SetField("wDisabledObjects",0);
            }
        }
        finally {root.Free();}
    }
}
