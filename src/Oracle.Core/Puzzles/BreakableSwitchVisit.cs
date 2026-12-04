namespace Oracle.Core;

/// <summary>A weapon-sensitive part and the bit it contributes to its shared puzzle.</summary>
public readonly record struct BreakableSwitchPlacement(LayoutAddress Room, byte Tile, byte Mask)
{
    public WalkingPosition Position => RoomTileState.CellCenter(Tile);
}

/// <summary>Admits the native part and its companion event without relying on room addresses.</summary>
public sealed class BreakableSwitchPuzzle(BreakableSwitchScripts scripts, RoomObjectCatalog objects, byte mode = 0)
{
    internal BreakableSwitchScripts Scripts => scripts;

    public BreakableSwitchPlacement? Find(LayoutAddress room)
    {
        var records = objects.Select(room.Group, room.Index, mode).ToArray();
        if (!records.Any(actor => actor.Kind is RoomObjectKind.Interaction or RoomObjectKind.PositionedInteraction &&
            actor.Id == scripts.Interaction && actor.Subtype == scripts.Subtype))
            return null;

        var parts = records.Where(actor => actor.Kind == RoomObjectKind.TilePart && actor.Id == scripts.Part).ToArray();
        return parts is [{ Subtype: var mask, Parameter: var tile }] && System.Numerics.BitOperations.IsPow2((uint)mask)
            ? new(room, tile, mask) : null;
    }

    /// <summary>Check the native room-flag group, including the current part.</summary>
    internal bool IsComplete(BreakableSwitchPlacement current, Func<LayoutAddress, byte> roomFlags)
    {
        byte expected = 0, active = current.Mask;
        for (var index = 0; index <= byte.MaxValue; index++)
        {
            var room = new LayoutAddress(current.Room.Group, (byte)index);
            if (Find(room) is not { } placed)
                continue;
            expected |= placed.Mask;
            if ((roomFlags(room) & scripts.RoomFlag) != 0)
                active |= placed.Mask;
        }
        return expected != current.Mask && active == expected;
    }
}

/// <summary>Stages part impact, then runs the imported ordinary and optional completion scene.</summary>
internal sealed class BreakableSwitchVisit(BreakableSwitchPlacement placement, bool broken)
{
    private bool _hit;
    private SceneScript? _scene;
    private bool _completion;
    private bool _pendingScene;
    public bool Broken { get; private set; } = broken;
    public bool Locked { get; private set; }
    public ushort? Text => _scene?.Text;

    internal void Strike(SwordBlade blade, byte radiusY, byte radiusX)
    {
        if (!Broken && blade.HitsActor(placement.Position, radiusY, radiusX))
            _hit = true;
    }

    internal void CloseText() => _scene?.CloseText();

    internal bool Tick(BreakableSwitchPuzzle puzzle, Func<LayoutAddress, byte> roomFlags,
        Action<RoomSceneEffect, ushort> apply)
    {
        // Hits are posted late in the frame and received in the next part update.
        if (_hit)
        {
            _hit = false;
            Broken = true;
            _pendingScene = true;
            return false;
        }
        if (_scene is null && !_pendingScene)
            return false;

        if (_pendingScene)
        {
            _pendingScene = false;
            _scene = new(puzzle.Scripts.OnBreak, applyRoomEffect: Effect);
        }
        else if (_scene?.Complete == true)
        {
            if (!_completion && puzzle.IsComplete(placement, roomFlags))
            {
                _completion = true;
                _scene = new(puzzle.Scripts.OnComplete, applyRoomEffect: Effect);
                apply(RoomSceneEffect.ShakeMagnitude, 2);
                return true; // The native handler selects the new program without running it yet.
            }
            Locked = false;
            _scene = null;
            return false;
        }

        _scene!.Tick(SceneSignal.None, default);
        return true;

        void Effect(RoomSceneEffect effect, ushort value)
        {
            if (effect == RoomSceneEffect.SetControlLock)
                Locked = value != 0;
            apply(effect, value);
        }
    }
}
