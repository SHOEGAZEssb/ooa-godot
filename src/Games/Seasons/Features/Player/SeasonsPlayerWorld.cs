
namespace Oracles;

/// <summary>Routes Seasons-specific item admission and interaction input through the active session.</summary>
internal sealed class SeasonsPlayerWorld(SeasonsGameplaySession session)
    : PlayerWorld(session.Rooms, session.Transitions, session.Entities, session.Collision, session.Sound,
        () => session.Menus?.Collision.CollisionsDisabled == true, session.Combat, session), IPlayerWorld
{
    private SubrosiaKeyDoorController? _subrosiaKeys;
    private GhiniTileSpawner? _ghiniSpawner;
    private RodOfSeasonsController Rod => session.Entities.RodOfSeasons ??= new(session);
    public bool RodOfSeasonsActive => session.Entities.RodOfSeasons?.Active == true;
    public bool AdmitEquippedItem(Player player, int item) => player.AdmitItemOverRod(this, item);
    public bool HandleGameItemInput(Player player, int item, Vector2 input, bool primaryButton,
        bool primaryInputSuppressed, bool braceletParentAtInput)
    {
        if (item == TreasureId.RodOfSeasons) player.StartRodOfSeasonsAction(this, input, primaryButton);
        if (item == TreasureId.Slingshot) player.StartSlingshotAction(input, session.Entities, session.Rooms, Satchel);
        return false;
    }
    public void BeginRodOfSeasons(Player player) => Rod.Begin(player);
    public void UpdateRodOfSeasonsParent() => session.Entities.RodOfSeasons?.UpdateParent();
    public void ClearRodOfSeasonsParent() => session.Entities.RodOfSeasons?.ClearParent();
    public override void ClearItemParents(Player player)
    {
        base.ClearItemParents(player);
        ClearRodOfSeasonsParent();
    }
    protected override bool UpdateNativeTileContact(byte handler,Vector2 position,Vector2I facing,Vector2 input) =>
        handler switch
        {
            6 => session.Engine!.Keyholes.UpdatePushAttempt(position,facing,input),
            7 => (_subrosiaKeys ??= new(session.Rooms,session.Entities,session.Sound)).UpdatePushAttempt(position,facing,input),
            8 => (_ghiniSpawner ??= new(session.Rooms,session.Entities)).UpdatePushAttempt(position,facing,input),
            _ => base.UpdateNativeTileContact(handler,position,facing,input)
        };
    public bool DialogueOpen => session.Interactions.DialogueOpen;
    public bool NativeTextActive => session.Entities.TextActiveSource();
    public bool ItemUsageDisabled => session.Entities.PlayerItemUsageDisabled;
    public byte NativeObjectDisableMask => session.DisabledObjects;
    public bool PlayerUpdatesFrozen => session.Entities.PlayerUpdatesFrozen;
    public bool NativePaletteChanging => session.Entities.DoorPaletteFadeActive;
    // Din's source troupe handler starts a real fast palette fade after
    // signal bit6. Its presentation-owned countdown is the native normal
    // Link palette gate even though this foreground owner has no WRAM
    // palette-mode mirror. Do not lose the last actual body registers.
    bool IPlayerWorld.RoomPaletteThreadActive => base.RoomPaletteThreadActive ||
        session.Opening is { Phase: SeasonsOpeningPhase.Troupe, Fading: true } &&
        (session.Signal(3) & 0x40) != 0;
    public bool TryInteract(Player player) => session.TryTalk();
    public bool TrySecondaryInteract(Player player) => session.Interactions.TrySecondaryInteract(player);
    /// <inheritdoc/>
    public void CheckRoomExit(Player player)
    {
        if (!player.ApplicationUpdateOwned) session.CheckRoomExit();
    }
}
