using System.Buffers.Binary;
using System.Text;

namespace Oracle.Core;

/// <summary>Source-backed entrance selection for the supported rooms, before tile substitutions.</summary>
public sealed class RoomEntryCatalog
{
    private static readonly byte[] Magic = "ORAD"u8.ToArray();
    private const byte Version = 41;
    private readonly byte[] _offsets;
    private readonly TilesetFields[] _choices;
    private readonly byte[] _makuFloors;
    private readonly Dictionary<byte, BlockShutterRule> _blockShutters;
    private readonly RandomEnemyRule[] _randomEnemies;
    private readonly PositionedEnemyPlacement[] _positionedEnemies;
    private readonly Dictionary<byte, FloorBlockTile> _floorBlockTiles;
    private readonly byte[] _blockedDungeonSpawnTiles;
    private readonly ShutterPlacement[] _enemyShutters;
    private readonly Dictionary<byte, ulong> _dropProbabilities;
    private readonly Dictionary<byte, PressureRevealRule> _pressureReveals;

    private readonly Dictionary<ushort, ChestPlacement> _chests;
    private readonly Dictionary<byte, DungeonDoorTile> _keyDoorTiles;
    private readonly Dictionary<byte, DungeonDoorTile> _entryShutterTiles;
    private readonly Dictionary<byte, StairPuzzleSetup> _stairPuzzles;
    private readonly Dictionary<byte, BlockGatePlacement> _blockGates;
    private readonly Dictionary<ushort, GroundTreasurePlacement> _groundTreasures;
    private readonly TileWarpPlacement[] _tileWarps;
    private readonly NpcTalkPlacement[] _npcTalk;
    private readonly TimedTileRecipe[] _tileSequences;
    private readonly VerticalEdgeWarpPlacement[] _edgeWarps;
    private readonly ScriptedEncounter[] _encounters;

    public RoomEntryCatalog(Game game, ReadOnlySpan<byte> offsets, IEnumerable<TilesetFields> choices,
        ReadOnlySpan<byte> makuFloors = default, IEnumerable<BlockShutterRule>? blockShutters = null,
        IEnumerable<RandomEnemyRule>? randomEnemies = null, IEnumerable<FloorBlockTile>? floorBlockTiles = null, ReadOnlySpan<byte> blockedDungeonSpawnTiles = default,
        IEnumerable<ShutterPlacement>? enemyShutters = null, IReadOnlyDictionary<byte, ulong>? dropProbabilities = null,
        IEnumerable<PressureRevealRule>? pressureReveals = null, IReadOnlyDictionary<ushort, ChestPlacement>? chests = null, IEnumerable<DungeonDoorTile>? keyDoorTiles = null, IEnumerable<StairPuzzleSetup>? stairPuzzles = null, IEnumerable<PositionedEnemyPlacement>? positionedEnemies = null, IEnumerable<BlockGatePlacement>? blockGates = null, IEnumerable<GroundTreasurePlacement>? groundTreasures = null, IEnumerable<TileWarpPlacement>? tileWarps = null, IEnumerable<NpcTalkPlacement>? npcTalk = null, IEnumerable<TimedTileRecipe>? tileSequences = null, IEnumerable<VerticalEdgeWarpPlacement>? edgeWarps = null, IEnumerable<ScriptedEncounter>? encounters = null, ScriptedChestRecipe? scriptedChest = null, DoorwayPlacement? firstSwordEntrance = null)
    {
        Game = game;
        var (offsetCount, choiceCount) = Shape(game);
        _offsets = offsets.ToArray();
        _choices = choices.ToArray();
        _makuFloors = makuFloors.ToArray();
        _blockShutters = (blockShutters ?? []).ToDictionary(rule => rule.Room);
        _randomEnemies = randomEnemies?.ToArray() ?? [];
        _positionedEnemies = positionedEnemies?.ToArray() ?? [];
        _floorBlockTiles = (floorBlockTiles ?? []).ToDictionary(tile => tile.Metatile);
        _blockedDungeonSpawnTiles = blockedDungeonSpawnTiles.ToArray();
        _enemyShutters = enemyShutters?.ToArray() ?? [];
        _dropProbabilities = dropProbabilities?.ToDictionary() ?? [];
        _pressureReveals = (pressureReveals ?? []).ToDictionary(rule => rule.Room);
        _chests = chests?.ToDictionary() ?? [];
        var doors = (keyDoorTiles ?? []).ToArray();
        _keyDoorTiles = doors.Where(tile => !tile.OpensOnEntry).ToDictionary(tile => tile.Closed);
        _entryShutterTiles = doors.Where(tile => tile.OpensOnEntry).ToDictionary(tile => tile.Closed);
        _encounters = encounters?.ToArray() ?? [];
        ScriptedChest = scriptedChest;
        FirstSwordEntrance = firstSwordEntrance;
        _edgeWarps = edgeWarps?.ToArray() ?? [];
        _tileSequences = tileSequences?.ToArray() ?? [];
        _npcTalk = npcTalk?.ToArray() ?? [];
        _tileWarps = tileWarps?.ToArray() ?? [];
        _groundTreasures = (groundTreasures ?? []).ToDictionary(row => (ushort)((row.Group << 8) | row.Room));
        _blockGates = (blockGates ?? []).ToDictionary(gate => gate.Room);
        _stairPuzzles = (stairPuzzles ?? []).ToDictionary(puzzle => puzzle.Stairs.Room);
        if (_offsets.Length != offsetCount || _choices.Length != choiceCount ||
            _makuFloors.Length != FloorBytes(game) || _choices.Any(x => x.LayoutGroup >= LayoutPack.GroupCount(game)))
            throw new InvalidDataException($"{game}: invalid entrance catalog dimensions or layout group.");
    }

    public Game Game { get; }
    public ScriptedChestRecipe? ScriptedChest { get; }
    public DoorwayPlacement? FirstSwordEntrance { get; }

    /// <summary>Find the imported setup for a floor-block-controlled shutter.</summary>
    public BlockShutterRule? BlockShutterFor(byte room)
        => _blockShutters.TryGetValue(room, out var setup) ? setup : null;

