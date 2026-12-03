using System.Security.Cryptography;
using Oracle.Core;

internal static class PastMakuDoorChecks
{
    internal static void Verify(string directory)
    {
        using var entryPack = Open("ages.orad");
        var entries = RoomEntryCatalog.Read(entryPack, Game.Ages);
        var town = entries.PastMakuGate(inside: false);
        var road = entries.PastMakuGate(inside: true);
        Require(town.Layout == new LayoutAddress(3, 0x48) && road.Layout == new LayoutAddress(4, 0x0d),
            "Wrong original past layout identity.");
        var townCollision = Load(town);
        var roadCollision = Load(road);
        using var terrain = Open($"ages-terrain-{town.Variant}.ortr");
        using var walking = Open("ages.orwk");
        using var text = Open("ages-maku-past-title.ordg");
        Require(Hash(roadCollision.Tiles) == "89c6cb5b01b6bca0915f4a6a20f543002f9e8386de14dad166e0a64d7b1eff61",
            "Wrong original past entrance collision.");
        CheckBackground(town, "d11bd32a4eae1b553ec10e11261a13666fc88cb9dc448548a267cc59bbab3b0e");
        CheckBackground(road, "7ddd376e6bced3867500d1371d4c444609d13363589380d871d85be9ae1af101");
        var walk = new MakuWalk(GroundWalking.Read(walking, Game.Ages), tree: null, townCollision,
            RoomTerrain.Read(terrain, Game.Ages, town), new Dictionary<byte, RoomCollision> { [0x0d] = roadCollision }, past: true);

        using var raw = new MemoryStream();
        using var writer = new BinaryWriter(raw);
        for (var tick = 0; tick < 5; tick++)
        {
            walk.Tick(DPad.Up);
            Position();
            writer.Write((byte)(walk.Phase == MakuWarpPhase.Walking ? 1 : 0));
        }
        CheckTrace("fe758b8236f5e1ca506115f4f9f32bc64f8965d38b8136e49ae317427cd1a0cc", "past doorway approach");
        Require(walk.Phase == MakuWarpPhase.Leaving && walk.RoomGroup == 1, "The original door did not request its warp.");
        walk.Tick(DPad.None);
        for (var tick = 0; tick < 29; tick++)
        {
            walk.Tick(DPad.None);
            Position();
        }
        CheckTrace("8922f73a5861073347c34efefd6f515811a19b9b14d7cce4dd8700d9083d9336", "past walk-in");
        Require(walk.RoomGroup == 4 && walk.Room == 0x0d && walk.Camera == new RoomCamera(40, 48) &&
            walk.Phase == MakuWarpPhase.Walking && walk.DungeonCheckpoint == new WalkingPosition(0x7800, 0x9500),
            "Wrong past Maku Road admission or checkpoint.");

        var title = NativeTextbox.Read(text, expectedIndex: 0x0d);
        Require(title.ImageCount == 9 && title.Top == 8, "The native past title had different art or placement.");
        title.Open();
        for (var index = 0; index < 87; index++)
        {
            Require(title.IsOpen && title.AwaitsInput == (index == 85), "The past title did not use its native gate.");
            title.Tick(title.AwaitsInput);
        }
        Require(!title.IsOpen, "The native title did not close.");

        for (var tick = 0; tick < 21; tick++)
        {
            walk.Tick(DPad.Down);
            Position();
            writer.Write((byte)walk.Camera.X);
            writer.Write((byte)walk.Camera.Y);
            writer.Write((byte)0); // dry ordinary ground
            writer.Write((byte)(walk.Phase == MakuWarpPhase.Walking ? 0 : 1));
        }
        CheckTrace("63f524ca2db5ce9691ba0c527a948d168974118e88187770731ec0c52c4055e4", "past return approach");
        for (var tick = 0; tick < 17; tick++)
        {
            walk.Tick(DPad.None);
            Position();
        }
        CheckTrace("791b5481bb83cbd692587358864339820c66a0d25cc1fce68023c5152cb83890", "past walk-off");
        walk.Tick(DPad.None);
        Require(walk.CompletedWarps == 2 && walk.Phase == MakuWarpPhase.Walking && walk.RoomGroup == 1 &&
            walk.Room == MakuWalk.TownRoom && walk.Position == new WalkingPosition(0x1800, 0x2800) && walk.Facing == 2,
            "The original return spawn differs.");
        walk.Tick(DPad.None);
        Require(walk.Phase == MakuWarpPhase.Walking, "The doorway retriggered without leaving its entered tile.");

        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
        RoomCollision Load(RoomEntry entry)
        {
            using var pack = Open($"ages-collision-{entry.Variant}.orcl");
            return RoomCollision.Read(pack, Game.Ages, entry);
        }
        void CheckBackground(RoomEntry entry, string digest)
        {
            using var pack = Open($"ages-bg-{entry.Variant}.orbg");
            Require(Hash(RoomBackground.Read(pack, Game.Ages, entry).RenderRgb()) == digest, $"PPU pixels differ in {entry.Layout}.");
        }
        void Position()
        {
            writer.Write(walk.Position.Y);
            writer.Write(walk.Position.X);
        }
        void CheckTrace(string digest, string step)
        {
            var actual = Hash(raw.ToArray());
            Require(actual == digest, $"Native {step} trace differs: {actual}.");
            raw.SetLength(0);
        }
    }

    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static void Require(bool matches, string problem)
    {
        if (!matches)
            throw new InvalidOperationException(problem);
    }
}
