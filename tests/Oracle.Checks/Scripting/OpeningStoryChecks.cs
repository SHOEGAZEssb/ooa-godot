using Oracle.Core;

internal static class OpeningStoryChecks
{
    internal static void Verify(string directory)
    {
        VerifyApproachCue();
        VerifyFollowerTrails();
        VerifyRosaRoom();
        VerifyPushBody();
        VerifyCast();

        void VerifyFollowerTrails()
        {
            foreach (var game in new[] { Game.Ages, Game.Seasons })
            {
                using var file = Open($"{game.ToString().ToLowerInvariant()}.orft");
                using var records = new BinaryReader(file);
                Check(records.ReadBytes(5).AsSpan().SequenceEqual("ORFT\x01"u8) &&
                      records.ReadByte() == (byte)game, $"{game} native follower trace format");
                var total = records.ReadUInt16();
                Check(total == 151, $"{game} native follower trace count");
                FollowerTrail? trail = null;
                for (var index = 0; index < total; index++)
                {
                    var op = records.ReadByte();
                    var leader = new FollowerPose(records.ReadByte(), records.ReadByte(), records.ReadByte());
                    var expected = new FollowerPose(records.ReadByte(), records.ReadByte(), records.ReadByte());
                    if (index == 0 && op == 0)
                        trail = new(leader);
                    else if (op == 1)
                        trail!.Observe(leader);
                    else if (op is >= 2 and <= 5)
                        trail!.CrossScreen(leader, (ScreenEdge)(op - 2));
                    else
                        throw new InvalidDataException("Invalid follower sample.");
                    Check(trail!.Pose == expected, $"{game} exact trail position and facing at update {index}: {trail.Pose}/{expected}");
                }
                Check(records.BaseStream.ReadByte() == -1, $"{game} complete native follower data");
            }
        }

        void VerifyRosaRoom()
        {
            const string key = "0177-4848";
            using var poses = Open($"seasons-follower-{key}.orfa");
            var rig = FollowerArtwork.Read(poses);
            Check(rig.Poses.All(direction => direction.Any(pose => pose.Any(value => value != 0))),
                "Seasons actual Rosa date sprites from the original companion initialization");

            // This isolates the native room and actor after the date gate;
            // it does not pretend the Ribbon trade is implemented.
            var walk = Build(Game.Seasons, [0x77], new(0x4800, 0x4800), group: 1);
            walk.BeginFollower(key);
            var expected = new FollowerTrail(FollowerPose.At(walk.Position, walk.Facing));
            for (var i = 0; i < 36; i++)
            {
                walk.Tick(i < 30 ? DPad.Right : DPad.None);
                expected.Observe(FollowerPose.At(walk.Position, walk.Facing));
                var recorded = walk.RoomFollower!.Value;
                Check(recorded.ArtworkKey == key && FollowerPose.At(recorded.Position, recorded.Facing) == expected.Pose,
                    $"Seasons date follower consumes the imported collision-clamped room movement {i}");
            }
            Check((walk.Position.X >> 8) > 85 && walk.RoomFollower is { Following: true, Facing: 1 } companion &&
                  companion.Position.X < walk.Position.X, "Seasons Rosa follows actual room movement instead of only a synthetic input trace");
        }

        void VerifyPushBody()
        {
            using var source = Open("ages.orpo");
            var episode = RoomPushEpisode.Read(source, Game.Ages);
            foreach (var (direction, x, target) in new[] { (ScreenEdge.Right, 40, 72), (ScreenEdge.Left, 72, 40) })
            {
                var body = new ScriptedPushBody(episode.Body);
                var contact = new WalkingPosition((ushort)(x << 8), 0x2700);
                var button = BlockPushRule.Button(direction);
                for (var i = 0; i < 10; i++)
                    Check(!body.TryPress(contact, button, (int)direction, itemHeld: false, allowed: true),
                        "partial pressure does not move the body");
                Check(!body.TryPress(contact, button, (int)direction, itemHeld: true, allowed: true),
                    "holding an item resets native object pressure");
                for (var i = 1; i <= 20; i++)
                    Check(body.TryPress(contact, button, (int)direction, itemHeld: false, allowed: true) == (i == 20),
                        $"Ages native pressure reaches {direction} threshold exactly");
                for (var i = 1; i <= 64; i++)
                {
                    body.Advance();
                    var expected = (56 << 8) + (direction == ScreenEdge.Right ? 1 : -1) * i * 0x40;
                    Check(body.Position == new WalkingPosition((ushort)expected, 0x2600) &&
                          body.Phase == (i == 64 ? PushBodyPhase.Settled : PushBodyPhase.Sliding),
                        $"Ages native {direction} stone advances a quarter pixel at update {i}");
                }
                Check(body.Position.X >> 8 == target, "Ages native destination for the chosen face");
            }
        }

        void VerifyApproachCue()
        {
            using var source = Open("ages.orac");
            var cue = RoomApproachCue.Read(source, Game.Ages).Single();
            Check(cue == new RoomApproachCue(new(0, 0x7a), ScreenEdge.Up, 7, 0x40, 0x0100, 30, 8),
                "Ages native edge trigger");
            var walk = Build(Game.Ages, [0x8a, 0x7a, 0x6a, 0x5a, 0x59], new(0x4800, 0x3800));
            using var castBytes = Open("ages.orns");
            var cast = RoomNpcSpawnCatalog.Read(castBytes, Game.Ages);
            walk.EnableNpcs(ground => cast.In(ground.Address, walk.RoomFlagsAt(ground.Address))
                .Select(placement => new NpcDialogue(placement, null)));
            walk.EnableApproachCues([cue], id => NativeTextbox.Read(Open($"ages-text-{id:x4}.ordg"), (byte)id));
            using var arrivalPack = Open("ages.orar");
            using var fontPack = Open("ages.ornf");
            var font = DialogueFont.Read(fontPack, Game.Ages);
            walk.EnableArrivalCues(RoomArrivalCue.Read(arrivalPack, Game.Ages), id => NativeTextbox.Read(
                Open($"ages-text-{id:x4}-name-3.ordg"), (byte)id, font, "Tim"));
            for (var i = 0; i < 250 && walk.ApproachText is null; i++)
                walk.Tick(DPad.Up);
            Check(walk.Room.Address == cue.Room && walk.ApproachText is not null &&
                  walk.Position == new WalkingPosition(0x4800, 0x0600) && walk.ControlsLocked &&
                  walk.CompletedCrossings == 1, "Ages walks through the actual different-tileset transition and waits at y=6");
            for (var i = 0; i < 200 && walk.ApproachText is not null; i++)
                walk.Tick(DPad.None, i % 2 == 0 ? ItemButtons.A : ItemButtons.None);
            Check(walk.ApproachText is null && (walk.RoomFlags & 0x40) == 0, "Ages closes dialogue before the scripted hold");
            for (var i = 0; i < 30; i++)
            {
                Check(walk.Position == new WalkingPosition(0x4800, 0x0600), "Ages native post-dialogue hold");
                walk.Tick(DPad.None);
            }
            for (var i = 0; i < 90 && walk.Room.Address == cue.Room; i++)
                walk.Tick(DPad.None);
            Check(walk.Room.Address == new LayoutAddress(0, 0x6a) &&
                  walk.Position == new WalkingPosition(0x4800, 0x7600) &&
                  (walk.RoomFlagsAt(cue.Room) & 0x40) != 0, "Ages one-time cue automatically walks and scrolls north");
            for (var i = 0; i < 360 && walk.ArrivalText is null; i++)
                walk.Tick(DPad.None);
            Check(walk.ArrivalText is not null && walk.ControlsLocked && walk.Facing == 0 &&
                  walk.Position == new WalkingPosition(0x4800, 0x4800), "Ages entry scene walks to the original named conversation");
            for (var i = 0; i < 2000 && walk.ArrivalText is not null; i++)
                walk.Tick(DPad.None, i % 2 == 0 ? ItemButtons.A : ItemButtons.None);
            Check(walk.ArrivalText is null && walk.RoomFollower is null,
                "Ages keeps the original pause after Impa speaks");
            for (var i = 0; i < 30; i++)
                walk.Tick(DPad.None);
            Check(walk.RoomFollower is null && (walk.RoomFlags & 0x40) == 0,
                "Ages does not replace Impa during the scripted pause");
            for (var i = 0; i < 40 && walk.RoomFollower?.Following != true; i++)
                walk.Tick(DPad.None);
            Check(walk.RoomFollower is { Following: true, Facing: 0 } follower &&
                  follower.Position == walk.Position && (walk.RoomFlags & 0x40) != 0,
                "Ages initial follower attaches at the original story handoff");
            using var followerArt = Open($"ages-follower-{walk.RoomFollower!.Value.ArtworkKey}.orfa");
            var rig = FollowerArtwork.Read(followerArt);
            Check(rig.Poses.All(poses => poses.Count(visible => visible.Any(pixel => pixel != 0)) > 1),
                "Ages actual Impa walking poses are imported in all four directions");

            for (var i = 0; i < 100 && (walk.Position.X >> 8) > 20; i++)
                walk.Tick(DPad.Left);
            Check(walk.RoomFollower is { Following: true, Facing: 3 } onFoot &&
                  (onFoot.Position.X >> 8) - (walk.Position.X >> 8) == 16 &&
                  onFoot.Position.Y == walk.Position.Y, "Ages follower visibly trails by 16 native changes");
            for (var i = 0; i < 190 && walk.Room.Address.Index == 0x6a; i++)
                walk.Tick(DPad.Up);
            Check(walk.Room.Address == new LayoutAddress(0, 0x5a) && walk.RoomFollower is { Following: true } followed &&
                  followed.Position.X == walk.Position.X && (followed.Position.Y >> 8) - (walk.Position.Y >> 8) == 16,
                "Ages native north crossing reseeds the same follower behind the entry edge");
            using var episodeBytes = Open("ages.orpo");
            var episode = RoomPushEpisode.Read(episodeBytes, Game.Ages);
            walk.EnablePushEpisode(episode, episode.Program.TextIds.Distinct().ToDictionary(id => id,
                id => NativeTextbox.Read(Open($"ages-text-{id:x4}.ordg"), (byte)id)));

            void Reach(DPad direction, Func<bool> reached, string path)
            {
                for (var tick = 0; tick < 180 && !reached(); tick++)
                    walk.Tick(direction);
                Check(reached(), $"{path}: {walk.Room.Address} {walk.Position}");
            }

            Reach(DPad.Up, () => walk.Position.Y >> 8 <= 88, "Ages actual left-branch route to the stone");
            Reach(DPad.Left, () => walk.Room.Address.Index == 0x59 && walk.Position.X >> 8 <= 129, "Ages westward crossing into the stone room");
            Reach(DPad.Up, () => walk.Position.Y >> 8 <= 79, "Ages steps into the original approach band");
            Reach(DPad.Left, () => walk.RoomFollower?.Following == false, "Ages original encounter bounds start the shared interpreter");
            var sceneLines = new List<ushort>();
            for (var tick = 0; tick < 2600; tick++)
            {
                walk.Tick(DPad.None, tick % 2 == 0 ? ItemButtons.A : ItemButtons.None);
                if (walk.PushSceneTextId is { } line && (sceneLines.Count == 0 || sceneLines[^1] != line))
                    sceneLines.Add(line);
                if (sceneLines.Count == 5 && !walk.ControlsLocked)
                    break;
            }
            Check(sceneLines.SequenceEqual(new ushort[] { 0x0104, 0x0105, 0x0106, 0x0107, 0x0108 }) &&
                  !walk.ControlsLocked && walk.Position == new WalkingPosition(0x3800, 0x4800),
                $"the native dialogue sequence gates the usable stone: {string.Join(",", sceneLines)} {walk.Position}");
            Reach(DPad.Left, () => walk.Position.X >> 8 <= 40, "Ages approaches the left face");
            Reach(DPad.Up, () => walk.Position.Y >> 8 <= 39, "Ages lines up beside the stone");
            for (var step = 0; step < 20; step++)
                walk.Tick(DPad.Right);
            Check(walk.ScenePushBody?.Phase == PushBodyPhase.Sliding, "the native stone starts after real continuous input");
            for (var step = 0; step < 70; step++)
                walk.Tick(DPad.None);
            Check(walk.ScenePushBody is { Phase: PushBodyPhase.Settled } && (walk.RoomFlags & 0x80) != 0 &&
                  walk.Collisions[0x24] == 15 && walk.Collisions[0x23] == 0,
                "the original right placement publishes its destination tile and room flag");
            bool heardAftermath = false;
            for (var tick = 0; tick < 1300 && walk.RoomFollower?.Following != true; tick++)
            {
                walk.Tick(DPad.None, tick % 2 == 0 ? ItemButtons.A : ItemButtons.None);
                heardAftermath |= walk.PushSceneTextId == 0x0109;
            }
            Check(heardAftermath && walk.RoomFollower is { Following: true, Facing: 2 } resumed &&
                  FollowerPose.At(resumed.Position, resumed.Facing) == FollowerPose.At(walk.Position, walk.Facing) && !walk.ControlsLocked,
                $"source aftermath dialogue hands the actor back to the shared follower: {heardAftermath} {walk.RoomFollower} Link={walk.Position} locked={walk.ControlsLocked}");
        }

        void VerifyCast()
        {
            using var reader = Open("seasons.orns");
            var cast = RoomNpcSpawnCatalog.Read(reader, Game.Seasons);
            var room = new LayoutAddress(0, 0x98);
            var castInCamp = cast.In(room, 0).ToArray();
            Check(castInCamp.Select(placement => placement.Text).SequenceEqual(
                new ushort[] { 0xc00, 0xc01, 0xc02, 0xc03, 0xc04, 0, 0xc06 }) &&
                  !cast.In(room, 0x40).Any(), "Seasons native cast and removal flag");
            using var patchStream = Open("seasons-room-vram-0098-0.orvp");
            var patch = RoomVramPatch.Read(patchStream, Game.Seasons, room, 0);
            Check(patch.IsActive(0, _ => false) && !patch.IsActive(0x40, _ => false), "camp graphics use the same condition");
            var walk = Build(Game.Seasons, [0x97, 0x98], new(0x4800, 0x4800), patch);
            var first = castInCamp[0];
            using var fontBytes = Open("seasons.ornf");
            var font = DialogueFont.Read(fontBytes, Game.Seasons);
            walk.EnableNpcs(ground => cast.In(ground.Address, walk.RoomFlagsAt(ground.Address)).Select(placement =>
            {
                var key = $"seasons-npc-{placement.ArtworkKey}";
                NpcIdleArtwork.Read(Open(key + ".orna"), placement);
                NativeTextbox? text = placement.Text switch
                {
                    0 => null,
                    0x0c04 or 0x0c06 => NativeTextbox.Read(Open($"seasons-text-{placement.Text:x4}-name-3.ordg"), (byte)placement.Text, font, "Tim"),
                    _ => NativeTextbox.Read(Open(key + ".ordg"), (byte)placement.Text),
                };
                return new NpcDialogue(placement, text, placement.RepeatText == 0 ? null : NativeTextbox.Read(
                    Open($"seasons-text-{placement.RepeatText:x4}.ordg"), (byte)placement.RepeatText));
            }));
            for (var i = 0; i < 180 && (walk.Room.Address != room || walk.Position.X < 0x1700); i++)
                walk.Tick(DPad.Right);
            Check(walk.Room.Address == room && walk.Npcs.Count == 7, "Seasons real east scroll admits the camp actors");
            for (var i = 0; i < 23; i++)
                walk.Tick(DPad.Up);
            Check(first.CanTalkFrom(walk.Position, (byte)walk.Facing), $"Seasons approach is in native A-button range: x={walk.Position.X:x4} y={walk.Position.Y:x4} facing={walk.Facing}");
            walk.Tick(DPad.None, ItemButtons.A);
            Check(walk.NpcText is not null && walk.Npcs[0].Cues == 0, "Seasons opens native troupe dialogue without marking it read");
            for (var i = 0; i < 1200 && walk.NpcText is not null; i++)
                walk.Tick(DPad.None, i % 2 == 0 ? ItemButtons.None : ItemButtons.A);
            walk.Tick(DPad.None);
            Check(walk.NpcText is null && walk.Npcs[0].Cues == 1, "Seasons conversation completion raises the original event bit");
        }

        LogicalRoomWalk Build(Game game, byte[] indices, WalkingPosition position, RoomVramPatch? patch = null, byte group = 0)
        {
            var name = game.ToString().ToLowerInvariant();
            using var layoutBytes = Open(name + ".orly");
            using var tileBytes = Open(name + ".orat");
            using var movement = Open(name + ".orwk");
            using var edges = Open(name + ".orst");
            using var warps = Open(name + ".orwp");
            var layouts = LayoutPack.Read(layoutBytes, game);
            var tilesets = RoomTilesetCatalog.Read(tileBytes, game);
            var rooms = new Dictionary<LayoutAddress, LogicalRoomGround>();
            foreach (var index in indices)
            {
                var room = new LayoutAddress(group, index);
                var selection = game == Game.Ages ? tilesets.AgesRoom(group, index, false) : tilesets.SeasonsRoom(group, index, Season.Spring);
                using var properties = Open($"{name}-metatiles-{MetatileProperties.Key(selection)}.ormt");
                var (collision, terrain) = MetatileProperties.Read(properties, game, selection).Compose(layouts.Get(selection.Layout), false);
                if (game == Game.Seasons && index == 0x98 && patch is not null)
                    collision = patch.ApplyCollision(collision);
                rooms.Add(room, new(room, selection.Tileset, collision, terrain) { DungeonIndex = selection.DungeonIndex });
            }
            var result = new LogicalRoomWalk(GroundWalking.Read(movement, game), OverworldEdges.Read(edges, game),
                WarpCatalog.Read(warps, game), address => rooms.GetValueOrDefault(address), rooms[new(group, indices[0])], position);
            result.EnableGroundEffects();
            return result;
        }

        FileStream Open(string file) => File.OpenRead(Path.Combine(directory, file));

        static void Check(bool success, string field)
        {
            if (!success)
                throw new InvalidDataException($"Original opening story differs: {field}.");
        }
    }
}
