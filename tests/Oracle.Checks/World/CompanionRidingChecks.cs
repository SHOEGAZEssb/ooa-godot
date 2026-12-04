using Oracle.Core;

internal static class CompanionRidingChecks
{
    internal static void Verify(string directory)
    {
        foreach (var game in new[] { Game.Ages, Game.Seasons })
        {
            using var trace = new BinaryReader(Open("orcv", "-companion-ride"));
            Check(trace.ReadBytes(5).AsSpan().SequenceEqual("ORCV\x01"u8) && trace.ReadByte() == (byte)game, "header");
            var addressed = trace.ReadUInt16();
            var address = new LayoutAddress((byte)(addressed >> 8), (byte)addressed);
            var (spawn, facing, subtype, ticks) = (trace.ReadByte(), trace.ReadByte(), trace.ReadByte(), trace.ReadUInt16());
            using var presetBytes = Open("orcj", "-companion-presets");
            var presets = CompanionPresets.Read(presetBytes, game);
            using var atlasBytes = Open("orat");
            var atlas = RoomTilesetCatalog.Read(atlasBytes, game);
            var selection = game == Game.Ages ? atlas.AgesRoom(address.Group, address.Index) : atlas.SeasonsRoom(address.Group, address.Index, Season.Spring);
            using var layouts = Open("orly");
            var layout = LayoutPack.Read(layouts, game).Get(selection.Layout);
            using var metatiles = Open("ormt", $"-metatiles-{MetatileProperties.Key(selection)}");
            var (collision, terrain) = MetatileProperties.Read(metatiles, game, selection).Compose(layout, false);
            var ground = new LogicalRoomGround(address, selection.Tileset, collision, terrain);
            using var objects = Open("orob");
            var actors = RoomObjectCatalog.Read(objects, game);
            var roomObjects = actors.Select(address.Group, address.Index);
            var position = presets.Find(roomObjects, 12, sub => sub == subtype);
            Check(position.HasValue && presets.Find(roomObjects, 12, _ => false) is null, "native spawner admission");
            using var walking = Open("orwk");
            using var edges = Open("orst");
            using var warps = Open("orwp");
            using var motion = Open("orfl");
            using var hazard = Open("orhz");
            var walker = new LogicalRoomWalk(GroundWalking.Read(walking, game), OverworldEdges.Read(edges, game),
                WarpCatalog.Read(warps, game), _ => null, ground, RoomTileState.CellCenter(spawn));
            walker.EnableGroundEffects(initialFacing: facing);
            walker.EnableCompanion(ActorMotion.Read(motion, game), ObjectWaterHazards.Read(hazard, game),
                room => room.Address == address && position is { } at ? (at, layout, selection.CollisionIndex) : null);

            for (var tick = 1; tick <= ticks; tick++)
            {
                var pad = trace.ReadByte();
                var phase = (CompanionRidePhase)trace.ReadByte();
                var swimming = trace.ReadBoolean();
                var direction = trace.ReadByte();
                var player = ReadPosition();
                var height = trace.ReadInt16();
                var animal = ReadPosition();
                walker.Tick((DPad)(pad & 0xf0), (ItemButtons)(pad & 3));
                var companion = walker.Companion!;
                Check(companion.Phase == phase, $"phase at {tick}: {companion.Phase} != {phase}");
                Check(walker.Position == player, $"position at {tick}: {walker.Position} != {player}");
                Check(companion.Position == animal && companion.LinkElevation == height &&
                    companion.InWater == swimming && (tick <= 3 || companion.Direction == direction),
                    $"companion at {tick}: {companion.Position} height {companion.LinkElevation} water {companion.InWater}, expected {animal} {height} {swimming}");
            }
            Check(trace.BaseStream.ReadByte() == -1, "end of trace");

            WalkingPosition ReadPosition() => new(Y: trace.ReadUInt16(), X: trace.ReadUInt16());
            Stream Open(string suffix, string infix = "")
                => File.OpenRead(Path.Combine(directory, game.ToString().ToLowerInvariant() + infix + "." + suffix));
            void Check(bool success, string detail)
            {
                if (!success)
                    throw new InvalidDataException($"Native {game} companion riding mismatch: {detail}.");
            }
        }
    }
}