    public PressureRevealRule? PressureRevealIn(byte room)
        => _pressureReveals.TryGetValue(room, out var setup) ? setup : null;

    public ChestPlacement? ChestIn(byte group, byte room)
        => _chests.TryGetValue((ushort)((group << 8) | room), out var chest) ? chest : null;

    public ulong? EnemyDropProbability(byte enemy)
        => _dropProbabilities.TryGetValue(enemy, out var probability) ? probability : null;

    /// <summary>Get enemy-controlled shutter objects from the original room object order.</summary>
    public IEnumerable<ShutterPlacement> EnemyShuttersIn(byte room)
        => _enemyShutters.Where(rule => rule.Room == room);

    /// <summary>Read the native random-enemy setups for a room, in object order.</summary>
    public IEnumerable<RandomEnemyRule> RandomEnemiesIn(byte room)
        => _randomEnemies.Where(rule => rule.Room == room);

    public IEnumerable<PositionedEnemyPlacement> PositionedEnemiesIn(byte room)
        => _positionedEnemies.Where(rule => rule.Room == room);

    /// <summary>Apply the native non-flying dungeon spawn surface filter.</summary>
    public bool CanSpawnOnDungeonTile(int tile, RoomLayout layout, RoomCollision collision)
        => collision.Tiles[tile] == 0 && !_blockedDungeonSpawnTiles.Contains(layout.TileAt(tile & 15, tile >> 4));

    /// <summary>Discover ordinary floor blocks from the layout and native metatile definitions.</summary>
    public IEnumerable<BlockPushRule> FloorBlocksIn(RoomLayout layout)
    {
        if (!layout.IsLarge)
            yield break;
        for (var y = 0; y < layout.Height; y++)
            for (var x = 0; x < layout.Width; x++)
                if (_floorBlockTiles.TryGetValue(layout.TileAt(x, y), out var tile))
                    yield return new BlockPushRule(y * layout.Stride + x, tile.Allowed, tile.Floor, tile.Settled);
    }

    /// <summary>Discover ordinary small-key doors by their native layout metatiles.</summary>
    public IEnumerable<SmallKeyDoorPlacement> SmallKeyDoorsIn(RoomLayout layout)
    {
        if (!layout.IsLarge)
            yield break;
        for (var y = 0; y < layout.Height; y++)
            for (var x = 0; x < layout.Width; x++)
                if (_keyDoorTiles.TryGetValue(layout.TileAt(x, y), out var tile))
                    yield return new SmallKeyDoorPlacement(checked((byte)(y * layout.Stride + x)), tile);
    }

    public ScriptedEncounter? EncounterIn(byte group, byte room)
        => _encounters.FirstOrDefault(row => row.Group == group && row.Room == room);

    public IEnumerable<VerticalEdgeWarpPlacement> EdgeWarpsIn(byte group, byte room)
        => _edgeWarps.Where(warp => warp.SourceGroup == group && warp.SourceRoom == room);

    public TimedTileRecipe? TileSequenceIn(byte group, byte room)
        => _tileSequences.FirstOrDefault(recipe => recipe.Group == group && recipe.Room == room);

    public IEnumerable<NpcTalkPlacement> NpcTalkIn(byte group, byte room)
        => _npcTalk.Where(npc => npc.Group == group && npc.Room == room);

    public IEnumerable<TileWarpPlacement> TileWarpsIn(byte group, byte room)
        => _tileWarps.Where(row => row.SourceGroup == group && row.SourceRoom == room);

    public GroundTreasurePlacement? GroundTreasureIn(byte group, byte room)
        => _groundTreasures.TryGetValue((ushort)((group << 8) | room), out var row) ? row : null;

    public BlockGatePlacement? BlockGateIn(byte room)
        => _blockGates.TryGetValue(room, out var gate) ? gate : null;

    public StairPuzzleSetup? StairPuzzleIn(byte room) => _stairPuzzles.GetValueOrDefault(room);

    public IEnumerable<EntryShutterPlacement> EntryShuttersIn(RoomLayout layout)
    {
        if (!layout.IsLarge)
            yield break;
        for (var y = 0; y < layout.Height; y++)
            for (var x = 0; x < layout.Width; x++)
                if (_entryShutterTiles.TryGetValue(layout.TileAt(x, y), out var tile))
                    yield return new EntryShutterPlacement(checked((byte)(y * layout.Stride + x)), tile.Edge, tile.Open);
    }

    /// <summary>Resolve the present Maku Tree entrance at logical address $0038.</summary>
    public RoomEntry MakuTree(bool rescued, bool swapLayoutGroup = false)
    {
        RequireGame(Game.Ages);
        var choice = (swapLayoutGroup ? 2 : 0) + (rescued ? 1 : 0);
        return new RoomEntry(new LayoutAddress(_choices[choice].LayoutGroup, 0x38), _choices[choice], (byte)choice);
    }

    /// <summary>Resolve the rescued route, including the opened barrier in each room capture.</summary>
    public RoomEntry MakuPassage(byte room) => room switch
    {
        MakuWalk.TreeRoom => MakuTree(rescued: true) with { Variant = 4 },
        MakuWalk.TownRoom when Game == Game.Ages => new(new LayoutAddress(_choices[4].LayoutGroup, room), _choices[4], 5),
        MakuWalk.TownRoom => throw new InvalidOperationException("The Maku passage is only available in Ages."),
        _ => throw new ArgumentOutOfRangeException(nameof(room)),
    };

    /// <summary>Resolve a room in the admitted Maku Road column, starting with the city entrance.</summary>
    public RoomEntry MakuPath(byte room = MakuWalk.PathRoom)
    {
        RequireGame(Game.Ages);
        if (!MakuWalk.IsPathRoom(room))
            throw new ArgumentOutOfRangeException(nameof(room));

        var tileset = _choices[5];
        return new RoomEntry(new LayoutAddress(tileset.LayoutGroup, room), tileset,
            (byte)(6 + MakuWalk.PathRoom - room));
    }

