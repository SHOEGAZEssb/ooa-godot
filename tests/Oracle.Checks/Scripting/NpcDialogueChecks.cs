using Oracle.Core;
using System.Security.Cryptography;

internal static class NpcDialogueChecks
{
    internal static void VerifySavedSprout(string directory)
    {
        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
        using var entryPack = Open("ages.orad");
        using var picturePack = Open("ages-saved-sprout.orna");
        using var textPack = Open("ages-saved-sprout.ordg");
        var catalog = RoomEntryCatalog.Read(entryPack, Game.Ages);
        var npc = catalog.NpcTalkIn(1, MakuWalk.TreeRoom).Single();
        Require(npc == new NpcTalkPlacement(1, 0x38, 0x28, 0x50, 8, 8, 0x05d5, 0x12), "The saved NPC record changed.");
        using var walkingPack = Open("ages.orwk");
        var walking = GroundWalking.Read(walkingPack, Game.Ages);
        var town = Load(catalog.PastMakuGate(inside: false));
        var tree = Load(catalog.PastMakuTree());
        var arrival = catalog.TileWarpsIn(4, 7).Single();
        Require(!Enter([]).IsNpcPresent(npc) && Enter([npc.RequiredStoryFlag]).IsNpcPresent(npc),
            "The original saved flag must control ordinary NPC admission.");

        MakuWalk Enter(byte[] flags)
        {
            var walk = new MakuWalk(walking, tree, town, past: true, initialStoryFlags: flags);
            walk.StartAtTileArrival(arrival);
            for (var tick = 0; tick < 3; tick++)
                walk.Tick(DPad.None);
            return walk;
        }

        RoomCollision Load(RoomEntry entry)
        {
            using var pack = Open($"ages-collision-{entry.Variant}.orcl");
            return RoomCollision.Read(pack, Game.Ages, entry);
        }

        var art = NpcIdleArtwork.Read(picturePack, npc);
        Require(art.FrameCount == 24 && art.Poses.Count == 2 &&
            Hash(art.Poses.SelectMany(pose => pose).ToArray()) == "3b73847927f0068898107aad9756eeb45b3550a0096a0ffe25b2482932dbd8c2",
            "The original saved Sprout animation changed.");
        Require(Hash(art.TalkGrid) == "4840851d7b0dceb5955735ca9e40dfc523e972db0802ffdf6388d7094f1da33d",
            "The native NPC talk grid changed.");
        var sample = 0;
        var radius = NpcIdleArtwork.TalkGridRadius;
        foreach (var (facing, dx, dy) in new (byte, int, int)[] { (0, 0, -10), (1, 10, 0), (2, 0, 10), (3, -10, 0) })
            for (var y = -radius; y <= radius; y++)
                for (var x = -radius; x <= radius; x++)
                {
                    var subject = new WalkingPosition((ushort)((npc.X - dx + x) << 8), (ushort)((npc.Y - dy + y) << 8));
                    Require(npc.CanTalkFrom(subject, facing) == (art.TalkGrid[sample++] != 0),
                        $"The original talk aperture differed at facing {facing}, offset ({x}, {y}).");
                }
        var box = NativeTextbox.Read(textPack, expectedIndex: (byte)npc.Text);
        var talk = new NpcDialogue(npc, box);
        var link = new WalkingPosition(0x503e, 0x36be);
        Require(!talk.TryOpen(0, 0x38, true, link, 0, true) && !talk.TryOpen(1, 0x38, false, link, 0, true) &&
            !talk.TryOpen(1, 0x38, true, link, 0, false) && talk.TryOpen(1, 0x38, true, link, 0, true),
            "Only eligible A-button presses may open the saved Sprout dialogue.");
        var imageBytes = Enumerable.Range(0, box.ImageCount).SelectMany(index => box.RenderRgb(index).ToArray()).ToArray();
        Require(Hash(imageBytes) == "e56ce77d79b87714d510bd83d008c25472334767528712dad11e1c72b9f21bb9",
            "The native talk textbox pixels changed.");
        for (var tick = 0; tick < 59; tick++)
            box.Tick(box.AwaitsInput);
        Require(!box.IsOpen && talk.TryOpen(1, 0x38, true, link, 0, true), "The NPC must accept another press after the conversation.");
    }

    private static string Hash(ReadOnlySpan<byte> data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
