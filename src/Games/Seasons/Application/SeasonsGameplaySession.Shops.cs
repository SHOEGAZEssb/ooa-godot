namespace Oracles;

internal partial class SeasonsGameplaySession : INpcInteractionScripts
{
    internal VasuShopEvent Vasu { get; private set; } = null!;
    private BusinessScrubEvent _businessScrub = null!;
    bool INpcInteractionScripts.BlocksGameplay => Vasu.BlocksGameplay || _businessScrub.BlocksGameplay;
    IReadOnlyList<NpcInteractionHandler> INpcInteractionScripts.Handlers =>
        [NpcInteractionHandler.ForNpc("businessScrub.s", (target, _) => _businessScrub.TryInteractNpc(target.Npc)),
            .. Vasu.Handlers, NpcInteractionHandler.ForPlayer("shopItem.s", TryGrabShopItem)];

    private bool TryGrabShopItem(Player player)
    {
        if (!Rooms.InShop) return false;
        foreach (var item in Entities.EntityAdapters<HoronShopItem>())
            if (item.TryGrab(player)) return true;
        return false;
    }
    void INpcInteractionScripts.Update(double delta)
    {
        Vasu.UpdateFrame();
        _businessScrub.UpdateFrame();
    }
    internal RingMenuController RingMenu => Menus!.Rings;
    internal SecretEntryController SecretEntry { get; private set; } = null!;

    private void InitializeShops()
    {
        void ShowShopText(int id, string message, int? position, bool choice, int flags = 0)
        {
            LastText = id;
            var screen = DialogueScreenContext.Gameplay(Link.Position.Y, -Transitions.WorldToGameplayScreen(Vector2.Zero).Y);
            Dialogue.ShowShopMessage(id, message, screen, choice, flags, position);
        }
        Vasu = new(Rooms, Entities, Inventory, Link, Dialogue,
            (id, message, position, choice, flags) => ShowShopText(id, message, position, choice, flags));
        _businessScrub = new(Entities, Inventory, Sound.PlaySound, Dialogue,
            (id, message, choice, flags) => ShowShopText(id, message, null, choice, flags));
        Vasu.BindRingMenu(RingMenu);
        SecretEntry = new(InterfaceLayer, Menus!.Lifecycle, Save, Inventory, Sound.PlaySound);
        Vasu.SetRingSecretMenuOpener(SecretEntry.OpenRingSecret);
        Vasu.SetRingSecretMenuCancellation(SecretEntry.CancelOwner);
        Entities.RoomInitializing += CancelShopsOnRoomInitialization;
    }

    private void CancelShopsOnRoomInitialization(int group, OracleRoomData room)
    {
        if (Vasu.HasState || _businessScrub.HasState) Dialogue.Close();
        _businessScrub.Cancel();
        Vasu.Cancel();
    }

    private void ReleaseShops()
    {
        if (Vasu is null) return;
        Entities.RoomInitializing -= CancelShopsOnRoomInitialization;
        _businessScrub.Cancel();
        Vasu.Cancel();
        SecretEntry.CancelOwner();
    }

    bool IGameplayForegroundPhases.AdvanceAdditionalMenus(double delta)
    {
        bool secretOwnedFrame = SecretEntry.IsActive;
        SecretEntry.Update(delta);
        return secretOwnedFrame || SecretEntry.IsActive;
    }
}
