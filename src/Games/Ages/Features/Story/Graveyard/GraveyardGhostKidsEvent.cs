namespace Oracles;

/// <summary>Source-specific boy.s / boy2.s handlers; the three placed slots
/// run independent imported scripts through the shared interaction dispatcher.</summary>
internal sealed class GraveyardGhostKidsEvent : IRoomEntryEvent
{
    private readonly RoomEventContext _context;
    private readonly GraveyardGhostKidsEventDatabase _database = new();
    private readonly GraveyardGhostKidsEventDatabaseEventRecord _record;
    private readonly NpcVisibilityRuleDatabase _visibility = new(AgesGameContent.AssetRoot);
    private readonly Dictionary<ChildRole, ChildSlot> _children = new();

    public GraveyardGhostKidsEvent(RoomEventContext context)
    {
        _context = context;
        _record = _database.Record;
    }

    public bool HasState => _children.Values.Any(child => !child.Entity.Finished);
    public bool RequiresRoomEventUpdate => false;
    public bool BlocksGameplay => _context.Player.IsCutsceneControlOwner(this);
    public bool MenusDisabled => HasState && Memory.ReadWramByte(AgesWramAddress.wMenuDisabled) != 0;
    internal bool Completed => _context.Rooms.SaveData.HasRoomFlag(_record.Group, _record.Room, (byte)_record.RoomFlag);
    internal int Signal => Memory.ReadWramByte(FearfulChildScriptHost.SignalAddress);
    internal GraveyardGhostKidsEventDatabaseEventRecord Record => _record;
    internal GraveyardGhostKidsEventDatabase Database => _database;
    internal RoomEventContext Context => _context;
    internal ChildSlot Child(ChildRole role) => _children[role];
    private OracleRuntimeState Memory => _context.Entities.RuntimeState;

    public bool Matches(int group, OracleRoomData room) => group == _record.Group && room.Id == _record.Room;

    public void Start(OracleRoomData room) { }
    public void UpdateFrame() { }

    internal IRoomEntity CreatePlacedActor(NpcRecord record)
    {
        var role = (record.Id, record.SubId) switch
        {
            (0x3c, 3) => ChildRole.Red,
            (0x3c, 4) => ChildRole.Green,
            (0x3f, 2) => ChildRole.Blue,
            _ => throw new InvalidOperationException("Unsupported fearful child interaction.")
        };
        var npc = NpcCharacter.CreateFromRecord(record, AgesGameContent.AssetRoot);
        npc.DeferNativeGraphics();
        npc.SetAnimationRate(0);
        bool Selected() => _visibility.ShouldShow(record, _context.Rooms.SaveData, Memory);
        ChildSlot child = null!;
        var entity = new NativeEventScriptNpcRoomEntity(npc, Memory, _context.Player,
            // boy.s requests graphics before the room flag predicate; boy2.s
            // checks the flag first. Both allocate the physical placement.
            () => role != ChildRole.Blue || Selected()
                ? InteractionGraphicsHeaders.For(AgesGameContent.AssetRoot).Get(record.Id, record.SubId) : null,
            _ => InitializeChild(child, Selected()), _ => AdvanceChild(child));
        child = new ChildSlot(role, entity);
        return entity;
    }

    private bool InitializeChild(ChildSlot child, bool selected)
    {
        var actor = child.Entity;
        if (!selected)
        {
            actor.Delete();
            return false;
        }
        if (_children.TryGetValue(child.Role, out var previous) && !previous.Entity.Finished)
            throw new InvalidOperationException("Duplicate live fearful child slot.");
        _children[child.Role] = child;
        actor.Npc.Retired += OnChildRetired;
        actor.Npc.InitializeDeferredGraphics();
        actor.Npc.SetScriptVisible(true);
        actor.Npc.SetExplicitDrawPriority(ObjectDrawPriority.BehindLinkZIndex, withTerrainEffects: true);
        actor.WriteByte(0x7d, actor.ReadByte(0x4d)); // var3d = initial xh
        int animation = child.Role switch
        {
            ChildRole.Red => _record.RedInitialAnimation,
            ChildRole.Green => _record.GreenInitialAnimation,
            _ => _record.BlueInitialAnimation
        };
        actor.Npc.SetScriptAnimation(Animation(actor.Npc, animation));
        switch (child.Role)
        {
            case ChildRole.Red:
                actor.WriteByte(0x5c, _record.RedPalette);
                // boy.s @initSubid03 writes the input/menu mask, not a Link ID override.
                _context.Player.BeginCutsceneControl(owner: this, retainsNativeNormalDispatch: true);
                Memory.SetWramByte(AgesWramAddress.wDisabledObjects, 1);
                Memory.SetWramByte(AgesWramAddress.wMenuDisabled, 1);
                LoadScript(child);
                break;
            case ChildRole.Green:
                actor.WriteByte(0x46, _record.GreenInitialWait);
                break;
        }
        // All three state-zero handlers return before the next script/jump visit.
        return false;
    }

