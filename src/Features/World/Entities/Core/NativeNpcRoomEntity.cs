
namespace Oracles;

internal class NativeNpcRoomEntity : NpcRoomEntity, INativeInteractionRoomEntity, IDetectionSource, INativeObjectGraphicsInitialization
{
    private readonly OracleRuntimeState _memory;
    private readonly Player? _player;
    private readonly Func<int, string> _animation, _text;
    private readonly Action<NativeNpcRoomEntity, Player>? _initialize;
    private NativeInteractionState _state = null!;
    internal int? WrittenNativeOamFlags => _state?.HasPublished(NativeInteractionObservation.OamFlags) == true
        ? ReadByte(0x5c) : null;
    protected override bool Initialized
    {
        get => _state is not null && _state[0x44] != 0;
        set => _state[0x44] = value ? 1 : 0;
    }
    internal NativeNpcRoomEntity(NpcCharacter npc, OracleRuntimeState memory, Player? player,
        Func<int, string> animation, Func<int, string> text, Action<NativeNpcRoomEntity, Player>? initialize = null)
        : base(npc)
    { _memory = memory; _player = player; _animation = animation; _text = text; _initialize = initialize; }
    public bool NativeInitializationPending => !Finished && !Initialized;
    internal Func<byte?>? InitializationGraphics { private get; set; }
    internal bool InitializationGraphicsOnlyOnRoomArrival { get; set; } = true;
    bool INativeObjectGraphicsInitialization.GraphicsOnlyOnRoomArrival => InitializationGraphicsOnlyOnRoomArrival;
    byte? INativeObjectGraphicsInitialization.PendingGraphicsHeader =>
        NativeInitializationPending ? InitializationGraphics?.Invoke() : null;
    Vector2 IDetectionSource.DetectionPosition => Npc.Position;
    int IDetectionSource.DetectionAngle => ReadByte(0x49);
    void IDetectionSource.SignalDetection() => WriteByte(0x7b, 0xff);
    public override bool RefreshStoryState => false;
    protected virtual int InitialNativeTextId => Entity.Record.TextId;
    public virtual void BindNativeInteractionSlot(int slot)
    {
        // Preserve the placed coordinates before clearing a slot. The
        // physical owner may be explicitly rebound to the same or another
        // page, e.g. native reconstruction and allocation fixtures.
        Vector2 position = Entity.Position;
        if (_state is not null)
        {
            Entity.BindNativeState(null);
            _state.Clear();
        }
        _state = new(_memory, slot);
        _state.Clear();
        var source = Entity.Record;
        _state.InitializeHeader(source.Id, source.SubId); _state[0x43] = source.Var03;
        _state.Position = position;
        _state.SetWord(0x72, InitialNativeTextId);
        _state[0x66] = 6; _state[0x67] = 6;
        Entity.BindNativeState(_state);
    }
    public virtual void ReleaseNativeInteractionSlot() { Script?.Cancel(); Delete(); Entity.BindNativeState(null); }
    internal int ReadByte(int offset) => _state[offset];
    internal void WriteByte(int offset, int value)
    {
        _state[offset] = value;
        if (offset == 0x5c)
        {
            _state.Publish(NativeInteractionObservation.OamFlags);
            Entity.SetBasePalette(value & 7);
        }
        ObjectByteWritten(offset, value);
        Entity.ProjectNativePosition();
    }
    protected virtual void ObjectByteWritten(int offset, int value) { }

    internal void SetHighTextIndex(int page)
    {
        // interactionSetHighTextIndex stores the page in both textID+1 and useTextID.
        const int useTextId = 0x70, textPage = 0x73, useLowIndex = 0x80;
        WriteByte(textPage, page);
        WriteByte(useTextId, useLowIndex | page);
    }

    internal void SetAnimation(int index) => Entity.SetScriptAnimation(_animation(index));
    internal void SetSpeedZ(int value) => _state.SetWord(0x54, value);
    internal void SetZFixed(int value)
    {
        _state.SetWord(0x4e, value);
        Entity.SetScriptDrawOffset(new(0, unchecked((sbyte)(value >> 8))));
    }

    // Native writes to zh retain the existing fractional byte.
    internal void SetZHigh(int value) => SetZFixed((_state.Word(0x4e) & 0xff) | ((value & 0xff) << 8));

    protected bool AdvanceScriptedJump(int gravity)
    {
        int z = (short)_state.Word(0x4e), speed = (short)_state.Word(0x54);
        bool landed = OracleObjectMath.UpdateSpeedZ(ref z, ref speed, gravity);
        SetZFixed(z);
        SetSpeedZ(speed);
        return landed;
    }
    internal string Text(int id) => _text(id);
    internal void AddTextId(int value)
    { int id = (Entity.TextId & 0xff00) | ((Entity.TextId + value) & 255); Entity.SetDialogue(id, Text(id), Entity.Record.CanFace); }
    // objectCopyPosition/objectTakePosition copy only the high Y, X and Z
    // bytes, leaving the destination's fractional bytes unchanged.
    internal void TakeNativePositionFrom(int sourceSlotAddress)
    {
        WriteByte(0x4b, _memory.ReadWramByte(sourceSlotAddress + 0x0b));
        WriteByte(0x4d, _memory.ReadWramByte(sourceSlotAddress + 0x0d));
        SetZHigh(_memory.ReadWramByte(sourceSlotAddress + 0x0f));
    }

    internal void Move(int speed, int angle) => Entity.Position = NativeObjectMovement.ApplySpeed(_memory,
        OracleObjectPosition.FromPixels(Entity.Position), speed, angle).PrecisePosition;
    // A native handler may call interactionInitGraphics with graphics header
    // zero. The invisible object still owns the imported animation bytes, but
    // must not create placeholder sprite data or a presentation clock.
    private protected void InitializeLogicOnlyAnimation(string animation)
    {
        if (!Npc.IsLogicOnly) throw new InvalidOperationException("Only graphics-free interactions own this native animation field.");
        var first = OracleGraphicsCache.GetAnimationDefinition(animation).Frames[0];
        WriteByte(0x60, first.Duration);
        WriteByte(0x61, first.Parameter);
    }

    internal virtual bool TryNativeTalk(NpcInteractionTarget target) => false;
    internal void Delete()
    {
        if (Finished) return;
        Finished = true; Entity.BindNativeState(null); _state.Clear(); Entity.SetActive(false);
    }
    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    { _initialize!(this, frame.Player); return false; }
    public override ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns) =>
        PrepareNativeScrollInitialization(_player, _memory.FrameCounter, spawns);

    private protected ScreenTransitionPresentation PrepareNativeScrollInitialization(Player? player, int frameCounter,
        ICollection<RoomEntitySpawn> spawns)
    {
        if (NativeInitializationPending && player is not null)
            UpdateFrame(new(player, frameCounter, false, null), spawns);
        return Npc.Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }
    public override bool BlocksLink(Vector2 center) => Initialized && !Finished && base.BlocksLink(center);
    public override NpcCharacter? FindTalkTarget(Player player) => Initialized && !Finished && (ReadByte(0x71) & 1) == 0
        ? base.FindTalkTarget(player) : null;
}
