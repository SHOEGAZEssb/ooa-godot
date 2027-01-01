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
        });
    }
}
