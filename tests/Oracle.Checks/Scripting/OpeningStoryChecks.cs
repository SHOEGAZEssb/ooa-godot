using Oracle.Core;

internal static class OpeningStoryChecks
{
    internal static void Verify(string directory)
    {
        VerifyApproachCue();
        VerifyCast();

        void VerifyApproachCue()
        {
            using var source = Open("ages.orac");
            var cue = RoomApproachCue.Read(source, Game.Ages).Single();
            Check(cue == new RoomApproachCue(new(0, 0x7a), ScreenEdge.Up, 7, 0x40, 0x0100, 30, 8),
                "Ages native edge trigger");
            var walk = Build(Game.Ages, [0x8a, 0x7a, 0x6a], new(0x4800, 0x3800));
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

        LogicalRoomWalk Build(Game game, byte[] indices, WalkingPosition position, RoomVramPatch? patch = null)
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
                var room = new LayoutAddress(0, index);
                var selection = game == Game.Ages ? tilesets.AgesRoom(0, index, false) : tilesets.SeasonsRoom(0, index, Season.Spring);
                using var properties = Open($"{name}-metatiles-{MetatileProperties.Key(selection)}.ormt");
                var (collision, terrain) = MetatileProperties.Read(properties, game, selection).Compose(layouts.Get(selection.Layout), false);
                if (game == Game.Seasons && index == 0x98 && patch is not null)
                    collision = patch.ApplyCollision(collision);
                rooms.Add(room, new(room, selection.Tileset, collision, terrain) { DungeonIndex = selection.DungeonIndex });
            }
            var result = new LogicalRoomWalk(GroundWalking.Read(movement, game), OverworldEdges.Read(edges, game),
                WarpCatalog.Read(warps, game), address => rooms.GetValueOrDefault(address), rooms[new(0, indices[0])], position);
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
