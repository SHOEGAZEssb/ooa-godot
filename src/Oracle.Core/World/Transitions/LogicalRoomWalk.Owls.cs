namespace Oracle.Core;

public sealed partial class LogicalRoomWalk
{
    private readonly List<int> _owlPartSlots = [];
    private Func<LogicalRoomGround, IEnumerable<RoomObjectRecord>>? _owlRecords;
    private Func<ushort, NativeTextbox?>? _findOwlHint;
    private EmberSeedRules? _owlSeedRules;
    private ActorMotion? _owlSeedMotion;
    private OracleRandom? _owlRandom;
    public IReadOnlyList<OwlStatue> Owls { get; private set; } = [];
    public NativeTextbox? OwlText { get; private set; }
    public ushort? OwlTextLine { get; private set; }
    public SatchelMystery? ThrownMysterySeed { get; private set; }
    public int MysterySeeds { get; private set; }

    /// <summary>Bind native owl placements, satchel flight, and the original hint text.</summary>
    public void EnableOwlHints(Func<LogicalRoomGround, IEnumerable<RoomObjectRecord>> records, Func<ushort, NativeTextbox?> text,
        EmberSeedRules seeds, ActorMotion motion, OracleRandom random)
    {
        (_owlRecords, _findOwlHint, _owlSeedRules, _owlSeedMotion, _owlRandom) = (records, text, seeds, motion, random);
        EnterOwls();
    }

    public void SetMysterySeeds(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        MysterySeeds = count;
    }

    private void EnterOwls()
    {
        ReleaseOwlParts();
        (OwlText, OwlTextLine, ThrownMysterySeed) = (null, null, null);
        Owls = [];
        if (Room.SideView || _owlRecords is null)
            return;
        var owls = new List<OwlStatue>();
        foreach (var record in _owlRecords(Room))
        {
            if (record is not { Kind: RoomObjectKind.TilePart, Id: 0x13 } || record.Parameter >= _tiles.Collisions.Length)
                continue;
            var slot = _loot.PartSlots.Reserve();
            if (slot < 0)
                break;
            _owlPartSlots.Add(slot);
            _tiles.ReplaceLogical(record.Parameter, 0, 15);
            owls.Add(new(record.Parameter, record.Subtype));
        }
        Owls = owls;
    }

    private void ReleaseOwlParts()
    {
        foreach (var slot in _owlPartSlots)
            _loot.PartSlots.Release(slot);
        _owlPartSlots.Clear();
    }

    private bool TickOwlText(byte pressed, int frame)
    {
        if (OwlText is not { } box)
            return false;
        PoseAngle = 0xff;
        box.Tick((pressed & 3) != 0, (pressed & 0xf0) != 0, frame);
        if (!box.IsOpen)
            (OwlText, OwlTextLine) = (null, null);
        return true;
    }

    private void TickMysterySeed(ItemButtons pressed)
    {
        if (ThrownMysterySeed is { } thrown)
        {
            thrown.Tick(Owls);
            if (thrown.State == 0)
                ThrownMysterySeed = null;
        }
        else if (Owls.Count != 0 && SelectedSatchelSeed == SatchelSeed.Mystery && MysterySeeds > 0 &&
            _owlSeedRules is { } rules && _owlSeedMotion is { } motion &&
            Inventory.IsHeld(InventoryItem.SeedSatchel, pressed) && !ControlsLocked && !Sword.LocksMovement &&
            Vitality.Health > 0 && Vitality.Knockback == 0 && Swimming == FlipperStage.Dry &&
            _featherJump is null && _bracelet?.OwnsAction != true && !BombOwnsAction)
        {
            MysterySeeds--;
            _owlRandom!.Next(); // The native Mystery Seed chooses an effect before checking for owl contact.
            ThrownMysterySeed = new(Position, Facing, rules, motion);
            ThrownMysterySeed.Scan(Owls);
        }

        foreach (var owl in Owls)
            if (owl.Tick() && _findOwlHint?.Invoke(owl.Hint) is { } box)
            {
                OwlText = box;
                OwlTextLine = owl.Hint;
                box.Open();
                ControlsLocked = true;
                PoseAngle = 0xff;
            }
    }
}
