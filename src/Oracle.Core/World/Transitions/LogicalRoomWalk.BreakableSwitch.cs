namespace Oracle.Core;

public sealed partial class LogicalRoomWalk
{
    private BreakableSwitchPuzzle? _switchPuzzle;
    private BreakableSwitchVisit? _breakableSwitch;
    private Func<ushort, NativeTextbox?>? _switchText;
    private OracleRandom? _switchRandom;
    private readonly RoomScreenShake _switchShake = new();
    private byte _switchRadiusY, _switchRadiusX;

    public BreakableSwitchPlacement? BreakableSwitch { get; private set; }
    public bool SwitchBroken => _breakableSwitch?.Broken == true;
    public NativeTextbox? SwitchText { get; private set; }

    public void EnableBreakableSwitches(BreakableSwitchPuzzle puzzle, BreakableSwitchArtwork part,
        OracleRandom random, Func<ushort, NativeTextbox?> text)
    {
        (_switchPuzzle, _switchRadiusY, _switchRadiusX, _switchRandom, _switchText) =
            (puzzle, part.RadiusY, part.RadiusX, random, text);
        EnterBreakableSwitch();
    }

    private void EnterBreakableSwitch()
    {
        _switchShake.Clear();
        SwitchText = null;
        BreakableSwitch = _switchPuzzle?.Find(Room.Address);
        _breakableSwitch = null;
        if (BreakableSwitch is not { } placement || _switchPuzzle is not { Scripts: var scripts } ||
            (uint)placement.Tile >= _tiles.Collisions.Length)
            return;
        _tiles.Replace(placement.Tile, scripts.BaseTile, scripts.Collision);
        _breakableSwitch = new(placement, (RoomFlags & scripts.RoomFlag) != 0);
    }

    private bool TickBreakableSwitch(byte pressed, int frame)
    {
        if (_breakableSwitch is not { } part || _switchPuzzle is not { } puzzle)
            return false;
        if (SwitchText is { } open)
        {
            open.Tick((pressed & 3) != 0, (pressed & 0xf0) != 0, frame);
            if (!open.IsOpen)
            {
                SwitchText = null;
                part.CloseText();
            }
            return true;
        }

        var consumed = part.Tick(puzzle, RoomFlagsAt, Apply);
        if (_switchRandom is not null)
            _switchShake.Tick(_switchRandom);
        if (part.Text is ushort line)
        {
            SwitchText = _switchText?.Invoke(line) ?? throw new InvalidOperationException($"Missing native room script text ${line:x4}.");
            SwitchText.Open();
        }
        return consumed;

        void Apply(RoomSceneEffect effect, ushort value)
        {
            switch (effect)
            {
                case RoomSceneEffect.OrRoomFlags:
                    _progress.Merge(Room.Address, (byte)value);
                    break;
                case RoomSceneEffect.SetStoryFlag:
                    _storyFlags.Add((byte)value);
                    break;
                case RoomSceneEffect.ShakeScreenX:
                    _switchShake.Start(value, horizontalOnly: true);
                    break;
                case RoomSceneEffect.ShakeMagnitude:
                    _switchShake.Magnitude = (byte)value;
                    break;
                case RoomSceneEffect.PlaySound:
                    // Publish the original cue through the room's existing effect channel.
                    var position = BreakableSwitch!.Value.Position;
                    RewardCues = [.. RewardCues, new(effect, value, (byte)(position.Y >> 8), (byte)(position.X >> 8))];
                    break;
            }
        }
    }
}
