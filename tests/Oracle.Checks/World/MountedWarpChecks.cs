using Oracle.Core;

internal static class MountedWarpChecks
{
    internal static void Verify(string directory)
    {
        foreach (var game in new[] { Game.Ages, Game.Seasons })
        {
            using var trace = new BinaryReader(Open("orcw", "-mounted-warp"));
            Check(trace.ReadBytes(5).AsSpan().SequenceEqual("ORCW\x01"u8) && trace.ReadByte() == (byte)game, "header");
            var source = Address(trace.ReadUInt16());
            var start = new WalkingPosition((ushort)(trace.ReadByte() << 8), (ushort)(trace.ReadByte() << 8));
            var length = trace.ReadUInt16();
            using var atlases = Open("orat");
            var catalog = RoomTilesetCatalog.Read(atlases, game);
            using var layouts = Open("orly");
            var pack = LayoutPack.Read(layouts, game);
            using var companionBytes = game == Game.Ages ? Open("orcx", "-companion-tilesets") : null;
            var companionTilesets = companionBytes is null ? null : CompanionRegionTilesets.Read(companionBytes);
            using var objects = Open("orob");
            var actors = RoomObjectCatalog.Read(objects, game);
            using var rules = Open("ormw", "-mounted-warp-rules");
            var warps = MountedWarpCatalog.Read(rules, game);
            using var walkBytes = Open("orwk");
            using var edgeBytes = Open("orst");
            using var warpBytes = Open("orwp");
            using var motion = Open("orfl");
            using var hazards = Open("orhz");
            var rooms = new Dictionary<LayoutAddress, (LogicalRoomGround Ground, RoomMetatileMap Map)>();
            var walker = new LogicalRoomWalk(GroundWalking.Read(walkBytes, game), OverworldEdges.Read(edgeBytes, game),
                WarpCatalog.Read(warpBytes, game), address => Room(address).Ground, Room(source).Ground, start);
            walker.EnableGroundEffects(initialFacing: 0);
            walker.EnableCompanion(ActorMotion.Read(motion, game), ObjectWaterHazards.Read(hazards, game), _ => null);
            walker.EnableMountedWarps(warps, room => (Room(room.Address).Map, actors.Select(room.Address.Group, room.Address.Index, companionTilesets?.ObjectMode(room.Address, 12) ?? 0)));
            walker.StartMountedCompanionFixture();
            using var audio = Open("ormu", "-room-music");
            var music = RoomMusicCatalog.Read(audio, game);
            walker.EnableAudio(music);

            var rounds = 0;
            var phase = false;
            for (var frame = 1; frame <= length; frame++)
            {
                var pad = trace.ReadByte();
                var expectedRoom = Address(trace.ReadUInt16());
                var pending = trace.ReadBoolean();
                var white = trace.ReadByte();
                var position = new WalkingPosition(Y: trace.ReadUInt16(), X: trace.ReadUInt16());
                var facing = trace.ReadByte();
                var wet = trace.ReadBoolean();
                walker.Tick((DPad)(pad & 0xf0));
                if (pending && !phase)
                    rounds++;
                Check(walker.Audio.Music == music.ForRoom(expectedRoom), $"music through the mounted warp at {frame}");
                phase = pending;
                Check(walker.Room.Address == expectedRoom && walker.MountedWarpActive == pending &&
                    walker.MountedWarpFade == white, $"transition at {frame}: {walker.Room.Address}, {walker.MountedWarpActive}, shade {walker.MountedWarpFade}; expected {expectedRoom}, {pending}, {white}");
                Check(walker.Companion is { Phase: CompanionRidePhase.Riding } rider && rider.InWater == wet &&
                    walker.Position == position && rider.Position == position && walker.Facing == facing,
                    $"rider at {frame}: {walker.Position}, facing {walker.Facing}, wet {walker.Companion?.InWater}; expected {position}, {facing}, {wet}");
            }
            Check(trace.BaseStream.ReadByte() == -1 && rounds == 2 && walker.Room.Address == source,
                "complete mounted round trip");

            var gate = new MountedWarpGate(new(MountedWarpTrigger.ArmedContact, 8, 16, 5, 0xbc, 0x97), 24, 32);
            var overlap = new WalkingPosition(32 << 8, 24 << 8);
            var outside = new WalkingPosition(32 << 8, 48 << 8);
            Check(!gate.Admits(overlap, mounted: true, null) && !gate.Admits(outside, mounted: false, null) &&
                !gate.Admits(overlap, mounted: false, null) && gate.Admits(overlap, mounted: true, null), "contact arming and mount requirement");

            (LogicalRoomGround Ground, RoomMetatileMap Map) Room(LayoutAddress address)
            {
                if (rooms.TryGetValue(address, out var cached))
                    return cached;
                var entry = game == Game.Ages ? companionTilesets?.Select(address, 12) ?? catalog.AgesRoom(address.Group, address.Index)
                    : catalog.SeasonsRoom(address.Group, address.Index, Season.Spring);
                var layout = pack.Get(entry.Layout);
                using var props = Open("ormt", $"-metatiles-{MetatileProperties.Key(entry)}");
                var (collision, terrain) = MetatileProperties.Read(props, game, entry).Compose(layout, address.Group >= 4);
                return rooms[address] = (new(address, entry.Tileset, collision, terrain) { DungeonIndex = entry.DungeonIndex },
                    new(layout, entry.CollisionIndex));
            }
            static LayoutAddress Address(ushort id) => new((byte)(id >> 8), (byte)id);
            Stream Open(string suffix, string infix = "")
                => File.OpenRead(Path.Combine(directory, game.ToString().ToLowerInvariant() + infix + "." + suffix));
            void Check(bool success, string reason)
            {
                if (!success)
                    throw new InvalidDataException($"Native {game} mounted warp mismatch: {reason}.");
            }
        }
    }
}
