
namespace Oracles;

// shared native push, shutter, button and staircase parameters.
internal class DungeonPuzzleDatabase
{
    private readonly string _root;
    private IReadOnlyList<CutsceneCommand>? _enemyClearChestCommands;
    internal IReadOnlyList<CutsceneCommand> EnemyClearChestCommands => _enemyClearChestCommands ??=
        CutsceneCommandCatalog.Load(_root+"cutscenes/enemy_clear_chest_commands.tsv");
    private IReadOnlyList<CutsceneCommand>? _shutterCommands;
    internal IReadOnlyList<CutsceneCommand> ShutterCommands => _shutterCommands ??=
        CutsceneCommandCatalog.Load(_root + "cutscenes/enemy_shutter_commands.tsv");
    private int[]? _shutterCursors;

    internal int ShutterEntry(int subId)
    {
        if (subId is not (>= 4 and <= 11 or >= 0x10 and <= 0x13)) throw new ArgumentOutOfRangeException(nameof(subId));
        string direction = (subId & 3) switch
        {
            0 => "up", 1 => "right", 2 => "down", _ => "left"
        };
        string entry = (subId < 8 ? "doorController_controlledByTriggers_" :
            subId < 0x10 ? "doorController_shutUntilEnemiesDead_" :
            "doorController_closeAfterLinkEnters_") + direction;
        return ShutterCommands.Single(command => command.Source.Script == entry &&
            command is CutsceneSetCollisionRadiiCommand).Source.CommandIndex;
    }

    internal int MinecartShutterEntry(int subId)
    {
        string name = subId switch
        {
            0 => "doorOpenerScript",
            0x0c => "doorController_minecartDoor_up",
            0x0d => "doorController_minecartDoor_right",
            0x0e => "doorController_minecartDoor_down",
            0x0f => "doorController_minecartDoor_left",
            _ => throw new ArgumentOutOfRangeException(nameof(subId))
        };
        return ShutterCommands.First(command => command.Source.Script == name).Source.CommandIndex;
    }

    internal int ShutterCursor(int instruction) =>
        (_shutterCursors ??= LoadShutterCursors())[instruction];

    private int[] LoadShutterCursors()
    {
        var table = GeneratedTable.Load(_root + "cutscenes/enemy_shutter_script_cursors.tsv",
            new("Door shutter native script continuations", GeneratedTableKeySemantics.Ordered,
                ["index", "cursor"], headerRequired: true));
        if (table.Rows.Count != ShutterCommands.Count)
            throw new InvalidOperationException("Door shutter command and native cursor counts differ.");
        return table.Rows.Select((row, i) => row.UnsignedDecimal(0) == i && row.HexWord(1) is >= 0x4000 and <= 0x7fff
            ? row.HexWord(1) : throw row.Invalid(1, "ordered door shutter native cursor")).ToArray();
    }

    private readonly Dictionary<string,int> _puzzleConstants = new(StringComparer.Ordinal);
    internal int PushableBlock => PuzzleConstant("pushable-block");
    internal int PushDelay => PuzzleConstant("push-delay");
    internal int SolveWait => PuzzleConstant("solve-wait");
    internal int ChestPuffWait => PuzzleConstant("chest-puff-wait");
    internal int SolveSound => PuzzleConstant("solve-sound");
    internal int DoorFrameWait => PuzzleConstant("door-frame-wait");
    internal int OpenTile => PuzzleConstant("open-tile");
    internal int DoorSound => PuzzleConstant("door-sound");
    internal readonly record struct BridgeDirection(int HalfTile, int FullTile, int Step, int WaitUpdates);
    private BridgeDirection[]? _bridgeDirections;
    internal BridgeDirection Bridge(int angle) => (_bridgeDirections ??= LoadBridgeDirections())[angle];

    private BridgeDirection[] LoadBridgeDirections()
    {
        var table = GeneratedTable.Load(_root + "objects/bridge_spawner.tsv",
            new("PART $0c", GeneratedTableKeySemantics.Ordered,
                ["angle", "half", "full", "step", "wait"], headerRequired: true));
        if (table.Rows.Count != 4) throw new InvalidOperationException($"{table.Path}: expected four bridge directions.");
        return table.Rows.Select((row, angle) =>
        {
            if (row.Decimal(0) != angle) throw row.Invalid(0, "PART $0c direction order");
            return new BridgeDirection(row.HexByte(1), row.HexByte(2), row.HexByte(3), row.Decimal(4, 1, byte.MaxValue));
        }).ToArray();
    }

