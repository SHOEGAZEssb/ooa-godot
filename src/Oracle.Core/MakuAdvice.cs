namespace Oracle.Core;

/// <summary>Bind the present Tree's common NPC dialogue to its map hint.</summary>
public sealed class MakuAdvice(NativeTextbox box)
{
    private const byte AdviceIndex = 3;
    private readonly NpcDialogue _dialogue = new(new(0, MakuWalk.TreeRoom, 0x40, 0x50, 8, 8, 0x0503), box);

    public NativeTextbox Box => _dialogue.Box;
    public byte? MapAdvice { get; private set; }

    public static MakuAdvice Read(Stream source) => new(NativeTextbox.Read(source, AdviceIndex));

    public bool TryOpen(byte room, MakuWarpPhase phase, WalkingPosition position, byte facing, bool aPressed)
    {
        if (!_dialogue.TryOpen(0, room, phase == MakuWarpPhase.Walking, position, facing, aPressed))
            return false;
        MapAdvice = AdviceIndex;
        return true;
    }
}
