namespace Oracles;

/// <summary>Native admission for a placed linked-secret NPC before its shared conversation.</summary>
internal sealed class LinkedSecretNpcRoomEntity : NativeNpcRoomEntity, IScreenTransitionPreloadRoomEntity
{
    private readonly LinkedGameNpcDatabaseRecord _secret;
    private bool _conversationReady;

    internal LinkedSecretNpcRoomEntity(NpcCharacter npc, OracleRuntimeState memory,
        LinkedGameNpcDatabaseRecord secret, Func<byte?> graphics)
        : base(npc, memory, null, _ => npc.Record.DownAnimation, _ => npc.Message)
    {
        _secret = secret;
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
        if (Admit()) AdvanceNpc(frame);
        // jumpifmemoryset misses on admitted linked NPCs and yields at
        // initcollisions. State zero still animates; the next visit can
        // register the conversation and load its text.
        return false;
    }

    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (!_conversationReady && Npc.RegisterScriptButton(replace: true))
        {
            _conversationReady = true;
            SetHighTextIndex(_secret.OfferTextId >> 8);
            WriteByte(0x72, _secret.OfferTextId & 0xff);
        }
        return false;
    }

    public override NpcCharacter? FindTalkTarget(Player player) =>
        _conversationReady ? base.FindTalkTarget(player) : null;

    private bool Admit()
    {
        WriteByte(0x5c, 2);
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