    /// <summary>Resolve the two sides of the actual Lynna Village doorway.</summary>
    public RoomEntry PastMakuGate(bool inside)
    {
        RequireGame(Game.Ages);
        var tileset = _choices[inside ? 9 : 8];
        return new RoomEntry(new LayoutAddress(tileset.LayoutGroup,
            inside ? MakuWalk.PastPathRoom : MakuWalk.TownRoom), tileset, inside ? (byte)13 : (byte)12);
    }

    /// <summary>Resolve a supported room immediately beyond the past entrance.</summary>
    public RoomEntry PastMakuInterior(byte room = 0x0c) => room switch
    {
        0x0c => PastMakuGate(inside: true) with { Layout = new LayoutAddress(4, room), Variant = 14 },
        0x0a => PastMakuGate(inside: true) with { Layout = new LayoutAddress(4, room), Variant = 15 },
        0x0b => PastMakuGate(inside: true) with { Layout = new LayoutAddress(4, room), Variant = 16 },
        0x08 => PastMakuGate(inside: true) with { Layout = new LayoutAddress(4, room), Variant = 17 },
        0x09 => MakuPushRoom(),
        0x06 => PastMakuGate(inside: true) with { Layout = new LayoutAddress(4, room), Variant = 18 },
        0x07 => PastMakuGate(inside: true) with { Layout = new LayoutAddress(4, room), Variant = 19 },
        _ => throw new ArgumentOutOfRangeException(nameof(room)),
    };

    /// <summary>Resolve the present or past Maku Road floor graph.</summary>
    public DungeonFloor MakuRoadFloor(bool past = false)
    {
        RequireGame(Game.Ages);
        return new DungeonFloor(_makuFloors.AsSpan(past ? DungeonFloor.CellCount : 0, DungeonFloor.CellCount));
    }

    /// <summary>Resolve the original past Tree landscape after reaching the north stair.</summary>
    public RoomEntry PastMakuTree()
    {
        RequireGame(Game.Ages);
        var tileset = _choices[10];
        return new RoomEntry(new LayoutAddress(tileset.LayoutGroup, MakuWalk.TreeRoom), tileset, 20);
    }

    /// <summary>Resolve the source room of the Maku Road 30-Rupee reward.</summary>
    public RoomEntry MakuRupeeRoom()
    {
        RequireGame(Game.Ages);
        var tileset = _choices[6];
        return new RoomEntry(new LayoutAddress(tileset.LayoutGroup, 5), tileset, 10);
    }

    /// <summary>Resolve the original pushblock stairs chamber in past Maku Road.</summary>
    public RoomEntry MakuPushRoom()
    {
        RequireGame(Game.Ages);
        var tileset = _choices[7];
        return new RoomEntry(new LayoutAddress(tileset.LayoutGroup, 9), tileset, 11);
    }

    /// <summary>Resolve the first Temple Remains screen at logical address $0014.</summary>
    public RoomEntry TempleRemains(Season season, bool lava)
    {
        RequireGame(Game.Seasons);
        if ((uint)season >= 4)
            throw new ArgumentOutOfRangeException(nameof(season));

        var choice = (int)season + (lava ? 4 : 0);
        var index = lava ? unchecked((byte)(0x14 + _offsets[(int)season])) : (byte)0x14;
        return new RoomEntry(new LayoutAddress(_choices[choice].LayoutGroup, index), _choices[choice], (byte)choice);
    }

    /// <summary>Resolve the verified spring destination east of default Temple Remains.</summary>
    public RoomEntry TempleRemainsEast()
    {
        var entry = TempleRemains(Season.Spring, lava: false);
        return new RoomEntry(new LayoutAddress(entry.Layout.Group, 0x15), entry.Tileset, 8);
    }

    /// <summary>Resolve the verified spring destination below default Temple Remains.</summary>
    public RoomEntry TempleRemainsSouth()
    {
        var entry = TempleRemains(Season.Spring, lava: false);
        return new RoomEntry(new LayoutAddress(entry.Layout.Group, 0x24), entry.Tileset, 9);
    }

    /// <summary>Resolve the native first-sword chamber at logical Seasons $0406.</summary>
    public RoomEntry FirstSwordChamber()
    {
        RequireGame(Game.Seasons);
        var tileset = _choices[8];
        return new RoomEntry(new LayoutAddress(tileset.LayoutGroup, 6), tileset, 10);
    }

    public RoomEntry FirstSwordReturn()
    {
        RequireGame(Game.Seasons);
        var tileset = _choices[9];
        return new RoomEntry(new LayoutAddress(tileset.LayoutGroup, 0xd4), tileset, 11);
    }

    public RoomEntry FirstSwordEntranceRoom()
    {
        RequireGame(Game.Seasons);
        var tileset = _choices[10];
        return new RoomEntry(new LayoutAddress(tileset.LayoutGroup, 4), tileset, 12);
    }

