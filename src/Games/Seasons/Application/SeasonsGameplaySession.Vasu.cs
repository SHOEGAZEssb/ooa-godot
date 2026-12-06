namespace Oracles;

internal partial class SeasonsGameplaySession
{
    internal VasuShopEvent Vasu { get; private set; } = null!;
    internal RingMenuController RingMenu => Menus!.Rings;
    internal SecretEntryController SecretEntry { get; private set; } = null!;

    private void InitializeVasu()
    {
        Vasu = new(Rooms, Entities, Inventory, Link, Dialogue, (id, message, position, choice) =>
        {
            LastText = id;
            var screen = DialogueScreenContext.Gameplay(Link.Position.Y, -Transitions.WorldToGameplayScreen(Vector2.Zero).Y);
            if (choice) Dialogue.ShowChoiceMessage(message, screen, textPosition: position, sourceTextId: id);
            else Dialogue.ShowMessage(message, screen, position, sourceTextId: id);
        });
        Vasu.BindRingMenu(RingMenu);
        SecretEntry = new(InterfaceLayer, Menus!.Lifecycle, Save, Inventory, Sound.PlaySound);
        Vasu.SetRingSecretMenuOpener(SecretEntry.OpenRingSecret);
        Vasu.SetRingSecretMenuCancellation(SecretEntry.CancelOwner);
        Entities.RoomInitializing += CancelVasuOnRoomInitialization;
    }

    private void CancelVasuOnRoomInitialization(int group, OracleRoomData room)
    {
        if (Vasu.HasState) Dialogue.Close();
        Vasu.Cancel();
    }

    private void ReleaseVasu()
    {
        if (Vasu is null) return;
        Entities.RoomInitializing -= CancelVasuOnRoomInitialization;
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