    private void LoadScript(ChildSlot child)
    {
        if (child.Role == ChildRole.Blue) child.Entity.SetHighTextIndex(0x29);
        var host = new FearfulChildScriptHost(_context, child.Entity);
        child.Runner = host.CreateRunner();
        child.Runner.Start(_database.Commands(child.Role));
    }

    private void AdvanceChild(ChildSlot child)
    {
        if (!_children.TryGetValue(child.Role, out var active) || !ReferenceEquals(active, child)) return;
        var actor = child.Entity;
        // Green and blue use the same vertical-motion helper before entering
        // boyRunSubid03. The red child enters that handler immediately.
        if (child.Role != ChildRole.Red && actor.ReadByte(0x45) < 2)
        {
            if (actor.ReadByte(0x45) == 0)
            {
                actor.Npc.AdvanceAnimationUpdates(1);
                if (child.Role == ChildRole.Green)
                {
                    int counter = (actor.ReadByte(0x46) - 1) & 0xff;
                    actor.WriteByte(0x46, counter);
                    if (counter != 0) return;
                }
                else if (Signal != 1) return;
                actor.WriteByte(0x45, 1);
                actor.SetSpeedZ(_record.JumpSpeedZ);
                _context.Sound.PlaySound(_record.JumpSound);
                return;
            }

            var native = actor.Npc.NativeState!;
            int z = (short)native.Word(0x4e), speed = (short)native.Word(0x54);
            bool landed = OracleObjectMath.UpdateSpeedZ(ref z, ref speed, _record.JumpGravity);
            actor.SetZFixed(z);
            actor.SetSpeedZ(speed);
            if (landed)
            {
                actor.WriteByte(0x45, 2);
                LoadScript(child);
            }
            return;
        }

        // boyRunSubid03: run script, then animate based on the real counter2
        // and speed unless var39 suppresses it, then check the screen boundary.
        child.Runner?.AdvanceFrame();
        if (actor.Finished) return;
        if (actor.ReadByte(0x79) == 0)
            actor.Npc.AdvanceAnimationUpdates(NpcCharacter.NativeAnimationUpdatesBySpeed(
                actor.ReadByte(0x47), actor.ReadByte(0x50)));
        Vector2 screen = OracleObjectMath.NormalizeSourceScreenPosition(
            _context.Transitions.WorldToGameplayScreen(actor.Npc.Position));
        if (OracleObjectMath.IsInsideOriginalScreenBoundary(screen)) return;
        // Each offscreen child sets the persistent flag and releases controls;
        // the first departure does not delete or freeze the other two slots.
        Memory.SetWramByte(AgesWramAddress.wDisabledObjects, 0);
        Memory.SetWramByte(AgesWramAddress.wMenuDisabled, 0);
        _context.Rooms.SaveData.SetRoomFlag(_record.Group, _record.Room, (byte)_record.RoomFlag);
        _context.Player.EndCutsceneControl(this);
        actor.Delete();
    }

    private void OnChildRetired(NpcCharacter npc)
    {
        var match = _children.FirstOrDefault(pair => ReferenceEquals(pair.Value.Entity.Npc, npc));
        if (match.Value is not null) _children.Remove(match.Key);
        if (!HasState) ReleaseControl();
    }

    private void ReleaseControl()
    {
        if (!_context.Player.IsCutsceneControlOwner(this)) return;
        Memory.SetWramByte(AgesWramAddress.wDisabledObjects, 0);
        Memory.SetWramByte(AgesWramAddress.wMenuDisabled, 0);
        _context.Player.EndCutsceneControl(this);
    }

    public void ReleaseOutgoingActors(int group, OracleRoomData room)
    {
        if (!_context.Entities.ScreenTransitionActive) return;
        // The native scroll retains outgoing slots until its normal cleanup.
        DetachChildren(delete: false);
    }

    public void Cancel() => DetachChildren(delete: !_context.Entities.ScreenTransitionActive);

    private void DetachChildren(bool delete)
    {
        foreach (var child in _children.Values.ToArray())
        {
            child.Entity.Npc.Retired -= OnChildRetired;
            if (delete && !child.Entity.Finished) child.Entity.Delete();
        }
        _children.Clear();
        ReleaseControl();
    }

    private static string Animation(NpcCharacter actor, int animation) => animation switch
    {
        0 => actor.Record.UpAnimation, 1 => actor.Record.RightAnimation,
        2 => actor.Record.DownAnimation, 3 => actor.Record.LeftAnimation,
        _ => throw new InvalidOperationException("Unsupported fearful child animation.")
    };

    internal sealed class ChildSlot(ChildRole role, NativeEventScriptNpcRoomEntity entity)
    {
        internal ChildRole Role { get; } = role;
        internal NativeEventScriptNpcRoomEntity Entity { get; } = entity;
        internal CutsceneCommandRunner? Runner { get; set; }
    }
}

internal enum ChildRole { Red, Green, Blue }
