
namespace Oracles;

/// <summary>Link's world services use room coordinates and one game-key sample per object pass.</summary>
public interface IPlayerWorld
{
    /// <summary>Low playtime byte published by the main thread. Object dispatch does not advance it.</summary>
    int FrameCounter { get; }
    bool IsTransitioning { get; }
    /// <summary>Link has consumed the walking warp state, not merely requested a transition.</summary>
    bool NativeLinkWalkingWarp => false;
    bool NativeLinkFadeSourceWarp => false;
    bool NativeWalkingFadeSourceSelected => false;
    bool NativePendingOrdinaryLinkWarp => false;
    bool NativeUnderwaterSourceFade => false;
    bool NativeCutsceneNormalSourceTransition => false;
    bool NativeDirectObjectFadeSource => false;
    int? NativeWalkingWarpCounter => null;
    bool NativeTimeWarpSourceLink => false;
    bool NativeTimeWarpArrivalMotionOwner => false;
    (int Substate, int Counter)? NativeTimeWarpArrivalRegisters => null;
    bool RequestDeepWaterDive(Player player, int packedPosition) => false;
    bool RequestUnderwaterSurface(Player player, ActiveTerrainInfo terrain) => false;
    bool DeathUpdatesSuspendedByWarp => false;
    bool PassesNpcs => false;
    bool InteractionMenusDisabled => false;
    bool ScreenScrolling { get; }
    /// <summary>Cutscene05 changes the room pack without replacing Link's object.</summary>
    bool NativeRoomPackTransition => false;
    bool NativeStationaryArrivalNormalLink => false;
    bool RoomExitPending => false;
    bool DialogueOpen { get; }
    /// <summary>Includes native text holds that can outlive a visible textbox.</summary>
    bool NativeTextActive => DialogueOpen;
    bool SwordDisabled { get; }
    bool SwordJinxed => false;
    void AdvanceSwordJinxCounter() { }
    bool ItemUsageDisabled { get; }
    bool FeatherBlockedByMagnet => false;
    bool InShop { get; }
    bool MovementDisabled { get; }
    /// <summary>Suspend Link and parent items without necessarily suspending room interactions.</summary>
    bool PlayerUpdatesFrozen => false;
    bool NativePaletteChanging => false;
    bool RoomPaletteThreadActive => false;
    /// <summary>A removed Link skips dispatch entirely. The object mask gates individual states.</summary>
    bool LinkDisabled => false;
    byte NativeObjectDisableMask => 0;
    bool RingTransformationsAllowed { get; }
    void CreateBabyTransformationPoof(Vector2 position, int z) { }
    void CreateTransformationDust(Vector2 position, int z) =>
        throw new NotSupportedException("transformedLink.s Pegasus dust requires the shared interaction owner.");
    bool RidingObject { get; }
    int RaisedFloorOffset
    {
        get => 0;
        set
        {
            if (value != 0)
                throw new NotSupportedException("Raised-floor Link requires the authoritative wLinkRaisedFloorOffset owner.");
        }
    }
    void UpdateLinkOnChest() { }
    byte UpdateActiveLinkTile(Vector2 position, bool airborne) => 0;
    void UpdateSideScrollActiveTile(Vector2 position) { }
    /// <summary>Routes a packed Y/X tile write through the room's changed-tile queue.</summary>
    void SetLinkTerrainTile(byte position, byte tile) =>
        throw new NotSupportedException("commonCode.s Link terrain mutation requires the shared changed-tile queue.");
    void BreakCrackedFloor(byte position, byte tile) =>
        throw new NotSupportedException("bank0.s:breakCrackedFloor requires the shared tile, audio and interaction owners.");
    bool NativeWarpsDisabled => false;
    void SetNativeWarpsDisabled(bool disabled) =>
        throw new NotSupportedException("Native Link grab states require the authoritative wWarpsDisabled owner.");
    void RequestWallmasterReturn() =>
        throw new NotSupportedException("linkState0c requires the dungeon return and deferred warp owners.");
    bool PlayerContactDisabled => false;
    Vector2? MountedCompanionPosition => null;
    Vector2? MountedRaftPosition => null;
    bool BombParentActive => false;
    bool BraceletParentActive => false;
    bool SideScrolling { get; }
    bool Underwater => false;
    SideScrollPlayerParameters SideScrollParameters { get; }
    bool ApplySwordHit(Player player, Rect2 hitbox);
    bool ApplySwordTileHit(Player player, int direction, bool swordPoke);
    bool ApplyExpertsRingTileHit(Player player, int direction);
    bool TryCreateSwordBeam(Player player, int direction);
    void PlaySound(int soundId);
    void RestartNativeSound() => throw new NotSupportedException("restartSound has no sound owner.");
    void BeginNativeWhiteFade(bool fadeOut, int delay) => throw new NotSupportedException("Native white fade has no palette owner.");
    void UpdateElectricShockPresentation(int counter) { }
    bool TryInteract(Player player);
    bool TrySecondaryInteract(Player player);
    bool AdmitEquippedItem(Player player, int item) => true;
    /// <summary>True consumes this movement update and requests a tile-warp check.</summary>
    bool HandleGameItemInput(Player player, int item, Vector2 input, bool primaryButton,
        bool primaryInputSuppressed, bool braceletParentAtInput) => false;
    /// <summary>An existing bomb can be lifted without spending another bomb.</summary>
    bool TryUseBomb(Player player) => false;
    bool UpdateBomb(
        Player player,
        Vector2 movementInput,
        bool itemButtonJustPressed) => false;
    void InterruptBomb(Player player, bool discard) { }
    /// <summary>The parent still animating after releasing its independent object.</summary>
    int ReleasedThrowParentItem => 0;
    /// <summary>Clears the throw pose without retiring the physical object.</summary>
    void ReleaseThrowParent(Player player) { }
    /// <summary>True immobilizes Link. On false the parent may still be waiting for wall contact.</summary>
    bool TryUseBracelet(Player player, bool primaryButton);
    bool UpdateBracelet(
        Player player,
        Vector2 movementInput,
        bool primaryHeld,
        bool secondaryHeld,
        bool itemButtonJustPressed);
    void InterruptBracelet(Player player, bool discard);
    void DropBraceletForScript(Player player) => InterruptBracelet(player, discard: false);
    /// <summary>Returns Link's hold duration in updates. Zero also covers Pegasus use without immobilization.</summary>
    int TryUseSeedSatchel(Player player);
    PegasusSeedState? Pegasus => null;
    bool SeedShooterActive => false;
    int SeedShooterAngle => 0;
    bool TryBeginSeedShooter(
        Player player, bool primaryButton, Vector2 movementInput) => false;
    /// <summary>Release can consume ammunition even when the item pool cannot allocate a projectile.</summary>
    bool UpdateSeedShooter(
        Player player, Vector2 movementInput,
        bool primaryHeld, bool secondaryHeld,
        bool directionJustPressed) => false;
    void InterruptSeedShooter() { }
    bool BoomerangParentActive => false;
    int BoomerangParentSlot => 0;
    int BoomerangParentGraphic => 0;
    bool TryBeginBoomerang(Player player, int parentSlot, bool primaryButton) => false;
    bool UpdateBoomerangParent(Player player) => false;
    void ClearBoomerangParent() { }
    bool BombchuParentActive => false;
    /// <summary>Includes a pending parent before initialization makes it active.</summary>
    bool BombchuParentAllocated => false;
    int BombchuParentSlot => 0;
    int BombchuParentGraphic => 0;
    bool TryBeginBombchu(Player player, int parentSlot) => false;
    bool InitializeBombchuParent(Player player) => false;
    void UpdateBombchuParent() { }
    void ClearBombchuParent() { }
    bool BiggoronActive => false;
    void BeginBiggoron(Player player) { }
    void UpdateBiggoronParent(bool prohibited) { }
    void CancelBiggoron() { }
    (Texture2D Texture, Vector2 Offset)? BiggoronLinkBody(Player player, bool damagePalette) => null;
    /// <summary>Cancel parent actions while preserving children with independent native lifetimes.</summary>
    void ClearItemParents(Player player) { }
    int BeginHarp(Player player) => 0;
    int PlayingInstrument => 0;
    int BeginFlute(Player player) => 0;
    void AdvanceHarp(Player player, int actionUpdate) { }
    int InstrumentAnimationParameter(int actionUpdate) => 0;
    void CompleteHarp(Player player, int song) { }
    void CancelHarp() { }
    bool TryCreateShovelChild(Player player, Vector2 point);
    bool ShovelChildActive => false;
    bool Collides(Vector2 playerPosition);
    /// <summary>Returns the permitted displacement in room pixels.</summary>
    Vector2 ResolveMovement(Vector2 playerPosition, Vector2 movement, bool allowWallSlide);
    /// <summary>Returns displacement for an encoded speed and angle. Angle bit 7 suppresses movement.</summary>
    Vector2 ResolveNativeMovement(Vector2 position, int speed, int angle, bool allowWallSlide,
        int? adjacentWalls = null) =>
        (angle & 0x80) != 0 ? Vector2.Zero :
          ResolveMovement(position, OracleObjectMovement.Shared.Delta(speed, angle), allowWallSlide);
    /// <summary>Returns the new precise position after wrapping 8.8 motion without collision checks.</summary>
    Vector2 ApplyNativeUnblockedMovement(Vector2 position,int speed,int angle)=>
        OracleObjectMovement.Shared.ApplySpeed(OracleObjectPosition.FromPixels(position),speed,angle).PrecisePosition;
    bool UpdatePushableBlocks(
        Vector2 playerPosition,
        Vector2I facing,
        Vector2 movementInput);
    int TilePushingDirection { get; set; }
    /// <summary>Samples Link's foot position, including native byte wrap.</summary>
    ActiveTerrainInfo GetActiveTerrain(Vector2 playerPosition);
    /// <summary>Uses the supplied object position without applying Link's foot offset.</summary>
    bool IsSolidAtPosition(Vector2 position) => throw new NotSupportedException("Native object-position collision is not bound.");
    TerrainInfo GetTerrainAtPosition(Vector2 position) => throw new NotSupportedException("Native object-position terrain is not bound.");
    int ActiveRoomGroup => throw new NotSupportedException("Native active room group is not bound.");
    /// <summary>The active room changes when a scroll starts, even if Link stays behind.</summary>
    int ActiveRoomId => throw new NotSupportedException("Native active room ID is not bound.");
    /// <summary>Projects a room position into gameplay pixels relative to the camera, excluding the HUD.</summary>
    Vector2 WorldToGameplayScreen(Vector2 position) => throw new NotSupportedException("Gameplay camera is not bound.");
    SideScrollTerrainState GetSideScrollTerrain(Vector2 playerPosition);
    SideScrollActiveTiles SideScrollActiveTiles { get; }
    int GetAdjacentWallsBitset(Vector2 playerPosition);
    bool SideScrollTileBlocksPoint(Vector2 point) => false;
    bool TryStartTerrainJump(Player player, Vector2 from, Vector2 attemptedMovement, int objectAngle);
    bool ApplyLandedTileHit(Vector2 playerPosition);
    void BeginLedgeScreenTransition(Player player);
    void ResumeLedgeHopAfterScroll(Player player);
    void CompleteLedgeLanding(Player player) => ApplyLandedTileHit(player.PrecisePosition);
    void SpawnDrowningSplash(Vector2 position, HazardType hazard);
    void SpawnSideScrollBubble(Vector2 position);
    void BeginFallDownHoleWarp(Player player, int packedPosition) =>
        throw new NotSupportedException(
            "This player world does not support dungeon warphole descents.");
    void DeactivateWarpAtPlayerPosition(Player player);
    bool CheckTileWarp(Player player);
    /// <summary>Standalone hosts check here. Application-owned updates sample exits once after interactions.</summary>
    void CheckRoomExit(Player player);
}
