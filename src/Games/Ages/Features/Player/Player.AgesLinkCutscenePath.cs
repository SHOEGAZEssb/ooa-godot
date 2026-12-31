namespace Oracles;

public partial class Player
{
    private const byte PathSubId = 5;
    private object? _agesLinkPathOwner;
    internal bool AgesLinkCutscenePathPending => _agesLinkPathOwner is not null;
    // The path interpreter reads this actual waypoint cursor on every state1 visit.
    internal int? NativeAgesLinkPathCursor => _agesLinkPathOwner is not null &&
        NativeDispatchId == CutsceneLinkId && _inventory.RuntimeState.ReadField("wLinkIDOverride") == 0 &&
        _inventory.RuntimeState.ReadWramByte(LinkSubIdAddress) == PathSubId &&
        _inventory.RuntimeState.ReadWramByte(LinkStateAddress) == 1
        ? _inventory.RuntimeState.ReadWramByte(0xd03d) : null;
    internal bool AgesLinkCutscenePathActive(object owner) => ReferenceEquals(_agesLinkPathOwner, owner);

    // All moveLinkToPosition script callers select the same special object,
    // differing only in the imported path index.
    internal void RequestAgesLinkCutscenePath(object owner, int path)
    {
        _ = AgesLinkCutsceneDatabase.Shared.Path(path);
        _agesLinkPathOwner = owner;
        RequestNativeLinkId(CutsceneLinkId);
        var memory = _inventory.RuntimeState;
        memory.SetWramByte(LinkSubIdAddress, PathSubId);
        memory.SetWramByte(0xd003, (byte)path);
    }

    internal void CancelAgesLinkCutscenePath(object owner)
    {
        if (!AgesLinkCutscenePathActive(owner)) return;
        _agesLinkPathOwner = null;
        var memory = _inventory.RuntimeState;
        memory.SetField("wLinkIDOverride", 0);
        memory.SetWramByte(LinkIdAddress, SpecialObjectId.Link);
        memory.SetWramByte(LinkStateAddress, 1);
        memory.SetWramByte(LinkSubIdAddress, 0);
        memory.SetWramByte(0xd003, 0);
        RestoreNativeLinkAfterCutscene(owner);
    }

    private bool AdvanceAgesLinkCutscenePath()
    {
        if (_agesLinkPathOwner is not { } owner) return false;
        var memory = _inventory.RuntimeState;
        int requested = memory.ReadField("wLinkIDOverride");
        if (requested != 0)
        {
            memory.SetField("wLinkIDOverride", 0);
            memory.SetWramByte(LinkIdAddress, (byte)(requested & ~OverrideBit));
            if (requested == OverrideBit)
            {
                _agesLinkPathOwner = null;
                memory.SetWramByte(LinkStateAddress, 1);
                RestoreNativeLinkAfterCutscene(owner);
                // linkState00 initializes appearance/collision, but retains
                // the actual planar $09/$10 from the completed $08:$05 path.
                PublishNativeNormalMotionAfterCutscene();
                return true;
            }
        }
        if (memory.ReadWramByte(LinkIdAddress) != CutsceneLinkId ||
            memory.ReadWramByte(LinkSubIdAddress) != PathSubId)
            throw new InvalidOperationException("moveLinkToPosition lost its native special-object dispatch.");

        if (memory.ReadWramByte(LinkStateAddress) == 0)
        {
            BeginCutsceneControl(owner: owner);
            InitializeNativeCutsceneAppearance();
            memory.SetWramByte(LinkStateAddress, 1);
            memory.SetWramByte(0xd010, ObjectSpeed.Speed100);
            SetNativeCutsceneSpeed(ObjectSpeed.Speed100);
            memory.SetWramByte(0xd03d, 0);
            memory.SetWramByte(0xd008, 0xff);
        }

        // linkCutscene_updateAngleOnPath reads the integer coordinate byte.
        // Equal waypoints are still direction/animation changes, and all
        // completed waypoints advance in this same special-object visit.
        var waypoints = AgesLinkCutsceneDatabase.Shared.Path(memory.ReadWramByte(0xd003));
        int cursor = memory.ReadWramByte(0xd03d);
        while (cursor < waypoints.Count)
        {
            var waypoint = waypoints[cursor];
            int current = OracleObjectPosition.HighByte(waypoint.Horizontal ? _precisePosition.X : _precisePosition.Y);
            int direction = waypoint.Horizontal
                ? (current < waypoint.Target ? ObjectDirection.Right : ObjectDirection.Left)
                : (current < waypoint.Target ? ObjectDirection.Down : ObjectDirection.Up);
            if (current == waypoint.Target)
                memory.SetWramByte(0xd03d, (byte)++cursor);
            if (memory.ReadWramByte(0xd008) != direction)
            {
                SetNativeCutsceneAngle(direction * 8);
                SetNativeCutsceneAnimation(direction);
                memory.SetWramByte(0xd009, (byte)(direction * 8));
            }
            if (current == waypoint.Target) continue;
            AnimateNativeCutsceneAnimation();
            AdvanceNativeCutsceneMovement(ObjectSpeed.Speed100, memory.ReadWramByte(0xd009));
            return true;
        }

        RequestNativeLinkId(SpecialObjectId.Link);
        return true;
    }
}
