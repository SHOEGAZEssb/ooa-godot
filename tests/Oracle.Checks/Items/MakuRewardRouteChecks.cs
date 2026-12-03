using Oracle.Core;

internal static class MakuRewardRouteChecks
{
    internal static void Verify(string directory)
    {
        using var entryPack = Open("ages.orad");
        var entries = RoomEntryCatalog.Read(entryPack, Game.Ages);
        using var walkingPack = Open("ages.orwk");
        using var pushPack = Open("ages-maku-push.orpb");
        using var rewardPack = Open("ages-maku-rupee.orrp");
        using var textPack = Open("ages-maku-rupee.ordg");
        var walking = GroundWalking.Read(walkingPack, Game.Ages);
        var push = MakuPushCapture.Read(pushPack);
        var puzzle = ReadRoom(entries.MakuPushRoom());
        var chamber = ReadRoom(entries.MakuRupeeRoom());
        var reward = new SideRoomRewardWalk(walking, chamber.Collision, chamber.Terrain,
            new(0x2800, 0x0800), 2, RupeeRewardCapture.Read(rewardPack).CreateReward());
        var text = NativeTextbox.Read(textPack, expectedIndex: 5);
        var route = new MakuRewardRoute(walking, puzzle.Collision, puzzle.Terrain,
            new MakuPushWalk(walking, puzzle.Collision, puzzle.Terrain), new RoomRewardSession(reward, text));

        var frame = 0;
        foreach (var sample in push.Traces[0])
            route.Tick(sample.Keys, false, false, ++frame);
        Require(!route.InRewardRoom && route.Puzzle.DescentRequested, "The original puzzle did not request its descent.");
        Step(DPad.Up, 1);
        Require(!route.InRewardRoom, "The descent arrived before the source update.");
        Step(DPad.Up, 1);
        Require(route.InRewardRoom && route.Position == push.ArrivalPosition && reward.Movement.Facing == push.ArrivalFacing,
            "The route did not arrive at the original ladder landing.");

        Step(DPad.Down, 113);
        Step(DPad.Right, 64);
        Step(DPad.Up, 48);
        Step(DPad.Right, 19);
        Require(!text.IsOpen && reward.Reward.Rupees == 0, "The reward fired before the native contact.");
        Step(DPad.Right, 1);
        var pickup = route.Position;
        Require(pickup == new WalkingPosition(0x7c00, 0x4900) && reward.Reward.Rupees == 30 &&
            reward.Reward.RoomFlags == 0x20 && text.IsOpen, "The connected chamber did not award its original Rupees and text.");

        for (var tick = 0; tick < 224; tick++)
        {
            Require(text.IsOpen && text.AwaitsInput == (tick is 127 or 222),
                $"The connected reward text gate differs on tick {tick}.");
            route.Tick(DPad.Left, text.AwaitsInput, false, ++frame);
            Require(route.Position == pickup, "Held movement leaked through the modal textbox.");
        }
        Require(!text.IsOpen && route.Reward.TextTicks == 224, "The connected reward text did not finish.");

        Step(DPad.Left, 20);
        Step(DPad.Down, 48);
        Step(DPad.Left, 64);
        Step(DPad.Up, 115);
        Require(route.Position == new WalkingPosition(0x2800, 0x0600) && route.WalkOffUpdates == 0,
            "The final ladder movement triggered the return too early.");
        Step(DPad.Up, 1);
        Require(route.Position == new WalkingPosition(0x2800, 0x0600) && route.WalkOffUpdates == 1,
            "The native screen edge did not request the return warp at its clamped position.");

        for (var update = 1; update <= 17; update++)
        {
            Step(DPad.Right, 1);
            var expected = new WalkingPosition(0x2800, unchecked((ushort)(0x0600 - Math.Clamp(update - 1, 0, 15) * 0x100)));
            Require(route.InRewardRoom && route.Position == expected, $"The original walk-off differs at update {update}.");
        }
        Step(DPad.Right, 1);
        Require(!route.InRewardRoom && route.ReturnedToPuzzle == 1 &&
            route.Position == new WalkingPosition(0xa800, 0x1800) && route.Puzzle.Facing == 1,
            "The connected route did not return to the native stair coordinate and facing.");
        Require(route.Puzzle.StairMetatile == 0x45 && route.Puzzle.RoomFlags == 0x90 &&
            route.Puzzle.SourceMetatile == 0x19 && route.Puzzle.DestinationMetatile == 0xa2 &&
            !route.Puzzle.SourceFloored && !route.Puzzle.BlockPlaced && reward.Reward.Rupees == 30,
            "Room reload reset persistent progress or retained a transient block position.");
        Step(DPad.None, 1);
        Require(!route.Puzzle.DescentRequested, "The entered-warp latch immediately reopened the stairs.");
        return;

        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
        (RoomCollision Collision, RoomTerrain Terrain) ReadRoom(RoomEntry entry)
        {
            using var collision = Open($"ages-collision-{entry.Variant}.orcl");
            using var terrain = Open($"ages-terrain-{entry.Variant}.ortr");
            return (RoomCollision.Read(collision, Game.Ages, entry), RoomTerrain.Read(terrain, Game.Ages, entry));
        }

        void Step(DPad input, int ticks)
        {
            for (var i = 0; i < ticks; i++)
                route.Tick(input, false, false, ++frame);
        }
    }

    private static void Require(bool matches, string message)
    {
        if (!matches)
            throw new InvalidOperationException(message);
    }
}
