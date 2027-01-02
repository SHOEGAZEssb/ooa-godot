namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsLostWoodsTransitionsRom()
    {
        WithGameplayCheckpoint(OracleGame.Seasons,root=>
        {
            var s=root._seasonsGameplay!;
            var native=new LinkCollisionRom(game:OracleGame.Seasons);
            var controller=SeasonsLostWoodsTransitions.Shared;
            foreach(int room in new[]{0x40,0xc9})
            foreach(int season in Enumerable.Range(0,4))
            foreach(int first in Enumerable.Range(0,4))
            foreach(int second in Enumerable.Range(0,4))
            foreach(int direction in Enumerable.Range(0,4))
            {
                native[0xcc55]=0xff;native[0xcc49]=0;native[0xcc4c]=(byte)room;native[0xcc4e]=(byte)season;
                native[0xcc53]=(byte)first;native[0xcc54]=(byte)second;native[0xcd00]=4;native[0xcd02]=(byte)direction;
                s.Memory.SetField("wRoomStateModifier",(byte)season);
                s.Memory.SetField("wLostWoodsTransitionCounter1",(byte)first);
                s.Memory.SetField("wLostWoodsTransitionCounter2",(byte)second);
                Vector2I heading=direction switch{0=>Vector2I.Up,1=>Vector2I.Right,2=>Vector2I.Down,_=>Vector2I.Left};
                native.Call(0x5d8b,bank:1);
                int target=controller.TryResolve(s.Memory,0,room,heading,out int resolved)?resolved:
                    (room+heading.X+heading.Y*16)&255;
                FailIf(s.Memory.ReadField("wLostWoodsTransitionCounter1")!=first||
                    s.Memory.ReadField("wLostWoodsTransitionCounter2")!=second,
                    "Previewing native Lost Woods must not advance sequence state.");
                controller.Commit(s.Memory,0,room,heading);
                FailIf(target!=native[0xcc4c]||s.Memory.ReadField("wLostWoodsTransitionCounter1")!=native[0xcc53]||
                    s.Memory.ReadField("wLostWoodsTransitionCounter2")!=native[0xcc54],
                    $"Lost Woods {room:x2}, season {season}, counts {first}/{second}, direction {direction}: room {target:x2}/{native[0xcc4c]:x2}, counters {s.Memory.ReadField("wLostWoodsTransitionCounter1")}/{native[0xcc53]}, {s.Memory.ReadField("wLostWoodsTransitionCounter2")}/{native[0xcc54]}.");
            }
        });
    }
}