    public void Write(Stream destination)
    {
        using var writer = new BinaryWriter(destination, Encoding.UTF8, leaveOpen: true);
        writer.Write(Magic);
        writer.Write(Version);
        writer.Write((byte)Game);
        writer.Write(_offsets);
        foreach (var choice in _choices)
            choice.Write(writer);
        writer.Write(_makuFloors);
        writer.Write(checked((byte)_blockShutters.Count));
        foreach (var rule in _blockShutters.Values)
        {
            writer.Write(rule.Room);
            writer.Write(checked((byte)rule.Push.Source));
            writer.Write((byte)rule.Direction);
            writer.Write(rule.Push.Floor);
            writer.Write(rule.Push.Settled);
            writer.Write(rule.InitialSource);
            writer.Write(rule.InitialDestination);
            writer.Write(rule.DoorTile);
            writer.Write(rule.ClosedDoor);
            writer.Write(rule.OpenDoor);
        }
        writer.Write(checked((byte)_randomEnemies.Length));
        foreach (var rule in _randomEnemies)
        {
            writer.Write(rule.Room);
            writer.Write(rule.Flags);
            writer.Write(rule.Enemy);
            writer.Write(rule.Subtype);
        }
        writer.Write(checked((byte)_floorBlockTiles.Count));
        foreach (var tile in _floorBlockTiles.Values)
        {
            writer.Write(tile.Metatile);
            writer.Write((byte)tile.Allowed);
            writer.Write(tile.Floor);
            writer.Write(tile.Settled);
        }
        writer.Write(checked((byte)_blockedDungeonSpawnTiles.Length));
        writer.Write(_blockedDungeonSpawnTiles);
        writer.Write(checked((byte)_enemyShutters.Length));
        foreach (var rule in _enemyShutters)
        {
            writer.Write(rule.Room);
            writer.Write(rule.Tile);
            writer.Write((byte)rule.Edge);
            writer.Write(rule.Closed);
            writer.Write(rule.Open);
            writer.Write(rule.RadiusY);
            writer.Write(rule.RadiusX);
        }
        writer.Write(checked((byte)_dropProbabilities.Count));
        foreach (var (enemy, probability) in _dropProbabilities.OrderBy(entry => entry.Key))
        {
            writer.Write(enemy);
            writer.Write(probability);
        }
        writer.Write(checked((byte)_pressureReveals.Count));
        foreach (var rule in _pressureReveals.Values)
        {
            writer.Write(rule.Room);
            writer.Write(rule.Switch.Tile);
            writer.Write(rule.Switch.Bit);
            writer.Write(rule.Switch.PressedTile);
            writer.Write(rule.Switch.RadiusY);
            writer.Write(rule.Switch.RadiusX);
            writer.Write(rule.Reveal.Tile);
            writer.Write(rule.Reveal.Trigger);
            writer.Write(rule.Reveal.RevealTile);
            writer.Write(rule.Reveal.Collision);
            writer.Write(rule.Reveal.Wait);
        }
        writer.Write(checked((ushort)_chests.Count));
        foreach (var (room, chest) in _chests.OrderBy(entry => entry.Key))
        {
            writer.Write(room);
            writer.Write(chest.Tile);
            writer.Write(chest.Treasure);
            writer.Write(chest.Subtype);
            writer.Write(chest.Presentation);
            writer.Write(chest.Parameter);
            writer.Write(chest.Text);
            writer.Write(chest.Graphics);
        }
        writer.Write(checked((byte)(_keyDoorTiles.Count + _entryShutterTiles.Count)));
        foreach (var door in _keyDoorTiles.Values.Concat(_entryShutterTiles.Values).OrderBy(door => door.Closed))
        {
            writer.Write(door.Closed);
            writer.Write((byte)((byte)door.Edge | (door.OpensOnEntry ? 0x80 : 0)));
            writer.Write(door.Open);
        }
        writer.Write(checked((byte)_stairPuzzles.Count));
        foreach (var puzzle in _stairPuzzles.Values)
        {
            var stairs = puzzle.Stairs;
            var button = puzzle.Switch;
            writer.Write(new byte[] { stairs.Room, stairs.Block, stairs.Stair, stairs.RevealedTile, stairs.PuffWait,
                button.Tile, button.Bit, button.PressedTile, button.RadiusY, button.RadiusX });
            writer.Write(checked((byte)puzzle.Shutters.Length));
            foreach (var gate in puzzle.Shutters)
            {
                var door = gate.Door;
                writer.Write(new byte[] { door.Tile, (byte)door.Edge, door.Closed, door.Open, door.RadiusY, door.RadiusX, gate.TriggerBit });
            }
        }
        writer.Write(checked((byte)_positionedEnemies.Length));
        foreach (var actor in _positionedEnemies)
            writer.Write(new byte[] { actor.Room, actor.Flags, actor.Enemy, actor.Subtype, actor.Y, actor.X });
        writer.Write(checked((byte)_blockGates.Count));
        foreach (var gate in _blockGates.Values.OrderBy(gate => gate.Room))
            writer.Write(new byte[] { gate.Room, gate.Tile, gate.ReleaseThreshold });
        writer.Write(checked((byte)_groundTreasures.Count));
        foreach (var row in _groundTreasures.Values.OrderBy(row => row.Group).ThenBy(row => row.Room))
            writer.Write(new byte[] { row.Group, row.Room, row.Y, row.X, row.Kind, row.Subtype });
        writer.Write(checked((byte)_tileWarps.Length));
        foreach (var warp in _tileWarps)
            writer.Write(new byte[] { warp.SourceGroup, warp.SourceRoom, warp.SourceTile,
                warp.DestinationGroup, warp.DestinationRoom, warp.DestinationTile, warp.ArrivalFacing });
        writer.Write(checked((byte)_npcTalk.Length));
        foreach (var npc in _npcTalk)
        {
            writer.Write(new byte[] { npc.Group, npc.Room, npc.Y, npc.X, npc.RadiusY, npc.RadiusX });
            writer.Write(npc.Text);
            writer.Write(npc.RequiredStoryFlag);
            writer.Write(npc.Script is not null);
            npc.Script?.Write(writer);
        }
        writer.Write(checked((byte)_tileSequences.Length));
        foreach (var sequence in _tileSequences)
        {
            writer.Write(new byte[] { sequence.Group, sequence.Room, sequence.CompletionFlag, checked((byte)sequence.Stages.Length), sequence.ShakeUpdates });
            foreach (var stage in sequence.Stages)
            {
                writer.Write(new byte[] { stage.Wait, checked((byte)stage.Tiles.Length), checked((byte)stage.Puffs.Length) });
                foreach (var tile in stage.Tiles)
                    writer.Write(new byte[] { tile.Tile, tile.Replacement, tile.Collision, tile.InterleaveTile ?? 0, tile.InterleaveTile is null ? (byte)0xff : tile.Alignment });
                foreach (var puff in stage.Puffs)
                {
                    writer.Write(puff.X);
                    writer.Write(puff.Y);
                }
            }
        }
        writer.Write(checked((byte)_edgeWarps.Length));
        foreach (var warp in _edgeWarps)
            writer.Write(new byte[] { warp.SourceGroup, warp.SourceRoom, (byte)warp.Edge, warp.DestinationGroup,
                warp.DestinationRoom, warp.StartX, warp.StartY, warp.RequiredRoomFlag });
        writer.Write(checked((byte)_encounters.Length));
        foreach (var encounter in _encounters)
        {
            writer.Write(new byte[] { encounter.Group, encounter.Room, checked((byte)encounter.Actors.Length) });
            foreach (var actor in encounter.Actors)
                writer.Write(new byte[] { actor.Flags, actor.Enemy, actor.Subtype, actor.Y, actor.X });
            writer.Write(encounter.Dialogue is not null);
            if (encounter.Dialogue is { } dialogue)
            {
                writer.Write(dialogue.LastEnemyText);
                writer.Write(dialogue.ClearedText);
                dialogue.Program.Write(writer);
            }
            writer.Write(encounter.Aftermath is not null);
            if (encounter.Aftermath is { } aftermath)
            {
                writer.Write(aftermath.SavedFlag);
                aftermath.Program.Write(writer);
                writer.Write(checked((byte)aftermath.Path.Length));
                foreach (var waypoint in aftermath.Path)
                {
                    writer.Write(waypoint.Horizontal);
                    writer.Write(waypoint.Target);
                }
            }
            writer.Write(encounter.Departure is not null);
            encounter.Departure?.Write(writer);
            writer.Write(encounter.Opening is not null);
            if (encounter.Opening is { } opening)
            {
                writer.Write(opening.Npc.X);
                writer.Write(opening.Npc.Y);
                writer.Write(opening.Puff.X);
                writer.Write(opening.Puff.Y);
                writer.Write(new[] { opening.PuffDelay, opening.Tile, opening.Replacement, opening.Collision, opening.Gravity });
                writer.Write(opening.JumpVelocity);
                writer.Write(opening.Approach.X);
                writer.Write(opening.Approach.Y);
                writer.Write(new[] { opening.ApproachRadiusY, opening.ApproachRadiusX, opening.HopPause });
                opening.Program.Write(writer);
            }
            writer.Write(encounter.Observer.HasValue);
            if (encounter.Observer is { } observer)
                writer.Write(new[] { observer.RadiusY, observer.RadiusX, observer.ReactionWait, observer.RestWait });
        }
        writer.Write(ScriptedChest is not null);
        if (ScriptedChest is { } scripted)
        {
            writer.Write(new[] { scripted.Tile, scripted.X, scripted.Y, scripted.RiseUpdates, scripted.Speed, scripted.GrantLevel, scripted.Return.Tile, scripted.Return.Facing });
            scripted.Program.Write(writer);
        }
        writer.Write(FirstSwordEntrance.HasValue);
        if (FirstSwordEntrance is { } caveDoor)
            writer.Write(new[] { caveDoor.SourceTile, caveDoor.ArrivalX, caveDoor.ArrivalY, caveDoor.Angle });
    }

