
namespace Oracles;

internal sealed class LynnaShopItemRoomEntity(ShopItem item, OracleRuntimeState? memory = null, Func<bool>? initialize = null,
    Func<byte?>? graphicsHeader = null)
    : RoomEntityAdapter<ShopItem>(item, item.SetTransitionDrawOffset, NativeObjectPool.Interaction),
        INativeInteractionRoomEntity, IFixedRoomEntity, IRoomEntityLifetime,
        IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze, IScreenTransitionPreloadRoomEntity,
        INativeObjectGraphicsInitialization
{
    private LynnaShopEvent? _owner;
    internal void Bind(LynnaShopEvent owner) => _owner = owner;
    private bool _initialized = initialize is null;
    internal bool NativeStock => memory is not null && initialize is not null;
    private bool _initializationFailed;
    // shopItemState5 deletes the purchased interaction once its text closes.
    // The slot lifetime follows the stock, not merely its hidden presentation.
    public bool Finished => _initializationFailed || Entity.Removed;
    // shopItemPopStackAndDeleteSelf returns from updateInteractions itself.
    public bool EndsInteractionPass => Finished;
    public bool NativeInitializationPending => !_initialized && !Finished;
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => NativeInitializationPending &&
        (memory!.ReadField("wInShop") & 2) != 0 ? graphicsHeader?.Invoke() : null;
    public bool UpdatesDuringDialogue => !_initialized;
    public bool UpdatesDuringRoomEntityFreeze => !_initialized;
    private void Initialize()
    {
        if (_initialized || Finished || (memory!.ReadField("wInShop") & 2) == 0) return;
        _initialized = true;
        _initializationFailed = !initialize!();
    }
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        Initialize();
        return !Finished && Entity.Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }
    public void UpdateFrame(
        RoomEntityFrame frame,
        ICollection<RoomEntitySpawn> spawns)
    {
        if (!_initialized) { Initialize(); return; }
        if (!Finished)
        {
            _owner?.AdvanceStockSlot(this);
            if (!Finished) Entity.UpdateFrame(frame.Player);
        }
    }
}
