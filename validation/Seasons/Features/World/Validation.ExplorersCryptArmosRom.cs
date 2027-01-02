namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsExplorersCryptArmosRom()
    {
        WithGameplayCheckpoint(OracleGame.Seasons,root=>
        {
            var s=root._seasonsGameplay!;
            s.LoadRoom(0x35,0,spawn:false,group:5);
            s.Link.WarpTo(new(120,144));
            var room=s.Room;
            var instruction=new NativeObjectInstruction(0,0,2,false,0,0x66,0,0x58,0x78,0,0,0,0,
                "interactionCode66");
            var parent=new SeasonsArmosButtonPuzzle(s,instruction,room);
            s.Entities.AddEntity(parent);
            int parentIndex=s.Entities.InteractionSlots.RequireIndex(parent);
            int at=0xd040+parentIndex*256;
            var native=new BraceletRom(room,s.Link.Position,0,0xff,game:OracleGame.Seasons);
            native[0xcc49]=5;native[0xcc4c]=0x35;native[0xcd00]=1;
            for(int offset=0;offset<64;offset++)native[at+offset]=s.Memory.ReadWramByte(at+offset);
            native.SetResidentObjectGraphics(1,InteractionGraphicsHeaders.For(room.AssetRoot).Get(0x66,1));
            parent.UpdateFrame(default,[]);native.AdvanceInteractions(s.FrameCounter);
            foreach(byte position in new byte[]{0x35,0x37,0x39,0x55,0x59,0x75,0x77,0x79,0x17,0x3b,0x5b,0x57})
                FailIf(room.GetUnderlyingStorageMetatile(position)!=native.Underlying(position),
                    $"D7 Armos setup underlying {position:x2} differs.");
            // Native plate 0 scans the corresponding row from $32, spawning
            // one physical moving interaction per actual statue.
            s.Entities.WriteActiveTriggers(1);native[0xccba]=1;
            for(int tick=0;tick<36;tick++)
            {
                var frame=new RoomEntityFrame(s.Link,s.FrameCounter,false,null);
                parent.UpdateFrame(frame,[]);
                foreach(var child in s.Entities.InteractionSlots.OccupiedSlots()
                    .Where(e=>e.Entity is SeasonsArmosButtonPuzzle&&e.Entity!=parent).ToArray())
                    ((SeasonsArmosButtonPuzzle)child.Entity).UpdateFrame(frame,[]);
                native.AdvanceInteractions(s.FrameCounter);
                var actual=s.Entities.InteractionSlots.OccupiedSlots()
                    .Where(e=>e.Entity is SeasonsArmosButtonPuzzle{Finished:false}).ToArray();
                var expected=Enumerable.Range(0,16).Where(slot=>native[0xd040+slot*256]!=0&&native[0xd041+slot*256]==0x66).ToArray();
                FailIf(actual.Length!=expected.Length||s.Entities.ActiveTriggers!=native[0xccba],
                    $"D7 Armos update {tick}: native physical slots/triggers {actual.Length}/{expected.Length} differ.");
                foreach(var e in actual)
                {
                    int address=0xd040+e.Index*256;
                    for(int offset=0x44;offset<=0x4d;offset++)
                        if(offset is 0x44 or 0x46 or 0x47 or 0x49 or 0x4a or 0x4b or 0x4c or 0x4d)
                            FailIf(s.Memory.ReadWramByte(address+(offset-0x40))!=native[address+(offset-0x40)],
                                $"D7 Armos update {tick}, slot {e.Index}, byte {offset:x2} differs.");
                }
            }
        });
    }
}
