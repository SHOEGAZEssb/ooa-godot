namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsTarmWallPreloadRom()
    {
        WithGameplayCheckpoint(OracleGame.Seasons, root =>
        {
            var s=root._seasonsGameplay!;
            foreach (var (id,season,flags,count) in new (int,int,byte,int)[]
                {(0x42,0,0,2),(0x42,3,0,2),(0x42,3,0x80,2),(0x52,0,0,1),(0x52,0,0x40,1)})
            {
                s.Save.SetRoomFlag(0,id,0xc0,false);
                if (flags!=0)s.Save.SetRoomFlag(0,id,flags);
                s.LoadRoom(id,season,group:0);
                var room=s.Room;
                var native=new BraceletRom(room,s.Link.PrecisePosition,0,0xff,game:OracleGame.Seasons);
                native.LoadSave(s.Save);
                native[0xcc49]=0;native[0xcc4c]=(byte)id;native[0xcc32]=(byte)season;
                native[0xcd00]=8;
                s.Memory.SetField("wRoomStateModifier",(byte)season);
                s.Memory.SetField("wScrollMode",8);
                var actors=s.Entities.EntityAdapters<SeasonsTarmRuinsPuzzle>().ToArray();
                FailIf(actors.Length!=count,"The original Tarm room must retain its source interaction count.");
                var slots=actors.Select(actor=>s.Entities.InteractionSlots.RequireIndex(actor)).ToArray();
                for(int i=0;i<actors.Length;i++)
                {
                    int at=0xd040+slots[i]*256;
                    for(int offset=0;offset<64;offset++)
                        native[at+offset]=s.Memory.ReadWramByte(at+offset);
                }
                native.AdvanceInteractions(s.FrameCounter);
                for(int i=0;i<actors.Length;i++)
                {
                    int at=0xd040+slots[i]*256;
                    actors[i].PrepareForScreenTransition([]);
                    FailIf(actors[i].Finished!=(native[at]==0) ||
                        s.Memory.ReadWramByte(at)!=native[at] ||
                        !actors[i].Finished && s.Memory.ReadWramByte(at+4)!=native[at+4],
                        $"Tarm {id:x2} season {season}, flags {flags:x2}, slot {at:x4}: incoming original slot lifetime differs.");
                }
            }

            // The winter statue has been moved onto its real target.
            // Compare the retained state-two interaction on the first
            // destination fade-in main visit of a native season reload.
            s.Save.SetRoomFlag(0,0x42,0xc0,false);
            s.LoadRoom(0x42,3,group:0);
            var app=new ApplicationValidationFixture(root);
            var wall=s.Entities.EntityAdapters<SeasonsTarmRuinsPuzzle>()
                .Single(actor=>s.Memory.ReadWramByte(0xd040+s.Entities.InteractionSlots.RequireIndex(actor)*256+0x0b)==0x80);
            int wallAddress=0xd040+s.Entities.InteractionSlots.RequireIndex(wall)*256;
            wall.PrepareForScreenTransition([]);
            s.Room.WritePackedLayoutWithoutCollision(0x55,0x9c);
            wall.UpdateFrame(new RoomEntityFrame(s.Link,s.FrameCounter,false,null),[]);
            FailIf(s.Memory.ReadWramByte(wallAddress+4)!=2,"The moved winter statue must enter the retained source state two.");
            var nativeReload=new BraceletRom(s.Room,s.Link.PrecisePosition,0,0xff,game:OracleGame.Seasons);
            nativeReload.LoadSave(s.Save);
            nativeReload[0xcc49]=0;nativeReload[0xcc4c]=0x42;nativeReload[0xcc32]=0;
            nativeReload[0xcd00]=1;nativeReload[0xc4ab]=7;
            for(int offset=0;offset<64;offset++)nativeReload[wallAddress+offset]=s.Memory.ReadWramByte(wallAddress+offset);
            nativeReload.AdvanceInteractions(s.FrameCounter);
            FailIf(nativeReload[wallAddress]!=0||(nativeReload[0xc742]&0x80)==0,
                "The original retained wall must delete and set its flag on the mode-seven arrival visit.");
            s.Memory.SetField("wRoomStateModifier",0);
            s.Memory.SetField("wcc4c",1);
            s.Transitions.BeginSeasonChange(s.Link);
            for(int i=0;i<160&&!s.Transitions.NativeArrivalPaletteOffset.HasValue;i++)
                app.StepHostUpdates(1,Vector2.Zero);
            FailIf(!s.Transitions.NativeArrivalPaletteOffset.HasValue,
                "The actual season reload must enter the destination palette thread.");
            if(!wall.Finished)app.StepLogicalUpdates(1,Vector2.Zero);
            FailIf(!wall.Finished||!s.Save.HasRoomFlag(0,0x42,OracleSaveData.RoomFlag80),
                "The retained seasonal wall must delete during the original destination fade-in.");
        });
    }
}