    public static RoomEntryCatalog Read(Stream source, Game expectedGame)
    {
        using var reader = new BinaryReader(source, Encoding.UTF8, leaveOpen: true);
        var header = reader.ReadBytes(6);
        if (header.Length != 6 || !header.AsSpan(0, 4).SequenceEqual(Magic) ||
            header[4] != Version || header[5] != (byte)expectedGame)
            throw new InvalidDataException($"{expectedGame}: invalid entrance pack header.");

        var (offsetCount, choiceCount) = Shape(expectedGame);
        var offsets = reader.ReadBytes(offsetCount);
        var choices = new TilesetFields[choiceCount];
        for (var index = 0; index < choices.Length; index++)
            choices[index] = TilesetFields.Decode(reader.ReadBytes(8));
        var floors = reader.ReadBytes(FloorBytes(expectedGame));
        var count = source.ReadByte();
        if (count < 0)
            throw new InvalidDataException("Missing block/shutter rule count.");
        var shutters = new BlockShutterRule[count];
        for (var index = 0; index < count; index++)
        {
            var values = reader.ReadBytes(10);
            if (values.Length != 10 || values[2] > 3 || values[1] >= 192 || values[7] >= 192)
                throw new InvalidDataException("Invalid block/shutter rule.");
            var push = new BlockPushRule(values[1], (ScreenEdge)values[2], values[3], values[4]);
            if ((uint)push.DestinationFor((ScreenEdge)values[2]) >= 192)
                throw new InvalidDataException("Invalid block destination.");
            shutters[index] = new BlockShutterRule(values[0], push, values[5], values[6], values[7], values[8], values[9]);
        }
        var enemyCount = source.ReadByte();
        if (enemyCount < 0)
            throw new InvalidDataException("Missing random-enemy records.");
        var enemies = new RandomEnemyRule[enemyCount];
        for (var index = 0; index < enemyCount; index++)
        {
            var values = reader.ReadBytes(4);
            if (values.Length != 4 || (values[1] >> 5) == 0)
                throw new InvalidDataException("Invalid random-enemy rule.");
            enemies[index] = new RandomEnemyRule(values[0], values[1], values[2], values[3]);
        }
        var floorBlockCount = source.ReadByte();
        if (floorBlockCount < 0)
            throw new InvalidDataException("Missing floor-block definitions.");
        var floorBlocks = new FloorBlockTile[floorBlockCount];
        for (var index = 0; index < floorBlocks.Length; index++)
        {
            var values = reader.ReadBytes(4);
            if (values.Length != 4 || values[1] == 0 || (values[1] & 15) != 0)
                throw new InvalidDataException("Invalid floor-block tile definition.");
            floorBlocks[index] = new FloorBlockTile(values[0], (DPad)values[1], values[2], values[3]);
        }
        var blockedCount = source.ReadByte();
        if (blockedCount < 0)
            throw new InvalidDataException("Missing enemy spawn surface filter.");
        var blocked = reader.ReadBytes(blockedCount);
        var shutterCount = source.ReadByte();
        if (blocked.Length != blockedCount || shutterCount < 0)
            throw new InvalidDataException("Missing enemy shutter records.");
        var enemyShutters = new ShutterPlacement[shutterCount];
        for (var index = 0; index < shutterCount; index++)
        {
            var values = reader.ReadBytes(7);
            if (values.Length != 7 || values[1] >= 176 || (values[1] & 15) == 15 || values[2] > 3 ||
                values[5] == 0 || values[6] == 0)
                throw new InvalidDataException("Invalid enemy shutter record.");
            enemyShutters[index] = new(values[0], values[1], (ScreenEdge)values[2], values[3], values[4], values[5], values[6]);
        }
        var probabilityCount = source.ReadByte();
        if (probabilityCount < 0)
            throw new InvalidDataException("Missing enemy drop probabilities.");
        var probabilities = new Dictionary<byte, ulong>(probabilityCount);
        for (var index = 0; index < probabilityCount; index++)
        {
            var values = reader.ReadBytes(9);
            if (values.Length != 9 || !probabilities.TryAdd(values[0], BinaryPrimitives.ReadUInt64LittleEndian(values.AsSpan(1))))
                throw new InvalidDataException("Truncated or repeated enemy drop probability.");
        }
        var revealCount = source.ReadByte();
        if (revealCount < 0)
            throw new InvalidDataException("Missing pressure-reveal records.");
        var reveals = new PressureRevealRule[revealCount];
        for (var index = 0; index < revealCount; index++)
        {
            var values = reader.ReadBytes(11);
            if (values.Length != 11 || values[1] >= 176 || (values[1] & 15) == 15 || values[2] > 7 ||
                values[4] == 0 || values[5] == 0 || values[6] >= 176 || (values[6] & 15) == 15 ||
                values[7] != 1 << values[2] || values[9] > 15 || values[10] == 0)
                throw new InvalidDataException("Invalid pressure-reveal record.");
            reveals[index] = new(values[0], new(values[1], values[2], values[3], values[4], values[5]),
                new(values[6], values[7], values[8], values[9], values[10]));
        }
        var chestHeader = reader.ReadBytes(2);
        if (chestHeader.Length != 2)
            throw new InvalidDataException("Missing chest table count.");
        var chestCount = BinaryPrimitives.ReadUInt16LittleEndian(chestHeader);
        var chests = new Dictionary<ushort, ChestPlacement>(chestCount);
        for (var index = 0; index < chestCount; index++)
        {
            var values = reader.ReadBytes(9);
            if (values.Length != 9 || values[1] > 7 || values[2] >= 0xb0 || (values[2] & 15) == 15 ||
                !chests.TryAdd(BinaryPrimitives.ReadUInt16LittleEndian(values),
                    new ChestPlacement(values[2], values[3], values[4], values[5], values[6], values[7], values[8])))
                throw new InvalidDataException("Invalid chest row.");
        }
        var keyDoorCount = source.ReadByte();
        if (keyDoorCount is < 0 or > 8)
            throw new InvalidDataException("Invalid small-key door table count.");
        var keyDoorTiles = new DungeonDoorTile[keyDoorCount];
        var doorTypes = new HashSet<byte>();
        for (var index = 0; index < keyDoorCount; index++)
        {
            var values = reader.ReadBytes(3);
            if (values.Length != 3 || (values[1] & 0x7c) != 0 || !doorTypes.Add(values[0]))
                throw new InvalidDataException("Invalid small-key door record.");
            keyDoorTiles[index] = new DungeonDoorTile(values[0], (ScreenEdge)(values[1] & 3), values[2], (values[1] & 0x80) != 0);
        }
        var puzzleCount = source.ReadByte();
        if (puzzleCount < 0)
            throw new InvalidDataException("Missing stair puzzle records.");
        var stairPuzzles = new StairPuzzleSetup[puzzleCount];
        for (var index = 0; index < puzzleCount; index++)
        {
            var values = reader.ReadBytes(10);
            var shuttersCount = source.ReadByte();
            if (values.Length != 10 || shuttersCount is < 0 or > 4 || values[1] >= 176 || values[2] >= 176 ||
                values[5] >= 176 || values[6] > 7 || values[4] == 0 || values[8] == 0 || values[9] == 0)
                throw new InvalidDataException("Invalid stair puzzle.");
            var triggerShutters = new TriggerShutterPlacement[shuttersCount];
            for (var j = 0; j < triggerShutters.Length; j++)
            {
                var door = reader.ReadBytes(7);
                if (door.Length != 7 || door[0] >= 176 || door[1] > 3 || door[4] == 0 || door[5] == 0 || door[6] > 7)
                    throw new InvalidDataException("Invalid trigger shutter.");
                triggerShutters[j] = new(new(values[0], door[0], (ScreenEdge)door[1], door[2], door[3], door[4], door[5]), door[6]);
            }
            stairPuzzles[index] = new(new(values[0], values[1], values[2], values[3], values[4]),
                new(values[5], values[6], values[7], values[8], values[9]), triggerShutters);
        }
        var positionedCount = source.ReadByte();
        if (positionedCount < 0)
            throw new InvalidDataException("Missing fixed-position enemy records.");
        var positioned = new PositionedEnemyPlacement[positionedCount];
        for (var index = 0; index < positionedCount; index++)
        {
            var values = reader.ReadBytes(6);
            if (values.Length != 6 || (values[2] & 0x80) != 0 || values[4] >= 176 || values[5] >= 240)
                throw new InvalidDataException("Invalid fixed-position enemy record.");
            positioned[index] = new(values[0], values[1], values[2], values[3], values[4], values[5]);
        }
        var blockGateCount = source.ReadByte();
        if (blockGateCount < 0)
            throw new InvalidDataException("Missing push-block gate records.");
        var blockGates = new BlockGatePlacement[blockGateCount];
        var gateRooms = new HashSet<byte>();
        for (var index = 0; index < blockGateCount; index++)
        {
            var values = reader.ReadBytes(3);
            if (values.Length != 3 || values[1] >= 176 || values[2] == 0 || !gateRooms.Add(values[0]))
                throw new InvalidDataException("Invalid push-block gate record.");
            blockGates[index] = new(values[0], values[1], values[2]);
        }
        var treasureCount = source.ReadByte();
        if (treasureCount < 0)
            throw new InvalidDataException("Missing fixed treasure records.");
        var groundTreasures = new GroundTreasurePlacement[treasureCount];
        var treasureRooms = new HashSet<ushort>();
        for (var index = 0; index < treasureCount; index++)
        {
            var row = reader.ReadBytes(6);
            if (row.Length != 6 || row[0] >= LayoutPack.GroupCount(expectedGame) || row[2] >= 176 || row[3] >= 240 ||
                !treasureRooms.Add((ushort)((row[0] << 8) | row[1])))
                throw new InvalidDataException("Invalid fixed treasure record.");
            groundTreasures[index] = new(row[0], row[1], row[2], row[3], row[4], row[5]);
        }
        var warpCount = source.ReadByte();
        if (warpCount < 0)
            throw new InvalidDataException("Missing position warp records.");
        var tileWarps = new TileWarpPlacement[warpCount];
        for (var index = 0; index < warpCount; index++)
        {
            var row = reader.ReadBytes(7);
            if (row.Length != 7 || row[0] > 4 || row[3] > 4 || row[2] >= 176 || row[5] >= 176 || row[6] > 3)
                throw new InvalidDataException("Invalid position warp record.");
            tileWarps[index] = new(row[0], row[1], row[2], row[3], row[4], row[5], row[6]);
        }
        var npcCount = source.ReadByte();
        if (npcCount < 0)
            throw new InvalidDataException("Missing ordinary NPC placements.");
        var npcTalk = new NpcTalkPlacement[npcCount];
        for (var index = 0; index < npcCount; index++)
        {
            var row = reader.ReadBytes(9);
            if (row.Length != 9 || row[0] > 4 || row[2] >= 176 || row[3] >= 240 || row[4] is 0 or > 16 || row[5] is 0 or > 16)
                throw new InvalidDataException("Invalid ordinary NPC placement.");
            var hasScript = reader.ReadByte();
            if (hasScript > 1)
                throw new InvalidDataException("Invalid ordinary NPC event script marker.");
            var text = BinaryPrimitives.ReadUInt16LittleEndian(row.AsSpan(6));
            var script = hasScript == 1 ? SceneProgram.Read(reader) : null;
            if (script is not null && !script.IsImmediateConversation(text))
                throw new InvalidDataException("An ordinary NPC event script must expose its single imported text.");
            npcTalk[index] = new(row[0], row[1], row[2], row[3], row[4], row[5], text, row[8], script);
        }
        var sequenceCount = source.ReadByte();
        if (sequenceCount < 0)
            throw new InvalidDataException("Missing timed tile sequences.");
        var sequences = new TimedTileRecipe[sequenceCount];
        for (var index = 0; index < sequences.Length; index++)
        {
            var sequenceHeader = reader.ReadBytes(5);
            if (sequenceHeader.Length != 5 || sequenceHeader[0] > 4 || sequenceHeader[2] == 0 || sequenceHeader[3] is 0 or > 16)
                throw new InvalidDataException("Invalid timed tile sequence.");
            var stages = new TimedTileStage[sequenceHeader[3]];
            for (var frame = 0; frame < stages.Length; frame++)
            {
                var stage = reader.ReadBytes(3);
                if (stage.Length != 3 || (frame < stages.Length - 1 && stage[0] == 0) || stage[1] > 16 || stage[2] > 16)
                    throw new InvalidDataException("Invalid timed tile stage.");
                var tiles = new TimedTileChange[stage[1]];
                for (var tile = 0; tile < tiles.Length; tile++)
                {
                    var row = reader.ReadBytes(5);
                    if (row.Length != 5 || row[0] >= 176 || row[2] > 15 || (row[4] > 3 && row[4] != 0xff))
                        throw new InvalidDataException("Invalid timed tile change.");
                    tiles[tile] = new(row[0], row[1], row[2], row[4] == 0xff ? null : row[3], row[4]);
                }
                var puffs = new WalkingPosition[stage[2]];
                for (var puff = 0; puff < puffs.Length; puff++)
                    puffs[puff] = new(reader.ReadUInt16(), reader.ReadUInt16());
                stages[frame] = new(stage[0], tiles, puffs);
            }
            sequences[index] = new(sequenceHeader[0], sequenceHeader[1], sequenceHeader[2], stages, sequenceHeader[4]);
        }
        var edgeCount = source.ReadByte();
        if (edgeCount < 0)
            throw new InvalidDataException("Missing vertical edge warp records.");
        var edgeWarps = new VerticalEdgeWarpPlacement[edgeCount];
        for (var index = 0; index < edgeWarps.Length; index++)
        {
            var row = reader.ReadBytes(8);
            if (row.Length != 8 || row[0] > 4 || row[3] > 4 || row[2] is not (0 or 2))
                throw new InvalidDataException("Invalid vertical edge warp record.");
            edgeWarps[index] = new(row[0], row[1], (ScreenEdge)row[2], row[3], row[4], row[5], row[6], row[7]);
        }
        var encounterCount = source.ReadByte();
        if (encounterCount < 0)
            throw new InvalidDataException("Missing scripted encounter records.");
        var encounters = new ScriptedEncounter[encounterCount];
        for (var index = 0; index < encounters.Length; index++)
        {
            var row = reader.ReadBytes(3);
            if (row.Length != 3 || row[0] > 4 || row[2] is 0 or > 7)
                throw new InvalidDataException("Invalid scripted encounter.");
            var actors = new PositionedEnemyPlacement[row[2]];
            for (var slot = 0; slot < actors.Length; slot++)
            {
                var cell = reader.ReadBytes(5);
                if (cell.Length != 5 || cell[1] >= 128 || cell[3] >= 176 || cell[4] >= 240)
                    throw new InvalidDataException("Invalid scripted enemy placement.");
                actors[slot] = new(row[1], cell[0], cell[1], cell[2], cell[3], cell[4]);
            }
            EncounterDialogueRecipe? dialogue = reader.ReadByte() switch
            {
                0 => null,
                1 => new(reader.ReadUInt16(), reader.ReadUInt16(), SceneProgram.Read(reader)),
                _ => throw new InvalidDataException("Invalid encounter dialogue marker.")
            };
            if (dialogue is not null && !dialogue.Program.TextIds.SequenceEqual([dialogue.LastEnemyText, dialogue.ClearedText]))
                throw new InvalidDataException("Invalid encounter warning or victory text.");
            var hasAftermath = reader.ReadByte();
            if (hasAftermath > 1)
                throw new InvalidDataException("Invalid encounter aftermath marker.");
            EncounterAftermathRecipe? aftermath = null;
            if (hasAftermath == 1)
            {
                var savedFlag = reader.ReadByte();
                var program = SceneProgram.Read(reader);
                if (program.TextIds.Count() != 2)
                    throw new InvalidDataException("Invalid aftermath dialogue.");
                var pathCount = reader.ReadByte();
                if (pathCount is 0 or > 16)
                    throw new InvalidDataException("Invalid cutscene path length.");
                var path = new AxisWaypoint[pathCount];
                for (var step = 0; step < pathCount; step++)
                {
                    var axis = reader.ReadByte();
                    if (axis > 1)
                        throw new InvalidDataException("Invalid cutscene path axis.");
                    path[step] = new(axis == 1, reader.ReadByte());
                }
                aftermath = new(path, program, savedFlag);
            }
            var hasDeparture = reader.ReadByte();
            if (hasDeparture > 1 || (hasDeparture == 1 && aftermath is null))
                throw new InvalidDataException("Invalid departure dialogue marker.");
            var departure = hasDeparture == 1 ? SceneProgram.Read(reader) : null;
            var hasOpening = reader.ReadByte();
            if (hasOpening > 1)
                throw new InvalidDataException("Invalid encounter opening marker.");
            EncounterOpeningRecipe? opening = null;
            if (hasOpening == 1)
            {
                var npc = new WalkingPosition(reader.ReadUInt16(), reader.ReadUInt16());
                var puff = new WalkingPosition(reader.ReadUInt16(), reader.ReadUInt16());
                var settings = reader.ReadBytes(5);
                if (settings.Length != 5 || settings[0] == 0 || settings[4] == 0)
                    throw new InvalidDataException("Invalid encounter opening timing.");
                var jump = reader.ReadInt16();
                if (jump >= 0)
                    throw new InvalidDataException("An encounter hop must begin upward.");
                var approach = new WalkingPosition(reader.ReadUInt16(), reader.ReadUInt16());
                var approachSettings = reader.ReadBytes(3);
                if (approachSettings.Length != 3 || approachSettings.Contains((byte)0))
                    throw new InvalidDataException("Invalid encounter approach settings.");
                var program = SceneProgram.Read(reader);
                if (program.TextIds.Count() != 3)
                    throw new InvalidDataException("Invalid encounter opening dialogue.");
                opening = new(npc, puff, settings[0], settings[1], settings[2], settings[3],
                    jump, settings[4], approach, approachSettings[0], approachSettings[1], approachSettings[2], program);
            }
            var hasObserver = reader.ReadByte();
            if (hasObserver > 1 || (hasObserver == 1 && opening is null))
                throw new InvalidDataException("Invalid encounter NPC marker.");
            EncounterObserverRecipe? observer = null;
            if (hasObserver == 1)
            {
                var npc = reader.ReadBytes(4);
                if (npc.Length != 4 || npc.Any(value => value == 0))
                    throw new InvalidDataException("Invalid encounter NPC reaction record.");
                observer = new(npc[0], npc[1], npc[2], npc[3]);
            }
            encounters[index] = new(row[0], row[1], actors, dialogue, aftermath, departure, opening, observer);
        }
        var hasScriptedChest = source.ReadByte();
        if (hasScriptedChest is < 0 or > 1)
            throw new InvalidDataException("Invalid scripted chest marker.");
        ScriptedChestRecipe? scriptedChest = null;
        if (hasScriptedChest == 1)
        {
            var row = reader.ReadBytes(8);
            if (row.Length != 8 || row[0] >= 0xb0 || row[1] >= 240 || row[2] >= 176 || row[3] == 0 || row[4] == 0 || row[5] == 0 || row[7] > 3)
                throw new InvalidDataException("Invalid scripted chest motion.");
            var program = SceneProgram.Read(reader);
            if (program.TextIds.Count() != 1)
                throw new InvalidDataException("Invalid scripted chest dialogue.");
            scriptedChest = new(row[0], row[1], row[2], row[3], row[4], row[5], program, new(row[6], row[7]));
        }
        var hasDoorway = source.ReadByte();
        if (hasDoorway is < 0 or > 1)
            throw new InvalidDataException("Invalid entrance doorway marker.");
        DoorwayPlacement? firstSwordEntrance = null;
        if (hasDoorway == 1)
        {
            var row = reader.ReadBytes(4);
            if (row.Length != 4 || row[0] >= 0x80 || row[1] >= 240 || row[3] is not (0 or 16))
                throw new InvalidDataException("Invalid entrance doorway arrival.");
            firstSwordEntrance = new(row[0], row[1], row[2], row[3]);
        }
        if (source.ReadByte() != -1)
            throw new InvalidDataException($"{expectedGame}: trailing bytes in entrance catalog.");

        return new RoomEntryCatalog(expectedGame, offsets, choices, floors, shutters, enemies, floorBlocks, blocked, enemyShutters, probabilities, reveals, chests, keyDoorTiles, stairPuzzles, positioned, blockGates, groundTreasures, tileWarps, npcTalk, sequences, edgeWarps, encounters, scriptedChest, firstSwordEntrance);
    }

    private void RequireGame(Game expected)
    {
        if (Game != expected)
            throw new InvalidOperationException($"Cannot resolve a room in {expected} from a {Game} catalog.");
    }

    private static int FloorBytes(Game game) => game == Game.Ages ? 2 * DungeonFloor.CellCount : 0;

    private static (int Offsets, int Choices) Shape(Game game) => game switch
    {
        Game.Ages => (0, 11),
        Game.Seasons => (4, 11),
        _ => throw new ArgumentOutOfRangeException(nameof(game)),
    };
}
