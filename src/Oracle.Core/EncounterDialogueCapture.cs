using System.Buffers.Binary;

namespace Oracle.Core;

/// <summary>Original script responses to enemy counts and the connected fight's first line.</summary>
public sealed class EncounterDialogueCapture
{
    public const int FightFrames = 82;
    private const int CaseFrames = 100;
    private const int CaseCount = 3;
    private const int FightStart = 5 + CaseFrames * CaseCount * 3;
    private readonly byte[] _data;

    private EncounterDialogueCapture(byte[] data) => _data = data;

    public static EncounterDialogueCapture Read(Stream source)
    {
        var data = new byte[FightStart + FightFrames * 10];
        source.ReadExactly(data);
        if (!data.AsSpan(0, 5).SequenceEqual("ORBD\x01"u8) || source.ReadByte() != -1)
            throw new InvalidDataException("Invalid encounter dialogue capture.");
        return new EncounterDialogueCapture(data);
    }

    public void VerifyController(EncounterDialogueRecipe recipe)
    {
        for (var scenario = 0; scenario < CaseCount; scenario++)
        {
            var script = new EncounterDialogue(recipe);
            for (var frame = 0; frame < CaseFrames; frame++)
            {
                var row = _data.AsSpan(5 + (scenario * CaseFrames + frame) * 3, 3);
                if (row[1] != 0)
                    script.CloseText();
                script.Tick(row[0]);
                var expected = TextId(row[2]);
                if (script.Text != expected)
                    throw new InvalidDataException($"Native dialogue scenario {scenario} update {frame + 1}: text {script.Text:x4}/{expected:x4}.");
            }
        }
    }

    public byte Input(int frame) => _data[FightStart + frame * 10];

    public void VerifyFight(int frame, MakuWalk walk)
    {
        var row = _data.AsSpan(FightStart + frame * 10, 10);
        var position = new WalkingPosition(BinaryPrimitives.ReadUInt16LittleEndian(row[3..]),
            BinaryPrimitives.ReadUInt16LittleEndian(row[1..]));
        var expected = TextId(row[9]);
        if (walk.Position != position || walk.Camera != new RoomCamera(row[5], row[6]) ||
            walk.Vitality.Health != row[7] || walk.ActiveArchers != row[8] || walk.BattleDialogue?.Text != expected)
            throw new InvalidDataException($"Native battle dialogue at update {frame + 1}: Link {walk.Position}/{position}, health " +
                $"{walk.Vitality.Health}/{row[7]}, enemies {walk.ActiveArchers}/{row[8]}, text {walk.BattleDialogue?.Text:x4}/{expected:x4}.");
    }

    private static ushort? TextId(byte low) => low == 0 ? null : (ushort)(0x0500 | low);
}
