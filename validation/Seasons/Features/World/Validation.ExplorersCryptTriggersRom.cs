namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsExplorersCryptTriggersRom()
    {
        WithGameplayCheckpoint(OracleGame.Seasons, root =>
        {
            var s=root._seasonsGameplay!;
            foreach(var presses in new byte[][]{[4,0x85,0xc7],[1,3,7]})
            {
                s.Save.SetRoomFlag(5,0x3e,OracleSaveData.RoomFlag80,false);
                s.LoadRoom(0x3e,0,spawn:false,group:5);
                var room=s.Room;
                var source=new NativeObjectInstruction(0,0,2,false,0,0x6b,0x23,0x58,0xc8,0,0,0,0,
                    "interactionCode6bSubid23");
                var actor=new SeasonsDungeonOrderedTrigger(s,source,room);
                s.Entities.AddEntity(actor);
                int slot=s.Entities.InteractionSlots.RequireIndex(actor), address=0xd040+slot*256;
                var native=new BraceletRom(room,s.Link.PrecisePosition,0,0xff,game:OracleGame.Seasons);
                native.LoadSave(s.Save);
                native[0xcc49]=5;native[0xcc4c]=0x3e;native[0xcd00]=1;
                for(int offset=0;offset<64;offset++)native[address+offset]=s.Memory.ReadWramByte(address+offset);
                var frame=new RoomEntityFrame(s.Link,s.FrameCounter,false,null);
                void Compare()
                {
                    FailIf(actor.Finished!=(native[address]==0)||s.Entities.ActiveTriggers!=native[0xccba] ||
                        !actor.Finished&&(s.Memory.ReadWramByte(address+4)!=native[address+4]||
                        s.Memory.ReadWramByte(address+6)!=native[address+6])||
                        s.Save.HasRoomFlag(5,0x3e,OracleSaveData.RoomFlag80)!=((native[0xca3e]&0x80)!=0),
                        "Explorer's Crypt ordered buttons differ in original trigger/state/countdown/flag.");
                }
                foreach(byte press in presses)
                {
                    s.Entities.WriteActiveTriggers(press);native[0xccba]=press;
                    actor.UpdateFrame(frame,[]);native.AdvanceInteractions(s.FrameCounter);Compare();
                }
                for(int i=0;i<30;i++)
                {actor.UpdateFrame(frame,[]);native.AdvanceInteractions(s.FrameCounter);Compare();}
                FailIf(!actor.Finished||s.Save.HasRoomFlag(5,0x3e,OracleSaveData.RoomFlag80)!=(presses[0]==4),
                    "The original ordered button puzzle must reward only the correct sequence.");
                if(presses[0]==4)
                    FailIf(room.GetPackedStorageMetatile(0x5c)!=native[0xcf5c],
                        "The original ordered button puzzle must publish its open tile.");
            }

            // The four-orb subtype is a native stateless translator.
            s.LoadRoom(0x4b,0,spawn:false,group:5);
            var orbSource=new NativeObjectInstruction(0,0,2,false,0,0x6b,0x24,0,0,0,0,0,0,
                "interactionCode6bSubid24");
            var orb=new SeasonsDungeonOrderedTrigger(s,orbSource,s.Room);
            s.Entities.AddEntity(orb);
            var rom=new LinkCollisionRom(game:OracleGame.Seasons);
            int orbSlot=s.Entities.InteractionSlots.RequireIndex(orb), at=0xd040+orbSlot*256;
            for(int offset=0;offset<64;offset++)rom[at+offset]=s.Memory.ReadWramByte(at+offset);
            for(int value=0;value<32;value++)
            {
                s.Memory.SetField("wToggleBlocksState",(byte)value);rom[0xcc31]=(byte)value;
                orb.UpdateFrame(default,[]);rom.Call(0x673e,bank:9,objectPage:at>>8,objectOffset:0x40);
                FailIf(s.Entities.ActiveTriggers!=rom[0xccba]||s.Memory.ReadWramByte(at+4)!=rom[at+4],
                    $"Four-orb state {value:x2}: source trigger translation differs.");
            }
        });
    }
}
