using System.Buffers.Binary;

namespace Oracle.Core;

/// <summary>Original script responses to enemy counts and the connected fight through both defeats.</summary>
public sealed class EncounterDialogueCapture
{
    public const int FightFrames = 243;
    private const int FightRow = 33;
    private const int CaseFrames = 100;
    private const int CaseCount = 3;
    private const int FightStart = 5 + CaseFrames * CaseCount * 3;
    private readonly byte[] _data;

    private EncounterDialogueCapture(byte[] data) => _data = data;

    public static EncounterDialogueCapture Read(Stream source)
    {
        var data = new byte[FightStart + FightFrames * FightRow];
        source.ReadExactly(data);
        if (!data.AsSpan(0, 5).SequenceEqual("ORBD\x02"u8) || source.ReadByte() != -1)
            throw new InvalidDataException("Invalid encounter dialogue capture.");
        return new EncounterDialogueCapture(data);
    }

    public void VerifyController(EncounterDialogueRecipe recipe)
    {
        for (var scenario = 0; scenario < CaseCount; scenario++)
        {
            var script = new SceneScript(recipe.Program);
            for (var frame = 0; frame < CaseFrames; frame++)
            {
                var row = _data.AsSpan(5 + (scenario * CaseFrames + frame) * 3, 3);
                if (row[1] != 0)
                    script.CloseText();
                script.Tick(SceneSignal.None, default, row[0]);
                var expected = TextId(row[2]);
                if (script.Text != expected)
                    throw new InvalidDataException($"Native dialogue scenario {scenario} update {frame + 1}: text {script.Text:x4}/{expected:x4}.");
            }
        }
    }

    public byte Input(int frame) => _data[FightStart + frame * FightRow];

    public void VerifyFight(int frame, MakuWalk walk)
    {
        var row = _data.AsSpan(FightStart + frame * FightRow, FightRow);
        var position = new WalkingPosition(BinaryPrimitives.ReadUInt16LittleEndian(row[3..]),
            BinaryPrimitives.ReadUInt16LittleEndian(row[1..]));
        var expected = TextId(row[9]);
        if (walk.Position != position || walk.Camera != new RoomCamera(row[5], row[6]) ||
            walk.Vitality.Health != row[7] || walk.ActiveArchers != row[8] || walk.BattleDialogue?.Text != expected)
            throw new InvalidDataException($"Native battle dialogue at update {frame + 1}: Link {walk.Position}/{position}, health " +
                $"{walk.Vitality.Health}/{row[7]}, enemies {walk.ActiveArchers}/{row[8]}, text {walk.BattleDialogue?.Text:x4}/{expected:x4}.");
        if (walk.Archers.Any(actor => actor.Defeat.Frame is not null) != (row[10] != 0) ||
            walk.Vitality.PendingDamage != row[11] || walk.Vitality.Invulnerability != row[12] ||
            walk.Vitality.Knockback != row[14] ||
            (walk.Vitality.Knockback != 0 && walk.Vitality.KnockbackAngle != row[13]))
            throw new InvalidDataException($"Native Link reaction at update {frame + 1}: damage {walk.Vitality.PendingDamage}/{row[11]}, " +
                $"protection {walk.Vitality.Invulnerability}/{row[12]}, knockback {walk.Vitality.Knockback}/{row[14]}, " +
                $"angle {walk.Vitality.KnockbackAngle}/{row[13]}.");
        for (var index = 0; index < walk.Archers.Count; index++)
        {
            var actor = walk.Archers[index];
            var source = row.Slice(15 + index * 9, 9);
            var expectedPosition = new WalkingPosition(BinaryPrimitives.ReadUInt16LittleEndian(source[7..]),
                BinaryPrimitives.ReadUInt16LittleEndian(source[5..]));
            if (actor.Visible != (source[0] != 0) || (actor.Visible &&
                (actor.Health != source[1] || actor.KnockbackTicks != source[2] ||
                 actor.Protection != source[3] || actor.KnockbackAngle != source[4] || actor.Position != expectedPosition)))
                throw new InvalidDataException($"Native archer {index + 1} at update {frame + 1}: " +
                    $"position {actor.Position}/{expectedPosition}, health {actor.Health}/{source[1]}, " +
                    $"recoil {actor.KnockbackTicks}/{source[2]}, protection {actor.Protection}/{source[3]}, angle {actor.KnockbackAngle}/{source[4]}.");
        }
    }

    private static ushort? TextId(byte low) => low == 0 ? null : (ushort)(0x0500 | low);
}
