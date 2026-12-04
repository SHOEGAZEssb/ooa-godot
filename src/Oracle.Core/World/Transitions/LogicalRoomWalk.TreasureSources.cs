namespace Oracle.Core;

public sealed partial class LogicalRoomWalk
{
    private Func<LogicalRoomGround, TreasureSourceScene?>? _admitTreasureSource;

    private QuestProgress _quest;

    public bool HasQuestTreasure(QuestTreasure treasure) => _quest.Contains(treasure);

    /// <summary>Grant a native essence ordinal from a completed dungeon or a diagnostic setup.</summary>
    public void GrantEssence(byte ordinal)
    {
        if (ordinal is 0 or > 8)
            throw new ArgumentOutOfRangeException(nameof(ordinal));
        _quest = _quest with { Essences = (byte)(_quest.Essences | (1 << (ordinal - 1))) };
    }

    /// <summary>Isolated legacy proof of the already-held quest prerequisite.</summary>
    public void SeedQuestTreasure(QuestTreasure treasure)
    {
        if (_frame != 0 || warps.Game != Game.Seasons)
            throw new InvalidOperationException("The quest fixture requires a fresh Seasons session.");
        _quest = _quest.Grant(treasure);
    }

    public TreasureSourceScene? TreasureSource { get; private set; }

    /// <summary>Bind the original treasure actor and the progression facts its script can read.</summary>
    public void EnableTreasureSources(RoomObjectCatalog objects, byte mode = 0)
    {
        _admitTreasureSource = room =>
        {
            var profile = TreasureSourceProfile.ForFlippers(warps.Game, _quest.Essences, HasStoryFlag(0x1f) || HasStoryFlag(0x28));
            if (profile is null || profile.RemovedFlag != 0 && (RoomFlags & profile.RemovedFlag) != 0)
                return null;
            var actors = objects.Select(room.Address.Group, room.Address.Index, mode).Where(row => row is
                { Kind: RoomObjectKind.PositionedInteraction } && row.Id == profile.ActorId && row.Subtype == profile.Subtype).ToArray();
            return actors.Length != 1 ? null : new(profile, actors[0], condition => condition switch
            {
                TreasureSourceProfile.AlreadyOwnsReward => HasFlippers,
                TreasureSourceProfile.HasRequiredTradeItem => HasQuestTreasure(QuestTreasure.MastersPlaque),
                _ => throw new InvalidDataException("Unknown treasure source condition."),
            }, GrantMovementTreasure, flag => _progress.Merge(Room.Address, flag));
        };
        EnterTreasureSource();
    }

    private void EnterTreasureSource() => TreasureSource = Room.SideView ? null : _admitTreasureSource?.Invoke(Room);

    private bool TickTreasureSource(bool pressedA, bool closeText, bool pickupOnly = false)
    {
        if (TreasureSource is not { } source)
            return false;
        if (!source.Active && (source.IsPickup != pickupOnly || ControlsLocked || Vitality.Health == 0 ||
            Vitality.Knockback != 0 || FeatherElevation != 0 || _bracelet?.OwnsAction == true ||
            !source.TryStart(Position, (byte)Facing, pressedA)))
            return false;
        source.Tick(Position, RoomFlags, closeText);
        ControlsLocked = source.Active;
        PoseAngle = 0xff;
        return true;
    }

    private void GrantMovementTreasure(MovementTreasure treasure)
    {
        switch (treasure)
        {
            case MovementTreasure.Flippers: GrantFlippers(); break;
            case MovementTreasure.MermaidSuit: GrantMermaidSuit(); break;
            default: throw new InvalidDataException("Unsupported movement treasure.");
        }
    }
}
