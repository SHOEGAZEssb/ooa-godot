namespace Oracles;

/// <summary>Native admission for a placed linked-secret NPC before its shared conversation.</summary>
internal sealed class LinkedSecretNpcRoomEntity : NativeNpcRoomEntity, IScreenTransitionPreloadRoomEntity
{
    private readonly LinkedGameNpcDatabaseRecord _secret;
    private readonly bool _runSecondInitializationScript;
    private readonly int _palette;
    private bool _conversationReady;

    internal LinkedSecretNpcRoomEntity(NpcCharacter npc, OracleRuntimeState memory,
        LinkedGameNpcDatabaseRecord secret, Func<byte?> graphics,
        bool runSecondInitializationScript, int palette)
        : base(npc, memory, null, _ => npc.Record.DownAnimation, _ => npc.Message)
    {
        _secret = secret;
        _runSecondInitializationScript = runSecondInitializationScript;
        _palette = palette;
        InitializationGraphics = graphics;
        InitializationGraphicsOnlyOnRoomArrival = false;
        npc.ClearNativeVisibility();
    }

    // The imported save predicate belongs to linkedNpc_checkShouldSpawn,
    // after allocation and graphics initialization, not object placement.
    public override bool RefreshStoryState => NativeInitializationPending;
    protected override int InitialNativeTextId => 0;

    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (Admit())
        {
            // The common script yields at initcollisions. Direct NPC
            // dispatchers run it again during state zero; Ghini falls
            // through only once and registers the button next visit.
            if (_runSecondInitializationScript) RegisterConversation();
            AdvanceNpc(frame);
        }
        return false;
    }

    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        RegisterConversation();
        return false;
    }

    private void RegisterConversation()
    {
        if (!_conversationReady && Npc.RegisterScriptButton(replace: true))
        {
            _conversationReady = true;
            SetHighTextIndex(_secret.OfferTextId >> 8);
            WriteByte(0x72, _secret.OfferTextId & 0xff);
        }
    }

    public override NpcCharacter? FindTalkTarget(Player player) =>
        _conversationReady ? base.FindTalkTarget(player) : null;

    private bool Admit()
    {
        WriteByte(0x5c, _palette);
        WriteByte(0x7f, _secret.SecretIndex);
        if (!Npc.Active)
        {
            Delete();
            return false;
        }

        Npc.ShowInitializedPresentation();
        return true;
    }

    ScreenTransitionPresentation IScreenTransitionPreloadRoomEntity.PrepareForScreenTransition(
        Player? player, ICollection<RoomEntitySpawn> spawns)
    {
        if (NativeInitializationPending)
        {
            if (player is not null)
                UpdateFrame(new(player, 0, false, null), spawns);
            else
            {
                Initialized = true;
                Admit();
            }
        }
        return Npc.Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }
}