    internal int DoorTorchWait => PuzzleConstant("door-torch-wait");
    internal int DoorEntryScratchMask => PuzzleConstant("door-entry-scratch-mask");
    internal int ButtonTile => PuzzleConstant("button-tile");
    internal int PressedButtonTile => PuzzleConstant("pressed-button-tile");
    internal int ButtonRadiusY => PuzzleConstant("button-radius-y");
    internal int ButtonRadiusX => PuzzleConstant("button-radius-x");
    internal int ButtonObjectReleaseDelay => PuzzleConstant("button-object-release-delay");
    internal int ButtonSound => PuzzleConstant("button-sound");
    internal int RespawningBushCutTile => PuzzleConstant("respawning-bush-cut-tile");
    internal int RespawningBushRegenTile => PuzzleConstant("respawning-bush-regen-tile");
    internal int RespawningBushReadyTile => PuzzleConstant("respawning-bush-ready-tile");
    internal int RespawningBushDelay => PuzzleConstant("respawning-bush-delay");
    internal int RespawningBushRegenWait => PuzzleConstant("respawning-bush-regen-wait");
    internal int RespawningBushReadyWait => PuzzleConstant("respawning-bush-ready-wait");
    internal int RespawningBushRadiusY => PuzzleConstant("respawning-bush-radius-y");
    internal int RespawningBushRadiusX => PuzzleConstant("respawning-bush-radius-x");
    internal int EnemyStairTile(int sourceTile) => PuzzleConstant($"enemy-stair-tile-{sourceTile-0x40}");
    internal int DoorAngle(int subId) => subId switch
    {
        0 => 0x10, // doorOpenerScript with angle ANGLE_DOWN (D3 essence shutter).
        >=0x04 and <=0x0b => 0x10+(subId&3)*2,
        >=0x10 and <=0x17 => PuzzleConstant($"door-angle-{subId:x2}"),
        _ => throw new ArgumentOutOfRangeException(nameof(subId),$"Unsupported INTERAC$1e shutter subid${subId:x2}.")
    };
    internal int DoorRadiusY(int subId) => subId>=0x10 ? PuzzleConstant($"door-y-{subId:x2}") : (subId&1)==0 ? 10 : 8;
    internal int DoorRadiusX(int subId) => subId>=0x10 ? PuzzleConstant($"door-x-{subId:x2}") : (subId&1)==0 ? 8 : 10;
    internal int DoorTorchCount(int subId) => PuzzleConstant($"door-speed-{subId:x2}");
    internal int ClosedTile(int subId) => ((DoorAngle(subId)>>1)&3) switch
    {
        0 => PuzzleConstant("closed-up"), 1 => PuzzleConstant("closed-right"),
        2 => PuzzleConstant("closed-down"), _ => PuzzleConstant("closed-left")
    };

    internal DungeonPuzzleDatabase(string root)
    {
        _root=root;
        var table=GeneratedTable.Load(root+"objects/dungeon_puzzle_constants.tsv",
            new("native dungeon puzzle parameters",GeneratedTableKeySemantics.Unique,
                ["key","value"],["key"],headerRequired:true));
        foreach(var row in table.Rows)_puzzleConstants.Add(row.RequiredString(0),row.Decimal(1));
        const int common = 32, fieldsPerDoor = 4;
        int profiles = OracleAssetPack.GameFor(root) == OracleGame.Ages ? 8 : 6;
        int expected = common + profiles * fieldsPerDoor;
        if (_puzzleConstants.Count != expected)
            throw new InvalidOperationException($"{table.Path}: expected {expected} native dungeon puzzle parameters.");
    }
    protected int PuzzleConstant(string key) => _puzzleConstants.TryGetValue(key,out int value)?value:
        throw new KeyNotFoundException($"Native dungeon puzzle parameter '{key}' was not imported.");
}
