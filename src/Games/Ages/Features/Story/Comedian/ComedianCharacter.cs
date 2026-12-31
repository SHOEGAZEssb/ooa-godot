
namespace Oracles;

/// <summary>
/// INTERAC_COMEDIAN's horizontal-only animation selector. The script owns the
/// moustache animation bank while the native state-1 handler owns direction.
/// </summary>
internal sealed partial class ComedianCharacter : NpcCharacter
{
    private ComedianEventRecord _comedian;
    private bool _mustacheEnabled;

    internal bool MustacheEnabled => _mustacheEnabled;
    internal bool NativePresentationInitialized { get; private set; }

    internal void InitializeComedian(
        NpcRecord npcRecord,
        ComedianEventRecord comedian)
    {
        AssetRoot = AgesGameContent.AssetRoot;
        Initialize(npcRecord, AgesGameContent.AssetRoot);
        _comedian = comedian;
        NativePresentationInitialized = false;
        ClearNativeVisibility();
        SetAnimationRate(0.0f);
    }

    internal void SetMustacheEnabled(bool enabled) =>
        _mustacheEnabled = enabled;

    internal void AdvanceInitialUpdate(Player player)
    {
        AdvanceAnimationUpdates(1);
        PreventPlayerPassing(player);
        UpdateDrawPriority(player, withTerrainEffects: true);
    }

    internal void AdmitNativePresentation(Player? player)
    {
        if (NativePresentationInitialized) return;
        NativePresentationInitialized = true;
        ShowInitializedPresentation();
        if (player is not null) UpdateDrawPriority(player, withTerrainEffects: true);
    }

    internal void UpdateComedian(Player player)
    {
        Vector2 link = OracleObjectMath.ToPixelPosition(player.Position);
        Vector2 position = OracleObjectMath.ToPixelPosition(Position);
        int direction = link.X >= position.X ? 1 : 0;
        int animation = (_mustacheEnabled ? 4 : 0) + direction;
        string encodedAnimation = _comedian.Animation(animation);
        if (CurrentScriptAnimationSource != encodedAnimation)
            SetScriptAnimation(encodedAnimation);

        AdvanceAnimationUpdates(1);
        PreventPlayerPassing(player);
        UpdateDrawPriority(player, withTerrainEffects: true);
    }
}

// The room event retains script timing; the physical INTERACTION visit owns
// the source state-zero draw admission, including restricted scroll visits.
internal sealed class ComedianRoomEntity(ComedianCharacter comedian)
    : NpcTalkRoomEntity(comedian, scriptSensitive: true), IFixedRoomEntity,
        INativeInteractionRoomEntity, IScreenTransitionPreloadRoomEntity
{
    public bool NativeInitializationPending => !comedian.NativePresentationInitialized;
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
        => comedian.AdmitNativePresentation(frame.Player);
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
        => PrepareForScreenTransition(null, spawns);
    public ScreenTransitionPresentation PrepareForScreenTransition(Player? player, ICollection<RoomEntitySpawn> spawns)
    {
        comedian.AdmitNativePresentation(player);
        return comedian.Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }
}
