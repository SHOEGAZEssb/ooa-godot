using System.Linq;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadSproutRoom()
    {
        string Pose(int id, int index) => ObjectPose($"interaction{id:x2}", index, false);
        var sprout = _placements.Single(o => o.Group == 1 && o.Room == 0x38 && o.Id == 0x88);
        var statue = _placements.Single(o => o.Group == 1 && o.Room == 0x38 && o.Id == 0x6b);
        Table("objects/maku_sprout_room",
            "# group\troom\tsprout-id\tsprout-subid\tsprout-y\tsprout-x\tsprout-sprite\tsprout-tile-base\tsprout-palette\tsprout-animation-0\tsprout-animation-1\tsprout-animation-2\tsprout-radius-y\tsprout-radius-x\tsaved-flag\tsaved-text-id\tsaved-text-position\tsaved-text-base64\tfinished-flag\tstatue-id\tstatue-subid\tstatue-y\tstatue-x\tstatue-packed-position\tstatue-collision\tstatue-radius-y\tstatue-radius-x\tstatue-appearance-tile\tstatue-normal-animation\tstatue-alternate-animation\tstatue-sprite\tstatue-tile-base\tstatue-palette\tstatue-source-inverted\tsource\n" +
            $"1\t38\t{sprout.Id:x2}\t{sprout.Sub:x2}\t{sprout.Y:x2}\t{sprout.X:x2}\tspr_maku_child\t0\t0" +
            $"\t{Pose(sprout.Id, 0)}\t{Pose(sprout.Id, 1)}\t{Pose(sprout.Id, 2)}\t08\t08\t12\t05d5\t0\t{Base64(RawDialogue(0x5d5))}" +
            $"\t14\t{statue.Id:x2}\t{statue.Sub:x2}\t{statue.Y:x2}\t{statue.X:x2}\t48\t0f\t08\t0a\tf9" +
            $"\t{Pose(statue.Id, 4)}\t{Pose(statue.Id, 5)}\tspr_linkstatue\t0\t6\t0" +
            "\tmainData.s:group1Map38ObjectData; makuSprout.s:interactionCode88; miscellaneous1.s:interaction6b_subid15\n");
    }
}
