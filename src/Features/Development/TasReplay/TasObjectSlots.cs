using System.Buffers;

namespace Oracles;

// Some clone objects own managed state rather than a byte-for-byte WRAM struct.
internal interface ITasEnemySlotIdentity
{
    EnemyCombatSourceDescriptor? Source { get; }
    int? NativeObjectId => Source?.Id;
    int? NativeCollisionTypeByte => null;
    int? NativeItemReactionByte => null;
}

// Managed NPC owners expose only state they actually retain. A missing
// logical position stays unknown rather than being inferred from rendering.
internal interface ITasNpcSlotState
{
    TasNpcSlotSnapshot? CaptureNativeNpcSlot();
}

internal readonly record struct TasNpcSlotSnapshot(
    int? State, OracleObjectPosition? Position, bool HasAnimation,
    int? ZFixed = null, int? Counter1 = null, int? Substate = null, int? ScriptCommandIndex = null,
    int? NativeSubid = null, int? Enabled = null, int? Counter2 = null, int? Angle = null, int? Speed = null,
    int? Direction = null, int? Var37 = null, int? Var38 = null, int? Var39 = null);

// Sample the allocator and the live actor, not the presentation transform or a
// reconstructed identifier. Raw bytes are a separate view of the clone's WRAM mirror.
internal sealed record TasObjectSlots(
    Dictionary<string, TasObjectSlot[]> Slots)
{
    // The pregame presentation precedes the gameplay runtime WRAM mirror.
    // Expose its actual logical owners only; leave unmapped pages and raw
    // bytes unavailable, rather than inventing a Game Boy memory image.
    internal static TasObjectSlots CapturePregame(NewGameIntroController intro, OracleGame game)
    {
        static TasObjectSlot[] Pages(int first, int count, int offset) => Enumerable.Range(first, count)
            .Select(page => new TasObjectSlot(0xd000 + page*256 + offset, string.Empty)).ToArray();
        var slots = new Dictionary<string, TasObjectSlot[]>()
        {
            ["special"] = Pages(0,6,0), ["item"] = Pages(6,10,0),
            ["interaction"] = Pages(0,16,0x40), ["enemy"] = Pages(0,16,0x80), ["part"] = Pages(0,16,0xc0)
        };
        var link = slots["special"][0];
        link.occupied = intro.LinkAllocated;
        if (intro.LinkAllocated)
        {
            link.owner = nameof(NewGameIntroController);
            link.fields["enabled"] = 1;
            link.fields["id"] = SpecialObjectId.LinkCutscene;
            link.fields["subid"] = game == OracleGame.Ages ? 0x0b : 0x0a;
            link.fields["state"] = 1;
            link.fields["substate"] = intro.LinkSubstate;
            if (intro.LinkWait is int wait)
            {
                link.fields["counter1"] = wait & 0xff;
                link.fields["counter2"] = wait >> 8;
            }
            link.fields["visible"] = intro.LinkVisible;
            link.fields["visible_flags"] = intro.LinkVisible ? 0x81 : 1;
            link.fields["x_fixed"] = intro.Record.LinkX << 8;
            link.fields["y_fixed"] = intro.Record.LinkY << 8;
            link.fields["z_fixed"] = unchecked((short)(intro.LinkZHigh << 8));
        }
        void Orb(int index, bool allocated, int subid)
        {
            var slot = slots["interaction"][index];
            slot.occupied = allocated;
            if (!allocated) return;
            slot.owner = nameof(NewGameIntroScreen);
            slot.fields["enabled"] = 0x81;
            slot.fields["id"] = 0x84;
            slot.fields["subid"] = subid;
            slot.fields["state"] = 1;
            slot.fields["visible"] = intro.OrbVisible;
            if (intro.OrbVisible) slot.fields["oam_flags"] = intro.OrbRenderPalette;
            slot.fields["visible_flags"] = (intro.OrbVisible ? 0x80 : 0) | (game == OracleGame.Seasons ? 1 : 0);
            slot.fields["related_obj1"] = 0xd000;
        }
        Orb(2, intro.DescendingOrbAllocated, game == OracleGame.Ages ? 0x0d : 9);
        Orb(3, intro.GlowingOrbAllocated, 6);
        return new(slots);
    }

    internal static TasObjectSlots Capture(GameplaySession session, Player player, bool? linkOccupied,
        TasRawSlotCache? rawCache = null)
    {
        // Preserve the exact pre-capture WRAM view without allocating and
        // copying unrelated persistent/room bytes and seed-tree state.
        var wram = ArrayPool<byte>.Shared.Rent(0x1000);
        try
        {
            session.Inventory.RuntimeState.CopyWramBytes(0xd000, wram.AsSpan(0, 0x1000));
            return Capture(session, player, linkOccupied, wram, rawCache);
        }
        finally { ArrayPool<byte>.Shared.Return(wram); }
    }

    private static TasObjectSlots Capture(GameplaySession session, Player player, bool? linkOccupied, byte[] wram,
        TasRawSlotCache? rawCache)
    {
        var entities = session.Entities;
        const int baseAddress = 0xd000, pageStride = 0x100, slotBytes = 0x40;

        string Raw(int address)
        {
            var bytes = wram.AsSpan(address - baseAddress, slotBytes);
            return rawCache is null ? TasRawSlotCache.Encode(bytes) : rawCache.Get(bytes, address);
        }

        TasObjectSlot[] Pages(int first, int count, int offset, Action<int,TasObjectSlot> inspect)
        {
            var slots = new TasObjectSlot[count];
            for (int i = 0; i < count; i++)
            {
                int page = first + i, address = baseAddress + page * pageStride + offset;
                var slot = new TasObjectSlot(address, Raw(address)) { occupied = false };
                inspect(page, slot);
                slots[i] = slot;
            }
            return slots;
        }

        int Byte(TasObjectSlot s, int offset) => wram[s.address - baseAddress + offset];
        int Word(TasObjectSlot s, int offset) => Byte(s, offset) | Byte(s, offset + 1) << 8;
        void MirrorFields(TasObjectSlot s)
        {
            foreach (var (name, offset) in CommonBytes)
                s.fields.Add(name, Byte(s, offset));
            s.fields.Add("y_fixed", Word(s, 0x0a));
            s.fields.Add("x_fixed", Word(s, 0x0c));
            s.fields.Add("z_fixed", unchecked((short)Word(s, 0x0e)));
            s.fields.Add("visible", (Byte(s, 0x1a) & 0x80) != 0);
        }

        var parents = new ParentItemSlotState[4];
        player.CollectLiveParentSlots(parents);
        return new(new Dictionary<string, TasObjectSlot[]>()
        {
            ["special"] = Pages(0, 6, 0x00, (i, slot) =>
            {
                // Slots 2–5 alias the reserved parent-item objects.
                if (i == 0)
                {
                    // The Player can own the slot without writing all native bytes.
                    slot.occupied = linkOccupied;
                    if (linkOccupied != true) return;
                    slot.owner = nameof(Player);
                    slot.fields["enabled"] = player.NativeLinkEnabled;
                    if (player.NativeDispatchId is int nativeId) slot.fields["id"] = nativeId;
                    // func_4553 resolves the final body animation using
                    // the actual Link versus parent priority registers.
                    if (player.NativeDispatchId == SpecialObjectId.Link)
                        slot.fields["var3f"] = Byte(slot, 0x3f);
                    if (player.NativeDispatchSubId is int nativeSubId) slot.fields["subid"] = nativeSubId;
                    if (player.NativeDispatchVar03 is int nativeVar03) slot.fields["var03"] = nativeVar03;
                    if (player.NativeAgesLinkPathCursor is int pathCursor)
                        slot.fields["var3d"] = pathCursor;
                    if (player.NativeDispatchState is int nativeState)
                    {
                        slot.fields["state"] = nativeState;
                        if (player.NativeDispatchSubstate(nativeState) is int substate) slot.fields["substate"] = substate;
                        if (player.NativeDispatchCounter1(nativeState) is int counter) slot.fields["counter1"] = counter;
                        if (nativeState == 1 && player.NativeDispatchId == SpecialObjectId.Link &&
                            player.NativeSwimmingCounter2 is int swimCounter)
                            slot.fields["counter2"] = swimCounter;
                        if (player.NativeMermaidImpulse is int impulse)
                            slot.fields["var3e"] = impulse;
                        if (nativeState == Player.BackgroundScrollState && player.NativeBackgroundScrollRoom is int room)
                            slot.fields["var37"] = room;
                        if (player.NativeRetainedFlipperStroke is int retainedStroke)
                            slot.fields["var35"] = retainedStroke;
                        else if (player.NativeFlipperStrokeState is int stroke)
                            slot.fields["var35"] = stroke;
                        if (player.NativeFlipperConvergence is { } convergence)
                        {
                            slot.fields["speed_tmp"] = convergence.TargetSpeed;
                            slot.fields["var12"] = convergence.Phase;
                            slot.fields["var13"] = convergence.Interval;
                        }
                        else if (player.NativeSideScrollTarget is { } sideTarget)
                        {
                            slot.fields["speed_tmp"] = sideTarget.TargetSpeed;
                            slot.fields["var36"] = sideTarget.TerrainMode;
                            if (player.NativeSideScrollGroundConvergence is { } sideConvergence)
                            {
                                slot.fields["var12"] = sideConvergence.Phase;
                                slot.fields["var13"] = sideConvergence.Interval;
                            }
                        }
                        else if (player.NativeGroundTargetSpeed is int targetSpeed)
                        {
                            slot.fields["speed_tmp"] = targetSpeed;
                            if (player.NativeGroundTerrainMode is int terrainMode) slot.fields["var36"] = terrainMode;
                            if (player.NativeGroundConvergence is { } groundConvergence)
                            {
                                slot.fields["var12"] = groundConvergence.Phase;
                                slot.fields["var13"] = groundConvergence.Interval;
                            }
                        }
                        if (player.NativeDispatchAngle(nativeState) is int angle) slot.fields["angle"] = angle;
                        if (player.NativeDispatchSpeed(nativeState) is int speed) slot.fields["speed"] = speed;
                        if (player.NativeDispatchSpeedZ(nativeState) is int speedZ) slot.fields["speed_z"] = speedZ;
                        // Ground, swim and side-view handlers use the live adjacent
                        // walls byte; airborne side-view refreshes after vertical motion.
                        // Source returns before probing retain the prior register,
                        // even when the movement owner is not visited.
                        if (player.NativeGaleRegistersRetained || player.NativeClearedRoomLoadWallProbe ||
                            player.NativeTimeWarpRegistersRetained && player.NativeWallProbeComparable ||
                            nativeState is 1 or 2 or 4 or 8 or 0x0b && player.NativeDispatchId == SpecialObjectId.Link &&
                            (player.NativeWallProbeComparable || player.NativeWallProbePublished &&
                                (player.MinecartRideActive || player.RaftRideActive)))
                            slot.fields["var33"] = Byte(slot, 0x33);
                    }
                    SetPosition(slot, player.PrecisePosition);
                    // The rider's post-object visibility byte has a separate
                    // source owner and supersedes Link's preceding write.
                    if (player.NativeCutsceneAppearancePublished || player.NativeLinkMountedVisibilityPublished || player.NativeWallmasterVisibilityRetained ||
                        (player.NativeSeasonsOpeningHandoffPending || player.NativePendingNormalIdOverride) && player.NativeLinkVisibilityPublished ||
                        player.NativeClearedRoomLoadAppearance ||
                        player.NativeDispatchId == SpecialObjectId.Link &&
                        (player.NativeDispatchState is 1 or 2 or 4 or 7 or 8 or 0x0b or 0x12 ||
                            player.NativeDispatchState == 0x0d && player.EnemyGrabSubstate is 1 or 4 ||
                            player.NativeDispatchState == Player.WarpingState && (session.Transitions.NativeDestinationWalkingWarpCounter.HasValue || player.NativeDestinationFallRegistersRetained || player.NativeSummonedWarpRegistersRetained || player.NativeTimeWarpRegistersRetained || player.NativeFadeSourceOamRetained)) &&
                        (player.NativeLinkVisibilityPublished || player.NativeDestinationFallRegistersRetained || player.NativeSummonedWarpRegistersRetained || player.NativeTimeWarpRegistersRetained) && !player.CompanionRideActive &&
                        !player.MinecartRideActive && !player.RaftRideActive)
                        slot.fields["visible_flags"] = Byte(slot, 0x1a);
                    if (player.NativeDispatchId == SpecialObjectId.Link &&
                        (session.Transitions.NativeSourceFadeVisibilityRetained ||
                         player.NativeDispatchState == Player.WarpingState && session.Transitions.NativeWalkingVisibilityRetained))
                        slot.fields["visible_flags"] = Byte(slot,0x1a);
                    slot.fields["visible"] = player.Visible;
                    if (player.NativeDispatchId == SpecialObjectId.Link &&
                        (player.NativeVehicleCollisionTypePublished && (player.MinecartRideActive || player.RaftRideActive) ||
                            (player.NativeLinkCollisionTypePublished || player.NativeDestinationFallRegistersRetained || player.NativeSummonedWarpRegistersRetained || player.NativeTimeWarpRegistersRetained || player.NativeGaleRegistersRetained ||
                             player.NativeWallmasterCollisionRetained || player.NativeEnemyGrabCollisionRetained) &&
                            !player.CompanionRideActive && !player.MinecartRideActive && !player.RaftRideActive))
                        slot.fields["collision_type"] = Byte(slot, 0x24);
                    if (player.NativeDispatchId == SpecialObjectId.Link && session.Transitions.NativeSourceFadeCollisionRetained)
                        slot.fields["collision_type"] = Byte(slot,0x24);
                    if (player.NativeCutsceneAppearancePublished)
                    {
                        // Cutscene state0 uses the same imported OAM source.
                        // Compare the actual live palette and restore register,
                        // not the Game Boy tile residency of a Godot sprite.
                        slot.fields["oam_flags"] = Byte(slot, 0x1c);
                        slot.fields["oam_flags_backup"] = Byte(slot, 0x1b);
                    }
                    if (player.NativeLinkOamPublished && player.NativeDispatchId == SpecialObjectId.Link &&
                        !player.CompanionRideActive && (!player.MinecartRideActive && !player.RaftRideActive ||
                            player.NativeMountedLinkRetainsNormalObject))
                    {
                        slot.fields["oam_tile_base"] = Byte(slot, 0x1d);
                        // State04/08 retain the actual state00 palette registers:
                        // its animation and item-gate visits do not write them.
                        // The post-Link invincibility owner still writes live
                        // flags; stone owns separate writes in its own state.
                        // Visible falling/recovering state02 uses that same
                        // initialized palette and the post-Link damage flashes.
                        // warpTransition3 animates the existing body without
                        // replacing either palette register. The actual walking
                        // transition clock identifies the owner on both sides.
                        if (player.NativeFadeSourceOamRetained || player.NativeSeasonsOpeningHandoffPending || player.NativePendingNormalIdOverride || player.NativeDispatchState is 1 or 4 or 8 or 0x0b or 0x0c ||
                            // linkState02 retains the initialized graphics even
                            // while its hidden counter waits for scroll bit7.
                            player.NativeDispatchState == 2 ||
                            player.NativeDispatchState is 7 or 0x12 && player.Visible ||
                            // linkState0d holds the existing graphics/palette
                            // while the enemy owns Link's contact state.
                            player.NativeDispatchState == 0x0d && player.EnemyGrabSubstate is 1 or 4 && player.Visible ||
                            // Ages warpTransition6's hidden arrival and
                            // flicker only write visibility; the actual
                            // initialized OAM palette remains live.
                            player.NativeDispatchState == Player.WarpingState && player.NativeTimeWarpRegistersRetained ||
                            player.NativeDispatchState == Player.WarpingState && player.Visible &&
                            (session.Transitions.NativeWalkingWarpCounter.HasValue || player.NativeDestinationFallRegistersRetained || player.NativeSummonedWarpRegistersRetained))
                        {
                            slot.fields["oam_flags"] = Byte(slot, 0x1c);
                            // resetLinkInvincibility restores the independently
                            // initialized backup, not the current flashing flags.
                            slot.fields["oam_flags_backup"] = Byte(slot, 0x1b);
                        }
                    }
                    if (player.NativeClearedRoomLoadAppearance)
                    {
                        slot.fields["oam_flags"] = Byte(slot, 0x1c);
                        slot.fields["oam_flags_backup"] = Byte(slot, 0x1b);
                        slot.fields["oam_tile_base"] = Byte(slot, 0x1d);
                    }
                    if (player.NativeLinkCollisionRadiiPublished &&
                        player.NativeDispatchId == SpecialObjectId.Link &&
                        (player.NativeDispatchState is 1 or 4 or 8 or 0x0b ||
                            player.NativeDispatchState == Player.WarpingState && (session.Transitions.NativeDestinationWalkingWarpCounter.HasValue || player.NativeDestinationFallRegistersRetained || player.NativeSummonedWarpRegistersRetained || player.NativeTimeWarpRegistersRetained)) &&
                        !player.CompanionRideActive && (!player.MinecartRideActive && !player.RaftRideActive ||
                            player.NativeMountedLinkRetainsNormalObject))
                    {
                        // State04/08 also retain the previously initialized
                        // collision geometry, even with the native object mask.
                        slot.fields["collision_radius_y"] = (int)player.NativeLinkCollisionRadii.Y;
                        slot.fields["collision_radius_x"] = (int)player.NativeLinkCollisionRadii.X;
                    }
                    slot.fields["direction"] = CarriedObjectMotion.DirectionIndex(player.FacingVector);
                    // Link's live height is owned by the active movement handler. The
                    // animation bytes are the actual shared runtime registers read by
                    // item, collision and animation handlers, not presentation frames.
                    slot.fields["z_fixed"] = unchecked((short)player.ObjectZFixed);
                    slot.fields["anim_counter"] = Byte(slot, 0x20);
                    slot.fields["anim_parameter"] = Byte(slot, 0x21);
                    // LinkNativeAnimationDatabase publishes and advances this
                    // actual source-bank cursor, including nonadjacent jumps.
                    slot.fields["animation_pointer"] = Word(slot, 0x22);
                    // The active animation mode directs the original frame
                    // composition logic; it is not the selected atlas pose.
                    slot.fields["var30"] = Byte(slot, 0x30);
                    // The native animation triple selects this base graphics
                    // frame; func_4553 consumes it when composing Link/parent poses.
                    slot.fields["var31"] = Byte(slot, 0x31);
                    // The native WALK graphics composer writes this offset
                    // only on visits that actually select a variant.
                    if (player.NativeWalkVariantPublished)
                        slot.fields["var34"] = Byte(slot, 0x34);
                    // D000 health is Link's actual fractional-damage register,
                    // not the save's heart count. All contact fields belong
                    // to the live Link damage/recoil owner.
                    slot.fields["health"] = player.NativeDamageAccumulator;
                    // $25 is collisionMode on enemy/part pages but
                    // damageToApply on the fixed physical Link page. One
                    // coverage bit for the shared byte, not two aliases.
                    slot.fields["collision_mode"] = player.PendingContactDamageRaw & 0xff;
                    slot.fields["hit_pending"] = player.NativeContactSignal;
                    if (player.NativeContactMask is int contactMask) slot.fields["var2a"] = contactMask;
                    slot.fields["invincibility_counter"] = unchecked((byte)(int)player.InvincibilityFrames);
                    slot.fields["knockback_angle"] = player.NativeKnockbackAngle;
                    slot.fields["knockback_counter"] = (int)player.KnockbackFrames;
                    // bombsBraceletParent.s stores a live object relation
                    // while lifting/carrying, not a presentation transform.
                    // A script drop can leave stale bytes, so do not compare
                    // them after the authoritative held owner releases.
                    if (entities.Bracelet?.NativeHeldTile == true)
                        slot.fields["related_obj2"] = 0xdc00; // reserved ITEM C
                    else if (player.World is PlayerWorld { NativeHeldBomb: { } heldBomb })
                        for (int page = 0xd7; page <= 0xdb; page++)
                            if (entities.InspectDynamicItemSlot(page) is { Owner: BombRoomEntity owner } &&
                                ReferenceEquals(owner.Bomb, heldBomb))
                            {
                                slot.fields["related_obj2"] = page << 8;
                                break;
                            }
                    if (player.NativeSeasonsDancePartnerPage is int partnerPage)
                        slot.fields["related_obj2_page"] = partnerPage;
                    if (!slot.fields.ContainsKey("related_obj2") &&
                        entities.InspectHeldNativeActorRelation(player) is int heldActor)
                        slot.fields["related_obj2"] = heldActor;
                }
                else if (i >= 2 && parents[i - 2].Enabled != 0)
                {
                    var parent = parents[i - 2];
                    slot.occupied = true;
                    slot.owner = nameof(Player);
                    // The claim is live even where the parent does not maintain
                    // a full WRAM record. Raw bytes remain a separate diagnostic.
                    if (Byte(slot, 0) != 0) MirrorFields(slot);
                    slot.fields["id"] = (int)parent.Id;
                    if (Byte(slot, 1) == parent.Id)
                        slot.fields["var3f"] = Byte(slot, 0x3f);
                    if (i == 2 && (parent.Id == ItemId.Sword && player.NativeSwordChildAllocated ||
                        parent.Id == ItemId.Punch && player.NativePunchChildActive ||
                        parent.Id == ItemId.Shooter && player.NativeShooterChildActive))
                        slot.fields["related_obj2"] = Word(slot, 0x18);
                    if (i == 2 && player.World is PlayerWorld world)
                    {
                        if (parent.Id == TreasureId.Bracelet && world.Bracelet.NativeParentState is int braceletState)
                        {
                            slot.fields["enabled"] = (int)parent.Enabled;
                            slot.fields["subid"] = Byte(slot, 2);
                            slot.fields["state"] = braceletState;
                            slot.fields["var03"] = Byte(slot, 3);
                            if (world.Bracelet.NativeParentLiftedTile is int liftedTile)
                                slot.fields["var37"] = liftedTile;
                        }
                        else if (parent.Id == TreasureId.Bombs && world.Bombs.NativeParentState is int bombState)
                        {
                            slot.fields["enabled"] = (int)parent.Enabled;
                            slot.fields["subid"] = Byte(slot, 2);
                            slot.fields["state"] = bombState;
                        }
                    }
                    // The shared pickup and throw consume the actual
                    // imported parent animation parameter and cursor only
                    // while the corresponding handler owns the physical page.
                    if (i == 2 && player.World is PlayerWorld liftWorld &&
                        (parent.Id == ItemId.Bracelet && (liftWorld.Bracelet.NativeLiftAnimationActive || liftWorld.Bracelet.NativeThrowAnimationActive ||
                             liftWorld.Bracelet.NativeWallAnimationActive || liftWorld.Bracelet.NativeLeverAnimationActive) ||
                         parent.Id == ItemId.Bomb && (liftWorld.Bombs.NativeLiftAnimationActive || liftWorld.Bombs.NativeThrowAnimationActive)))
                    {
                        int parameter = Byte(slot, 0x21);
                        slot.fields["anim_parameter"] = parameter;
                        slot.fields["var31"] = Byte(slot, 0x31);
                        // The terminal state4 visit retires the parent before
                        // reading its counter or next-frame pointer.
                        if ((parameter & 0x80) == 0 || liftWorld.Bracelet.NativeWallAnimationActive ||
                            liftWorld.Bracelet.NativeLeverAnimationActive)
                        {
                            slot.fields["anim_counter"] = Byte(slot, 0x20);
                            slot.fields["animation_pointer"] = Word(slot, 0x22);
                        }
                    }
                    if (parent.Id == TreasureId.Shovel && player.IsUsingShovel ||
                        parent.Id == TreasureId.SwitchHook && player.IsUsingSwitchHook)
                    {
                        slot.fields["enabled"] = (int)parent.Enabled;
                        slot.fields["subid"] = Byte(slot, 2);
                        slot.fields["state"] = 1;
                    }
                    if (parent.Id is TreasureId.SeedSatchel or TreasureId.Slingshot &&
                        player.NativeSeedParentState(i, (int)parent.Id) is int seedState)
                    {
                        slot.fields["enabled"] = (int)parent.Enabled;
                        // A pending reservation has not yet entered state0;
                        // initializeParentItem writes no subtype to a clear page.
                        slot.fields["subid"] = seedState == 0 ? 0 : Byte(slot, 2);
                        slot.fields["state"] = seedState;
                    }
                    if (parent.Id == TreasureId.Punch && player.IsUsingPunch ||
                        parent.Id == TreasureId.CaneOfSomaria && player.IsUsingSomaria)
                    {
                        // Each actual admitted parent executes state0's
                        // animation load/incState on the allocation visit.
                        // Punch explicitly raises its enabled byte to ff.
                        slot.fields["enabled"] = (int)parent.Enabled;
                        slot.fields["subid"] = Byte(slot, 2);
                        slot.fields["state"] = 1;
                    }
                    if (parent.Id == TreasureId.Shooter && player.IsUsingSeedShooter)
                    {
                        // initializeParentItem retains its table priority
                        // and the cleared parent subtype. Its actual aim and
                        // post-shot countdown belong to SeedShooterController.
                        slot.fields["enabled"] = (int)parent.Enabled;
                        slot.fields["subid"] = Byte(slot, 2);
                        slot.fields["var03"] = Byte(slot, 3);
                        slot.fields["state"] = Byte(slot, 4);
                        slot.fields["counter2"] = Byte(slot, 7);
                        slot.fields["angle"] = Byte(slot, 9);
                        slot.fields["var31"] = Byte(slot, 0x31);
                    }
                    if (parent.Id == TreasureId.Sword)
                    {
                        if (player.NativeSwordParentEnabled is int enabled)
                        {
                            slot.fields["enabled"] = enabled;
                            slot.fields["anim_counter"] = Byte(slot, 0x20);
                            slot.fields["anim_parameter"] = Byte(slot, 0x21);
                            // The sword parent advances the same native
                            // animation-bank cursor and base graphic as Link.
                            slot.fields["animation_pointer"] = Word(slot, 0x22);
                            slot.fields["var30"] = Byte(slot, 0x30);
                            slot.fields["var31"] = Byte(slot, 0x31);
                        }
                        if (player.NativeSwordParentSubid is int subid) slot.fields["subid"] = subid;
                        if (player.NativeSwordParentState is int state) slot.fields["state"] = state;
                        slot.fields["var03"] = Byte(slot, 3);
                        if (player.NativeSwordParentCounter1 is int counter) slot.fields["counter1"] = counter;
                        if (player.NativeSwordParentDamageModifier is int modifier) slot.fields["var3a"] = modifier;
                    }
                }
                else if (Byte(slot, 0) != 0)
                {
                    slot.occupied = true;
                    MirrorFields(slot);
                }
            }),
            ["item"] = Pages(6, 10, 0x00, (i, slot) =>
            {
                if (i == 6 && player.NativeSwordChildAllocated)
                {
                    slot.occupied = true;
                    slot.owner = nameof(Player);
                    slot.fields["id"] = TreasureId.Sword;
                    slot.fields["subid"] = 0;
                    slot.fields["enabled"] = 3; // reserved w1WeaponItem
                    if (player.NativeSwordChildState is int state) slot.fields["state"] = state;
                    slot.fields["direction"] = player.NativeSwordChildDirection;
                    slot.fields["angle"] = player.NativeSwordChildAngle;
                    slot.fields["collision_type"] = player.NativeSwordChildCollisionType;
                    // The sword parent reads the full contact byte, not
                    // ENEMY's bit7 just-hit latch. Preserve its actual flags.
                    slot.fields["var2a"] = (int)player.PendingSwordContact;
                    slot.fields["knockback_counter"] = player.NativeSwordPendingRecoilCounter;
                    if (player.NativeSwordPendingRecoilAngle is int recoilAngle)
                        slot.fields["knockback_angle"] = recoilAngle;
                    if (player.NativeSwordChildFlashCounter is int flashCounter)
                        slot.fields["counter1"] = flashCounter;
                    if (player.NativeSwordChildDamage is int damage) slot.fields["damage"] = damage;
                    if (player.NativeSwordChildLevelDamage is int levelDamage) slot.fields["var31"] = levelDamage;
                    if (player.NativeSwordChildBaseDamage is int baseDamage) slot.fields["var3a"] = baseDamage;
                    if (player.NativeSwordContactArc is { } arc)
                    {
                        slot.fields["var30"] = arc.Index;
                        slot.fields["collision_radius_y"] = arc.Geometry.RadiusY;
                        slot.fields["collision_radius_x"] = arc.Geometry.RadiusX;
                    }
                    if (player.NativeSwordContactPosition is { } contact)
                    {
                        slot.fields["x_fixed"] = contact.X;
                        slot.fields["y_fixed"] = contact.Y;
                        slot.fields["z_fixed"] = contact.Z;
                    }
                    slot.fields["related_obj1"] = Word(slot, 0x16);
                    slot.fields["visible_flags"] = player.NativeSwordChildVisibleFlags;
                    if ((player.NativeSwordChildVisibleFlags & 0x80) != 0)
                        slot.fields["oam_flags"] = player.NativeSwordChildOamFlags;
                    slot.fields["visible"] = (player.NativeSwordChildVisibleFlags & 0x80) != 0;
                }
                else if (i == 6 && entities.Somaria?.Weapon is { Finished: false } cane)
                {
                    // The live Cane child, not the parent animation, owns D600.
                    // The displayed integer position does not expose native fractions.
                    slot.occupied = true;
                    slot.owner = nameof(SomariaWeapon);
                    // common itemCreateChild increments the reserved
                    // D600 enabled byte from 2 to 3; only itemDelete frees it.
                    slot.fields["enabled"] = 3;
                    slot.fields["id"] = ItemId.CaneOfSomaria;
                    slot.fields["subid"] = 0;
                    slot.fields["state"] = cane.State;
                    slot.fields["collision_type"] = cane.Collision;
                    if (cane.NativeArcIndex is int arc)
                    {
                        slot.fields["var30"] = arc;
                        slot.fields["collision_radius_y"] = cane.Radius.Y;
                        slot.fields["collision_radius_x"] = cane.Radius.X;
                    }
                    slot.fields["visible"] = cane.Visible;
                    if (cane.State != 0 && cane.Visible)
                    {
                        slot.fields["visible_flags"] = cane.NativeRenderVisibleFlags;
                        slot.fields["oam_flags"] = cane.NativeRenderOamFlags;
                    }
                }
                else if (i == 6 && player.IsUsingSlingshot)
                {
                    // Seasons' generic seed parent owns the reserved
                    // ITEM $13 weapon for its live animation lifetime.
                    slot.occupied = true;
                    slot.owner = nameof(Player);
                    slot.fields["id"] = TreasureId.Slingshot;
                    slot.fields["subid"] = 0;
                    slot.fields["enabled"] = 3;
                    slot.fields["state"] = 1;
                    SetPosition(slot, player.PrecisePosition);
                    slot.fields["z_fixed"] = player.ObjectZFixed;
                }
                else if (i == 6 && player.NativeShooterChildActive)
                {
                    slot.occupied = true;
                    slot.owner = nameof(NativeShooterWeapon);
                    MirrorFields(slot);
                    if (Byte(slot,4) != 0)
                    {
                        slot.fields["oam_flags"] = Byte(slot,0x1c);
                        slot.fields["oam_flags_backup"] = Byte(slot,0x1b);
                    }
                    slot.fields["collision_type"] = Byte(slot, 0x24);
                    slot.fields["damage"] = Byte(slot, 0x28);
                    slot.fields["related_obj1"] = Word(slot, 0x16);
                    slot.fields["collision_radius_y"] = Byte(slot, 0x26);
                    slot.fields["collision_radius_x"] = Byte(slot, 0x27);
                    slot.fields["health"] = Byte(slot, 0x29);
                    slot.fields["var30"] = Byte(slot, 0x30);
                }
                else if (i == 6 && player.NativePunchChildActive)
                {
                    slot.occupied = true;
                    slot.owner = nameof(NativePunchWeapon);
                    slot.fields["collision_type"] = Byte(slot, 0x24);
                    slot.fields["damage"] = Byte(slot, 0x28);
                    slot.fields["related_obj1"] = Word(slot, 0x16);
                    slot.fields["collision_radius_y"] = Byte(slot, 0x26);
                    slot.fields["collision_radius_x"] = Byte(slot, 0x27);
                    foreach (var (name, offset) in CommonBytes)
                        if (name is "enabled" or "id" or "subid" or "state" or "counter1" or "direction" or "angle")
                            slot.fields[name] = Byte(slot, offset);
                    slot.fields["health"] = Byte(slot, 0x29);
                    slot.fields["x_fixed"] = Word(slot, 0x0c);
                    slot.fields["y_fixed"] = Word(slot, 0x0a);
                    slot.fields["z_fixed"] = unchecked((short)Word(slot, 0x0e));
                    slot.fields["visible"] = false;
                }
                else if (i == 6 && entities.SwitchHook?.Item is { Finished: false } hook)
                {
                    slot.occupied = true;
                    slot.owner = nameof(SwitchHookItem);
                    slot.fields["enabled"] = 3;
                    slot.fields["id"] = 0x0a;
                    slot.fields["subid"] = hook.NativeSubId;
                    slot.fields["state"] = hook.State;
                    slot.fields["substate"] = hook.Substate;
                    slot.fields["counter1"] = hook.Counter;
                    slot.fields["visible"] = hook.NativeVisible;
                    if (hook.State != 0 && hook.NativeVisible)
                    {
                        slot.fields["oam_flags"] = hook.NativeRenderOamFlags;
                        slot.fields["visible_flags"] = hook.NativeRenderVisibleFlags;
                    }
                    if (hook.State != 0)
                    {
                        SetPosition(slot, hook.PrecisePosition);
                        slot.fields["angle"] = hook.Angle;
                        slot.fields["z_fixed"] = hook.ZHigh * 256;
                    }
                }
                else if (i == 14 && entities.SwitchHook?.Helper is { } helper)
                {
                    slot.occupied = true;
                    slot.owner = nameof(SwitchHookHelper);
                    slot.fields["id"] = 9;
                    slot.fields["enabled"] = 1;
                    slot.fields["state"] = helper.Initialized ? 1 : 0;
                    slot.fields["visible"] = false;
                    SetPosition(slot, helper.Position);
                }
                else if (i == 6 && entities.ReservedCompanionAttack is { } attack)
                {
                    slot.occupied = true;
                    slot.owner = attack.GetType().Name;
                    slot.fields["enabled"] = 1;
                    slot.fields["id"] = 0x28; // shared Ricky/Moosh ITEM_28
                    slot.fields["subid"] = 0;
                    var (pending, counter, z) = attack switch
                    {
                        RickyPunchAttackRoomEntity punch => (punch.InitializationPending, punch.Counter, punch.NativeZFixed),
                        MooshStompAttackRoomEntity stomp => (stomp.InitializationPending, stomp.Counter, stomp.NativeZFixed),
                        _ => throw new InvalidOperationException("Reserved ITEM_28 has an unexpected owner.")
                    };
                    slot.fields["state"] = pending ? 0 : 1;
                    slot.fields["counter1"] = pending ? 0 : counter;
                    slot.fields["visible"] = false;
                    if (!pending)
                    {
                        SetPosition(slot, attack.Node.Position);
                        slot.fields["z_fixed"] = z;
                    }
                }
                else if (i is >= 7 and <= 11)
                {
                    var item = entities.InspectDynamicItemSlot(0xd0 + i);
                    slot.occupied = item.HasValue;
                    if (item is not { } entry) return;
                    slot.owner = entry.Owner.GetType().Name;
                    if (entry.Owner is ShovelItemRoomEntity) MirrorFields(slot);
                    else slot.fields["id"] = entry.Id;
                    if (entry.Owner is EmberSeedRoomEntity && entities.NativeDynamicItemEnabledKnown(0xd0 + i, entry.Owner))
                        slot.fields["enabled"] = Byte(slot, 0);
                    if (entry.Owner is SwitchHookItem chain && entry.Id == 0x0b)
                    {
                        if (entities.NativeDynamicItemEnabledKnown(0xd0 + i, entry.Owner))
                            slot.fields["enabled"] = Byte(slot, 0);
                        // ITEM$0b has no subtype; allocation writes only ID
                        // into the cleared dynamic page. The counter drives
                        // the actual three intermediate draw positions.
                        slot.fields["subid"] = 0;
                        if (chain.ChainVisible)
                        {
                            slot.fields["counter1"] = chain.ChainCounter;
                            slot.fields["oam_flags"] = chain.NativeChainRenderOamFlags;
                            slot.fields["visible_flags"] = chain.NativeChainRenderVisibleFlags;
                        }
                        SetPosition(slot, chain.ChainPosition);
                        slot.fields["z_fixed"] = chain.ChainZHigh * 256;
                        slot.fields["visible"] = chain.ChainVisible;
                    }
                    else if (entry.Owner is MinecartCollisionRoomEntity)
                    {
                        // ITEM $1d owns an actual independent physical slot.
                        // The post handler copies only the cart's high XYZ
                        // bytes, retaining the original slot fractions.
                        slot.fields["enabled"] = Byte(slot, 0);
                        slot.fields["subid"] = Byte(slot, 2);
                        slot.fields["state"] = Byte(slot, 4);
                        slot.fields["x_fixed"] = Word(slot, 0x0c);
                        slot.fields["y_fixed"] = Word(slot, 0x0a);
                        slot.fields["z_fixed"] = unchecked((short)Word(slot, 0x0e));
                        slot.fields["visible"] = (Byte(slot, 0x1a) & 0x80) != 0;
                        if (Byte(slot, 4) != 0)
                        {
                            slot.fields["health"] = Byte(slot, 0x29);
                            slot.fields["hit_pending"] = (Byte(slot, 0x2a) & 0x80) != 0;
                        }
                    }
                    else if (entry.Owner is SomariaBlockRoomEntity somaria)
                    {
                        var block = somaria.Block;
                        if (entities.NativeDynamicItemEnabledKnown(0xd0 + i, entry.Owner))
                            slot.fields["enabled"] = Byte(slot, 0);
                        slot.fields["subid"] = 0;
                        slot.fields["state"] = block.State;
                        slot.fields["visible"] = block.Visible;
                        SetPosition(slot, block.NativePrecisePosition);
                        slot.fields["z_fixed"] = unchecked((short)block.NativeZFixed);
                        if (block.NativeMovementAngle is int angle) slot.fields["angle"] = angle;
                        if (block.NativeMovementSpeed is int speed) slot.fields["speed"] = speed;
                        if (block.NativeMovementSpeedZ is int speedZ) slot.fields["speed_z"] = speedZ;
                        if (block.State != 0)
                        {
                            slot.fields["substate"] = block.Substate;
                            slot.fields["health"] = block.Health;
                            slot.fields["collision_type"] = block.Collision;
                            slot.fields["collision_radius_x"] = block.Radius.X;
                            slot.fields["collision_radius_y"] = block.Radius.Y;
                            slot.fields["anim_counter"] = block.NativeAnimationCounter;
                            slot.fields["anim_parameter"] = block.NativeAnimationParameter;
                            if (block.Visible)
                            {
                                slot.fields["oam_flags"] = block.NativeRenderOamFlags;
                                slot.fields["visible_flags"] = block.NativeRenderVisibleFlags;
                            }
                            if (block.State == 3) slot.fields["var32"] = block.PackedPosition;
                            if (block.State == 4 && block.Substate == 1) slot.fields["counter1"] = block.Counter;
                        }
                    }
                    else if (entry.Owner is BombRoomEntity bombRoom)
                    {
                        var bomb = bombRoom.Bomb;
                        if (entities.NativeDynamicItemEnabledKnown(0xd0 + i, entry.Owner))
                            slot.fields["enabled"] = Byte(slot, 0);
                        slot.fields["subid"] = bomb.NativeSubId;
                        if (bomb.NativeState is int state) slot.fields["state"] = state;
                        SetPosition(slot, bomb.PrecisePosition);
                        slot.fields["z_fixed"] = bomb.ZFixed;
                        slot.fields["visible"] = bomb.Visible;
                        if (!bomb.SetupPending && bomb.Visible &&
                            bomb.ZIndex is ObjectDrawPriority.FixedHighPriorityZIndex or ObjectDrawPriority.InFrontOfLinkZIndex)
                        {
                            slot.fields["oam_flags"] = bomb.NativeRenderOamFlags;
                            slot.fields["visible_flags"] = bomb.NativeRenderVisibleFlags;
                        }
                        slot.fields["anim_counter"] = bomb.NativeAnimationCounter;
                        slot.fields["anim_parameter"] = bomb.NativeAnimationParameter;
                        if (bomb.State == BombState.Thrown)
                        {
                            slot.fields["speed"] = bomb.SpeedRaw;
                            slot.fields["speed_z"] = bomb.SpeedZ;
                        }
                        if (bomb.NativeThrownAngle is int angle) slot.fields["angle"] = angle;
                        if (bomb.NativeCollisionRadii is { } radii)
                        {
                            slot.fields["collision_radius_y"] = radii.Y;
                            slot.fields["collision_radius_x"] = radii.X;
                        }
                        if (bomb.NativeExplosionCollisionType is int collisionType)
                            slot.fields["collision_type"] = collisionType;
                        if (bomb.NativeDamage is int damage) slot.fields["damage"] = damage;
                        // Held / terminal speedZ retention is not yet a known register.
                        slot.fields["diagnostic_speed_z"] = bomb.SpeedZ;
                        slot.fields["throw_direction"] = bomb.ThrowDirection == Vector2I.Zero ? 0xff :
                            CarriedObjectMotion.DirectionIndex(bomb.ThrowDirection) * 8;
                        if (bomb.State == BombState.Exploding) slot.fields["counter1"] = unchecked((byte)bomb.BreakProbe);
                    }
                    else if (entry.Owner is EmberSeedRoomEntity { Node: EmberSeedEffect seed })
                    {
                        if (seed.LaunchKind == SeedLaunchKind.Satchel) slot.fields["subid"] = 0;
                        if (OracleAssetPack.GameFor(seed.AssetRoot) == OracleGame.Ages)
                            slot.fields["ages_seed_shooter_origin"] = seed.LaunchKind == SeedLaunchKind.Shooter;
                        slot.fields["state"] = seed.NativeState;
                        // Keep all prior Ember observations, including the
                        // existing initialization/retained animation contract.
                        if (seed.SeedItem == ItemId.EmberSeed || seed.NativeState != 0)
                        {
                            if (seed.SeedItem == ItemId.EmberSeed || seed.State is EmberState.Scent or EmberState.Gale)
                                slot.fields["counter1"] = seed.FlameCounter;
                            if (seed.SeedItem == ItemId.EmberSeed || seed.State == EmberState.Flying)
                                slot.fields["angle"] = seed.NativeAngle;
                            slot.fields["z_fixed"] = seed.ZFixed;
                            slot.fields["anim_counter"] = seed.NativeAnimationCounter;
                            slot.fields["anim_parameter"] = seed.NativeAnimationParameter;
                            slot.fields["visible"] = seed.Visible;
                            SetPosition(slot, seed.PrecisePosition);
                        }
                        if (seed.NativeState != 0)
                        {
                            if (seed.NativePlanarSpeed is int seedSpeed) slot.fields["speed"] = seedSpeed;
                            if (seed.State == EmberState.Flying && seed.LaunchKind == SeedLaunchKind.Satchel ||
                                seed.State is EmberState.Burning or EmberState.Scent)
                                slot.fields["speed_z"] = seed.SpeedZ;
                            slot.fields["oam_flags"] = seed.NativeRenderOamFlags;
                            slot.fields["visible_flags"] = seed.NativeRenderVisibleFlags;
                            if (OracleAssetPack.GameFor(seed.AssetRoot) == OracleGame.Ages && seed.State == EmberState.Flying)
                                slot.fields["var34"] = seed.BouncesRemaining;
                            if (seed.SeedItem == ItemId.MysterySeed && seed.State == EmberState.Flying && seed.MysteryEffect >= 0)
                                slot.fields["var03"] = seed.MysteryEffect;
                            if (seed.State == EmberState.Gale && seed.NativeState == 2)
                            {
                                slot.fields["substate"] = seed.GaleSubstate;
                                slot.fields["counter2"] = seed.GaleCounter2;
                            }
                        }
                    }
                }
                else if (i == 12 && entities.Bracelet is { LiftedObject: { } tile } bracelet)
                {
                    // w1ReservedItemC is the live carried metatile, not a projected draw position.
                    slot.occupied = true;
                    slot.owner = nameof(BraceletLiftedObject);
                    slot.fields["enabled"] = Byte(slot, 0);
                    slot.fields["id"] = ItemId.Bracelet;
                    slot.fields["subid"] = (int)bracelet.LiftedTileId;
                    if (bracelet.NativeChildBreakEffect is int breakEffect)
                        slot.fields["var03"] = breakEffect;
                    slot.fields["state"] = tile.Thrown ? 3 : 2;
                    slot.fields["visible"] = tile.Visible;
                    if (tile.Visible && tile.ZIndex == ObjectDrawPriority.FixedHighPriorityZIndex)
                    {
                        slot.fields["oam_flags"] = tile.NativeRenderOamFlags;
                        slot.fields["visible_flags"] = 0xc0;
                    }
                    // objectCopyPosition copies Link's logical high bytes, not
                    // the screen-space offset used to present Link during scroll.
                    SetPosition(slot, tile.Thrown || tile.NativeDropPending ? tile.GroundPosition :
                        OracleObjectMath.ToPixelPosition(player.PrecisePosition) + new Vector2(tile.Position.X, 0));
                    slot.fields["z_fixed"] = tile.Thrown || tile.NativeDropPending ? tile.ZFixed : (int)tile.Position.Y << 8;
                    if (tile.NativeDropPending)
                    {
                        slot.fields["substate"] = 3;
                        slot.fields["angle"] = 0xff;
                    }
                    if (tile.Thrown)
                    {
                        slot.fields["angle"] = tile.Angle;
                        slot.fields["speed"] = tile.SpeedRaw;
                        if ((Byte(slot, 0) & 2) == 0)
                        {
                            slot.fields["speed_z"] = tile.SpeedZ;
                            slot.fields["var39"] = bracelet.NativeThrowGravity;
                        }
                    }
                }
                else if (i == 12 && entities.ReservedBraceletChildActive)
                {
                    // A non-tile thrown object keeps its own native object slot plus ITEM C.
                    slot.occupied = true;
                    slot.owner = nameof(IBraceletChildRoomEntity);
                    slot.fields["id"] = ItemId.Bracelet;
                    slot.fields["subid"] = 0;
                    if (entities.ReservedNativeBraceletMotion is { } motion)
                    {
                        // bombsBraceletParent creates the non-tile collision
                        // child by incrementing the inactive reserved byte.
                        // itemCode16 state0 sets bit1 and immediately calls
                        // itemBeginThrow, which clears it before that visit ends.
                        slot.fields["enabled"] = 1;
                        slot.fields["state"] = motion.Initialized ? 3 : 0;
                        if (motion.Initialized)
                        {
                            SetPosition(slot, motion.Position);
                            slot.fields["z_fixed"] = motion.ZFixed;
                            slot.fields["angle"] = motion.Angle;
                            slot.fields["speed"] = motion.Speed;
                            slot.fields["speed_z"] = motion.SpeedZ;
                            slot.fields["var39"] = motion.Gravity;
                        }
                    }
                }
                else if (i == 15 && entities.ReservedPegasusDust is { } dust)
                {
                    slot.occupied = true;
                    slot.owner = nameof(PegasusDustRoomEntity);
                    slot.fields["enabled"] = 3;
                    slot.fields["id"] = ItemId.Dust;
                    slot.fields["subid"] = dust.NativeSubid;
                    slot.fields["state"] = 0;
                    slot.fields["substate"] = dust.Substate;
                    slot.fields["counter1"] = dust.NativeCounter;
                    slot.fields["z_fixed"] = dust.NativeZFixed;
                    slot.fields["visible"] = dust.Visible;
                    slot.fields["visible_flags"] = dust.NativeVisibleFlags;
                    slot.fields["oam_flags"] = dust.OamFlags;
                    slot.fields["oam_tile_base"] = dust.TileBase;
                    slot.fields["anim_counter"] = dust.NativeAnimationCounter;
                    slot.fields["anim_parameter"] = dust.NativeAnimationParameter;
                    slot.fields["animation_pointer"] = dust.NativeAnimationPointer;
                    // dust.s alternates two live four-byte cloud records.
                    slot.fields["var30"] = dust.Clouds[0];
                    slot.fields["var31"] = dust.Clouds[1];
                    slot.fields["var32"] = dust.Clouds[2];
                    slot.fields["var33"] = dust.Clouds[3];
                    slot.fields["var34"] = dust.Clouds[4];
                    slot.fields["var35"] = dust.Clouds[5];
                    slot.fields["var36"] = dust.Clouds[6];
                    slot.fields["var37"] = dust.Clouds[7];
                    SetPosition(slot, dust.Position);
                }
                else if (Byte(slot, 0) != 0)
                {
                    slot.occupied = true;
                    MirrorFields(slot);
                }
            }),
            ["interaction"] = Pages(0, 16, 0x40, (i, slot) =>
            {
                var actor = entities.InteractionSlots.Resolve(i);
                if (i == 0 && entities.ReservedKeyDoor is { Opening: true } door)
                {
                    if (actor is not null)
                        throw new InvalidOperationException("Reserved interaction D040 has two live owners.");
                    slot.occupied = true;
                    slot.owner = nameof(DungeonKeyDoorController);
                    slot.fields["id"] = InteractionId.DoorController;
                    slot.fields["subid"] = 0; // reserved key door uses the ordinary opening script
                    slot.fields["enabled"] = door.NativeEnabled;
                    slot.fields["state"] = door.NativeState;
                    slot.fields["substate"] = door.NativeSubstate;
                    slot.fields["counter1"] = door.OpeningCounter;
                    slot.fields["angle"] = door.NativeAngle;
                    if (door.NativePackedPosition is int packed) slot.fields["var3e"] = packed;
                    if (door.NativeScriptCursor is int cursor) slot.fields["related_obj2"] = cursor;
                    // The controller drives background tiles; never a sprite.
                    slot.fields["visible"] = false;
                    SetPosition(slot, door.NativePosition);
                    return;
                }
                // D140 is reserved: the live block controller is not an allocated
                // dynamic adapter. Do not treat the absence of an adapter as empty.
                if (i == 1 && entities.ReservedPushBlock is { Active: true } block)
                {
                    if (actor is not null)
                        throw new InvalidOperationException("Reserved interaction D140 has two live owners.");
                    slot.occupied = true;
                    slot.owner = nameof(PushBlockController);
                    slot.fields["id"] = InteractionId.PushBlock;
                    slot.fields["subid"] = 0; // reserved ordinary pushblock has no variant
                    slot.fields["enabled"] = block.NativeEnabled;
                    slot.fields["state"] = block.NativeState;
                    slot.fields["counter1"] = block.NativeCounter;
                    slot.fields["angle"] = block.NativeAngle;
                    slot.fields["speed"] = block.NativeSpeed;
                    slot.fields["visible"] = block.Visible;
                    if (block.NativeInitialized && block.Visible && block.BlockTexture is not null)
                    {
                        slot.fields["oam_flags"] = block.NativeRenderOamFlags;
                        slot.fields["visible_flags"] = block.NativeRenderVisibleFlags;
                    }
                    slot.fields["z_fixed"] = block.BlockZHigh * 256;
                    slot.fields["var30"] = block.NativeSourceTilePosition;
                    if (block.NativeInitialized) slot.fields["var33"] = block.NativeDestinationTile;
                    SetPosition(slot, block.NativePosition);
                    return;
                }
                slot.occupied = actor is not null;
                slot.owner = actor?.GetType().Name;
                if (actor is null) return;
                if (actor is FallingDownHoleRoomEntity && actor.PresentationNode is FallingDownHoleEffect fall)
                {
                    slot.fields["enabled"] = (entities.IsOutgoingEntity(actor) ? 2 : 1) | (fall.Initialized ? 0x80 : 0);
                    slot.fields["id"] = 0x0f;
                    slot.fields["subid"] = fall.NativeSubId;
                    slot.fields["state"] = fall.NativeState;
                    slot.fields["visible"] = fall.Visible;
                    slot.fields["visible_flags"] = fall.NativeVisibilityFlags;
                    if (fall.Initialized && fall.Visible) slot.fields["oam_flags"] = fall.NativeRenderOamFlags;
                    slot.fields["anim_counter"] = fall.NativeAnimationCounter;
                    slot.fields["anim_parameter"] = fall.NativeAnimationParameter;
                    slot.fields["speed"] = fall.NativeSpeed;
                    SetPosition(slot, fall.PrecisePosition);
                }
                if (actor is RalphAfterRaftonRoomEntity raftonRalph)
                {
                    // ralphState0 initializes the same placed actor before
                    // running subid03; neither handler changes its admission bits.
                    slot.fields["enabled"] = entities.IsOutgoingEntity(raftonRalph) ? 2 : 1;
                    slot.fields["id"] = raftonRalph.Npc.Record.Id;
                    slot.fields["subid"] = raftonRalph.Npc.Record.SubId;
                    slot.fields["state"] = raftonRalph.NativeInitializationPending ? 0 : 1;
                }
                if (actor is WaterPushblockRoomEntity waterBlock)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(waterBlock) ? 2 : 1;
                    slot.fields["id"] = waterBlock.Record.Id;
                    slot.fields["subid"] = waterBlock.Record.SubId;
                    slot.fields["state"] = waterBlock.State;
                    slot.fields["substate"] = waterBlock.Substate;
                    slot.fields["counter1"] = waterBlock.Counter;
                    if (waterBlock.State != 0)
                    {
                        slot.fields["visible"] = waterBlock.Visible;
                        if (waterBlock.NativeDrawFlags is int blockFlags) slot.fields["visible_flags"] = blockFlags;
                        if (waterBlock.Visible)
                            slot.fields["oam_flags"] = (InteractionGraphicsHeaders.For(waterBlock.AssetRoot)
                                .GetInitialOamFlags(waterBlock.Record.Id,waterBlock.Record.SubId) & 0xf8) | waterBlock.Record.Palette;
                        var radii = waterBlock.LiveCollisionRadii;
                        slot.fields["collision_radius_y"] = (int)radii.Y;
                        slot.fields["collision_radius_x"] = (int)radii.X;
                    }
                }
                if (actor is DungeonPatternTriggerRoomEntity patternTrigger)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(patternTrigger) ? 2 : 1;
                    slot.fields["id"] = 0x21;
                    slot.fields["subid"] = 0x0f;
                    slot.fields["state"] = 0; // source verifies tiles without incrementing state.
                }
                if (actor is PortalRevealRoomEntity portalReveal)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(portalReveal) ? 2 : 1;
                    slot.fields["id"] = 0xdc;
                    slot.fields["subid"] = portalReveal.Record.SubId;
                    slot.fields["state"] = portalReveal.NativeState;
                    SetPosition(slot, portalReveal.Node.Position);
                    if (portalReveal.NativeState == 1) slot.fields["var03"] = portalReveal.Record.RoomFlag;
                }
                if (actor is KeyholeControllerRoomEntity keyhole)
                {
                    // The imported controller record owns the native placed slot;
                    // miscPuzzles_setScriptAndIncState sets the always-update bit.
                    slot.fields["enabled"] = (entities.IsOutgoingEntity(keyhole) ? 2 : 1) | (keyhole.Initialized ? 0x80 : 0);
                    slot.fields["id"] = keyhole.Record.Id;
                    slot.fields["subid"] = keyhole.Record.SubId;
                    slot.fields["state"] = keyhole.Initialized ? 1 : 0;
                }
                if (actor is DungeonRoomFlagMirrorRoomEntity roomFlagMirror)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(roomFlagMirror) ? 2 : 1;
                    slot.fields["id"] = roomFlagMirror.Record.Id;
                    slot.fields["subid"] = roomFlagMirror.Record.SubId;
                    slot.fields["state"] = 0; // source never increments state before deleting itself.
                }
                if (actor is MermaidBossKeyRoomEntity bossKeyLeverController)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(bossKeyLeverController) ? 2 : 1;
                    slot.fields["id"] = 0x90;
                    slot.fields["subid"] = 0;
                    slot.fields["state"] = bossKeyLeverController.State;
                    if (bossKeyLeverController.State != 0)
                        slot.fields["counter2"] = bossKeyLeverController.NativeFirstFailure;
                }
                if (actor is WaterfallWarpRoomEntity waterfallWarp)
                {
                    slot.fields["enabled"] = (entities.IsOutgoingEntity(waterfallWarp) ? 2 : 1) |
                        (waterfallWarp.Record.Subid == 2 && waterfallWarp.State != 0 ? 0x80 : 0);
                    slot.fields["id"] = 0x1f;
                    slot.fields["subid"] = waterfallWarp.Record.Subid;
                    slot.fields["state"] = waterfallWarp.State;
                    if (waterfallWarp.Record.Subid == 1)
                    {
                        SetPosition(slot, waterfallWarp.Record.Position);
                        if (waterfallWarp.State != 0)
                        {
                            slot.fields["collision_radius_y"] = (int)waterfallWarp.Record.Radii.Y;
                            slot.fields["collision_radius_x"] = (int)waterfallWarp.Record.Radii.X;
                        }
                    }
                }
                if (actor is ConditionalEventOwnedNpcRoomEntity standingEscort &&
                    standingEscort.Npc.Record is { Id: AgesInteractionId.Soldier, SubId: 0x0b })
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(standingEscort) ? 2 : 1;
                    slot.fields["id"] = standingEscort.Npc.Record.Id;
                    slot.fields["subid"] = standingEscort.Npc.Record.SubId;
                    slot.fields["state"] = standingEscort.NativeInitializationPending ? 0 : 1;
                }
                if (actor is InitialVisitEventOwnedNpcRoomEntity arrivalGuard &&
                    arrivalGuard.Npc.Record is { Id: 0x58, SubId: 2 })
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(arrivalGuard) ? 2 : 1;
                    slot.fields["id"] = arrivalGuard.Npc.Record.Id;
                    slot.fields["subid"] = arrivalGuard.Npc.Record.SubId;
                    slot.fields["state"] = arrivalGuard.NativeInitializationPending ? 0 : 1;
                }
                if (actor is TileFillerRoomEntity tileFiller)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(tileFiller) ? 2 : 1;
                    slot.fields["id"] = 0x25;
                    slot.fields["subid"] = 0;
                    slot.fields["state"] = tileFiller.NativeState;
                    SetPosition(slot, tileFiller.Position);
                    if (tileFiller.NativeState == 1) slot.fields["var30"] = tileFiller.Endpoint;
                }
                if (actor is MoonlitGrottoArmosEventRoomEntity moonlit)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(moonlit) ? 2 : 1;
                    slot.fields["id"] = 0x21;
                    slot.fields["subid"] = moonlit.NativeSubId;
                    slot.fields["state"] = moonlit.NativeState;
                }
                if (actor is MermaidChangingFloorRoomEntity changingFloor)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(changingFloor) ? 2 : 1;
                    slot.fields["id"] = 0x90;
                    slot.fields["subid"] = 4;
                    slot.fields["state"] = changingFloor.NativeState;
                    if (changingFloor.NativeState == 1)
                    {
                        slot.fields["counter1"] = changingFloor.NativePattern;
                        slot.fields["counter2"] = changingFloor.NativeLastToggle;
                    }
                }
                if (actor is TorchTriggerTranslatorRoomEntity translator)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(translator) ? 2 : 1;
                    slot.fields["id"] = 0x24;
                    slot.fields["subid"] = 2;
                    slot.fields["state"] = 0;
                    // The source uses its position high bytes as the actual
                    // required torch count and trigger mask, not a coordinate.
                    slot.fields["y_fixed"] = translator.RequiredCount << 8;
                    slot.fields["x_fixed"] = (1 << translator.TriggerBit) << 8;
                }
                if (actor is DimitriRescueScriptRoomEntity dimitriRescueController)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(dimitriRescueController) ? 2 : 1;
                    slot.fields["id"] = 0x71;
                    slot.fields["subid"] = 7;
                    slot.fields["state"] = dimitriRescueController.NativeState;
                }
                if (actor is AccessoryRoomEntity accessory && accessory.Node is NpcCharacter accessoryNpc)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(accessory) ? 2 : 1;
                    slot.fields["id"] = accessoryNpc.Record.Id;
                    slot.fields["subid"] = accessoryNpc.Record.SubId;
                    slot.fields["var03"] = 1; // this adapter executes the parent-animation attachment path.
                    slot.fields["state"] = accessory.State;
                }
                if (actor is DungeonEntranceRoomEntity entrance)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(actor) ? 2 : 1;
                    slot.fields["id"] = InteractionId.DungeonStuff;
                    slot.fields["subid"] = 0;
                    slot.fields["state"] = entrance.NativeState;
                    SetPosition(slot, entrance.Node.Position);
                    if (entrance.NativeState == 1)
                    {
                        slot.fields["collision_radius_y"] = entrance.EntryRadius;
                        slot.fields["collision_radius_x"] = entrance.EntryRadius;
                    }
                }
                if (actor is DungeonBossKeyMirrorRoomEntity)
                {
                    // Ages DC:$11 is a persistent state-zero room-stream
                    // worker; it never sets the always-update bit.
                    slot.fields["enabled"] = entities.IsOutgoingEntity(actor) ? 2 : 1;
                    slot.fields["id"] = AgesInteractionId.Miscellaneous2;
                    slot.fields["subid"] = 0x11;
                    slot.fields["state"] = 0;
                }
                if (actor is TokayNpcRoomEntity tokay && tokay.NativeEnabled is int tokayEnabled)
                {
                    slot.fields["enabled"] = tokayEnabled;
                    slot.fields["id"] = tokay.Npc.Record.Id;
                    slot.fields["subid"] = tokay.Npc.Record.SubId;
                    if (tokay.NativeCookAwayFromStart is int away) slot.fields["var3e"] = away;
                    if (tokay.Npc.Record.SubId is >= 0x12 and <= 0x18 or 0x1f &&
                        tokay.Npc.NativeFacingCooldownPublished)
                    {
                        slot.fields["angle"] = tokay.Npc.NativeAngle;
                        slot.fields["invincibility_counter"] = tokay.Npc.NativeFacingCooldown;
                    }
                }
                if (actor is FloorColorChangerRoomEntity colorChanger)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(colorChanger) ? 2 : 1;
                    slot.fields["id"] = 0x22;
                    slot.fields["subid"] = 0;
                    slot.fields["state"] = colorChanger.Initialized ? 1 : 0;
                    SetPosition(slot, colorChanger.Position);
                    if (colorChanger.Initialized) slot.fields["var03"] = colorChanger.LastControlTile;
                }
                else if (actor is FloorColorWorkerRoomEntity colorWorker)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(colorWorker) ? 2 : 1;
                    slot.fields["id"] = 0x22;
                    slot.fields["subid"] = 1;
                    slot.fields["state"] = colorWorker.Initialized ? 1 : 0;
                    slot.fields["var03"] = colorWorker.TargetTile;
                    SetPosition(slot, colorWorker.Position);
                    if (colorWorker.Initialized)
                    {
                        slot.fields["var30"] = colorWorker.ControlTile;
                        slot.fields["counter1"] = colorWorker.Index;
                    }
                }
                if (actor is ToggleFloorRoomEntity toggle)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(toggle) ? 2 : 1;
                    slot.fields["id"] = 0x15;
                    slot.fields["subid"] = 0;
                    slot.fields["state"] = toggle.Initialized ? 1 : 0;
                    if (toggle.Initialized) slot.fields["var30"] = toggle.LastTilePosition;
                }
                else if (actor is ToggleFloorTileRoomEntity toggleTile)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(toggleTile) ? 2 : 1;
                    slot.fields["id"] = 0x15;
                    slot.fields["subid"] = 1;
                    // The pending landing handler always runs in state zero.
                    slot.fields["state"] = 0;
                    slot.fields["var03"] = toggleTile.TilePosition;
                    slot.fields["var30"] = toggleTile.TakeoffPosition;
                }
                if (actor is MinibossPortalRoomEntity { NativeSubId: 0 } minibossPortal &&
                    actor.PresentationNode is MinibossPortal minibossVisual)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(minibossPortal) ? 2 : 1;
                    slot.fields["id"] = InteractionId.MinibossPortal;
                    slot.fields["subid"] = minibossPortal.NativeSubId;
                    int portalState = minibossPortal.NativeState;
                    slot.fields["state"] = portalState;
                    if (portalState != 0)
                    {
                        SetPosition(slot, minibossVisual.Position);
                        slot.fields["visible"] = minibossVisual.Visible;
                        slot.fields["visible_flags"] = minibossVisual.NativeVisibleFlags;
                        if (minibossVisual.Visible)
                            slot.fields["oam_flags"] = minibossVisual.NativeRenderOamFlags;
                        slot.fields["collision_radius_y"] = minibossPortal.NativeRadius;
                        slot.fields["collision_radius_x"] = minibossPortal.NativeRadius;
                        slot.fields["anim_counter"] = minibossVisual.AnimationCounter;
                        slot.fields["anim_parameter"] = minibossVisual.AnimationParameter;
                        if (portalState == 3)
                            slot.fields["counter1"] = minibossPortal.NativeSpinCounter;
                    }
                }
                if (actor is MovingSideScrollPlatformRoomEntity sidePlatform)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(sidePlatform) ? 2 : 1;
                    slot.fields["id"] = InteractionId.MovingSideScrollPlatform;
                    slot.fields["subid"] = sidePlatform.MovementRecord.SubId;
                    slot.fields["state"] = sidePlatform.NativeState;
                    SetPosition(slot, sidePlatform.PrecisePosition);
                    slot.fields["var34"] = sidePlatform.LinkRiding ? 1 : 0;
                    if (sidePlatform.NativeState != 0)
                    {
                        var record = sidePlatform.MovementRecord;
                        slot.fields["visible"] = sidePlatform.Visible;
                        slot.fields["visible_flags"] = sidePlatform.Visible
                            ? 0x80 | ObjectDrawPriority.ToVisibleBucket(sidePlatform.ZIndex) : 0;
                        slot.fields["direction"] = record.Direction;
                        slot.fields["speed"] = record.Speed;
                        slot.fields["collision_radius_y"] = record.RadiusY;
                        slot.fields["collision_radius_x"] = record.RadiusX;
                        if (sidePlatform.NativeState == 12)
                            slot.fields["counter1"] = sidePlatform.WaitCounter;
                        else
                        {
                            slot.fields["angle"] = sidePlatform.NativeMovementAngle;
                            slot.fields[sidePlatform.NativeState is 8 or 10 ? "var32" : "var33"] =
                                sidePlatform.CurrentCommand.Endpoint;
                        }
                    }
                }
                if (actor is MovingPlatformRoomEntity platform)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(platform) ? 2 : 1;
                    slot.fields["id"] = InteractionId.MovingPlatform;
                    slot.fields["subid"] = platform.NativeSubId;
                    slot.fields["state"] = platform.Initialized ? 1 : 0;
                    SetPosition(slot, platform.PrecisePosition);
                    if (platform.Initialized)
                    {
                        slot.fields["var32"] = platform.Script;
                        slot.fields["related_obj2"] = platform.NativeScriptCursor;
                        slot.fields["substate"] = platform.Moving ? 1 : 0;
                        slot.fields["counter1"] = platform.Counter;
                        slot.fields["speed"] = platform.Speed;
                        if (platform.Moving)
                            slot.fields["angle"] = platform.Angle;
                        slot.fields["collision_radius_y"] = (int)platform.CollisionRadii.Y;
                        slot.fields["collision_radius_x"] = (int)platform.CollisionRadii.X;
                        slot.fields["visible"] = platform.Visible;
                        slot.fields["visible_flags"] = platform.NativeVisibleFlags;
                    }
                }
                if (actor.PresentationNode is OverworldKeyUseEffect key)
                {
                    // createKeySpriteInteraction checks getFreeInteractionSlot;
                    // interactionCode18 sets bit7 on its actual state0 visit.
                    slot.fields["enabled"] = (entities.IsOutgoingEntity(actor) ? 2 : 1) | (key.State != 0 ? 0x80 : 0);
                    slot.fields["id"] = InteractionId.OverworldKeySprite;
                    slot.fields["subid"] = key.SubId;
                    slot.fields["state"] = key.State;
                    slot.fields["counter1"] = key.Counter;
                    slot.fields["z_fixed"] = key.ZFixed;
                    if (key.State != 0) slot.fields["speed_z"] = key.SpeedZ;
                    slot.fields["visible"] = key.Visible;
                    slot.fields["visible_flags"] = key.Visible ? 0x80 : 0;
                    if (key.State != 0 && key.Visible) slot.fields["oam_flags"] = key.NativeRenderOamFlags;
                    SetPosition(slot, key.Position);
                }
                if (actor is TuniNutRoomEntity nut)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(nut) ? 2 : 1;
                    slot.fields["id"] = 0xb1;
                    slot.fields["subid"] = 0;
                    slot.fields["state"] = nut.State;
                    SetPosition(slot, nut.PrecisePosition);
                    slot.fields["z_fixed"] = nut.Height;
                    slot.fields["visible"] = nut.Visible;
                    slot.fields["visible_flags"] = nut.NativeVisibleFlags;
                    if (nut.State != 0 && nut.Visible)
                        slot.fields["oam_flags"] = nut.NativeRenderOamFlags;
                    if (nut.State == 3)
                        slot.fields["substate"] = nut.Substate;
                    if (nut.State == 2 || nut.State == 3 && nut.Substate is 0 or 1 or 4)
                        slot.fields["counter1"] = nut.Counter;
                }
                if (actor is TuniNutSparkleRoomEntity nutSparkle)
                {
                    slot.fields["enabled"] = (entities.IsOutgoingEntity(nutSparkle) ? 2 : 1) |
                        (nutSparkle.State == 1 ? 0x80 : 0);
                    slot.fields["id"] = InteractionId.Sparkle;
                    slot.fields["subid"] = 7;
                    slot.fields["state"] = nutSparkle.State;
                    slot.fields["visible"] = nutSparkle.Visible;
                    slot.fields["visible_flags"] = nutSparkle.NativeVisibleFlags;
                    if (nutSparkle.State != 0 && nutSparkle.Visible)
                        slot.fields["oam_flags"] = nutSparkle.NativeRenderOamFlags;
                }
                if (actor is InteractionSparkleRoomEntity { Sparkle: { Subid: 0 } terminalSparkle } &&
                    OracleAssetPack.GameFor(terminalSparkle.AssetRoot) == OracleGame.Ages)
                {
                    // Ages $84:$00 uses the actual terminal animation; Seasons
                    // subid zero instead owns a separate flicker/countdown handler.
                    slot.fields["enabled"] = (entities.IsOutgoingEntity(actor) ? 2 : 1) |
                        (terminalSparkle.NativeState == 1 ? 0x80 : 0);
                    slot.fields["id"] = InteractionId.Sparkle;
                    slot.fields["subid"] = terminalSparkle.Subid;
                    slot.fields["state"] = terminalSparkle.NativeState;
                    slot.fields["var03"] = terminalSparkle.NativeVar03;
                    slot.fields["visible"] = terminalSparkle.Visible;
                    slot.fields["visible_flags"] = terminalSparkle.NativeVisibleFlags;
                    slot.fields["anim_counter"] = terminalSparkle.NativeAnimationCounter;
                    slot.fields["anim_parameter"] = terminalSparkle.AnimationParameter;
                    SetPosition(slot, terminalSparkle.PrecisePosition);
                    slot.fields["z_fixed"] = terminalSparkle.ZHigh * 256;
                    if (terminalSparkle.NativeOamFlags is int palette)
                    {
                        slot.fields["oam_flags"] = palette;
                        CaptureSpriteTileSelection(slot, entities, actor,
                            InteractionGraphicsHeaders.For(terminalSparkle.AssetRoot).Get(InteractionId.Sparkle, 0), terminalSparkle.NativeTileOffset);
                    }
                }
                else if (actor is InteractionSparkleRoomEntity { Sparkle: { Subid: 1 or 2 } sparkle })
                {
                    slot.fields["enabled"] = (entities.IsOutgoingEntity(actor!) ? 2 : 1) | (sparkle.NativeState == 1 ? 0x80 : 0);
                    slot.fields["id"] = InteractionId.Sparkle;
                    slot.fields["subid"] = sparkle.Subid;
                    slot.fields["var03"] = sparkle.NativeVar03;
                    slot.fields["state"] = sparkle.NativeState;
                    // A terminal $84:$01 is allocated clear and never writes
                    // these movement/substate or countdown fields in either ROM.
                    slot.fields["substate"] = 0;
                    slot.fields["counter1"] = 0;
                    slot.fields["counter2"] = 0;
                    slot.fields["direction"] = 0;
                    slot.fields["angle"] = 0;
                    slot.fields["speed"] = sparkle.Subid == 2 ? sparkle.NativeSpeedY & 0xff : 0;
                    if (sparkle.Subid == 2)
                    {
                        slot.fields["speed_tmp"] = (sparkle.NativeSpeedY >> 8) & 0xff;
                        slot.fields["var12"] = sparkle.NativeSpeedX & 0xff;
                        slot.fields["var13"] = (sparkle.NativeSpeedX >> 8) & 0xff;
                    }
                    slot.fields["anim_counter"] = sparkle.NativeAnimationCounter;
                    slot.fields["anim_parameter"] = sparkle.AnimationParameter;
                    if (sparkle.NativeAnimationPointer is int cursor)
                        slot.fields["animation_pointer"] = cursor;
                    slot.fields["visible"] = sparkle.Visible;
                    slot.fields["visible_flags"] = sparkle.NativeVisibleFlags;
                    if (sparkle.NativeOamFlags is int palette)
                    {
                        slot.fields["oam_flags"] = palette;
                        CaptureSpriteTileSelection(slot, entities, actor,
                            InteractionGraphicsHeaders.For(sparkle.AssetRoot).Get(InteractionId.Sparkle, sparkle.Subid), sparkle.NativeTileOffset);
                    }
                    slot.fields["z_fixed"] = sparkle.ZHigh * 256;
                    SetPosition(slot, sparkle.PrecisePosition);
                }
                else if (actor is FountainDecorationRoomEntity fountain)
                {
                    MirrorFields(slot);
                    if (!fountain.NativeInitializationPending && fountain.Visible)
                        slot.fields["oam_flags"] = fountain.NativeRenderOamFlags;
                }
                else if (actor is DustPuffEmitterRoomEntity or PlayHarpSongRoomEntity or VolcanoRoomEntity or AnimatedDecorationRoomEntity or TokayEyeballSlotRoomEntity or NativeStaticAccessoryRoomEntity or TokayShopItemRoomEntity)
                {
                    MirrorFields(slot);
                    if (actor is NativeStaticAccessoryRoomEntity { NativeInitializationPending:false,Visible:true } staticAccessory)
                        slot.fields.TryAdd("oam_flags",staticAccessory.NativeRenderOamFlags);
                    if (actor is AnimatedDecorationRoomEntity { NativeInitializationPending:false,Visible:true } animated)
                        slot.fields.TryAdd("oam_flags",animated.NativeRenderOamFlags);
                    if (actor is TokayShopItemRoomEntity && actor.PresentationNode is TokayShopItem { Visible:true } tokayItem)
                        slot.fields.TryAdd("oam_flags",tokayItem.NativeRenderOamFlags);
                }
                else if (actor is RickyGlovesControllerRoomEntity gloves)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(gloves) ? 2 : 1;
                    slot.fields["id"] = gloves.NativeId;
                    slot.fields["subid"] = gloves.NativeSubId;
                    slot.fields["state"] = gloves.State;
                }
                else if (actor is FairyHidingMinigameRoomEntity fairyParent)
                {
                    var record = fairyParent.Record;
                    slot.fields["enabled"] = entities.IsOutgoingEntity(fairyParent) ? 2 : 1;
                    slot.fields["id"] = record.Id;
                    slot.fields["subid"] = record.SubId;
                    slot.fields["state"] = fairyParent.State;
                    if (record.SubId is 1 or 2) SetPosition(slot, new Vector2(record.X, record.Y));
                    if (record.SubId == 0 ? fairyParent.State == 2 : fairyParent.State != 0)
                        slot.fields["counter1"] = fairyParent.Counter;
                    if (fairyParent.NativeHiddenFairy is int hidden) slot.fields["var03"] = hidden;
                    if (fairyParent.NativeOriginalTile is int tile) slot.fields["var38"] = tile;
                    if (fairyParent.NativeExitRadii is { } radii)
                    {
                        slot.fields["collision_radius_y"] = radii.Y;
                        slot.fields["collision_radius_x"] = radii.X;
                    }
                }
                else if (actor.PresentationNode is InteractionExplosionEffect explosion)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(actor) ? 2 : 1;
                    slot.fields["id"] = 0x56;
                    slot.fields["subid"] = 0;
                    slot.fields["var03"] = explosion.NativeVar03;
                    slot.fields["state"] = explosion.NativeInitialized ? 1 : 0;
                    SetPosition(slot, explosion.Position);
                    if (explosion.NativeInitialized)
                    {
                        slot.fields["anim_counter"] = explosion.AnimationCounter;
                        slot.fields["anim_parameter"] = explosion.AnimationParameter;
                        slot.fields["visible"] = explosion.Visible;
                        slot.fields["visible_flags"] = (explosion.Visible ? 0x80 : 0) |
                            ObjectDrawPriority.ToVisibleBucket(explosion.ZIndex);
                        if (explosion.Visible) slot.fields["oam_flags"] = explosion.NativeRenderOamFlags;
                    }
                }
                else if (actor is BlackTowerPatrollingWorkerRoomEntity patrolWorker)
                {
                    var patrolNpc = patrolWorker.Npc;
                    slot.fields["enabled"] = entities.IsOutgoingEntity(patrolWorker) ? 2 : 1;
                    slot.fields["id"] = patrolNpc.Record.Id;
                    slot.fields["subid"] = patrolNpc.Record.SubId;
                    slot.fields["var03"] = patrolNpc.Record.Var03;
                    slot.fields["state"] = patrolWorker.Initialized ? 1 : 0;
                    if (patrolWorker.Initialized && patrolWorker.Script is { } patrolScript)
                    {
                        slot.fields["x_fixed"] = patrolWorker.PrecisePosition.XFixed;
                        slot.fields["y_fixed"] = patrolWorker.PrecisePosition.YFixed;
                        slot.fields["counter1"] = patrolScript.NativeCounter1;
                        slot.patrol_trace = new(patrolScript.CurrentCommandIndex, patrolScript.Counter,
                            patrolWorker.PatrolCounter, patrolScript.NativeCounter1);
                        slot.fields["var3f"] = patrolWorker.PatrolMode;
                        slot.fields["var3e"] = patrolWorker.PatrolDirection;
                        slot.fields["var31"] = patrolScript.ButtonPending ? 1 : 0;
                        slot.fields["angle"] = patrolNpc.NativeAngle;
                        slot.fields["var32"] = patrolNpc.TextId & 0xff;
                        slot.fields["var33"] = patrolNpc.TextId >> 8;
                        slot.fields["anim_counter"] = patrolNpc.CurrentAnimationCounter;
                        slot.fields["anim_parameter"] = patrolNpc.CurrentAnimationParameter;
                        slot.fields["visible"] = patrolNpc.Visible;
                        if (patrolNpc.NativeDrawFlags is int patrolFlags) slot.fields["visible_flags"] = patrolFlags;
                    }
                    else SetPosition(slot, patrolNpc.Position);
                }
                else if (actor is BlackTowerSoldierRoomEntity towerSoldier)
                {
                    var soldierNpc = towerSoldier.Npc;
                    slot.fields["enabled"] = entities.IsOutgoingEntity(towerSoldier) ? 2 : 1;
                    slot.fields["id"] = soldierNpc.Record.Id;
                    slot.fields["subid"] = soldierNpc.Record.SubId;
                    slot.fields["state"] = towerSoldier.Initialized ? 1 : 0;
                    SetPosition(slot, soldierNpc.Position);
                    if (towerSoldier.Initialized)
                    {
                        slot.fields["angle"] = soldierNpc.NativeAngle;
                        slot.fields["invincibility_counter"] = soldierNpc.NativeFacingCooldown;
                        slot.fields["anim_counter"] = soldierNpc.CurrentAnimationCounter;
                        slot.fields["anim_parameter"] = soldierNpc.CurrentAnimationParameter;
                        slot.fields["visible"] = soldierNpc.Visible;
                        if (soldierNpc.NativeDrawFlags is int soldierFlags) slot.fields["visible_flags"] = soldierFlags;
                        slot.fields["collision_radius_y"] = (int)soldierNpc.LiveCollisionRadii.Y;
                        slot.fields["collision_radius_x"] = (int)soldierNpc.LiveCollisionRadii.X;
                    }
                }
                else if (actor is MooshRescueGhiniRoomEntity ghini && !ghini.Finished && ghini.Node is NpcCharacter rescueGhini)
                {
                    // interactionCode73 sets bit7 only after the actual
                    // state-zero admission predicate and graphics init.
                    slot.fields["enabled"] = (entities.IsOutgoingEntity(ghini) ? 2 : 1) | (ghini.State == 0 ? 0 : 0x80);
                    slot.fields["id"] = rescueGhini.Record.Id;
                    slot.fields["subid"] = rescueGhini.Record.SubId;
                    slot.fields["state"] = ghini.State;
                }
                else if (actor is MooshRescueControllerRoomEntity rescueController && !rescueController.Finished)
                {
                    // companionScript_subid00 has ordinary enabled1
                    // admission, including throughout its source script.
                    slot.fields["enabled"] = entities.IsOutgoingEntity(rescueController) ? 2 : 1;
                    slot.fields["id"] = 0x71;
                    slot.fields["subid"] = 0;
                    slot.fields["state"] = rescueController.State;
                }
                else if (actor is CompanionForestControllerRoomEntity forestController)
                {
                    var record = forestController.Record;
                    slot.fields["enabled"] = entities.IsOutgoingEntity(forestController) ? 2 : 1;
                    slot.fields["id"] = record.Id;
                    slot.fields["subid"] = record.SubId;
                    slot.fields["state"] = forestController.State;
                    if (record.SubId is 9 or 10 && forestController.State != 0)
                        slot.fields["counter1"] = forestController.Counter;
                    if (forestController.NativeFluteCompanionIndex is int index)
                        slot.fields["var39"] = index;
                    if (record.SubId == 10 && forestController.State == 3 &&
                        forestController.PresentationNode is NpcCharacter flute)
                    {
                        slot.fields["visible"] = flute.Visible;
                        if (flute.NativeDrawFlags is int flags) slot.fields["visible_flags"] = flags;
                        if (flute.Visible)
                        {
                            SetPosition(slot, flute.Position);
                            slot.fields["oam_flags"] = flute.Record.Palette;
                        }
                    }
                }
                else if (actor is DiscoveredForestFairyRoomEntity foundFairy)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(foundFairy) ? 2 : 1;
                    slot.fields["id"] = AgesInteractionId.ForestFairy;
                    slot.fields["subid"] = foundFairy.Actor.Record.SubId;
                    slot.fields["var03"] = foundFairy.NativeIndex;
                    slot.fields["state"] = foundFairy.NativeState;
                    if (foundFairy.NativeState != 0)
                    {
                        SetPosition(slot, foundFairy.Actor.Position);
                        slot.fields["z_fixed"] = foundFairy.NativeZFixed;
                        slot.fields["collision_radius_y"] = (int)foundFairy.Actor.LiveCollisionRadii.Y;
                        slot.fields["collision_radius_x"] = (int)foundFairy.Actor.LiveCollisionRadii.X;
                        slot.fields["oam_flags"] = foundFairy.Actor.Record.Palette;
                        slot.fields["visible"] = foundFairy.Actor.Visible;
                        if (foundFairy.Actor.NativeDrawFlags is int flags) slot.fields["visible_flags"] = flags;
                    }
                }
                else if (actor is ForestFairyFlight flight)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(flight) ? 2 : 1;
                    slot.fields["id"] = AgesInteractionId.ForestFairy;
                    slot.fields["subid"] = flight.NativeSubId;
                    slot.fields["var03"] = flight.PresetIndex;
                    slot.fields["state"] = flight.NativeState;
                    if (!flight.NativeInitializationPending)
                    {
                        slot.fields["x_fixed"] = unchecked((ushort)flight.XFixed);
                        slot.fields["y_fixed"] = unchecked((ushort)flight.YFixed);
                        slot.fields["z_fixed"] = flight.NativeZFixed;
                        slot.fields["angle"] = flight.Angle;
                        slot.fields["direction"] = flight.NativeDirection;
                        slot.fields["speed"] = ForestFairyFlight.NativeSpeed;
                        slot.fields["counter1"] = flight.Counter1;
                        slot.fields["counter2"] = flight.Counter2;
                        slot.fields["var38"] = flight.NativeTargetY;
                        slot.fields["var39"] = flight.NativeTargetX;
                        slot.fields["var3a"] = flight.SparkleCounter;
                        slot.fields["oam_flags"] = flight.Actor.Record.Palette;
                        slot.fields["visible"] = flight.Actor.Visible;
                        if (flight.Actor.NativeDrawFlags is int flags) slot.fields["visible_flags"] = flags;
                    }
                }
                else if (actor is CompanionBarrierRoomEntity barrier)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(barrier) ? 2 : 1;
                    slot.fields["id"] = barrier.Record.Id;
                    slot.fields["subid"] = barrier.Record.SubId;
                    slot.fields["state"] = barrier.State;
                    if (barrier.NativeCompanionIndex is int companionIndex)
                        slot.fields["var30"] = companionIndex;
                    SetPosition(slot, barrier.Position);
                }
                else if (actor is DungeonPatternHintRoomEntity hint)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(hint) ? 2 : 1;
                    slot.fields["id"] = AgesInteractionId.DungeonEvents;
                    slot.fields["subid"] = 0x16;
                    // The state is the actual trigger latch; the original never
                    // reads object coordinates or draws a sprite for this handler.
                    slot.fields["state"] = hint.Showing ? 1 : 0;
                }
                else if (actor is ColoredCubeRoomEntity cube)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(cube) ? 2 : 1;
                    slot.fields["id"] = 0x19;
                    slot.fields["subid"] = cube.NativeSubId;
                    slot.fields["state"] = cube.NativeState;
                    SetPosition(slot, cube.Position);
                    if (cube.NativeState != 0)
                    {
                        slot.fields["direction"] = cube.Orientation;
                        slot.fields["counter1"] = cube.NativePushCounter;
                        slot.fields["counter2"] = cube.NativeHoleCounter;
                        slot.fields["anim_counter"] = cube.NativeAnimationCounter;
                        slot.fields["visible"] = cube.Visible;
                        if (cube.Visible)
                        {
                            slot.fields["visible_flags"] = 0x80 | ObjectDrawPriority.ToVisibleBucket(cube.ZIndex);
                            slot.fields["oam_flags"] = (InteractionGraphicsHeaders.For(cube.AssetRoot)
                                .GetInitialOamFlags(0x19,cube.NativeSubId) & 0xf8) | cube.RenderBasePalette;
                        }
                    }
                }
                else if (actor is DungeonStateController stateController)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(stateController) ? 2 : 1;
                    slot.fields["id"] = stateController.Record.Id;
                    slot.fields["subid"] = stateController.Record.SubId;
                    slot.fields["state"] = stateController.NativeState;
                    switch (stateController.Record.Kind)
                    {
                        case DungeonObjectKind.CubeColorSource:
                            SetPosition(slot, stateController.Record.Position);
                            if (stateController.NativeState != 0)
                                slot.fields["var03"] = stateController.NativeLastTile;
                            break;
                        case DungeonObjectKind.FloorSwitchBit:
                            slot.fields["y_fixed"] = stateController.Record.Y << 8;
                            slot.fields["x_fixed"] = stateController.Record.X << 8;
                            break;
                        case DungeonObjectKind.CubeSwitchSensor:
                            slot.fields["x_fixed"] = stateController.Record.X << 8;
                            break;
                    }
                }
                else if (actor is ExtendableBridgeRoomEntity bridge)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(bridge) ? 2 : 1;
                    slot.fields["id"] = AgesInteractionId.ExtendableBridge;
                    slot.fields["subid"] = bridge.NativeSubId;
                    slot.fields["state"] = bridge.NativeState;
                    slot.fields["x_fixed"] = bridge.PatternVariant << 8;
                    slot.fields["y_fixed"] = bridge.PackedPosition << 8;
                    if (bridge.NativeState != 0)
                    {
                        slot.fields["substate"] = bridge.NativeSubstate;
                        slot.fields["var03"] = bridge.ToggleMask;
                        slot.fields["var30"] = bridge.NativeLastSwitchState;
                        if (bridge.UpdatingTiles)
                        {
                            slot.fields["counter1"] = bridge.Counter;
                            slot.fields["var31"] = bridge.NativePatternTile;
                        }
                    }
                }
                else if (actor is DungeonTilePatternFallingKeyRoomEntity tileKey)
                {
                    // The constructor admits only dungeonEvents $21:$09;
                    // its source handler stays in state zero until deletion.
                    slot.fields["enabled"] = entities.IsOutgoingEntity(tileKey) ? 2 : 1;
                    slot.fields["id"] = 0x21;
                    slot.fields["subid"] = 9;
                    slot.fields["state"] = 0;
                    SetPosition(slot, tileKey.Position);
                }
                else if (actor is VolcanoEruptionRoomEntity eruption)
                {
                    // Ages allocates volcanoHandler $b2:$01; Seasons places
                    // smallVolcano $51 with the source rock subtype.
                    slot.fields["enabled"] = entities.IsOutgoingEntity(eruption) ? 2 : 1;
                    slot.fields["id"] = session.Inventory.RuntimeState.Game == OracleGame.Ages ? 0xb2 : 0x51;
                    slot.fields["subid"] = (int)eruption.Kind;
                    slot.fields["state"] = eruption.State;
                    slot.fields["counter1"] = eruption.Counter;
                    SetPosition(slot, eruption.Node.Position);
                }
                else if (actor is TokayRescueEmberRoomEntity rescueEmber)
                {
                    // tokayCutsceneEmberSeed.s sets the always-update bit
                    // on its first source visit, after graphics initialization.
                    slot.fields["enabled"] = (entities.IsOutgoingEntity(rescueEmber) ? 2 : 1) |
                        (rescueEmber.Phase != 0 ? 0x80 : 0);
                    slot.fields["id"] = AgesInteractionId.TokayCutsceneEmberSeed;
                    slot.fields["subid"] = 0;
                    slot.fields["state"] = rescueEmber.Phase;
                    slot.fields["counter1"] = rescueEmber.Counter;
                    slot.fields["z_fixed"] = rescueEmber.ZFixed;
                    if (rescueEmber.Phase != 0)
                    {
                        slot.fields["visible"] = rescueEmber.Visible;
                        slot.fields["visible_flags"] = rescueEmber.NativeVisibleFlags;
                        slot.fields["oam_flags"] = rescueEmber.NativeRenderOamFlags;
                    }
                    SetPosition(slot, rescueEmber.Position);
                }
                else if (actor is DungeonPatternKeyRoomEntity patternKey)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(patternKey) ? 2 : 1;
                    slot.fields["id"] = patternKey.Record.Id;
                    slot.fields["subid"] = patternKey.Record.SubId;
                    // dungeonEvents subids 01/05/10 stay in state zero until retirement.
                    slot.fields["state"] = 0;
                    SetPosition(slot, patternKey.Record.Position);
                }
                else if (actor is ColoredCubeSensorRoomEntity { IsLightSensor: false } triggerSensor)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(triggerSensor) ? 2 : 1;
                    slot.fields["id"] = triggerSensor.Record.Id;
                    slot.fields["subid"] = triggerSensor.Record.SubId;
                    slot.fields["state"] = triggerSensor.NativeState;
                }
                else if (actor is ColoredCubeSensorRoomEntity { IsLightSensor: true } sensor)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(sensor) ? 2 : 1;
                    slot.fields["id"] = sensor.Record.Id;
                    slot.fields["subid"] = sensor.Record.SubId;
                    slot.fields["state"] = sensor.NativeState;
                    if (sensor.NativeState != 0)
                        slot.fields["var03"] = sensor.NativeLastPosition;
                    // objectGetTileAtPosition consumes the placed sensor's
                    // native coordinates, not its invisible scene transform.
                    SetPosition(slot, sensor.Record.Position);
                }
                else if (actor is ColoredCubeFlameRoomEntity flame)
                {
                    slot.fields["enabled"] = Byte(slot, 0);
                    slot.fields["id"] = 0x1a;
                    slot.fields["subid"] = 0;
                    slot.fields["state"] = flame.Initialized ? 1 : 0;
                    slot.fields["visible"] = flame.Visible;
                    slot.fields["visible_flags"] = flame.NativeVisibleFlags;
                    slot.fields["anim_counter"] = flame.NativeAnimationCounter;
                    slot.fields["anim_parameter"] = flame.NativeAnimationParameter;
                    if (flame.Initialized && flame.Visible) slot.fields["oam_flags"] = flame.NativeRenderOamFlags;
                    SetPosition(slot, flame.Position);
                }
                else if (actor is MoonlitGrottoFallingKeyRoomEntity fallingKey)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(fallingKey) ? 2 : 1;
                    slot.fields["id"] = AgesInteractionId.DungeonEvents;
                    slot.fields["subid"] = 0x0e;
                    // The predicate stays in state zero until checked treasure allocation deletes it.
                    slot.fields["state"] = 0;
                    SetPosition(slot, fallingKey.NativeSpawnPosition);
                }
                else if (actor is DungeonPuzzleChestRoomEntity puzzleChest)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(puzzleChest) ? 2 : 1;
                    slot.fields["id"] = puzzleChest.Record.Id;
                    slot.fields["subid"] = puzzleChest.Record.SubId;
                    // Every represented predicate stays in state00; the source
                    // reads this actual position for the chest tile and puff before deletion.
                    slot.fields["state"] = 0;
                    SetPosition(slot, puzzleChest.Position);
                }
                else if (actor is MinecartGateRoomEntity minecartGate)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(minecartGate) ? 2 : 1;
                    slot.fields["id"] = 0x1b;
                    slot.fields["subid"] = minecartGate.NativeSubId;
                    slot.fields["state"] = minecartGate.NativeState;
                    SetPosition(slot, minecartGate.Position);
                    if (minecartGate.NativeState != 0)
                    {
                        slot.fields["var03"] = minecartGate.NativeSwitchMask;
                        slot.fields["var30"] = minecartGate.NativeAnimationTarget;
                        slot.fields["anim_counter"] = minecartGate.NativeAnimationCounter;
                        slot.fields["anim_parameter"] = minecartGate.NativeAnimationParameter;
                        slot.fields["visible"] = minecartGate.Visible;
                        slot.fields["visible_flags"] = minecartGate.NativeVisibleFlags;
                    }
                }
                else if (actor is TingleRoomEntity tingle)
                {
                    if (tingle.NativeEnabled is int enabled) slot.fields["enabled"] = enabled;
                    slot.fields["id"] = tingle.Npc.Record.Id;
                    slot.fields["subid"] = tingle.Npc.Record.SubId;
                    slot.fields["state"] = tingle.State;
                    SetPosition(slot, tingle.Npc.Position);
                    if (tingle.State != 0)
                    {
                        slot.fields["z_fixed"] = tingle.ZFixed;
                        slot.fields["visible"] = tingle.Npc.Visible;
                        if (tingle.Npc.Visible)
                            slot.fields["oam_flags"] = (InteractionGraphicsHeaders.For(tingle.Npc.AssetRoot)
                                .GetInitialOamFlags(tingle.Npc.Record.Id,tingle.Npc.Record.SubId) & 0xf8) | tingle.Npc.Record.Palette;
                        if (tingle.Npc.NativeDrawFlags is int flags) slot.fields["visible_flags"] = flags;
                        slot.fields["anim_counter"] = tingle.Npc.CurrentAnimationCounter;
                        slot.fields["anim_parameter"] = tingle.Npc.CurrentAnimationParameter;
                        if (tingle.State == 3)
                        {
                            slot.fields["counter1"] = tingle.NativeFallCounter;
                            slot.fields["speed_z"] = tingle.NativeFallSpeedZ;
                        }
                    }
                }
                else if (actor is ChestTreasureRoomEntity chestTreasure)
                {
                    // Reserved $d0 has a live source state owner, not a
                    // transient texture. Compare the actual birth and grant registers.
                    foreach (var (field, offset) in new (string, int)[]
                    {
                        ("enabled", 0), ("id", 1), ("subid", 2),
                        ("state", 4), ("substate", 5), ("visible_flags", 0x1a)
                    }) slot.fields[field] = Byte(slot, offset);
                    SetPosition(slot, chestTreasure.Effect.PrecisePosition);
                    slot.fields["visible"] = chestTreasure.Effect.Visible;
                    if (chestTreasure.NativeInitializationPending)
                        slot.fields["var03"] = Byte(slot, 3); // input to interactionLoadTreasureData
                    else
                    {
                        if (chestTreasure.Effect.Visible)
                            slot.fields["oam_flags"] = chestTreasure.Effect.NativeRenderOamFlags;
                        if (Byte(slot, 5) == 1)
                        {
                            slot.fields["counter1"] = Byte(slot, 6);
                            if (Byte(slot, 0x31) != TreasureSpawnMode.FromChestB)
                            {
                                slot.fields["angle"] = Byte(slot, 9);
                                slot.fields["speed"] = Byte(slot, 0x10);
                            }
                        }
                        foreach (var (field, offset) in new (string, int)[]
                        {
                            ("var30", 0x30), ("var31", 0x31), ("var32", 0x32),
                            ("var33", 0x33), ("var34", 0x34), ("var35", 0x35)
                        }) slot.fields[field] = Byte(slot, offset);
                    }
                }
                else if (actor is GroundTreasureRoomEntity groundTreasure)
                {
                    var pickup = groundTreasure.Pickup;
                    if (groundTreasure.NativeEnabled is int treasureEnabled) slot.fields["enabled"] = treasureEnabled;
                    slot.fields["id"] = InteractionId.Treasure;
                    slot.fields["subid"] = groundTreasure.NativeSubId;
                    slot.fields["state"] = (int)pickup.State;
                    if (!groundTreasure.NativeInitializationPending && pickup.Visible)
                    {
                        slot.fields["visible"] = true;
                        slot.fields["visible_flags"] = pickup.NativeRenderVisibleFlags;
                        slot.fields["oam_flags"] = pickup.NativeRenderOamFlags(groundTreasure.NativeSubId);
                    }
                    if (pickup.State == PickupState.Initializing && groundTreasure.NativeBirthParameterOverride is int ring)
                        slot.fields["var38"] = ring;
                    if (pickup.State is PickupState.Spawning or PickupState.Waiting or PickupState.Collected)
                    {
                        slot.fields["var30"] = groundTreasure.NativeTreasureId;
                        slot.fields["var31"] = pickup.Record.SpawnMode;
                        slot.fields["var32"] = pickup.Record.GrabMode;
                        slot.fields["collision_radius_y"] = pickup.CurrentCollisionRadius;
                        slot.fields["collision_radius_x"] = pickup.CurrentCollisionRadius;
                    }
                    if (pickup.State is PickupState.Spawning or PickupState.Waiting)
                    {
                        if (pickup.Record.SpawnMode != TreasureSpawnMode.FromChestB || pickup.SpawnSubstate < 2)
                        {
                            slot.fields["var33"] = groundTreasure.NativeGrantRoomFlag;
                            slot.fields["var34"] = groundTreasure.NativeGrantParameter;
                            slot.fields["var35"] = groundTreasure.NativeGrantText;
                        }
                        if (pickup.Record.SpawnMode == TreasureSpawnMode.FromChestB)
                        {
                            // Source $de copies Link's high coordinates into the cleared child;
                            // mode 6 keeps them until the delayed grant copies the held offset.
                            SetPosition(slot, pickup.Position);
                            slot.fields["substate"] = pickup.SpawnSubstate;
                            if (pickup.SpawnSubstate == 1) slot.fields["counter1"] = pickup.SpawnCounter;
                            slot.fields["visible"] = pickup.Visible;
                            slot.fields["visible_flags"] = pickup.Visible ? 0x80 : 0;
                        }
                    }
                }
                else if (actor is EnemyClearChestRoomEntity enemyChest)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(enemyChest) ? 2 : 1;
                    slot.fields["id"] = InteractionId.DungeonStuff;
                    slot.fields["subid"] = 2;
                    slot.fields["state"] = enemyChest.NativeState;
                    SetPosition(slot, enemyChest.Position);
                    if (enemyChest.NativeState != 0)
                        slot.fields["counter1"] = enemyChest.Counter;
                    if (enemyChest.NativeRadii is { } radii)
                    {
                        slot.fields["collision_radius_y"] = radii.Y;
                        slot.fields["collision_radius_x"] = radii.X;
                    }
                }
                else if (actor is DungeonKeyUseRoomEntity && actor.PresentationNode is DungeonKeyUseEffect keySprite)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(actor) ? 2 : 1;
                    slot.fields["id"] = InteractionId.DungeonKeySprite;
                    if (keySprite.NativeSubId is int subtype) slot.fields["subid"] = subtype;
                    slot.fields["state"] = keySprite.NativeState;
                    slot.fields["visible"] = keySprite.Visible;
                    SetPosition(slot, keySprite.Position);
                    if (keySprite.Initialized)
                    {
                        slot.fields["counter1"] = keySprite.Counter;
                        slot.fields["z_fixed"] = keySprite.Z << 8;
                        slot.fields["visible_flags"] = keySprite.Visible ? 0x80 : 0;
                        slot.fields["anim_parameter"] = keySprite.AnimationParameter;
                        if (keySprite.Visible) slot.fields["oam_flags"] = keySprite.NativeRenderOamFlags;
                    }
                }
                else if (actor is PushBlockTriggerRoomEntity pushTrigger)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(pushTrigger) ? 2 : 1;
                    slot.fields["id"] = InteractionId.PushBlockTrigger;
                    slot.fields["subid"] = 1;
                    slot.fields["state"] = pushTrigger.NativeState;
                    SetPosition(slot, pushTrigger.Position);
                    if (pushTrigger.NativeState is 1 or 2)
                    {
                        slot.fields["var18"] = pushTrigger.PackedPosition;
                        slot.fields["var19"] = pushTrigger.OriginalTile;
                    }
                    if (pushTrigger.NativeState == 3)
                        slot.fields["counter1"] = pushTrigger.NativeCounter;
                }
                else if (actor is EnemySmallKeyRoomEntity keyWatcher)
                {
                    // dungeonStuff.s subid01 stays allocated through its
                    // checknoenemies/spawnitem/scriptend source visits.
                    slot.fields["enabled"] = entities.IsOutgoingEntity(keyWatcher) ? 2 : 1;
                    slot.fields["id"] = InteractionId.DungeonStuff;
                    slot.fields["subid"] = 1;
                    slot.fields["state"] = keyWatcher.NativeState;
                    SetPosition(slot, keyWatcher.Position);
                }
                else if (actor is DungeonTriggerChestScriptRoomEntity triggerChest)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(triggerChest) ? 2 : 1;
                    slot.fields["id"] = triggerChest.Id;
                    slot.fields["subid"] = triggerChest.SubId;
                    slot.fields["state"] = triggerChest.Initialized ? 1 : 0;
                    if (triggerChest.Initialized)
                    {
                        slot.fields["counter1"] = triggerChest.NativeCounter1;
                        slot.fields["counter2"] = triggerChest.Counter2Alias;
                    }
                    SetPosition(slot, triggerChest.Position);
                }
                else if (actor is SpiritsGraveMovingPlatformSpawner platformSpawner)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(platformSpawner) ? 2 : 1;
                    slot.fields["id"] = InteractionId.DungeonScript;
                    slot.fields["subid"] = 5;
                    slot.fields["state"] = platformSpawner.Initialized ? 1 : 0;
                    if (platformSpawner.Initialized)
                    {
                        slot.fields["counter1"] = platformSpawner.NativeCounter1;
                        slot.fields["counter2"] = platformSpawner.Counter2Alias;
                    }
                    SetPosition(slot, platformSpawner.Position);
                }
                else if (actor is CompanionPresetSpawnerRoomEntity preset)
                {
                    // Both source room parsers allocate the placed preset
                    // with ordinary enabled bits. companionSpawner only
                    // dispatches its subid and deletes; it has no live state1.
                    slot.fields["enabled"] = entities.IsOutgoingEntity(preset) ? 2 : 1;
                    slot.fields["id"] = preset.Id;
                    slot.fields["subid"] = preset.SubId;
                    slot.fields["state"] = 0;
                }
                else if (actor is DungeonOrbChestRoomEntity orbChest)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(orbChest) ? 2 : 1;
                    slot.fields["id"] = orbChest.Record.Id;
                    slot.fields["subid"] = orbChest.Record.SubId;
                    slot.fields["state"] = orbChest.Initialized ? 1 : 0;
                    slot.fields["counter1"] = orbChest.NativeCounter1;
                    slot.fields["counter2"] = orbChest.Counter2Alias;
                    SetPosition(slot, orbChest.Position);
                }
                else if (actor is DungeonTileScriptRoomEntity tileScript)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(tileScript) ? 2 : 1;
                    slot.fields["id"] = tileScript.Record.Id;
                    slot.fields["subid"] = tileScript.Record.SubId;
                    slot.fields["state"] = tileScript.Initialized ? 1 : 0;
                    slot.fields["counter1"] = tileScript.Counter;
                    if (tileScript.UsesTilePosition)
                        SetPosition(slot, tileScript.Position);
                }
                else if (actor is DungeonSignalScriptRoomEntity signalScript)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(signalScript) ? 2 : 1;
                    slot.fields["id"] = signalScript.Record.Id;
                    slot.fields["subid"] = signalScript.Record.SubId;
                    slot.fields["state"] = signalScript.Initialized ? 1 : 0;
                    // Preserve the conjunction's already-verified
                    // allocation-time wait register as well as live waits.
                    if (signalScript.Initialized || signalScript.UsesWaitCounter)
                        slot.fields["counter1"] = signalScript.Counter;
                    if (signalScript.Initialized)
                        slot.fields["counter2"] = signalScript.Counter2Alias;
                }
                else if (actor is SharedDungeonScriptRoomEntity sharedScript)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(sharedScript) ? 2 : 1;
                    slot.fields["id"] = sharedScript.Record.Id;
                    slot.fields["subid"] = sharedScript.Record.SubId;
                    slot.fields["state"] = sharedScript.Initialized ? 1 : 0;
                    if (sharedScript.Initialized)
                    {
                        slot.fields["counter1"] = sharedScript.NativeCounter1;
                        slot.fields["counter2"] = sharedScript.NativeCounter2;
                    }
                    SetPosition(slot, sharedScript.Position);
                }
                else if (actor is DungeonScriptRoomEntity)
                {
                    // The common invisible interpreter owns a real bound
                    // page; wait and alias counters are the live registers.
                    slot.fields["enabled"] = Byte(slot, 0);
                    slot.fields["id"] = Byte(slot, 1);
                    slot.fields["subid"] = Byte(slot, 2);
                    slot.fields["state"] = Byte(slot, 4);
                    slot.fields["counter1"] = Byte(slot, 6);
                    slot.fields["counter2"] = Byte(slot, 7);
                    slot.fields["x_fixed"] = Word(slot, 0x0c);
                    slot.fields["y_fixed"] = Word(slot, 0x0a);
                    slot.fields["visible"] = (Byte(slot, 0x1a) & 0x80) != 0;
                }
                else if (actor is MinecartInteractionRoomEntity)
                {
                    // INTERAC $16 owns its actual bound native structure,
                    // including the static animation selected only at state0.
                    // Publish those registers, not unrelated cleared memory.
                    slot.fields["enabled"] = Byte(slot, 0x00);
                    slot.fields["id"] = Byte(slot, 0x01);
                    slot.fields["subid"] = Byte(slot, 0x02);
                    slot.fields["state"] = Byte(slot, 0x04);
                    slot.fields["counter1"] = Byte(slot, 0x06);
                    slot.fields["direction"] = Byte(slot, 0x08);
                    slot.fields["angle"] = Byte(slot, 0x09);
                    slot.fields["y_fixed"] = Word(slot, 0x0a);
                    slot.fields["x_fixed"] = Word(slot, 0x0c);
                    slot.fields["z_fixed"] = unchecked((short)Word(slot, 0x0e));
                    slot.fields["visible_flags"] = Byte(slot, 0x1a);
                    slot.fields["visible"] = (Byte(slot, 0x1a) & 0x80) != 0;
                    slot.fields["anim_counter"] = Byte(slot, 0x20);
                    slot.fields["anim_parameter"] = Byte(slot, 0x21);
                }
                else if (actor is RemoteMakuConfettiEffect.ConfettiSlot confetti)
                {
                    MirrorFields(slot);
                    if (confetti.NativeRenderOamFlags is int colors) slot.fields["oam_flags"] = colors;
                    slot.fields["var30"] = Byte(slot, 0x30);
                    slot.fields["var33"] = Byte(slot, 0x33);
                    if (Byte(slot, 4) == 1) slot.fields["var37"] = Byte(slot, 0x37);
                    if (Byte(slot, 4) == 2)
                    {
                        // Both eras use actual component Y/X speeds, rather than a scalar angle.
                        slot.fields["speed_tmp"] = Byte(slot, 0x11);
                        slot.fields["var12"] = Byte(slot, 0x12);
                        slot.fields["var13"] = Byte(slot, 0x13);
                        if (Byte(slot, 2) == 0)
                        {
                            slot.fields["var3d"] = Byte(slot, 0x3d); // Y acceleration high byte
                            slot.fields["var3e"] = Byte(slot, 0x3e); // X acceleration low byte
                        }
                        else if (Byte(slot, 2) == 1)
                            slot.fields["speed_z"] = unchecked((short)Word(slot, 0x14)); // past X acceleration
                    }
                }
                else if (actor?.PresentationNode is PickaxeDirtChip dirt)
                {
                    slot.fields["enabled"] = (entities.IsOutgoingEntity(actor) ? 2 : 1) |
                        (dirt.StateInitialized ? 0x80 : 0);
                    slot.fields["id"] = 0x92;
                    slot.fields["subid"] = 6;
                    slot.fields["var03"] = dirt.Palette;
                    slot.fields["state"] = dirt.StateInitialized ? 1 : 0;
                    slot.fields["substate"] = 0;
                    slot.fields["counter1"] = 0;
                    slot.fields["counter2"] = dirt.NativeCounter2;
                    slot.fields["direction"] = 0;
                    slot.fields["angle"] = dirt.NativeAngle;
                    slot.fields["speed"] = dirt.NativeSpeed;
                    slot.fields["z_fixed"] = dirt.ZFixed;
                    slot.fields["visible"] = dirt.Visible;
                    slot.fields["visible_flags"] = dirt.NativeVisibleFlags;
                    if (dirt.StateInitialized && dirt.Visible)
                        slot.fields["oam_flags"] = dirt.NativeRenderOamFlags;
                    slot.fields["anim_counter"] = dirt.NativeAnimationCounter;
                    slot.fields["anim_parameter"] = 0;
                    SetPosition(slot, dirt.PrecisePosition);
                }
                else if (actor is MoonlitGrottoCrystalEventRoomEntity crystalEvent)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(crystalEvent) ? 2 : 1;
                    slot.fields["id"] = AgesInteractionId.DungeonEvents;
                    slot.fields["subid"] = 0x0d;
                    slot.fields["state"] = crystalEvent.NativeState;
                    slot.fields["counter1"] = crystalEvent.NativeCounter1;
                    slot.fields["counter2"] = crystalEvent.NativeCounter2;
                }
                else if (actor is SwitchTileTogglerRoomEntity toggler)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(toggler) ? 2 : 1;
                    slot.fields["id"] = InteractionId.SwitchTileToggler;
                    slot.fields["subid"] = toggler.Record.SubId;
                    slot.fields["state"] = toggler.NativeState;
                    slot.fields["var03"] = toggler.LastSwitchState;
                    slot.fields["x_fixed"] = toggler.Record.X * 256;
                    slot.fields["y_fixed"] = toggler.Record.Y * 256;
                    slot.fields["visible"] = false;
                }
                else if (actor is TimeWarpInteractionRoomEntity timeWarp)
                {
                    slot.fields["enabled"] = 1;
                    slot.fields["id"] = 0xdd;
                    slot.fields["subid"] = timeWarp.Subid;
                    slot.fields["var03"] = timeWarp.Var03;
                    slot.fields["state"] = timeWarp.State;
                    slot.fields["counter1"] = timeWarp.Counter1;
                    slot.fields["substate"] = 0;
                    slot.fields["counter2"] = 0;
                    slot.fields["direction"] = 0;
                    slot.fields["angle"] = 0;
                    slot.fields["speed"] = 0;
                    slot.fields["z_fixed"] = 0;
                    slot.fields["visible"] = timeWarp.Visible;
                    slot.fields["visible_flags"] = timeWarp.VisibleFlags;
                    if (timeWarp.State != 0 && timeWarp.Visible) slot.fields["oam_flags"] = timeWarp.NativeRenderOamFlags;
                    slot.fields["anim_counter"] = timeWarp.AnimationCounter;
                    slot.fields["anim_parameter"] = timeWarp.AnimationParameter;
                    SetPosition(slot, timeWarp.Position);
                }
                else if (actor?.PresentationNode is DecorationRoomEntity flag && flag.NativeId is int flagId)
                {
                    // Both actual Moblin flag handlers retain ordinary
                    // parser allocation bits until their source deletion.
                    if (flagId == 0x80 && flag.NativeSubId == 1 || flagId == 0x74 && flag.NativeSubId == 0x0c)
                        slot.fields["enabled"] = entities.IsOutgoingEntity(actor) ? 2 : 1;
                    slot.fields["id"] = flagId;
                    slot.fields["subid"] = flag.NativeSubId;
                    slot.fields["state"] = flag.NativeState;
                    slot.fields["visible"] = flag.Visible;
                    if (flag.NativeState != 0 && flag.Visible &&
                        (flagId == 0x80 && flag.NativeSubId == 1 || flagId == 0x74 && flag.NativeSubId == 0x0c))
                    {
                        slot.fields["visible_flags"] = 0x80 | ObjectDrawPriority.ToVisibleBucket(flag.ZIndex);
                        slot.fields["oam_flags"] = (InteractionGraphicsHeaders.For(flag.AssetRoot)
                            .GetInitialOamFlags(flagId,flag.NativeSubId) & 0xf8) | flag.RenderBasePalette;
                    }
                    slot.fields["anim_counter"] = flag.NativeAnimationCounter;
                    slot.fields["anim_parameter"] = flag.NativeAnimationParameter;
                    SetPosition(slot, flag.Position);
                }
                else if (actor?.PresentationNode is EraOrSeasonInfoDisplay banner)
                {
                    slot.fields["enabled"] = (entities.IsOutgoingEntity(actor) ? 2 : 1) |
                        (banner.Stage != EraOrSeasonInfoStage.Initializing ? 0x80 : 0);
                    slot.fields["id"] = InteractionId.EraOrSeasonInfo;
                    slot.fields["subid"] = banner.SubId;
                    slot.fields["state"] = (int)banner.Stage;
                    slot.fields["counter1"] = banner.Counter;
                    // The native banner starts zeroed and neither its state
                    // machine nor animation initialization writes movement data.
                    slot.fields["var03"] = 0;
                    slot.fields["substate"] = 0;
                    slot.fields["counter2"] = 0;
                    slot.fields["direction"] = 0;
                    slot.fields["angle"] = 0;
                    slot.fields["speed"] = 0;
                    slot.fields["z_fixed"] = 0;
                    slot.fields["visible"] = banner.Visible;
                    slot.fields["visible_flags"] = banner.Visible ? 0x80 : 0;
                    if (banner.Visible && banner.NativeRenderPalette is int bannerPalette)
                        slot.fields["oam_flags"] = bannerPalette;
                    slot.fields["anim_counter"] = banner.NativeAnimationCounter;
                    slot.fields["anim_parameter"] = banner.NativeAnimationParameter;
                    SetPosition(slot, banner.Position);
                }
                else if (actor is ExclamationMarkRoomEntity mark && mark.Node is NpcCharacter markNpc)
                {
                    slot.fields["id"] = InteractionId.ExclamationMark;
                    slot.fields["subid"] = 0;
                    slot.fields["enabled"] = (entities.IsOutgoingEntity(mark) ? 2 : 1) | (mark.Initialized ? 0x80 : 0);
                    slot.fields["state"] = mark.Initialized ? 1 : 0;
                    slot.fields["counter1"] = mark.Counter;
                    slot.fields["visible"] = markNpc.Visible;
                    // Both source $9f:$00 descriptors use bank zero and the
                    // actor's actual imported palette; the handler never rewrites it.
                    if (mark.Initialized && markNpc.Visible) slot.fields["oam_flags"] = markNpc.Record.Palette;
                    if (!mark.Initialized) slot.fields["visible_flags"] = 0;
                    else if (markNpc.NativeDrawFlags is int flags) slot.fields["visible_flags"] = flags;
                    slot.fields["anim_counter"] = mark.Initialized ? markNpc.CurrentAnimationCounter : 0;
                    slot.fields["anim_parameter"] = mark.Initialized ? markNpc.CurrentAnimationParameter : 0;
                    SetPosition(slot, markNpc.Position);
                }
                else if (actor is ContactWarpRoomEntity or DiveWarpRoomEntity)
                {
                    // The contact warp owns an actual initialized interaction
                    // record and never publishes animation or visible bits.
                    MirrorFields(slot);
                }
                else if (actor is WingDungeonCollapseRoomEntity or GreatFairyRoomEntity)
                {
                    // These placed interactions own their physical records.
                    // Fairy animation and palette are still presenter-owned.
                    foreach (var (name, offset) in CommonBytes)
                        if (name is "enabled" or "id" or "subid" or "state" or "substate"
                            || actor is WingDungeonCollapseRoomEntity && name == "counter1")
                            slot.fields[name] = Byte(slot, offset);
                    slot.fields["x_fixed"] = Word(slot, 0x0c);
                    slot.fields["y_fixed"] = Word(slot, 0x0a);
                    slot.fields["z_fixed"] = unchecked((short)Word(slot, 0x0e));
                    slot.fields["visible"] = actor.PresentationNode?.Visible == true;
                }
                else if (actor is OverworldSwitchBridge)
                {
                    // Nuun/Natzu watchers own a bound native record, including
                    // the physical slot admission and source identity.
                    foreach (var (name, offset) in CommonBytes)
                        if (name is "enabled" or "id" or "subid" or "state" or "counter1")
                            slot.fields[name] = Byte(slot, offset);
                }
                else if (actor is NativeBallRoomEntity ballOwner && actor.PresentationNode is Room149Ball ball)
                {
                    // boy.s creates the $95 interaction through the shared
                    // allocator; ball.s retains its allocation until room cleanup.
                    slot.fields["enabled"] = entities.IsOutgoingEntity(ballOwner) ? 2 : 1;
                    slot.fields["id"] = 0x95;
                    slot.fields["subid"] = ball.SubId;
                    slot.fields["state"] = ballOwner.State;
                    slot.fields["substate"] = ball.Stopped ? 2 : ball.Idle ? 0 : 1;
                    slot.fields["z_fixed"] = ball.ZFixed;
                    slot.fields["speed_z"] = ball.SpeedZ;
                    if (ballOwner.State != 0 && ball.Active && ball.Visible)
                    {
                        slot.fields["visible"] = ball.Visible;
                        slot.fields["visible_flags"] = 0x80 | ObjectDrawPriority.ToVisibleBucket(ball.ZIndex);
                        slot.fields["oam_flags"] = ball.NativeRenderOamFlags;
                    }
                }
                else if (actor is LynnaShopItemRoomEntity { NativeStock: true } && actor.PresentationNode is ShopItem stock)
                {
                    // shopItem.s retains the actual placement admission until
                    // checkout deletes the slot, including source substitutions.
                    slot.fields["enabled"] = (entities.IsOutgoingEntity(actor) ? 2 : 1) | (stock.NativeGrabReservation ? 2 : 0);
                    slot.fields["id"] = InteractionId.ShopItem;
                    slot.fields["subid"] = stock.Record.SubId;
                    if (stock.Initialized && stock.Visible)
                    {
                        slot.fields["visible"] = stock.Visible;
                        slot.fields["visible_flags"] = 0x80 | ObjectDrawPriority.ToVisibleBucket(stock.ZIndex);
                        slot.fields["oam_flags"] = (InteractionGraphicsHeaders.For(stock.AssetRoot)
                            .GetInitialOamFlags(InteractionId.ShopItem,stock.Record.SubId) & 0xf8) | stock.Record.Palette;
                    }
                }
                else if (actor is LynnaShopkeeperRoomEntity keeper)
                {
                    // shopkeeperState0 sets the always-update bit on its visit.
                    slot.fields["enabled"] = (entities.IsOutgoingEntity(keeper) ? 2 : 1) | (keeper.NativeInitialized ? 0x80 : 0);
                    slot.fields["id"] = InteractionId.Shopkeeper;
                    // Source only alters subtype 1 for the chest-game flag.
                    // Ordinary $00 and $02 retain their actual placement.
                    if (keeper.Npc.Record.SubId is 0 or 2)
                    {
                        slot.fields["subid"] = keeper.Npc.Record.SubId;
                        if (keeper.NativeInitialized && keeper.Npc.NativeDrawFlags is int keeperFlags)
                        {
                            slot.fields["visible"] = keeper.Npc.Visible;
                            slot.fields["visible_flags"] = keeperFlags;
                            if (keeper.Npc.Visible)
                                slot.fields["oam_flags"] = (InteractionGraphicsHeaders.For(keeper.Npc.AssetRoot)
                                    .GetInitialOamFlags(InteractionId.Shopkeeper,keeper.Npc.Record.SubId) & 0xf8) | keeper.Npc.Record.Palette;
                        }
                    }
                }
                else if (actor is HoronShopItem)
                {
                    foreach (var (name, offset) in CommonBytes)
                        if (name is "enabled" or "id" or "subid" or "state")
                            slot.fields[name] = Byte(slot, offset);
                }
                else if (actor is DarkRoomRewardRoomEntity)
                {
                    // miscellaneous2.s:$dc:$00 is a state-zero watcher until
                    // collection or the exact torch count retires its page.
                    slot.fields["enabled"] = entities.IsOutgoingEntity(actor) ? 2 : 1;
                    slot.fields["id"] = 0xdc;
                    slot.fields["subid"] = 0;
                    slot.fields["state"] = 0;
                }
                else if (actor is GashaSpotRoomEntity && actor.PresentationNode is GashaSpotInteraction gasha)
                {
                    // Real interaction record, not inferred from the soil tile.
                    // Nut/reward animation is presentation-owned and unmeasured.
                    foreach (var (name, offset) in CommonBytes)
                        if (name is "enabled" or "id" or "subid" or "var03" or "state" or "visible_flags")
                            slot.fields[name] = Byte(slot, offset);
                    slot.fields["x_fixed"] = Word(slot, 0x0c);
                    slot.fields["y_fixed"] = Word(slot, 0x0a);
                    slot.fields["z_fixed"] = unchecked((short)Word(slot, 0x0e));
                    slot.fields["visible"] = gasha.Visible;
                    if (gasha.Visible)
                        slot.fields["oam_flags"] = gasha.NativeRenderOamFlags;
                }
                else if (actor is FloatingMusicNoteRoomEntity note)
                {
                    // The native state is bound to the physical record;
                    // the static animation is owned by the real presenter.
                    foreach (var (name, offset) in CommonBytes)
                        if (name is not ("anim_counter" or "anim_parameter"))
                            slot.fields[name] = Byte(slot, offset);
                    slot.fields["anim_counter"] = note.NativeAnimationCounter;
                    slot.fields["anim_parameter"] = note.NativeAnimationParameter;
                    if (note.NativePalette is int palette)
                    {
                        slot.fields["oam_flags"] = palette;
                        var noteActor = (NpcCharacter)note.Node;
                        var noteRecord = noteActor.Record;
                        CaptureSpriteTileSelection(slot, entities, note,
                            InteractionGraphicsHeaders.For(noteActor.AssetRoot).Get(noteRecord.Id, noteRecord.SubId), noteRecord.TileBase);
                    }
                    slot.fields["x_fixed"] = Word(slot, 0x0c);
                    slot.fields["y_fixed"] = Word(slot, 0x0a);
                    slot.fields["z_fixed"] = unchecked((short)Word(slot, 0x0e));
                    slot.fields["var30"] = Byte(slot, 0x30);
                    slot.fields["visible"] = (Byte(slot, 0x1a) & 0x80) != 0;
                }
                else if(actor?.PresentationNode is ShootingGalleryGameController gallery)
                {
                    slot.fields["id"]=AgesInteractionId.ShootingGallery;
                    slot.fields["subid"]=3;
                    slot.fields["enabled"]=entities.IsOutgoingEntity(actor!)?2:1;
                    slot.fields["state"]=gallery.State;
                    slot.fields["counter1"]=gallery.Counter;
                    if (gallery.State != 0) slot.fields["var3f"]=gallery.NativeRound;
                    slot.fields["visible"]=false;
                    SetPosition(slot,gallery.Position);
                }
                else if (actor is PalacePossessionRoomEntity palace)
                {
                    slot.fields["id"] = palace.Id;
                    slot.fields["subid"] = palace.SubId;
                    slot.fields["state"] = palace.State;
                    slot.fields["z_fixed"] = palace.ZFixed;
                    SetPosition(slot, palace.PrecisePosition);
                    // possessedNayru.s and nayruSavedCutscene.s use ordinary
                    // allocation; neither sets the always-update enabled bit.
                    slot.fields["enabled"] = entities.IsOutgoingEntity(palace) ? 2 : 1;
                    if (palace.Id == 0x6d)
                    {
                        slot.fields["visible"] = palace.Node.Visible;
                        if (palace.NativeVisibleFlags is int flags) slot.fields["visible_flags"] = flags;
                        if (palace.State != 0 && palace.Node.Visible)
                            slot.fields["oam_flags"] = palace.NativePossessionRenderOamFlags;
                        if (palace.SubId == 0)
                            slot.fields["var37"] = palace.GhostSignal;
                        else if (palace.NativeParent is { } parent && entities.InteractionSlots.IndexOf(parent) is int parentIndex && parentIndex >= 0)
                            slot.fields["related_obj1"] = 0xd040 + parentIndex * 256;
                        if (palace.SubId == 2 && palace.State == 2)
                        {
                            slot.fields["speed"] = palace.NativeSpeed;
                            slot.fields["angle"] = palace.NativeAngle;
                            slot.fields["counter1"] = palace.ScriptWaitCounter;
                            slot.fields["counter2"] = palace.ScriptMotionCounter;
                        }
                    }
                    // The rescue ghost and Ambi own explicit physical
                    // counter1 clocks, separate from interpreter wait timers.
                    if (palace.Id == 0x6e)
                    {
                        if (palace.State != 0)
                        {
                            slot.fields["visible"] = palace.Node.Visible;
                            if (palace.NativeVisibleFlags is int flags) slot.fields["visible_flags"] = flags;
                            if (palace.Node.Visible) slot.fields["oam_flags"] = palace.NativeRenderOamFlags;
                        }
                        if (palace.UsesRescueScriptMotion)
                        {
                            slot.fields["speed"] = palace.NativeSpeed;
                            slot.fields["angle"] = palace.NativeAngle;
                            slot.fields["counter2"] = palace.ScriptMotionCounter;
                            if (palace.SubId is 0 or 3 or 4)
                                slot.fields["counter1"] = palace.ScriptWaitCounter;
                        }
                        if (palace.SubId is 1 or 2) slot.fields["counter1"] = palace.NativeCounter1;
                        if (palace.SubId == 1 && palace.State >= 2)
                            slot.fields["direction"] = palace.NativeTurnAnimation;
                        if (palace.SubId == 2)
                        {
                            slot.fields["speed"] = palace.NativeSpeed;
                            slot.fields["angle"] = palace.NativeAngle;
                        }
                        if (palace.SubId == 4) slot.fields["var03"] = palace.NativeGuardIndex;
                    }
                }
                else if (actor is NayruRescueActorRoomEntity rescue)
                {
                    slot.fields["id"] = rescue.Id;
                    slot.fields["subid"] = rescue.SubId;
                    slot.fields["state"] = rescue.State;
                    slot.fields["substate"] = rescue.Substate;
                    slot.fields["z_fixed"] = rescue.ZFixed;
                    slot.fields["visible"] = rescue.NativeVisible;
                    if (rescue is { Id:0x3d, SubId:3 } or { Id:0x8d, SubId:0 })
                    {
                        if (rescue.NativeVisibleFlags is int flags) slot.fields["visible_flags"] = flags;
                        if (rescue.State != 0 && rescue.NativeVisible)
                            slot.fields["oam_flags"] = rescue.NativeRenderOamFlags;
                    }
                    SetPosition(slot, rescue.PrecisePosition);
                    if (rescue is { Id: 0x36, SubId: 2 } or { Id: 0x37, SubId: 4 } or
                        { Id: 0x3c, SubId: 5 } or { Id: 0x3d, SubId: 3 } or { Id: 0x8d, SubId: 0 })
                        // The Maku arrival companions and cloaked Twinrova retain only ordinary
                        // allocation admission; their scripts do not set bit 7.
                        slot.fields["enabled"] = entities.IsOutgoingEntity(rescue) ? 2 : 1;
                    if (rescue.Id == 0x87 && rescue.SubId == 3)
                    {
                        // makuTree.s @setVisibleAndSpawnFlower sets enabled
                        // bit 7 after state-zero initialization. The actual
                        // rescue owner keeps executing during dialogue.
                        slot.fields["enabled"] = (entities.IsOutgoingEntity(rescue) ? 2 : 1) |
                            (rescue.State != 0 ? 0x80 : 0);
                    }
                    if (rescue.RescueMonkey)
                    {
                        slot.fields["var03"] = rescue.NativeMonkeyIndex;
                        slot.fields["counter1"] = rescue.NativeMonkeyCounter1;
                        slot.fields["counter2"] = rescue.NativeMonkeyCounter2;
                        slot.fields["enabled"] = entities.IsOutgoingEntity(rescue) ? 2 : 1;
                        slot.fields["anim_counter"] = rescue.NativeMonkeyAnimationCounter;
                        slot.fields["anim_parameter"] = rescue.NativeMonkeyAnimationParameter;
                        if (rescue.NativeMonkeyVisibleFlags is int flags) slot.fields["visible_flags"] = flags;
                        if (rescue.NativeMonkeyPalette is int palette) slot.fields["oam_flags"] = palette;
                        if (rescue.NativeMonkeySpeedZ is int velocity) slot.fields["speed_z"] = velocity;
                    }
                }
                else if (actor is LeverLavaFillerRoomEntity lava)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(lava) ? 2 : 1;
                    slot.fields["id"] = 0xd8;
                    slot.fields["subid"] = lava.NativeSubId;
                    slot.fields["state"] = lava.State;
                    if (lava.State != 0)
                        slot.fields["counter2"] = lava.NativeInterval;
                    if (lava.State is 2 or 3 or 4)
                        slot.fields["counter1"] = lava.Counter;
                }
                else if (actor is LeverRoomEntity lever)
                {
                    slot.fields["enabled"] = lever.NativeGrabRetained ? 3 : entities.IsOutgoingEntity(lever) ? 2 : 1;
                    slot.fields["id"] = 0x61;
                    slot.fields["subid"] = lever.NativeSubid;
                    slot.fields["state"] = lever.NativeLeverState;
                    if (lever.NativeLeverSubstate is int substate) slot.fields["substate"] = substate;
                    if (lever.NativeLeverAngle is int angle) slot.fields["angle"] = angle;
                    if (lever.NativeLeverSpeed is int speed) slot.fields["speed"] = speed;
                    if (lever.NativeLeverPullLatch is int latch) slot.fields["var35"] = latch;
                    slot.fields["visible"] = lever.Visible;
                    SetPosition(slot, lever.NativePrecisePosition);
                    if (lever.NativeDrawFlags is int flags) slot.fields["visible_flags"] = flags;
                    if (lever.NativeInitialized)
                    {
                        // State zero masks the role selector after graphics admission.
                        // Preserve the actual admitted graphics record's bank.
                        if (lever.Visible)
                            slot.fields["oam_flags"] = (InteractionGraphicsHeaders.For(lever.AssetRoot)
                                .GetInitialOamFlags(lever.Record.Id,lever.Record.SubId) & 0xf8) | lever.Record.Palette;
                        slot.fields["var30"] = lever.BaseY;
                        slot.fields["var31"] = lever.NativePullLength;
                        slot.fields["var32"] = lever.NativePullAddress & 0xff;
                        slot.fields["var33"] = lever.NativePullAddress >> 8;
                        slot.fields["var34"] = lever.NativeLinkYOffset;
                        slot.fields["collision_radius_x"] = lever.NativeLeverRadii.X;
                        slot.fields["collision_radius_y"] = lever.NativeLeverRadii.Y;
                        slot.fields["anim_counter"] = lever.CurrentAnimationCounter;
                        slot.fields["anim_parameter"] = lever.CurrentAnimationParameter;
                    }
                    var linkedConnection = entities.InteractionSlots.OccupiedSlots().FirstOrDefault(
                        pair => pair.Entity is LeverConnectionRoomEntity link && ReferenceEquals(link.NativeParent, lever));
                    if (linkedConnection.Entity is not null) slot.fields["related_obj1"] = 0x40 | ((0xd0 + linkedConnection.Index) << 8);
                }
                else if (actor is LeverConnectionRoomEntity connection)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(connection) ? 2 : 1;
                    slot.fields["id"] = 0x61;
                    slot.fields["subid"] = 0x80;
                    slot.fields["state"] = connection.NativeInitialized ? 1 : 0;
                    slot.fields["visible"] = connection.Visible;
                    if (connection.NativeDrawFlags is int flags) slot.fields["visible_flags"] = flags;
                    if (connection.NativeInitialized)
                    {
                        SetPosition(slot, connection.Position);
                        slot.fields["anim_counter"] = connection.CurrentAnimationCounter;
                        slot.fields["anim_parameter"] = connection.CurrentAnimationParameter;
                    }
                    int parentSlot = entities.InteractionSlots.IndexOf(connection.NativeParent);
                    if (parentSlot >= 0) slot.fields["related_obj1"] = 0x40 | ((0xd0 + parentSlot) << 8);
                }
                else if (actor is DungeonEssence essence)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(essence) ? 2 : 1;
                    slot.fields["id"] = InteractionId.Essence;
                    slot.fields["subid"] = 0;
                    if (essence.NativeMotionState is int state) slot.fields["state"] = state;
                    if (essence.NativeMotionCounter is int counter) slot.fields["counter1"] = counter;
                    if (essence.NativeApproachAngle is int angle) slot.fields["angle"] = angle;
                    if (essence.NativeApproachSpeed is int speed) slot.fields["speed"] = speed;
                    if (essence.NativeSpeedZ is int velocity) slot.fields["speed_z"] = velocity;
                    if (essence.NativeCollisionRadiusX is int xRadius) slot.fields["collision_radius_x"] = xRadius;
                    if (essence.NativeCollisionRadiusY is int yRadius) slot.fields["collision_radius_y"] = yRadius;
                    if (essence.Initialized) slot.fields["var03"] = essence.EssenceIndex;
                    slot.fields["visible"] = essence.Visible;
                    slot.fields["visible_flags"] = essence.NativeVisibleFlags;
                    if (essence.Initialized && essence.Visible) slot.fields["oam_flags"] = essence.NativeRenderOamFlags;
                    slot.fields["z_fixed"] = essence.NativeZFixed;
                    slot.fields["anim_counter"] = essence.NativeAnimationCounter;
                    slot.fields["anim_parameter"] = essence.NativeAnimationParameter;
                    SetPosition(slot, essence.NativePosition);
                }
                else if (actor is DungeonEssencePedestal pedestal)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(pedestal) ? 2 : 1;
                    slot.fields["id"] = InteractionId.Essence;
                    slot.fields["subid"] = 1;
                    slot.fields["state"] = pedestal.Initialized ? 1 : 0;
                    slot.fields["visible"] = pedestal.Visible;
                    slot.fields["visible_flags"] = pedestal.NativeVisibleFlags;
                    if (pedestal.Initialized && pedestal.Visible)
                        slot.fields["oam_flags"] = (InteractionGraphicsHeaders.For(pedestal.AssetRoot)
                            .GetInitialOamFlags(InteractionId.Essence,1) & 0xf8) | pedestal.RenderBasePalette;
                    slot.fields["anim_counter"] = pedestal.NativeAnimationCounter;
                    slot.fields["anim_parameter"] = pedestal.NativeAnimationParameter;
                    if (pedestal.Initialized)
                    {
                        slot.fields["collision_radius_y"] = DungeonEssencePedestal.CollisionRadiusY;
                        slot.fields["collision_radius_x"] = DungeonEssencePedestal.CollisionRadiusX;
                    }
                    SetPosition(slot, pedestal.Position);
                }
                else if (actor is DungeonEssenceGlow glow)
                {
                    slot.fields["enabled"] = glow.NativeEnabled;
                    slot.fields["id"] = InteractionId.Essence;
                    slot.fields["subid"] = 2;
                    slot.fields["state"] = glow.Initialized ? 1 : 0;
                    slot.fields["related_obj1"] = glow.NativeParentAddress;
                    slot.fields["visible"] = glow.Visible;
                    slot.fields["visible_flags"] = glow.NativeVisibleFlags;
                    if (glow.Initialized && glow.Visible) slot.fields["oam_flags"] = glow.NativeRenderOamFlags;
                    slot.fields["anim_counter"] = glow.NativeAnimationCounter;
                    slot.fields["anim_parameter"] = glow.NativeAnimationParameter;
                    slot.fields["z_fixed"] = glow.Z << 8;
                    SetPosition(slot, glow.Position);
                }
                else if (actor is RoomTileChangeWatcherRoomEntity watcher)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(watcher) ? 2 : 1;
                    slot.fields["id"] = 0xdc;
                    slot.fields["subid"] = 8;
                    slot.fields["state"] = watcher.Initialized ? 1 : 0;
                    // $dc:$08 consumes the native yh/xh as packed layout
                    // address and room-flag mask, not screen coordinates.
                    slot.fields["y_fixed"] = watcher.Record.Position << 8;
                    slot.fields["x_fixed"] = watcher.Record.RoomFlag << 8;
                    if (watcher.NativeInitialTile is int tile) slot.fields["var03"] = tile;
                }
                else if (actor is TimePortalRoomEntity && actor.PresentationNode is TimePortal portal)
                {
                    slot.fields["id"] = portal.NativeId;
                    slot.fields["subid"] = portal.NativeSubId;
                    slot.fields["state"] = portal.NativeState;
                    slot.fields["visible"] = portal.Visible;
                    slot.fields["visible_flags"] = portal.NativeVisibleFlags;
                    slot.fields["enabled"] = Byte(slot, 0x00);
                    slot.fields["anim_counter"] = portal.NativeAnimationCounter;
                    slot.fields["anim_parameter"] = portal.NativeAnimationParameter;
                    SetPosition(slot, portal.Position);
                    slot.fields["z_fixed"] = portal.GroundZFixed;
                    if (portal.NativeShortPosition is byte packed) slot.fields["var03"] = (int)packed;
                    if (portal.NativeOamFlags is int flags)
                    {
                        slot.fields["oam_flags"] = flags;
                        CaptureSpriteTileSelection(slot, entities, actor,
                            InteractionGraphicsHeaders.For(portal.AssetRoot).Get(portal.NativeId, portal.NativeSubId), portal.NativeTileOffset);
                    }
                    if (portal.NativeOamFlagsBackup is int backup) slot.fields["oam_flags_backup"] = backup;
                    if (portal.NativeAnimationPointer is int cursor) slot.fields["animation_pointer"] = cursor;
                    if (portal.NativeCollisionRadius is int radius)
                    {
                        slot.fields["collision_radius_y"] = radius;
                        slot.fields["collision_radius_x"] = radius;
                    }
                }
                else if (actor is MinecartShutterRoomEntity minecartShutter)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(minecartShutter) ? 2 : 1;
                    slot.fields["id"] = InteractionId.DoorController;
                    slot.fields["subid"] = minecartShutter.NativeSubId;
                    slot.fields["state"] = minecartShutter.NativeState;
                    slot.fields["substate"] = minecartShutter.NativeSubstate;
                    if (minecartShutter.NativeSubstate == 1)
                        slot.fields["counter1"] = minecartShutter.NativeCounter;
                    if (minecartShutter.NativeAngle is int angle)
                        slot.fields["angle"] = angle;
                    if (minecartShutter.NativeRadii is { } radii)
                    {
                        slot.fields["collision_radius_y"] = radii.Y;
                        slot.fields["collision_radius_x"] = radii.X;
                    }
                    if (minecartShutter.NativeScriptCursor is int cursor) slot.fields["related_obj2"] = cursor;
                    if (minecartShutter.NativeScriptReturn is int ret)
                    {
                        slot.fields["var35"] = ret & 0xff;
                        slot.fields["var36"] = ret >> 8;
                    }
                    if (minecartShutter.NativeState != 0)
                    {
                        SetPosition(slot, minecartShutter.Position);
                        slot.fields["var3e"] = minecartShutter.PackedPosition;
                    }
                }
                else if (actor is DungeonDoorRoomEntity shutter)
                {
                    slot.fields["enabled"] = Byte(slot, 0);
                    slot.fields["id"] = InteractionId.DoorController;
                    slot.fields["subid"] = shutter.SubId;
                    slot.fields["state"] = shutter.NativeState;
                    slot.fields["substate"] = shutter.NativeSubstate;
                    slot.fields["counter1"] = shutter.NativeCounter;
                    slot.fields["counter2"] = (int)shutter.Counter2Alias;
                    slot.fields["angle"] = shutter.NativeAngle;
                    slot.fields["speed"] = shutter.NativeSpeed;
                    if (shutter.NativeDoorCollisionRadii is Vector2I radii)
                    {
                        slot.fields["collision_radius_y"] = radii.Y;
                        slot.fields["collision_radius_x"] = radii.X;
                    }
                    if (shutter.NativeTriggerMask is int triggerMask)
                        slot.fields["var3d"] = triggerMask;
                    if (shutter.NativeScriptCursor is int cursor) slot.fields["related_obj2"] = cursor;
                    if (shutter.NativeScriptReturn is int returnAddress)
                    {
                        slot.fields["var35"] = returnAddress & 0xff;
                        slot.fields["var36"] = returnAddress >> 8;
                    }
                    slot.fields["visible"] = false; // tile controller, no sprite
                    // State zero still stores packed entry position and
                    // parameter in YH/XH; the live XY is converted by its visit.
                    if (shutter.NativeState != 0)
                    {
                        SetPosition(slot, shutter.NativePosition);
                        // @state0 saves packed YH into var3e before converting
                        // its coordinates. This is the actual tile address
                        // used for interleaving, replacing and closing doors.
                        slot.fields["var3e"] = shutter.PackedPosition;
                    }
                }
                else if (actor is StatueEyeballRoomEntity && actor.PresentationNode is StatueEyeball eye)
                {
                    slot.fields["enabled"] = Byte(slot, 0);
                    slot.fields["id"] = InteractionId.StatueEyeball;
                    slot.fields["subid"] = 2; // ordinary pupil spawned by subid 1
                    slot.fields["state"] = eye.Initialized ? 1 : 0;
                    slot.fields["visible"] = eye.Visible;
                    slot.fields["visible_flags"] = (int)eye.NativeVisibleFlags;
                    slot.fields["anim_counter"] = eye.NativeAnimationCounter;
                    slot.fields["anim_parameter"] = eye.NativeAnimationParameter;
                    if (eye.NativePalette is int palette)
                    {
                        slot.fields["oam_flags"] = palette;
                        CaptureSpriteTileSelection(slot, entities, actor,
                            InteractionGraphicsHeaders.For(eye.AssetRoot).Get(InteractionId.StatueEyeball, 2), eye.NativeTileOffset);
                    }
                    SetPosition(slot, eye.Position);
                }
                else if (actor is TileIndexObjectScannerRoomEntity scanner && !scanner.Finished)
                {
                    // INTERAC $c7 occupies an ordinary allocated page until
                    // its full layout scan and the final interactionDelete.
                    slot.fields["enabled"] = entities.IsOutgoingEntity(scanner) ? 2 : 1;
                    slot.fields["id"] = InteractionId.CreateObjectAtEachTileIndex;
                    slot.fields["subid"] = scanner.NativeSubId;
                    slot.fields["state"] = 0;
                }
                else if (actor is StatueEyeballSpawnerRoomEntity eyeSpawner)
                {
                    // The placed scanner has ordinary admission until its
                    // source dispatch has attempted the children and deletes.
                    slot.fields["enabled"] = entities.IsOutgoingEntity(eyeSpawner) ? 2 : 1;
                    slot.fields["id"] = InteractionId.StatueEyeball;
                    slot.fields["subid"] = eyeSpawner.NativeSubid;
                    slot.fields["state"] = 0;
                    slot.fields["visible"] = false;
                }
                else if (actor is EyePuzzleStatueRoomEntity puzzleEye && actor.PresentationNode is StatueEyeball puzzle)
                {
                    slot.fields["id"] = InteractionId.StatueEyeball;
                    slot.fields["subid"] = 4;
                    slot.fields["state"] = puzzleEye.NativeState;
                    slot.fields["substate"] = puzzleEye.NativeSubstate;
                    slot.fields["counter1"] = puzzleEye.NativeCounter;
                    slot.fields["visible"] = puzzle.Visible;
                    slot.fields["anim_counter"] = puzzle.NativeAnimationCounter;
                    slot.fields["anim_parameter"] = puzzle.NativeAnimationParameter;
                    if (puzzle.NativePalette is int palette) slot.fields["oam_flags"] = palette;
                    SetPosition(slot, puzzle.Position);
                }
                else if (actor is GoronCaveRoomEntity { NativeInitializationPending:true } goron &&
                    goron.Npc.Record is {Id:AgesInteractionId.GoronElder,SubId:2})
                {
                    slot.fields["id"]=AgesInteractionId.GoronElder;
                    slot.fields["subid"]=2;
                    if (goron.NativeEnabledKnown) slot.fields["enabled"] = goron.NativeEnabled;
                    slot.fields["state"]=0;
                    slot.fields["visible"]=false;
                    slot.fields["visible_flags"]=0;
                    SetPosition(slot,goron.Npc.Position);
                }
                else if (actor is GoronCaveRoomEntity caveGoron)
                {
                    var record = caveGoron.Npc.Record;
                    slot.fields["id"] = record.Id;
                    slot.fields["subid"] = record.SubId;
                    // The reviewed handlers retain the physical allocation
                    // byte through their scripts and ordinary NPC visits.
                    if (caveGoron.NativeEnabledKnown) slot.fields["enabled"] = caveGoron.NativeEnabled;
                    // The ordinary $66 villagers and $30:01 host use
                    // interactionInitGraphics (bank zero), then the actual
                    // NPC renderer's palette and native relative draw bucket.
                    // Subid10's script writes the same live Npc palette.
                    if (caveGoron.Host is { Initialized: true } &&
                        (record.Id == AgesInteractionId.Goron && record.SubId is >= 3 and <= 0x10 ||
                         record.Id == AgesInteractionId.ShootingGallery && record.SubId == 1 ||
                         record.Id == AgesInteractionId.GoronElder && record.SubId is 0 or 1))
                    {
                        slot.fields["visible"] = caveGoron.Npc.Visible;
                        if (caveGoron.Npc.NativeDrawFlags is int renderFlags)
                            slot.fields["visible_flags"] = renderFlags;
                        if (caveGoron.Npc.Visible)
                            slot.fields["oam_flags"] = (InteractionGraphicsHeaders.For(caveGoron.Npc.AssetRoot)
                                .GetInitialOamFlags(record.Id,record.SubId) & 0xf8) | record.Palette;
                    }
                    if (record.Id == AgesInteractionId.Goron)
                    {
                        // goron.s reads the placed variant; the dance controller
                        // and support dancer own their actual native states.
                        slot.fields["var03"] = record.Var03;
                        if (caveGoron.Host is { } host)
                        {
                            if (!host.Initialized) slot.fields["state"] = 0;
                            else if (host.Dance is { } dance)
                            {
                                slot.fields["state"] = dance.State;
                                // In the active rhythm states, the dance
                                // controller owns the physical handler
                                // substate, countdown and vertical motion.
                                // State1 instead runs the ordinary script.
                                if (dance.State is >= 2 and <= 4)
                                {
                                    slot.fields["substate"] = dance.Substate;
                                    slot.fields["counter1"] = dance.NativeCounter1 & 0xff;
                                    slot.fields["z_fixed"] = dance.ZFixed;
                                    slot.fields["speed_z"] = dance.SpeedZ;
                                }
                                else if (dance.State == 1)
                                    slot.fields["counter1"] = host.NativeScriptCounter1;
                            }
                            else if (record.SubId == 1)
                                slot.fields["state"] = host.SupportDancerState;
                            else if (record.SubId == 0x0b && host.NativeBigBangAnimationGate is int gate)
                            {
                                slot.fields["state"] = 1;
                                slot.fields["var3e"] = gate;
                            }
                            // The actual dance actors retain their placed
                            // coordinates and publish a live native animation.
                            if (record.SubId is 0 or 1)
                            {
                                SetPosition(slot, caveGoron.Npc.Position);
                                if (host.Initialized)
                                {
                                    // The dancer script directly owns the
                                    // selected A latch, independently of its
                                    // physical allocation-only WRAM binding.
                                    if (host.NativeScriptButton is int button)
                                        slot.fields["var31"] = button;
                                    if (host.NativeSupportScriptCursor is int scriptCursor)
                                        slot.fields["related_obj2"] = scriptCursor; // Interaction.scriptPtr alias
                                    if (host.NativeSupportFacingAnimationBase is int facingBase)
                                        slot.fields["var37"] = facingBase; // effective source animation selection
                                    if (host.NativeSupportScriptReturn is int scriptReturn)
                                    {
                                        // Interaction.scriptRet is live only while a call is outstanding.
                                        slot.fields["var35"] = scriptReturn & 0xff;
                                        slot.fields["var36"] = scriptReturn >> 8;
                                    }
                                    slot.fields["visible"] = caveGoron.Npc.Visible;
                                    // Source scripts initialize these actual
                                    // body-contact radii before the first normal visit.
                                    var radii = caveGoron.Npc.LiveCollisionRadii;
                                    slot.fields["collision_radius_y"] = (int)radii.Y;
                                    slot.fields["collision_radius_x"] = (int)radii.X;
                                    slot.fields["anim_counter"] = caveGoron.Npc.CurrentAnimationCounter;
                                    slot.fields["anim_parameter"] = caveGoron.Npc.CurrentAnimationParameter;
                                    if (caveGoron.Npc.CurrentNativeAnimationPointer is int cursor)
                                        slot.fields["animation_pointer"] = cursor;
                                    if (host.NativeOamFlags is int oamFlags)
                                        slot.fields["oam_flags"] = oamFlags;
                                    if (host.NativeOamFlagsBackup is int oamBackup)
                                        slot.fields["oam_flags_backup"] = oamBackup;
                                    // npcFaceLinkAndAnimate owns angle and the
                                    // face-change cooldown in invincibilityCounter.
                                    // Dance pose selection retains both physical bytes.
                                    slot.fields["angle"] = caveGoron.Npc.NativeAngle;
                                    slot.fields["invincibility_counter"] = caveGoron.Npc.NativeFacingCooldown;
                                    if (caveGoron.Npc.NativeDrawFlags is int flags)
                                        slot.fields["visible_flags"] = flags;
                                    if (record.SubId == 1)
                                        slot.fields["z_fixed"] = host.SupportDancerZ;
                                }
                            }
                        }
                    }
                }
                else if (actor is SeasonsOpeningActor opening)
                {
                    // The opening actor owns its live identity; Impa can change
                    // subid at runtime. The troupe handler has two native states,
                    // unlike the actor's internal cutscene substate.
                    slot.fields["id"] = opening.Id;
                    slot.fields["subid"] = opening.Subid;
                    if (opening.Id == 0x4e)
                    {
                        slot.fields["var03"] = opening.Variable;
                        slot.fields["state"] = opening.Initialized ? 1 : 0;
                        if (opening.NativeOpeningEnabled is int enabled)
                            slot.fields["enabled"] = enabled;
                        // The troupe, Din, and tornado implement $45's
                        // own jump tables; the campfire has no substate.
                        if (opening.Initialized)
                        {
                            if (opening.Subid is >= 0 and <= 4 or 6 or 7)
                            {
                                slot.fields["substate"] = opening.State;
                                // Script waits and the frightened troupe's
                                // countdown share the interpreter's $46 byte.
                                slot.fields["counter1"] = opening.Runner.NativeCounter1;
                            }
                            if (opening.Subid is >= 0 and <= 6)
                            {
                                var radii = opening.Node.LiveCollisionRadii;
                                slot.fields["collision_radius_y"] = (int)radii.Y;
                                slot.fields["collision_radius_x"] = (int)radii.X;
                            }
                            if (opening.Subid is >= 0 and <= 4 && opening.State == 3 ||
                                opening.Subid == 6 && opening.State == 6)
                            {
                                slot.fields["angle"] = opening.TroupeMotionAngle;
                                slot.fields["speed"] = opening.TroupeMotionSpeed;
                            }
                            if (opening.Subid is >= 0 and <= 7)
                            {
                                // interactionInitGraphics installs the imported
                                // palette/bank attribute; troupe scripts only
                                // select animation frames, not this register.
                                if (opening.Node.Visible) slot.fields["oam_flags"] = opening.NativeOamFlags;
                                slot.fields["visible"] = opening.Node.Visible;
                                if (opening.Node.NativeDrawFlags is int flags)
                                    slot.fields["visible_flags"] = flags;
                                SetPosition(slot, opening.Node.Position);
                                slot.fields["anim_counter"] = opening.Node.CurrentAnimationCounter;
                                slot.fields["anim_parameter"] = opening.Node.CurrentAnimationParameter;
                                if (opening.Node.CurrentNativeAnimationPointer is int cursor)
                                    slot.fields["animation_pointer"] = cursor;
                            }
                        }
                    }
                    else if (opening.Id == 0xa5 && opening.Subid is 6 or 9)
                    {
                        slot.fields["enabled"] = entities.IsOutgoingEntity(opening) ? 2 : 1;
                        slot.fields["state"] = opening.Initialized ? 1 : 0;
                        if (opening.Initialized)
                        {
                            SetPosition(slot, opening.Node.Position);
                            slot.fields["z_fixed"] = opening.ZFixed;
                            slot.fields["visible"] = opening.Node.Visible;
                            if (opening.Node.Visible) slot.fields["oam_flags"] = opening.NativeOamFlags;
                            if (opening.Node.NativeDrawFlags is int flags)
                                slot.fields["visible_flags"] = flags;
                            slot.fields["anim_counter"] = opening.Node.CurrentAnimationCounter;
                            slot.fields["anim_parameter"] = opening.Node.CurrentAnimationParameter;
                            if (opening.Node.CurrentNativeAnimationPointer is int cursor)
                                slot.fields["animation_pointer"] = cursor;
                            if (opening.Subid == 9)
                            {
                                slot.fields["var38"] = opening.Bytes[0x78];
                                slot.fields["counter1"] = opening.Runner.NativeCounter1;
                                if (opening.Runner.CurrentCommand is CutsceneMoveCommand &&
                                    opening.Runner.CurrentCommandUpdates > 0 && opening.Runner.Counter > 0)
                                {
                                    slot.fields["counter2"] = opening.Runner.Counter;
                                    slot.fields["angle"] = opening.Runner.ActorAngle("Self");
                                    slot.fields["speed"] = opening.Runner.ActorSpeed("Self");
                                }
                                if (opening.ZFixed != 0)
                                    slot.fields["speed_z"] = opening.SpeedZ;
                            }
                        }
                    }
                    else if (opening.Id == 0x88)
                    {
                        slot.fields["enabled"] = (entities.IsOutgoingEntity(opening) ? 2 : 1) |
                            (opening.AlwaysUpdate ? 0x80 : 0);
                        slot.fields["state"] = opening.Initialized ? 1 : 0;
                        if (opening.Initialized)
                        {
                            slot.fields["substate"] = opening.State;
                            slot.fields["counter1"] = opening.LightningCounter;
                            slot.fields["visible"] = opening.Node.Visible;
                            if (opening.Node.Visible) slot.fields["oam_flags"] = opening.NativeOamFlags;
                            if (opening.Node.NativeDrawFlags is int flags)
                                slot.fields["visible_flags"] = flags;
                            if (opening.Node.Visible)
                                SetPosition(slot, opening.Node.Position);
                            if (opening.State == 1)
                            {
                                slot.fields["related_obj2"] = opening.LightningRowNativeWord;
                                slot.fields["counter2"] = opening.LightningPalette;
                                slot.fields["var30"] = opening.LightningPaletteApplied;
                                if (opening.LightningPalette == 2 && opening.LightningPaletteApplied != 0)
                                {
                                    slot.fields["anim_counter"] = opening.Node.CurrentAnimationCounter;
                                    slot.fields["anim_parameter"] = opening.Node.CurrentAnimationParameter;
                                    if (opening.Node.CurrentNativeAnimationPointer is int cursor)
                                        slot.fields["animation_pointer"] = cursor;
                                }
                            }
                        }
                    }
                    else if (opening.Id == 0x77)
                    {
                        slot.fields["enabled"] = entities.IsOutgoingEntity(opening) ? 2 : 1;
                        slot.fields["state"] = opening.Initialized ? 1 : 0;
                        if (opening.Initialized)
                        {
                            // The imported graphic attribute includes the native source bank and palette.
                            slot.fields["oam_flags"] = opening.NativeOamFlags;
                            CaptureSpriteTileSelection(slot, entities, opening,
                                InteractionGraphicsHeaders.For(opening.Node.AssetRoot).Get(opening.Id, opening.Subid),
                                opening.Node.Record.TileBase);
                            slot.fields["visible"] = opening.Node.Visible;
                            if (opening.Node.NativeDrawFlags is int flags)
                                slot.fields["visible_flags"] = flags;
                            if (opening.Node.Visible)
                                SetPosition(slot, opening.Node.Position);
                        }
                    }
                    else if (opening.Id == 0x86)
                    {
                        slot.fields["enabled"] = entities.IsOutgoingEntity(opening) ? 2 : 1;
                        slot.fields["state"] = opening.Initialized ? 1 : 0;
                        if (opening.Initialized)
                        {
                            // The imported graphic attribute includes the native source bank and palette.
                            slot.fields["oam_flags"] = opening.NativeOamFlags;
                            slot.fields["var03"] = opening.ExplosionSceneLatch;
                            SetPosition(slot, opening.Node.Position);
                            slot.fields["visible"] = opening.Node.Visible;
                            if (opening.Node.NativeDrawFlags is int flags)
                                slot.fields["visible_flags"] = flags;
                            // INTERAC $86 uses common graphics index zero,
                            // so its actual render tile base has no VRAM slot offset.
                            slot.fields["oam_tile_base"] = opening.Node.Record.TileBase;
                            slot.fields["anim_counter"] = opening.Node.CurrentAnimationCounter;
                            slot.fields["anim_parameter"] = opening.Node.CurrentAnimationParameter;
                            if (opening.ExplosionAnimationPointer is int cursor)
                                slot.fields["animation_pointer"] = cursor;
                        }
                    }
                    else if (opening.Id == 0x85)
                    {
                        // introSceneMusic.s uses only its physical lifecycle
                        // and the retained actual requested volume ($77).
                        slot.fields["enabled"] = entities.IsOutgoingEntity(opening) ? 2 : 1;
                        slot.fields["state"] = opening.Initialized ? 1 : 0;
                        if (opening.Initialized)
                            slot.fields["var37"] = opening.Bytes[0x77];
                    }
                    else if (opening.Id == 0x4f)
                    {
                        slot.fields["var03"] = opening.Variable;
                        slot.fields["state"] = opening.Initialized ? 1 : 0;
                        if (opening.NativeOpeningEnabled is int enabled)
                            slot.fields["enabled"] = enabled;
                        if (opening.Initialized)
                        {
                            if (opening.Subid is >= 0 and <= 4)
                                slot.fields["substate"] = opening.State;
                            slot.fields["counter1"] = opening.ImprisonmentCounter1;
                            if (opening.Subid == 3)
                                slot.fields["counter2"] = opening.ImprisonmentCounter2;
                            if (opening.Subid is >= 2 and <= 4)
                            {
                                slot.fields["angle"] = opening.ImprisonmentAngle;
                                slot.fields["speed"] = opening.ImprisonmentSpeed;
                            }
                            if (opening.Subid == 0)
                                slot.fields["z_fixed"] = opening.ZFixed;
                            // dinImprisonedEvent initializes the same source
                            // attribute; only publish actual visible objects.
                            if (opening.Node.Visible && opening.Subid is >= 0 and <= 5)
                                slot.fields["oam_flags"] = opening.NativeOamFlags;
                            SetPosition(slot, opening.Node.Position);
                            slot.fields["anim_counter"] = opening.Node.CurrentAnimationCounter;
                            slot.fields["anim_parameter"] = opening.Node.CurrentAnimationParameter;
                            if ((opening.Subid is 0 or 5 || opening.Subid == 1 && opening.State == 0 || opening.Subid == 3 && opening.State == 1) &&
                                opening.Node.CurrentNativeAnimationPointer is int cursor)
                                slot.fields["animation_pointer"] = cursor;
                            slot.fields["visible"] = opening.Node.Visible;
                            if (opening.Node.NativeDrawFlags is int flags)
                                slot.fields["visible_flags"] = flags;
                        }
                    }
                }
                else if (actor is ShootingGalleryTargetDebrisRoomEntity && actor.PresentationNode is ShootingGalleryTargetDebris fragment)
                {
                    // ball.s func_6bca uses checked objectCreateInteraction;
                    // fallingRock_subid04/05 sets bit7 on state0.
                    slot.fields["enabled"] = (entities.IsOutgoingEntity(actor) ? 2 : 1) | (fragment.State != 0 ? 0x80 : 0);
                    slot.fields["id"] = 0x92;
                    slot.fields["subid"] = fragment.SubId;
                    slot.fields["state"] = fragment.State;
                    slot.fields["counter1"] = fragment.Counter;
                    slot.fields["angle"] = fragment.Angle;
                    if (fragment.State != 0) slot.fields["speed"] = fragment.Speed;
                    slot.fields["visible"] = fragment.Visible;
                    slot.fields["visible_flags"] = fragment.Visible ? 0xc1 : 0;
                    if (fragment.State != 0 && fragment.Visible)
                        slot.fields["oam_flags"] =
                            (InteractionGraphicsHeaders.For(fragment.AssetRoot).GetInitialOamFlags(0x92,fragment.SubId) & 0xf8) | fragment.Palette;
                    SetPosition(slot,fragment.PrecisePosition);
                }
                else if (actor is FallingRockRoomEntity rock)
                {
                    slot.fields["id"] = 0x92;
                    // The rock spawner and falling rock keep ordinary room
                    // admission; debris and twinkles set the always-update bit.
                    slot.fields["enabled"] = (entities.IsOutgoingEntity(rock) ? 2 : 1) | (rock.AlwaysUpdates ? 0x80 : 0);
                    if(rock.SubId==3)
                    {
                        slot.fields["anim_counter"]=rock.AnimationCounter;
                        slot.fields["anim_parameter"]=rock.AnimationParameter;
                    }
                    slot.fields["subid"] = rock.SubId;
                    slot.fields["var03"] = rock.Var03;
                    slot.fields["state"] = rock.State;
                    slot.fields["counter1"] = rock.Counter;
                    slot.fields["counter2"] = rock.Counter2;
                    slot.fields["angle"] = rock.Angle;
                    slot.fields["speed"] = rock.Speed;
                    slot.fields["z_fixed"] = rock.ZFixed;
                    slot.fields["visible"] = rock.Visible;
                    if (rock.VisibleFlags is int flags) slot.fields["visible_flags"] = flags;
                    if (rock.Visible && rock.NativeRenderOamFlags is int rockColors)
                        slot.fields["oam_flags"] = rockColors;
                    SetPosition(slot, rock.PrecisePosition);
                }
                else if (actor is KillPuffRoomEntity && actor.PresentationNode is KillEnemyPuffEffect killPuff)
                {
                    slot.fields["id"] = InteractionId.KillEnemyPuff;
                    slot.fields["subid"] = 0;
                    slot.fields["enabled"] = (entities.IsOutgoingEntity(actor) ? 2 : 1) |
                        (killPuff.Initialized ? 0x80 : 0);
                    slot.fields["state"] = killPuff.Initialized ? 1 : 0;
                    slot.fields["anim_parameter"] = killPuff.AnimationParameter;
                    if (killPuff.NativeAnimationCounter is int counter)
                        slot.fields["anim_counter"] = counter;
                    slot.fields["visible"] = killPuff.Visible;
                    slot.fields["visible_flags"] = killPuff.NativeVisibleFlags;
                    if (killPuff.Initialized && killPuff.Visible) slot.fields["oam_flags"] = killPuff.NativeRenderOamFlags;
                    slot.fields["z_fixed"] = killPuff.ZHigh * 256;
                    SetPosition(slot, killPuff.Position);
                }
                else if (actor is SarcophagusRoomEntity sarcophagus)
                {
                    slot.fields["enabled"] = (entities.IsOutgoingEntity(sarcophagus) ? 2 : 1) | sarcophagus.NativeGrabEnabled;
                    slot.fields["id"] = 0x82;
                    slot.fields["subid"] = sarcophagus.NativeSubId;
                    slot.fields["state"] = sarcophagus.State;
                    slot.fields["substate"] = sarcophagus.Substate;
                    if (sarcophagus.State == 3)
                    {
                        slot.fields["counter1"] = sarcophagus.Counter;
                        slot.fields["visible"] = sarcophagus.Visible;
                        if (sarcophagus.Visible)
                        {
                            slot.fields["visible_flags"] = sarcophagus.NativeBreakDrawFlags;
                            slot.fields["oam_flags"] = sarcophagus.NativeBreakOamFlags;
                        }
                    }
                    SetPosition(slot, sarcophagus.Position);
                }
                else if (actor is RaftInteractionRoomEntity waitingRaft && Byte(slot,0) != 0)
                {
                    // The actor binds and updates its actual native
                    // physical INTERAC page, independent of mounted D1.
                    slot.fields["enabled"] = Byte(slot,0);
                    slot.fields["id"] = Byte(slot,1);
                    slot.fields["subid"] = Byte(slot,2);
                    slot.fields["state"] = Byte(slot,4);
                    slot.fields["direction"] = Byte(slot,8);
                    slot.fields["visible_flags"] = Byte(slot,0x1a);
                    if (waitingRaft.State != 0)
                    {
                        slot.fields["visible"] = waitingRaft.Visible;
                        if (waitingRaft.Visible) slot.fields["oam_flags"] = waitingRaft.NativeRenderOamFlags;
                        slot.fields["anim_counter"] = Byte(slot,0x20);
                        slot.fields["anim_parameter"] = Byte(slot,0x21);
                    }
                    SetPosition(slot,waitingRaft.PrecisePosition);
                }
                else if (actor is ShovelDebrisRoomEntity && actor.PresentationNode is ShovelDebrisEffect chips)
                {
                    // breakTileDebris.s:$0a state0 initializes the speed and
                    // always-update flag. Actual outgoing slots retain bit7.
                    slot.fields["enabled"] = (entities.IsOutgoingEntity(actor) ? 2 : 1) | (chips.Initialized ? 0x80 : 0);
                    slot.fields["id"] = 0x0a;
                    slot.fields["subid"] = 0;
                    slot.fields["state"] = chips.Initialized ? 1 : 0;
                    slot.fields["visible"] = chips.Visible;
                    slot.fields["visible_flags"] = chips.NativeVisibleFlags;
                    if (chips.Initialized && chips.Visible)
                        slot.fields["oam_flags"] = chips.NativeRenderOamFlags;
                    slot.fields["direction"] = chips.NativeDirection;
                    slot.fields["angle"] = chips.NativeDirection * 8;
                    if (chips.Initialized)
                    {
                        slot.fields["speed"] = chips.NativeSpeed;
                        slot.fields["speed_z"] = chips.SpeedZ;
                        slot.fields["anim_parameter"] = chips.CurrentParameter;
                    }
                    slot.fields["z_fixed"] = chips.ZFixed;
                    SetPosition(slot, chips.PrecisePosition);
                }
                else if (actor is RetractableTriggerChestRoomEntity chest)
                {
                    // interaction21_subid17 always dispatches state zero,
                    // preserving ordinary room admission until deletion.
                    // Native YH/XH are the tile selector and trigger mask,
                    // not the invisible controller's presentation position.
                    slot.fields["enabled"] = entities.IsOutgoingEntity(chest) ? 2 : 1;
                    slot.fields["id"] = 0x21;
                    slot.fields["subid"] = 0x17;
                    slot.fields["state"] = 0;
                    slot.fields["y_fixed"] = chest.PackedPosition * 256;
                    slot.fields["x_fixed"] = chest.NativeTriggerMask * 256;
                }
                else if (actor is OctogonInteractionRoomEntity octogonSplash && octogonSplash.NativeId == 0x8e)
                {
                    // octogon.s allocates an ordinary slot and writes its
                    // direction (not subid). State0 loads the splash animation.
                    slot.fields["enabled"] = entities.IsOutgoingEntity(octogonSplash) ? 2 : 1;
                    slot.fields["id"] = octogonSplash.NativeId;
                    slot.fields["subid"] = octogonSplash.NativeSubId;
                    slot.fields["visible"] = octogonSplash.Visible;
                    if (octogonSplash.State != 0 && octogonSplash.Visible)
                        slot.fields["oam_flags"] = octogonSplash.NativeRenderOamFlags;
                    slot.fields["state"] = octogonSplash.State;
                    slot.fields["direction"] = octogonSplash.NativeSplashDirection;
                    slot.fields["visible_flags"] = octogonSplash.NativeVisibleFlags;
                    if (octogonSplash.State == 1)
                    {
                        slot.fields["anim_counter"] = octogonSplash.NativeSplashAnimationCounter;
                        slot.fields["anim_parameter"] = octogonSplash.NativeSplashAnimationParameter;
                    }
                }
                else if (actor is MermaidTorchOrderRoomEntity torchOrder)
                {
                    // miscPuzzles_subid07 keeps the original ordinary slot.
                    // Counter1 caches the actual four-torch layout mask and
                    // substate selects the next valid sequence entry.
                    slot.fields["enabled"] = entities.IsOutgoingEntity(torchOrder) ? 2 : 1;
                    slot.fields["id"] = 0x90;
                    slot.fields["subid"] = 7;
                    slot.fields["state"] = torchOrder.Initialized ? 1 : 0;
                    slot.fields["substate"] = torchOrder.Step;
                    slot.fields["counter1"] = torchOrder.LastLitMask;
                }
                else if (actor is OctogonInteractionRoomEntity octogonBubble && octogonBubble.NativeId == 0x91)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(octogonBubble) ? 2 : 1;
                    slot.fields["id"] = octogonBubble.NativeId;
                    slot.fields["subid"] = octogonBubble.NativeSubId;
                    slot.fields["state"] = octogonBubble.State;
                    SetPosition(slot, octogonBubble.Position);
                    slot.fields["z_fixed"] = octogonBubble.NativeZFixed;
                    if (octogonBubble.NativeSubId == 1)
                    {
                        if (octogonBubble.NativeParentSlot >= 0)
                            slot.fields["related_obj1"] = 0xd080 + octogonBubble.NativeParentSlot * 256;
                        if (octogonBubble.State == 1)
                            slot.fields["counter1"] = octogonBubble.Counter1;
                    }
                    else
                    {
                        slot.fields["visible"] = octogonBubble.Visible;
                        slot.fields["visible_flags"] = octogonBubble.NativeVisibleFlags;
                        if (octogonBubble.State == 1 && octogonBubble.Visible)
                            slot.fields["oam_flags"] = octogonBubble.NativeRenderOamFlags;
                        if (octogonBubble.State == 1)
                        {
                            slot.fields["counter1"] = octogonBubble.Counter1;
                            slot.fields["counter2"] = octogonBubble.Counter2;
                            slot.fields["angle"] = octogonBubble.Angle;
                            slot.fields["speed"] = octogonBubble.NativeBubbleSpeed;
                            slot.fields["var30"] = unchecked((byte)octogonBubble.TurnStep);
                            slot.fields["var31"] = octogonBubble.Turns;
                        }
                    }
                }
                else if (actor is SideScrollBubbleRoomEntity bubble)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(bubble) ? 2 : 1;
                    slot.fields["id"] = 0x91;
                    slot.fields["subid"] = 0;
                    slot.fields["state"] = bubble.Initialized ? 1 : 0;
                    SetPosition(slot, bubble.PrecisePosition);
                    slot.fields["visible"] = bubble.Visible;
                    slot.fields["visible_flags"] = bubble.NativeVisibleFlags;
                    if (bubble.Initialized)
                    {
                        if (bubble.Visible) slot.fields["oam_flags"] = bubble.NativeRenderOamFlags;
                        slot.fields["counter1"] = bubble.TurnCounter;
                        slot.fields["angle"] = bubble.Angle;
                        slot.fields["speed"] = bubble.NativeSpeed;
                        slot.fields["var30"] = bubble.NativeTurnStep;
                        slot.fields["var31"] = bubble.TurnsRemaining;
                    }
                }
                else if (actor is PatchRoomEntity patchBody && patchBody.Npc.Record.SubId is 0 or 1)
                {
                    if (patchBody.NativeEnabled is int enabled) slot.fields["enabled"] = enabled;
                    slot.fields["id"] = patchBody.Npc.Record.Id;
                    slot.fields["subid"] = patchBody.Npc.Record.SubId;
                    slot.fields["state"] = patchBody.NativePatchState;
                    slot.fields["visible"] = patchBody.Npc.Visible;
                    if (!patchBody.NativeInitializationPending && patchBody.Npc.NativeDrawFlags is int flags)
                        slot.fields["visible_flags"] = flags;
                    if (!patchBody.NativeInitializationPending && patchBody.Npc.Visible)
                    {
                        var npc = patchBody.Npc;
                        slot.fields["oam_flags"] = (InteractionGraphicsHeaders.For(npc.AssetRoot)
                            .GetInitialOamFlags(npc.Record.Id,npc.Record.SubId) & 0xf8) | npc.Record.Palette;
                    }
                }
                else if (actor is PatchBeetleManagerRoomEntity manager)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(manager) ? 2 : 1;
                    slot.fields["id"] = 0x94;
                    slot.fields["subid"] = 3;
                    slot.fields["state"] = manager.NativeState;
                    if (manager.NativeState != 0) slot.fields["counter1"] = manager.NativeCounter;
                    if (manager.SourceNpc is { } parent && entities.InteractionSlots.OccupiedSlots()
                        .FirstOrDefault(pair => ReferenceEquals(pair.Entity?.PresentationNode, parent)) is { Entity: not null } binding)
                        slot.fields["related_obj1"] = 0xd040 + binding.Index*256;
                }
                else if (actor is PatchRoomEntity brokenPatchItem && brokenPatchItem.Npc.Record.SubId is 4 or 5)
                {
                    // patch_subid02 allocates the real child and relatedObj1.
                    slot.fields["enabled"] = entities.IsOutgoingEntity(brokenPatchItem) ? 2 : 1;
                    slot.fields["id"] = brokenPatchItem.Npc.Record.Id;
                    slot.fields["subid"] = brokenPatchItem.Npc.Record.SubId;
                    if (brokenPatchItem.BrokenItemState is int brokenState)
                    {
                        slot.fields["state"] = brokenState;
                        if (brokenState != 0)
                        {
                            var npc = brokenPatchItem.Npc;
                            slot.fields["visible"] = npc.Visible;
                            if (npc.NativeDrawFlags is int brokenFlags) slot.fields["visible_flags"] = brokenFlags;
                            if (npc.Visible) slot.fields["oam_flags"] = (InteractionGraphicsHeaders.For(npc.AssetRoot)
                                .GetInitialOamFlags(npc.Record.Id,npc.Record.SubId) & 0xf8) | npc.Record.Palette;
                        }
                    }
                    if (brokenPatchItem.BrokenItemCart is { } cartOwner)
                    {
                        int cartIndex = entities.InteractionSlots.IndexOf(cartOwner);
                        if (cartIndex >= 0) slot.fields["related_obj1"] = 0xd040 + cartIndex * 0x100;
                    }
                }
                else if (actor is PatchRoomEntity fixedPatchItem && fixedPatchItem.Npc.Record.SubId is 6 or 7 &&
                    fixedPatchItem.FixedItemState is int fixedState)
                {
                    // patch_subid01's successful objectCreateInteraction
                    // allocates the repaired item with a live parent pointer.
                    slot.fields["enabled"] = entities.IsOutgoingEntity(fixedPatchItem) ? 2 : 1;
                    slot.fields["id"] = fixedPatchItem.Npc.Record.Id;
                    slot.fields["subid"] = fixedPatchItem.Npc.Record.SubId;
                    slot.fields["state"] = fixedState;
                    if (fixedState != 0)
                    {
                        var npc = fixedPatchItem.Npc;
                        slot.fields["visible"] = npc.Visible;
                        if (npc.NativeDrawFlags is int flags) slot.fields["visible_flags"] = flags;
                        if (npc.Visible) slot.fields["oam_flags"] = npc.NativeExplicitOamFlags ??
                            ((InteractionGraphicsHeaders.For(npc.AssetRoot).GetInitialOamFlags(npc.Record.Id,npc.Record.SubId) & 0xf8) | npc.Record.Palette);
                    }
                    if (fixedPatchItem.FixedItemCounter is int fixedCounter)
                        slot.fields["counter1"] = fixedCounter;
                    if (fixedPatchItem.FixedItemParent is { } fixedParent && entities.InteractionSlots.OccupiedSlots()
                        .FirstOrDefault(pair => ReferenceEquals(pair.Entity?.PresentationNode, fixedParent)) is { Entity: not null } parentBinding)
                        slot.fields["related_obj1"] = 0xd040 + parentBinding.Index * 256;
                }
                else if (actor is PatchRoomEntity patchCart && patchCart.Npc.Record.SubId == 2)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(patchCart) ? 2 : 1;
                    slot.fields["id"] = patchCart.Npc.Record.Id;
                    slot.fields["subid"] = 2;
                    slot.fields["state"] = patchCart.CartState;
                    SetPosition(slot, patchCart.CartPosition);
                    slot.fields["visible"] = patchCart.Npc.Visible;
                    if (patchCart.CartState != 0)
                    {
                        slot.fields["angle"] = patchCart.CartAngle;
                        slot.fields["speed"] = patchCart.CartSpeed;
                        slot.fields["collision_radius_y"] = (int)patchCart.Npc.LiveCollisionRadii.Y;
                        slot.fields["collision_radius_x"] = (int)patchCart.Npc.LiveCollisionRadii.X;
                        slot.fields["anim_counter"] = patchCart.Npc.CurrentAnimationCounter;
                        slot.fields["anim_parameter"] = patchCart.Npc.CurrentAnimationParameter;
                        if (patchCart.Npc.NativeDrawFlags is int flags)
                            slot.fields["visible_flags"] = flags;
                        if (patchCart.Npc.Visible)
                            slot.fields["oam_flags"] = (InteractionGraphicsHeaders.For(patchCart.Npc.AssetRoot)
                                .GetInitialOamFlags(patchCart.Npc.Record.Id,2) & 0xf8) | patchCart.Npc.Record.Palette;
                    }
                }
                else if (actor is MakuLinkStatueRoomEntity { Initialized: false, Finished: false } pendingStatue &&
                    pendingStatue.Node is NpcCharacter statueNpc && statueNpc.Record.SubId == 0x15)
                {
                    // $6b:$15's finished-game predicate is its state-zero
                    // handler, not a room parser condition.
                    slot.fields["enabled"] = entities.IsOutgoingEntity(pendingStatue) ? 2 : 1;
                    slot.fields["id"] = statueNpc.Record.Id;
                    slot.fields["subid"] = statueNpc.Record.SubId;
                    slot.fields["state"] = 0;
                }
                else if (actor is MakuPortalDecorationRoomEntity { Finished: false } portalSpawner)
                {
                    // $dc:$14 is the ordinary placed one-visit producer.
                    slot.fields["enabled"] = entities.IsOutgoingEntity(portalSpawner) ? 2 : 1;
                    slot.fields["id"] = AgesInteractionId.Miscellaneous2;
                    slot.fields["subid"] = 0x14;
                    slot.fields["state"] = 0;
                }
                else if (actor is TriforceStonePlacedRoomEntity stone)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(stone) ? 2 : 1;
                    slot.fields["id"] = stone.Id;
                    slot.fields["subid"] = stone.SubId;
                    slot.fields["state"] = stone.State;
                    SetPosition(slot, stone.PrecisePosition);
                    slot.fields["visible"] = stone.Npc.Visible;
                    if (stone.State == 1)
                    {
                        slot.fields["substate"] = stone.Substate;
                        if (stone.Npc.NativeDrawFlags is int flags)
                            slot.fields["visible_flags"] = flags;
                        if (stone.Npc.Visible) slot.fields["oam_flags"] =
                            (InteractionGraphicsHeaders.For(stone.Npc.AssetRoot).GetInitialOamFlags(stone.Id,stone.SubId) & 0xf8) | stone.Npc.Record.Palette;
                        if (stone.Substate < 2)
                        {
                            slot.fields["collision_radius_y"] = (int)stone.Npc.LiveCollisionRadii.Y;
                            slot.fields["collision_radius_x"] = (int)stone.Npc.LiveCollisionRadii.X;
                        }
                        if (stone.NativeCounter1 is int counter) slot.fields["counter1"] = counter;
                        if (stone.Substate == 1)
                        {
                            slot.fields["angle"] = stone.Angle;
                            slot.fields["speed"] = stone.Speed;
                        }
                    }
                }
                else if (actor is NativeSplashRoomEntity && actor.PresentationNode is SplashEffect splash)
                {
                    slot.fields["id"] = splash.NativeId;
                    slot.fields["subid"] = 0;
                    slot.fields["enabled"] = (entities.IsOutgoingEntity(actor) ? 2 : 1) | (splash.Initialized ? 0x80 : 0);
                    slot.fields["state"] = splash.Initialized ? 1 : 0;
                    slot.fields["visible"] = splash.Visible;
                    slot.fields["visible_flags"] = splash.NativeVisibleFlags;
                    if (splash.Initialized && splash.Visible) slot.fields["oam_flags"] = splash.NativeRenderOamFlags;
                    SetPosition(slot, splash.Position);
                    if (splash.Initialized)
                    {
                        slot.fields["anim_counter"] = splash.AnimationCounter;
                        slot.fields["anim_parameter"] = splash.CurrentParameter;
                    }
                }
                else if (actor is SwordBeamClinkRoomEntity clink)
                {
                    slot.fields["id"] = 7;
                    slot.fields["enabled"] = clink.NativeEnabled(entities.IsOutgoingEntity(clink));
                    slot.fields["state"] = clink.NativeState;
                    var clinkVisual = (ClinkEffect)clink.Node;
                    slot.fields["subid"] = clinkVisual.NativeSubId;
                    slot.fields["visible"] = clinkVisual.Visible;
                    slot.fields["visible_flags"] = clinkVisual.NativeVisibleFlags;
                    if (clink.NativeState != 0 && clinkVisual.Visible)
                        slot.fields["oam_flags"] = clinkVisual.NativeRenderOamFlags;
                }
                else if (actor is StationaryDebrisRoomEntity && actor.PresentationNode is StationaryDebrisEffect debris)
                {
                    slot.fields["id"] = debris.InteractionId;
                    slot.fields["subid"] = debris.NativeSubId;
                    slot.fields["enabled"] = (entities.IsOutgoingEntity(actor) ? 2 : 1) |
                        (debris.Initialized && debris.AlwaysUpdates ? 0x80 : 0);
                    slot.fields["state"] = debris.Initialized ? 1 : 0;
                    slot.fields["anim_counter"] = debris.NativeAnimationCounter;
                    slot.fields["anim_parameter"] = debris.Initialized ? debris.CurrentParameter : 0;
                    slot.fields["visible"] = debris.Visible;
                    slot.fields["visible_flags"] = debris.NativeVisibleFlags;
                    if (debris.Initialized && debris.Visible && debris.NativeRenderOamFlags is int debrisFlags)
                        slot.fields["oam_flags"] = debrisFlags;
                    // Grass producers already have reviewed exact coordinates.
                    // Other callers may publish native high-byte-only copies.
                    if (debris is GrassDebrisEffect) SetPosition(slot, debris.Position);
                }
                else if (actor is FamilyNpcRoomEntity { Npc.Record.Id: InteractionId.Bipin, Npc.Record.SubId: 0x0a } pastBipin &&
                    pastBipin.Npc.NativeState is null)
                {
                    // The original placed past-era Bipin has no always-update
                    // bit; the dynamic family actors retain their own bound state.
                    slot.fields["enabled"] = entities.IsOutgoingEntity(pastBipin) ? 2 : 1;
                    slot.fields["id"] = pastBipin.Npc.Record.Id;
                    slot.fields["subid"] = pastBipin.Npc.Record.SubId;
                    if (pastBipin.NativePresentationInitialized && pastBipin.Npc.NativeDrawFlags is int flags)
                    {
                        slot.fields["visible"] = pastBipin.Npc.Visible;
                        slot.fields["visible_flags"] = flags;
                        if (pastBipin.Npc.Visible)
                            slot.fields["oam_flags"] = (InteractionGraphicsHeaders.For(pastBipin.Npc.AssetRoot)
                                .GetInitialOamFlags(InteractionId.Bipin,0x0a) & 0xf8) | pastBipin.Npc.Record.Palette;
                    }
                }
                else if (actor is NpcTalkRoomEntity { Npc: ComedianCharacter } comedian)
                {
                    // interactionCode65 is an ordinary source-placed
                    // interaction; the actual comedian script never sets bit7.
                    slot.fields["enabled"] = entities.IsOutgoingEntity(comedian) ? 2 : 1;
                    slot.fields["id"] = comedian.Npc.Record.Id;
                    slot.fields["subid"] = comedian.Npc.Record.SubId;
                    if (comedian.Npc is ComedianCharacter { NativePresentationInitialized:false })
                    {
                        slot.fields["visible"] = false;
                        slot.fields["visible_flags"] = 0;
                    }
                    else if (comedian.Npc is ComedianCharacter performer &&
                        performer.NativeDrawFlags is int flags)
                    {
                        slot.fields["visible"] = performer.Visible;
                        slot.fields["visible_flags"] = flags;
                        if (performer.Visible)
                            slot.fields["oam_flags"] = (InteractionGraphicsHeaders.For(performer.AssetRoot)
                                .GetInitialOamFlags(AgesInteractionId.Comedian,performer.Record.SubId) & 0xf8) | performer.Record.Palette;
                    }
                }
                else if (actor is ITasNpcSlotState npcState && actor.PresentationNode is NpcCharacter cutsceneNpc &&
                    npcState.CaptureNativeNpcSlot() is TasNpcSlotSnapshot snapshot)
                {
                    slot.fields["id"] = cutsceneNpc.Record.Id;
                    slot.fields["subid"] = snapshot.NativeSubid ?? cutsceneNpc.Record.SubId;
                    if (snapshot.Enabled is int enabled) slot.fields["enabled"] = enabled;
                    if (actor is PirateShipRoomEntity)
                    {
                        // checkLoadPirateShip writes enabled=$01 to reserved
                        // D140; the placed departure variants use the ordinary
                        // parser and no pirateShip handler sets bit7.
                        slot.fields["enabled"] = entities.IsOutgoingEntity(actor) ? 2 : 1;
                    }
                    if (actor is PirateShipRoomEntity { State: not 0 } && cutsceneNpc.Visible)
                        slot.fields["oam_flags"] = (InteractionGraphicsHeaders.For(cutsceneNpc.AssetRoot)
                            .GetInitialOamFlags(cutsceneNpc.Record.Id,cutsceneNpc.Record.SubId) & 0xf8) | cutsceneNpc.Record.Palette;
                    if (actor is LinkedSwordRoomEntity)
                    {
                        // ralph_createLinkedSwordAnimation uses the ordinary
                        // interaction allocator. The sword handler retains
                        // the room admission bits until parent retirement.
                        slot.fields["enabled"] = entities.IsOutgoingEntity(actor) ? 2 : 1;
                    }
                    if (actor is ForestNpcRoomEntity forestNpc)
                    {
                        // The native placed forest NPC never sets always-update.
                        slot.fields["enabled"] = entities.IsOutgoingEntity(forestNpc) ? 2 : 1;
                        if (snapshot.HasAnimation)
                        {
                            slot.fields["oam_flags"] = cutsceneNpc.Record.Palette;
                            // The shared generic script consumes this actual imported text.
                            // The secret NPC has a different script and no textID initializer.
                            if (cutsceneNpc.Record.SubId != 0x0b)
                            {
                                slot.fields["var32"] = cutsceneNpc.TextId & 0xff;
                                slot.fields["var33"] = cutsceneNpc.TextId >> 8;
                            }
                        }
                    }
                    if (snapshot.Counter2 is int counter2) slot.fields["counter2"] = counter2;
                    if (snapshot.Angle is int angle) slot.fields["angle"] = angle;
                    if (snapshot.Speed is int speed) slot.fields["speed"] = speed;
                    if (snapshot.Direction is int direction) slot.fields["direction"] = direction;
                    if (snapshot.Var37 is int var37) slot.fields["var37"] = var37;
                    if (snapshot.Var38 is int var38) slot.fields["var38"] = var38;
                    if (snapshot.Var39 is int var39) slot.fields["var39"] = var39;
                    slot.fields["var03"] = cutsceneNpc.Record.Var03;
                    if (snapshot.State is int state) slot.fields["state"] = state;
                    if (snapshot.Substate is int substate) slot.fields["substate"] = substate;
                    if (snapshot.Counter1 is int counter) slot.fields["counter1"] = counter;
                    if (snapshot.ScriptCommandIndex is int command) slot.fields["script_command_index"] = command;
                    // The owner retains actual logical position and animation
                    // rather than fabricating a full native WRAM mirror.
                    if (snapshot.Position is OracleObjectPosition logicalPosition)
                    {
                        slot.fields["x_fixed"] = logicalPosition.XFixed;
                        slot.fields["y_fixed"] = logicalPosition.YFixed;
                    }
                    if (snapshot.ZFixed is int z)
                        slot.fields["z_fixed"] = z;
                    slot.fields["visible"] = cutsceneNpc.Visible;
                    if (snapshot.HasAnimation)
                    {
                        // Zelda's Ages handler retains its initialized graphics
                        // palette while executing the source script.
                        if (OracleAssetPack.GameFor(cutsceneNpc.AssetRoot) == OracleGame.Ages &&
                            cutsceneNpc.Visible &&
                            (cutsceneNpc.Record is { Id:0x4c, SubId:0 } ||
                             actor is DeferredCutsceneNpcRoomEntity &&
                                cutsceneNpc.Record is { Id:0x32, SubId:0 } or { Id:0x3d, SubId:1 } ||
                             actor is CutsceneNpcRoomEntity && cutsceneNpc.Record is { Id:0xbb, SubId:0 } ||
                             actor is LinkedSwordRoomEntity && cutsceneNpc.Record is { Id:0x5e, SubId:0 }))
                            slot.fields["oam_flags"] = cutsceneNpc.NativeExplicitOamFlags ??
                                ((InteractionGraphicsHeaders.For(cutsceneNpc.AssetRoot)
                                    .GetInitialOamFlags(cutsceneNpc.Record.Id,cutsceneNpc.Record.SubId) & 0xf8) | cutsceneNpc.Record.Palette);
                        slot.fields["anim_counter"] = cutsceneNpc.CurrentAnimationCounter;
                        slot.fields["anim_parameter"] = cutsceneNpc.CurrentAnimationParameter;
                        if (cutsceneNpc.NativeDrawFlags is int flags)
                            slot.fields["visible_flags"] = flags;
                    }
                }
                else if (actor is DimitriDepartureRoomEntity && Byte(slot,0) != 0)
                {
                    // The actual native interaction owner writes these live
                    // physical identity and dispatch registers. It never has
                    // a visible NPC body, so do not infer presentation bytes.
                    slot.fields["enabled"] = Byte(slot,0);
                    slot.fields["id"] = Byte(slot,1);
                    slot.fields["subid"] = Byte(slot,2);
                    slot.fields["state"] = Byte(slot,4);
                }
                else if (actor is ConditionalEventOwnedNpcRoomEntity nayruConditional &&
                    nayruConditional.Npc.Record is { Id: AgesInteractionId.Nayru, SubId: 1 } && Byte(slot,0) == 0)
                {
                    // nayruState0/@init01 admits or deletes this real placed
                    // event NPC. The source hides the sprite, not its slot.
                    slot.fields["enabled"] = entities.IsOutgoingEntity(nayruConditional) ? 2 : 1;
                    slot.fields["id"] = nayruConditional.Npc.Record.Id;
                    slot.fields["subid"] = nayruConditional.Npc.Record.SubId;
                    slot.fields["state"] = nayruConditional.NativeInitializationPending ? 0 : 1;
                }
                else if (actor is SymmetryCompanionBarrierRoomEntity symmetryBarrier && Byte(slot, 0) == 0)
                {
                    // Ordinary source placement; companionScript_subid0d
                    // never changes state or the ordinary enable bits.
                    // The live physical owner can survive an unavailable
                    // raw mirror during room-transition capture.
                    slot.fields["enabled"] = entities.IsOutgoingEntity(symmetryBarrier) ? 2 : 1;
                    slot.fields["id"] = symmetryBarrier.NativePlacement.Id;
                    slot.fields["subid"] = symmetryBarrier.NativePlacement.SubId;
                    slot.fields["state"] = 0;
                }
                else if (actor is (NativeNpcRoomEntity or EventOwnedNpcRoomEntity or LeverSlidingBlockRoomEntity or CarpenterExitRoomEntity or SymmetryCompanionBarrierRoomEntity or CarpenterRoomEntity { NativeInitializationPending: true }) && Byte(slot, 0) != 0)
                {
                    MirrorFields(slot);
                    // Source makuTree_func_70a2 reads the actual text selector;
                    // the era index selects the map-text byte. $3e is unused.
                    if (actor is RemoteMakuPlacedInteraction remoteMaku && Byte(slot, 4) == 1)
                    {
                        slot.fields["var3d"] = Byte(slot, 0x3d);
                        slot.fields["var3f"] = Byte(slot, 0x3f);
                        if (remoteMaku.NativeWaitCursor is int cursor)
                            slot.fields["related_obj2"] = cursor;
                    }
                    if (actor.PresentationNode is NpcCharacter { NativeState: not null, NativeScriptCollisionRadiiPublished: true })
                    {
                        // Actual script collision initialization/write, not the
                        // presentation's provisional allocation geometry.
                        slot.fields["collision_radius_y"] = Byte(slot, 0x26);
                        slot.fields["collision_radius_x"] = Byte(slot, 0x27);
                    }
                    if (actor.PresentationNode is NpcCharacter { NativeState: not null, NativeScriptButtonPublished: true })
                        slot.fields["var31"] = Byte(slot, 0x31); // actual script A-button register
                    if (actor.PresentationNode is NpcCharacter { NativeState: not null, NativeScriptTextIdPublished: true })
                    {
                        slot.fields["var32"] = Byte(slot, 0x32);
                        slot.fields["var33"] = Byte(slot, 0x33);
                    }
                    if (actor.PresentationNode is NpcCharacter { NativeState: not null, NativeFacingCooldownPublished: true })
                        slot.fields["invincibility_counter"] = Byte(slot, 0x2b);
                    // Native slot allocation starts with zero animation/visibility.
                    // After the first handler visit, the actor owns these live
                    // fields; its WRAM mirror is not an animation clock. A live
                    // interaction can reset state to zero without releasing its
                    // slot or graphics (the native subtype handoff does this).
                    if (actor.PresentationNode is NpcCharacter { NativeState: not null, IsLogicOnly: false } npc &&
                        (Byte(slot, 4) != 0 ||
                         (actor is NativeNpcRoomEntity { NativeInitializationPending: false } && npc.NativeDrawFlags is not null) ||
                         (npc.NativeDrawFlags is int liveFlags && (liveFlags & 0x80) != 0)))
                    {
                        slot.fields["visible"] = npc.Visible;
                        slot.fields["anim_counter"] = npc.CurrentAnimationCounter;
                        slot.fields["anim_parameter"] = npc.CurrentAnimationParameter;
                        if (npc.NativeDrawFlags is int flags) slot.fields["visible_flags"] = flags;
                        else slot.fields.Remove("visible_flags");
                        if (actor is AttachedInteractionSparkleRoomEntity && npc.Visible)
                            slot.fields["oam_flags"] = (InteractionGraphicsHeaders.For(npc.AssetRoot)
                                .GetInitialOamFlags(npc.Record.Id,npc.Record.SubId) & 0xf8) | npc.Record.Palette;
                    }
                }
                if (actor is VasuShopNpcRoomEntity vasu && vasu.NativeEnabled is int vasuEnabled)
                {
                    // The actual scroll owner supplies the low allocation
                    // phase; bit7 is published by the handler and read by dispatch.
                    slot.fields["enabled"] = (vasuEnabled & 0x80) | (entities.IsOutgoingEntity(vasu) ? 2 : 1);
                    slot.fields["id"] = vasu.Npc.Record.Id;
                    slot.fields["subid"] = vasu.Npc.Record.SubId;
                    if (!vasu.NativeInitializationPending)
                    {
                        slot.fields["visible"] = vasu.Npc.Visible;
                        if (vasu.Npc.NativeDrawFlags is int vasuFlags) slot.fields["visible_flags"] = vasuFlags;
                        if (vasu.Npc.Visible)
                            slot.fields["oam_flags"] = vasu.Npc.NativeExplicitOamFlags ??
                                ((InteractionGraphicsHeaders.For(vasu.Npc.AssetRoot)
                                    .GetInitialOamFlags(vasu.Npc.Record.Id, vasu.Npc.Record.SubId) & 0xf8) | vasu.Npc.Record.Palette);
                    }
                }
                if (actor is Room149NpcRoomEntity family && family.Node is NpcCharacter familyNpc)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(family) ? 2 : 1;
                    slot.fields["id"] = familyNpc.Record.Id;
                    slot.fields["subid"] = familyNpc.Record.SubId;
                    slot.fields["state"] = family.NativeInitializationPending ? 0 : 1;
                }
                if (actor is WaitingNayruAnimalRoomEntity waitingAnimal)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(waitingAnimal) ? 2 : 1;
                    slot.fields["id"] = waitingAnimal.Npc.Record.Id;
                    slot.fields["subid"] = waitingAnimal.Npc.Record.SubId;
                    slot.fields["state"] = waitingAnimal.NativeState;
                    if (waitingAnimal.Npc.Record.Id != 0x4b)
                        slot.fields["var03"] = waitingAnimal.Npc.Record.Var03;
                    SetPosition(slot, waitingAnimal.Npc.Position);
                }
                if (actor is BusinessScrubRoomEntity scrub)
                {
                    slot.fields["enabled"] = Byte(slot, 0);
                    slot.fields["id"] = Byte(slot, 1);
                    slot.fields["subid"] = Byte(slot, 2);
                    slot.fields["state"] = scrub.NativeState;
                }
                if (actor is BusinessScrubBushRoomEntity bush)
                {
                    slot.fields["enabled"] = Byte(slot, 0);
                    slot.fields["id"] = Byte(slot, 1);
                    slot.fields["subid"] = Byte(slot, 2);
                    slot.fields["state"] = bush.NativeState;
                    slot.fields["var18"] = Byte(slot, 0x18);
                    if (bush.NativeVisibleFlags is int bushFlags)
                    {
                        slot.fields["visible"] = (bushFlags & 0x80) != 0;
                        slot.fields["visible_flags"] = bushFlags;
                        if ((bushFlags & 0x80) != 0)
                            slot.fields["oam_flags"] = bush.NativeRenderOamFlags;
                    }
                }
                // These source handlers initialize graphics before replacing
                // the physical script subtype; the admitted record is the
                // renderer's actual bank and palette owner.
                if (actor is CarpenterRoomEntity { NativeInitializationPending:false } carpenter &&
                    carpenter.Npc.Visible && carpenter.Npc.NativeDrawFlags is int carpenterFlags &&
                    (carpenterFlags & 0x80) != 0)
                {
                    var npc = carpenter.Npc;
                    int originalSub = npc.BaseRecord.SubId & 0x0f;
                    int flags = originalSub is 0 or 1 ? 0 :
                        InteractionGraphicsHeaders.For(npc.AssetRoot).GetInitialOamFlags(0x9a,npc.BaseRecord.SubId) & 0xf8;
                    slot.fields.TryAdd("oam_flags",flags | npc.Record.Palette);
                }
                if (actor is (NativeEventScriptNpcRoomEntity or MakuTreeRoomEntity) && actor is NativeNpcRoomEntity makuTree &&
                    makuTree.Npc is { Visible:true } treeNpc &&
                    treeNpc.Record.Id == 0x87 && treeNpc.NativeDrawFlags is int treeFlags && (treeFlags & 0x80) != 0 &&
                    !makuTree.NativeInitializationPending)
                {
                    slot.fields.TryAdd("oam_flags", (InteractionGraphicsHeaders.For(treeNpc.AssetRoot)
                        .GetInitialOamFlags(0x87,treeNpc.Record.SubId) & 0xf8) | treeNpc.Record.Palette);
                }
                // These actual event handlers load source graphics once;
                // Maku sprout changes its physical subtype before graphics.
                if (actor is NativeEventScriptNpcRoomEntity { NativeInitializationPending:false } eventNpc &&
                    eventNpc.Npc is { IsLogicOnly:false, Visible:true } eventVisual &&
                    eventVisual.NativeDrawFlags is int eventFlags && (eventFlags & 0x80) != 0 &&
                    slot.fields.TryGetValue("id",out var eventId) && eventId is int sourceEventId &&
                    slot.fields.TryGetValue("subid",out var eventSub) && eventSub is int sourceEventSub &&
                    sourceEventId == eventVisual.Record.Id &&
                    (sourceEventId == 0x88 && sourceEventSub == 1 ||
                     sourceEventSub == eventVisual.Record.SubId &&
                     (sourceEventId == 0x64 && sourceEventSub is >= 0 and <= 2 ||
                      sourceEventId == 0x69 && sourceEventSub is 0 or 1 ||
                      sourceEventId == 0x3f && sourceEventSub == 2 ||
                      sourceEventId == 0x4d && sourceEventSub == 8)))
                {
                    int sourceFlags = eventNpc.WrittenNativeOamFlags ?? eventVisual.NativeExplicitOamFlags ??
                        InteractionGraphicsHeaders.For(eventVisual.AssetRoot).GetInitialOamFlags(sourceEventId,sourceEventSub);
                    slot.fields.TryAdd("oam_flags",(sourceFlags & 0xf8) | eventVisual.Record.Palette);
                }
                if (actor is LeverSlidingBlockRoomEntity { Visible:true } slidingBlock &&
                    slidingBlock.NativeDrawFlags is int slidingBlockFlags && (slidingBlockFlags & 0x80) != 0)
                    slot.fields.TryAdd("oam_flags", (InteractionGraphicsHeaders.For(slidingBlock.AssetRoot)
                        .GetInitialOamFlags(0x6b,0x0d) & 0xf8) | slidingBlock.Record.Palette);
                if (actor is GoronBombStatueRoomEntity statue)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(statue) ? 2 : 1;
                    slot.fields["id"] = statue.Npc.Record.Id;
                    slot.fields["subid"] = statue.Npc.Record.SubId;
                    slot.fields["state"] = statue.NativeState;
                    if (statue.NativeState != 0 && statue.Npc.NativeDrawFlags is int statueFlags)
                    {
                        slot.fields["visible"] = statue.Npc.Visible;
                        slot.fields["visible_flags"] = statueFlags;
                        if (statue.Npc.Visible) slot.fields["oam_flags"] =
                            (InteractionGraphicsHeaders.For(statue.Npc.AssetRoot).GetInitialOamFlags(statue.Npc.Record.Id,statue.Npc.Record.SubId) & 0xf8) | statue.Npc.Record.Palette;
                    }
                }
                if (actor is NpcRoomEntity villager && villager.Npc.Record is
                    ({ Id: AgesInteractionId.PastGirl, SubId: 0 } or
                     { Id: AgesInteractionId.Boy, SubId: 2 } or
                     { Id: AgesInteractionId.MaleVillager, SubId: 3 or 4 or 5 or 6 or 7 } or
                     { Id: AgesInteractionId.FemaleVillager, SubId: >= 1 and <= 5 } or
                     { Id: AgesInteractionId.MiscMan2, SubId: 2 or 3 or 4 } or
                     { Id: AgesInteractionId.MiscMan, SubId: 0 or 1 } or
                     { Id: AgesInteractionId.Soldier, SubId: 1 or 0x0d } or
                     { Id: AgesInteractionId.HardhatWorker, SubId: 1 } or
                     { Id: AgesInteractionId.PastOldLady, SubId: 0 or 1 } or
                     { Id: 0x39, SubId: 2 or 3 }) &&
                    OracleAssetPack.GameFor(villager.Npc.AssetRoot) == OracleGame.Ages)
                {
                    // These source progression handlers either delete their
                    // physical slot on admission or retain its ordinary enabled
                    // byte and state1 while running the selected script.
                    slot.fields["enabled"] = entities.IsOutgoingEntity(villager) ? 2 : 1;
                    slot.fields["id"] = villager.Npc.Record.Id;
                    slot.fields["subid"] = villager.Npc.Record.SubId;
                    slot.fields["state"] = villager.NativeGenericHandlerState;
                    if (villager.Npc.Record.Id == AgesInteractionId.Soldier)
                        slot.fields["var03"] = villager.Npc.Record.Var03;
                }
                // Ordinary placed NPC handlers below perform their
                // source story/script checks after the physical allocation.
                // Publish only the actual unentered state-zero page here;
                // later script-specific admission flags remain owner-scoped.
                if (actor is NpcRoomEntity { NativeGenericHandlerState: 0 } pendingOrdinary &&
                    OracleAssetPack.GameFor(pendingOrdinary.Npc.AssetRoot) == OracleGame.Ages &&
                    pendingOrdinary.Npc.Record is
                    ({ Id: AgesInteractionId.Subrosian, SubId: 0 or 2 } or
                     { Id: AgesInteractionId.ImpaNpc, SubId: 2 } or
                     { Id: AgesInteractionId.Nayru, SubId: 0x0c or 0x0d } or
                     { Id: AgesInteractionId.Ambi, SubId: 0x0a } or
                     { Id: AgesInteractionId.Ralph, SubId: 0x12 } or
                     { Id: AgesInteractionId.PastGuy, SubId: 1 or 2 } or
                     { Id: AgesInteractionId.MiscMan, SubId: 3 or 4 } or
                     { Id: AgesInteractionId.Rosa, SubId: 1 }))
                {
                    slot.fields.TryAdd("enabled",entities.IsOutgoingEntity(pendingOrdinary) ? 2 : 1);
                    slot.fields.TryAdd("id",pendingOrdinary.Npc.Record.Id);
                    slot.fields.TryAdd("subid",pendingOrdinary.Npc.Record.SubId);
                    slot.fields.TryAdd("state",0);
                }
                if (actor is MonkeyRoomEntity savedMonkey)
                {
                    // INTERAC$39:$05 uses the placed or getFreeInteractionSlot
                    // page, with ordinary enable bits throughout its source
                    // admission, child initialization and active script.
                    slot.fields["enabled"] = entities.IsOutgoingEntity(savedMonkey) ? 2 : 1;
                    slot.fields["id"] = 0x39;
                    slot.fields["subid"] = 5;
                    slot.fields["var03"] = savedMonkey.Index;
                    slot.fields["state"] = savedMonkey.NativeState;
                }
                if (actor is AgesScriptNpcRoomEntity { NativePendingPostgamePlacement: true } postgame)
                {
                    // The five placed postgame actors reserve actual pages
                    // before their original state-zero predicates run.
                    slot.fields["enabled"] = entities.IsOutgoingEntity(postgame) ? 2 : 1;
                    slot.fields["id"] = postgame.Npc.Record.Id;
                    slot.fields["subid"] = postgame.Npc.Record.SubId;
                    slot.fields["var03"] = postgame.Npc.Record.Var03;
                    slot.fields["state"] = 0;
                    SetPosition(slot,postgame.Npc.Position);
                }
                if (actor is MamamuRoamingDogRoomEntity { State: 0, Finished: false } pendingDog &&
                    pendingDog.Node is NpcCharacter dogNpc)
                {
                    // dog_subid01 checks the quest and current room selector
                    // only after ordinary allocation.
                    slot.fields.TryAdd("enabled",entities.IsOutgoingEntity(pendingDog) ? 2 : 1);
                    slot.fields.TryAdd("id",dogNpc.Record.Id);
                    slot.fields.TryAdd("subid",dogNpc.Record.SubId);
                    slot.fields.TryAdd("state",0);
                }
                if (actor is StoneRabbitRoomEntity { ReservesInitializationSlot: true } pendingRabbit)
                {
                    // rabbitMain.s initializes graphics before the actual
                    // stone predicate. The original page remains allocated
                    // until that state-zero visit decides to delete.
                    slot.fields.TryAdd("enabled",entities.IsOutgoingEntity(pendingRabbit) ? 2 : 1);
                    slot.fields.TryAdd("id",pendingRabbit.Npc.Record.Id);
                    slot.fields.TryAdd("subid",pendingRabbit.Npc.Record.SubId);
                    slot.fields.TryAdd("state",0);
                }
                if (actor is ConditionalEventOwnedNpcRoomEntity { NativeInitializationPending: true } pendingActor)
                {
                    // This adapter is created exclusively from a placed native
                    // interaction. All its source predicates run after the
                    // ordinary allocation, before any handler sets bit7.
                    slot.fields.TryAdd("enabled",entities.IsOutgoingEntity(pendingActor) ? 2 : 1);
                    slot.fields.TryAdd("id",pendingActor.Npc.Record.Id);
                    slot.fields.TryAdd("subid",pendingActor.Npc.Record.SubId);
                    slot.fields.TryAdd("state",0);
                }
                if (actor is NayruHouseNpcRoomEntity house)
                {
                    // impaNpc.s subid00, nayru.s subid0b and zelda.s
                    // subid07 reject state0 or keep the actual placed slot.
                    slot.fields["enabled"] = entities.IsOutgoingEntity(house) ? 2 : 1;
                    slot.fields["id"] = house.Npc.Record.Id;
                    slot.fields["subid"] = house.Npc.Record.SubId;
                    slot.fields["state"] = house.NativeGenericHandlerState;
                    if (house.NativeGenericHandlerState == 1 && house.Npc.Record.Id == AgesInteractionId.ImpaNpc)
                        slot.fields["var03"] = house.Npc.Record.Var03;
                }
                if (actor is OldManRupeesRoomEntity rupeeMan)
                {
                    // oldManWithRupees.s has ordinary source placement
                    // and never sets the always-update bit.
                    slot.fields["enabled"] = entities.IsOutgoingEntity(rupeeMan) ? 2 : 1;
                    slot.fields["id"] = rupeeMan.Npc.Record.Id;
                    slot.fields["subid"] = rupeeMan.Npc.Record.SubId;
                    slot.fields["state"] = rupeeMan.NativeInitializationPending ? 0 : 1;
                    slot.fields["visible"] = rupeeMan.Npc.Visible;
                    if (rupeeMan.Npc.NativeDrawFlags is int flags)
                        slot.fields["visible_flags"] = flags;
                    if (!rupeeMan.NativeInitializationPending && rupeeMan.Npc.Visible)
                        slot.fields["oam_flags"] = (InteractionGraphicsHeaders.For(rupeeMan.Npc.AssetRoot)
                            .GetInitialOamFlags(rupeeMan.Npc.Record.Id,rupeeMan.Npc.Record.SubId) & 0xf8) | rupeeMan.Npc.Record.Palette;
                }
                if (actor is NpcRoomEntity ordinary && ordinary.NativeGenericScriptCursor is int genericCursor)
                {
                    // The actual bound ordinary host reached the shared ROM
                    // interpreter. The synthetic $97 transfer has no cursor
                    // in genericNpcScript and is deliberately not exposed.
                    slot.fields["id"] = ordinary.Npc.Record.Id;
                    slot.fields["subid"] = ordinary.Npc.Record.SubId;
                    slot.fields["related_obj2"] = genericCursor;
                }
                if (actor is SwitchTriggerTranslatorRoomEntity switchTranslator)
                {
                    // Ages triggerTranslator.s never advances state0.
                    // Ordinary placement retains enabled1 until the common
                    // outgoing mark enables bit1 and the handler deletes.
                    slot.fields["enabled"] = entities.IsOutgoingEntity(switchTranslator) ? 2 : 1;
                    slot.fields["id"] = 0x24;
                    slot.fields["subid"] = switchTranslator.NativeSubId;
                    slot.fields["state"] = 0;
                }
                if (actor is CollapsingFloorRoomEntity collapsingFloor)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(collapsingFloor) ? 2 : 1;
                    slot.fields["id"] = 0xdc;
                    slot.fields["subid"] = 0x0b;
                    slot.fields["state"] = collapsingFloor.State;
                    SetPosition(slot, collapsingFloor.Node.Position);
                    if (collapsingFloor.State is 2 or 3) slot.fields["counter1"] = collapsingFloor.Counter;
                }
                if (actor is CompanionTutorialRoomEntity tutorial)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(tutorial) ? 2 : 1;
                    slot.fields["id"] = tutorial.Record.Id;
                    slot.fields["subid"] = tutorial.Record.SubId;
                    slot.fields["state"] = tutorial.State;
                    slot.fields["visible"] = false;
                    SetPosition(slot, tutorial.Position);
                }
                if (actor is TrampolineRoomEntity trampoline)
                {
                    slot.fields["id"] = 0x7c;
                    slot.fields["subid"] = 0;
                    slot.fields["state"] = trampoline.NativeState;
                    slot.fields["counter1"] = trampoline.NativeCounter1;
                    slot.fields["angle"] = trampoline.NativeAngle;
                    slot.fields["visible"] = trampoline.Visible;
                    SetPosition(slot, trampoline.Position);
                }
                if (actor is DungeonSpinnerRoomEntity spinner)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(spinner) ? 2 : 1;
                    slot.fields["id"] = InteractionId.Spinner;
                    slot.fields["subid"] = spinner.NativeSubid;
                    slot.fields["state"] = spinner.NativeState;
                    slot.fields["counter1"] = spinner.NativeCounter1;
                    slot.fields["visible"] = spinner.Visible;
                    slot.fields["visible_flags"] = spinner.NativeVisibleFlags;
                    if (spinner.NativeState != 0 && spinner.Visible) slot.fields["oam_flags"] = spinner.NativeRenderOamFlags;
                    slot.fields["anim_counter"] = spinner.NativeAnimationCounter;
                    slot.fields["anim_parameter"] = spinner.NativeAnimationParameter;
                    SetPosition(slot, spinner.NativePosition);
                    if (spinner.NativeState != 0) slot.fields["angle"] = spinner.NativeAngle;
                    if (spinner.NativeCollisionRadius is int radius)
                    {
                        slot.fields["collision_radius_y"] = radius;
                        slot.fields["collision_radius_x"] = radius;
                    }
                }
                if (actor is DungeonSpinnerArrowRoomEntity arrow)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(arrow) ? 2 : 1;
                    slot.fields["id"] = InteractionId.Spinner;
                    slot.fields["subid"] = 2;
                    slot.fields["state"] = arrow.NativeState;
                    slot.fields["angle"] = arrow.NativeAngle;
                    slot.fields["anim_counter"] = arrow.NativeAnimationCounter;
                    slot.fields["anim_parameter"] = arrow.NativeAnimationParameter;
                    slot.fields["visible"] = arrow.Visible;
                    slot.fields["visible_flags"] = arrow.NativeVisibleFlags;
                    if (arrow.NativeState != 0 && arrow.Visible) slot.fields["oam_flags"] = arrow.NativeRenderOamFlags;
                    SetPosition(slot, arrow.Position);
                }
                if (actor is DungeonRollerRoomEntity roller)
                {
                    slot.fields["id"] = InteractionId.Roller;
                    slot.fields["subid"] = roller.NativeSubId;
                    slot.fields["state"] = roller.State;
                    slot.fields["counter1"] = roller.PushWait;
                    slot.fields["counter2"] = roller.ReturnWait;
                    slot.fields["angle"] = roller.NativeAngle;
                    slot.fields["anim_counter"] = roller.NativeAnimationCounter;
                    slot.fields["anim_parameter"] = roller.NativeAnimationParameter;
                    slot.fields["visible"] = roller.Visible;
                    SetPosition(slot, roller.Position);
                }
                if (actor?.PresentationNode is DungeonInteractionVisualEntity { Visible:true } renderVisual &&
                    slot.fields.TryGetValue("id",out var visualId) && visualId is int actualVisualId &&
                    slot.fields.TryGetValue("subid",out var visualSubId) && visualSubId is int actualVisualSubId &&
                    slot.fields.TryGetValue("state",out var visualState) && visualState is int actualVisualState && actualVisualState != 0 &&
                    actualVisualId is (0x14 or 0x16 or 0x1b or 0x62 or 0x79 or 0xa1))
                {
                    int sourceFlags=InteractionGraphicsHeaders.For(renderVisual.AssetRoot)
                        .GetInitialOamFlags(actualVisualId,actualVisualSubId);
                    slot.fields.TryAdd("oam_flags",(sourceFlags & 0xf8) | renderVisual.RenderBasePalette);
                }
                // Source-admitted NPC graphics: use the real renderer and
                // preserve the imported source bank bit (or an actual handler
                // write to $5c). Never invent state or overwrite a specialized
                // sampler. These Ages handlers either retain their source
                // bank or write through the native palette owner.
                if (actor?.PresentationNode is NpcCharacter { IsLogicOnly:false, Visible:true } renderNpc &&
                    OracleAssetPack.GameFor(renderNpc.AssetRoot) == OracleGame.Ages &&
                    renderNpc.NativeDrawFlags is int npcRenderFlags && (npcRenderFlags & 0x80) != 0 &&
                    slot.fields.TryGetValue("id",out var sampledId) && sampledId is int actualId &&
                    slot.fields.TryGetValue("subid",out var sampledSubId) && sampledSubId is int actualSubId &&
                    actualId == renderNpc.Record.Id && actualSubId == renderNpc.Record.SubId &&
                    (actor is NpcRoomEntity { NativeGenericHandlerState:1 } ||
                     actor is TokayNpcRoomEntity { NativeGraphicsAdmitted:true } ||
                     slot.fields.TryGetValue("state",out var admittedState) && admittedState is int liveState && liveState != 0) &&
                    (actualId is (0x30 or 0x31 or 0x36 or 0x37 or 0x38 or 0x39 or 0x3a or 0x3b or 0x3c or 0x3e or
                        0x40 or 0x41 or 0x43 or 0x44 or 0x45 or 0x48 or 0x4b or 0x4f or 0x57 or 0x58 or 0x59 or 0x5b or 0x5d or 0x61 or 0x62 or
                        0x63 or 0x72 or 0x86 or 0x87 or 0x89 or 0x8b or 0x96 or 0x9d or 0xbf or 0xce) ||
                        actor is MiscellaneousTreasureRoomEntity && actualId == 0x6b && actualSubId is 0x0a or 0x0b or 0x0c))
                {
                    slot.fields.TryAdd("visible",renderNpc.Visible);
                    slot.fields.TryAdd("visible_flags",npcRenderFlags);
                    int sourceFlags = actor is NativeNpcRoomEntity { WrittenNativeOamFlags: int written }
                        ? written : renderNpc.NativeExplicitOamFlags ??
                            InteractionGraphicsHeaders.For(renderNpc.AssetRoot).GetInitialOamFlags(actualId,actualSubId);
                    slot.fields.TryAdd("oam_flags",(sourceFlags & 0xf8) | renderNpc.Record.Palette);
                }
                // Compare actual room-stream allocations before their first
                // source handler. Ordinary placed enabled=1 (or outgoing=2)
                // is owned by getFreeInteractionSlot/setObjectsEnabledTo2.
                // Never reuse a declaration for a later state or child.
                bool pendingPlaced = actor is StaticTreasureProducerRoomEntity { Finished:false } or
                    DungeonCrystalRestoreRoomEntity { Finished:false } or ZeldaRescueActor { State:0, Finished:false } or
                    RickyGloveSpawnerRoomEntity { NativeInitializationPending:true } or
                    OctogonEncounterInitializerRoomEntity { Finished:false } or PalaceApproachRoomEntity { NativeInitializationPending:true } ||
                    actor is NpcRoomEntity { NativeGenericHandlerState:0 };
                if (pendingPlaced && actor is not null && entities.PlacedInteractionIdentityOf(actor) is { } placed)
                {
                    slot.fields.TryAdd("enabled", entities.IsOutgoingEntity(actor) ? 2 : 1);
                    slot.fields.TryAdd("id",placed.Id);
                    slot.fields.TryAdd("subid",placed.SubId);
                    slot.fields.TryAdd("state",0);
                }
            }),
            ["enemy"] = Pages(0, 16, 0x80, (i, slot) =>
            {
                slot.occupied = entities.EnemySlots.IsReserved(i);
                var actor = entities.EnemySlots.At(i);
                slot.owner = actor?.GetType().Name;
                if (actor is null) return;
                if (entities.EnemySlots.NativeEnabledKnown(i))
                    slot.fields["enabled"] = Byte(slot, 0);
                if (actor is ITasEnemySlotIdentity { Source: { } source })
                {
                    slot.fields["id"] = source.Id;
                    slot.fields["subid"] = source.SubId;
                }
                if (actor is ArmosSpawnerRoomEntity armosSpawner)
                {
                    slot.fields["id"] = EnemyId.Armos;
                    slot.fields["subid"] = 0; // the Moonlit nested object stream's spawner form.
                    slot.fields["state"] = armosSpawner.State;
                }
                if (actor is SeedTreeControllerRoomEntity seedTree)
                {
                    slot.fields["id"] = 0x5a;
                    slot.fields["subid"] = seedTree.NativeSubId;
                    slot.fields["state"] = seedTree.NativeState;
                }
                if (actor is ItemDropProducerRoomEntity && actor.PresentationNode is ItemDropProducer producer)
                {
                    // enemyCode59 retains the source subtype, position, state,
                    // untouched counter1 and the captured metatile at var30.
                    slot.fields["enabled"] = Byte(slot, 0);
                    slot.fields["id"] = EnemyId.ItemDropProducer;
                    slot.fields["subid"] = producer.SubId;
                    slot.fields["state"] = producer.Initialized ? 1 : 0;
                    slot.fields["counter1"] = producer.Counter1;
                    slot.fields["visible"] = producer.Visible;
                    SetPosition(slot, producer.Position);
                    slot.fields["z_fixed"] = producer.ZFixed;
                    if (producer.NativeCapturedTile is byte tile) slot.fields["var30"] = (int)tile;
                    if (producer.NativeStandardRandom is byte producerSeed) slot.fields["var3d"] = (int)producerSeed;
                }
                if (actor is FireballShooterRoomEntity fireballShooter)
                {
                    slot.fields["id"] = EnemyId.FireballShooter;
                    slot.fields["subid"] = fireballShooter.SubId;
                    slot.fields["state"] = fireballShooter.State;
                    if ((fireballShooter.SubId & 0x80) != 0)
                    {
                        slot.fields["var03"] = fireballShooter.NativeTimingIndex;
                        SetPosition(slot, fireballShooter.Position);
                        if (fireballShooter.State == 9) slot.fields["counter1"] = fireballShooter.Counter1;
                    }
                    else
                        slot.fields["y_fixed"] = (int)fireballShooter.Position.Y << 8;
                }
                if (actor is TargetCartCrystalRoomEntity crystal)
                {
                    slot.fields["id"] = AgesEnemyId.TargetCartCrystal;
                    slot.fields["subid"] = crystal.SubId;
                    slot.fields["state"] = crystal.NativeState;
                    slot.fields["counter1"] = crystal.NativeCounter;
                    slot.fields["var03"] = crystal.NativeBehaviour;
                    slot.fields["angle"] = crystal.NativeAngle;
                    slot.fields["speed"] = crystal.NativeSpeed;
                    slot.fields["hit_pending"] = crystal.NativeHitPending;
                    if (crystal.NativeState != 0)
                    {
                        SetPosition(slot, crystal.NativePosition);
                        slot.fields["visible"] = crystal.Node.Visible;
                        if (crystal.Node is NpcCharacter { NativeDrawFlags: int crystalFlags } crystalActor)
                        {
                            slot.fields["visible_flags"] = crystalFlags;
                            if (crystalActor.Visible && crystal.NativeRenderOamFlags is int colors)
                                slot.fields["oam_flags"] = colors;
                        }
                    }
                }
                if (actor is PossessedNayruRoomEntity possession)
                {
                    var possessed = possession.Actor;
                    slot.fields["id"] = 0x61;
                    slot.fields["subid"] = possessed.SubId;
                    slot.fields["state"] = possessed.State;
                    slot.fields["substate"] = possessed.Substate;
                    slot.fields["counter1"] = possessed.Counter;
                    slot.fields["counter2"] = possessed.Counter2;
                    if (possessed.SubId == 2 && possessed.NativeParent is { } parent)
                        foreach (var binding in entities.EnemySlots.OccupiedSlots())
                            if (ReferenceEquals(binding.Entity?.PresentationNode, parent))
                                slot.fields["related_obj1"] = 0xd080 + binding.Index * 0x100;
                    if (possessed.SubId == 2 || possessed.SubId <= 1 && possessed.State >= 9)
                        slot.fields["var33"] = possessed.RemainingHits;
                    if (possessed.State != 0)
                    {
                        SetPosition(slot, possessed.Position);
                        slot.fields["z_fixed"] = possessed.ZFixed;
                        slot.fields["angle"] = possessed.Angle;
                        slot.fields["speed"] = possessed.Speed;
                        slot.fields["oam_flags_backup"] = possessed.NativePaletteBackup;
                        slot.fields["visible"] = possessed.Visible;
                        slot.fields["visible_flags"] = possessed.NativePossessionVisibleFlags;
                        if (possessed.Visible) slot.fields["oam_flags"] = possessed.NativePossessionOamFlags;
                        slot.fields["collision_type"] = 0x61 | (possessed.CollisionEnabled ? 0x80 : 0);
                        slot.fields["collision_mode"] = possessed.CollisionMode;
                        slot.fields["anim_counter"] = possessed.Animation.RemainingUpdates;
                        slot.fields["anim_parameter"] = possessed.AnimationParameter;
                        if (possessed.SubId <= 1 && possessed.State >= 9)
                            slot.fields["var34"] = possessed.NativePillar;
                        if (possessed.SubId <= 1 && possessed.State == 10 || possessed.SubId == 2 && possessed.State == 13)
                        {
                            slot.fields["var31"] = possessed.Target.Y;
                            slot.fields["var32"] = possessed.Target.X;
                        }
                    }
                }
                if (actor is VineSproutRoomEntity vine)
                {
                    slot.fields["id"] = AgesEnemyId.VineSprout;
                    slot.fields["subid"] = vine.NativeSubId;
                    slot.fields["state"] = vine.NativeState;
                    slot.fields["substate"] = vine.NativeSubstate;
                    slot.fields["counter1"] = vine.NativeCounter;
                    slot.fields["z_fixed"] = vine.NativeZFixed;
                    if (vine.NativeState != 0)
                    {
                        SetPosition(slot, vine.Position);
                        slot.fields["visible"] = vine.Visible;
                        slot.fields["visible_flags"] = vine.NativeRenderVisibleFlags;
                        if (vine.Visible && vine.NativeRenderOamFlags is int colors) slot.fields["oam_flags"] = colors;
                    }
                }
                if (actor is FlyingTileSpawnerRoomEntity tileSpawner)
                {
                    slot.fields["id"] = tileSpawner.Definition.Id;
                    slot.fields["subid"] = tileSpawner.NativeSubId;
                    slot.fields["state"] = tileSpawner.State == FlyingTileSpawnerState.Uninitialized ? 0 : 1;
                    slot.fields["substate"] = tileSpawner.State == FlyingTileSpawnerState.Waiting ? 1 : 0;
                    slot.fields["var03"] = tileSpawner.State == FlyingTileSpawnerState.Waiting ? tileSpawner.ChildSubId : 0;
                    slot.fields["counter1"] = tileSpawner.Counter;
                    slot.fields["visible"] = tileSpawner.Visible;
                    SetPosition(slot, tileSpawner.Position);
                }
                if (actor is MultipartBossSpawner spawner)
                {
                    slot.fields["state"] = spawner.NativeState;
                    if (spawner.NativePosition is Vector2 position) SetPosition(slot, position);
                }
                if (actor is PumpkinHeadBossRoomEntity body && body.Node is PumpkinHeadBoss boss && boss.BodyNativeState >= 0)
                {
                    SetPosition(slot, boss.NativeChildPosition(1));
                    slot.fields["state"] = boss.BodyNativeState;
                    if (boss.BodyNativeState < 0x10) slot.fields["counter1"] = boss.BodyNativeCounter;
                    slot.fields["z_fixed"] = boss.IntroZFixed(1);
                    slot.fields["health"] = boss.InitializationPending ? 0 : boss.BodyHealth;
                    slot.fields["hit_pending"] = boss.BodyHitPending;
                    slot.fields["invincibility_counter"] = boss.BodyInvincibility;
                    slot.fields["visible"] = boss.NativeBodyDrawn;
                    if (boss.NativeExplicitDrawFlags(1) is int bodyFlags) slot.fields["visible_flags"] = bodyFlags;
                    if (boss.NativePartRenderOamFlags(1) is int bodyPalette) slot.fields["oam_flags"] = bodyPalette;
                    if (boss.IntroActive) slot.fields["visible"] = boss.IntroChildVisible(1);
                    else if (boss.BodyNativeState < 0x10) slot.fields["angle"] = boss.Angle;
                    if (boss.BodyNativeState >= 9)
                    {
                        slot.fields["anim_counter"] = boss.BodyAnimationCounter;
                        slot.fields["anim_parameter"] = boss.BodyAnimationParameter;
                    }
                }
                if (actor is PumpkinHeadFollowerRoomEntity follower)
                {
                    var encounter = follower.Boss;
                    int subId = follower.SubId;
                    slot.fields["visible"] = subId == 2 ? encounter.NativeGhostDrawn : encounter.NativeHeadDrawn;
                    if (encounter.NativeExplicitDrawFlags(subId) is int followerFlags) slot.fields["visible_flags"] = followerFlags;
                    if (encounter.NativePartRenderOamFlags(subId) is int followerPalette) slot.fields["oam_flags"] = followerPalette;
                    if (encounter.IntroActive)
                    {
                        SetPosition(slot, encounter.NativeChildPosition(subId));
                        slot.fields["state"] = encounter.IntroState(subId);
                        slot.fields["z_fixed"] = encounter.IntroZFixed(subId);
                        slot.fields["visible"] = encounter.IntroChildVisible(subId);
                        if (encounter.IntroState(subId) >= 9)
                        {
                            slot.fields["anim_counter"] = encounter.FollowerAnimationCounter(subId);
                            slot.fields["anim_parameter"] = encounter.FollowerAnimationParameter(subId);
                            if (subId == 3) slot.fields["angle"] = encounter.HeadNativeAngle;
                        }
                    }
                    else if (encounter.ExposedLaunchActive)
                    {
                        SetPosition(slot, encounter.NativeChildPosition(subId));
                        slot.fields["state"] = encounter.NativeExposedState(subId);
                        slot.fields["z_fixed"] = encounter.NativeExposedZFixed(subId);
                    }
                    else if (subId == 2 && encounter.GhostDeathStarted)
                    {
                        SetPosition(slot, encounter.GhostPosition);
                        slot.fields["state"] = encounter.NativeExposedState(subId);
                        slot.fields["counter1"] = encounter.GhostDeathCounter;
                        slot.fields["z_fixed"] = encounter.NativeExposedZFixed(subId);
                        slot.fields["visible"] = encounter.GhostVisible;
                        slot.fields["hit_pending"] = encounter.GhostHitPending;
                    }
                    else if (encounter.State is BossState.Active or BossState.PreparingStomp)
                    {
                        SetPosition(slot, encounter.NativeChildPosition(subId));
                        slot.fields["z_fixed"] = encounter.FollowerNormalZFixed(subId);
                        slot.fields["anim_counter"] = encounter.FollowerAnimationCounter(subId);
                        slot.fields["anim_parameter"] = encounter.FollowerAnimationParameter(subId);
                        if (subId == 3) slot.fields["angle"] = encounter.HeadNativeAngle;
                    }
                    if (subId == 2) slot.fields["health"] = encounter.IntroActive && encounter.IntroState(subId) == 0 ? 0 : encounter.GhostHealth;
                }
                if (actor?.PresentationNode is not EnemyCharacter enemy) return;
                SetPosition(slot, enemy.NativeLogicalPosition);
                slot.fields["health"] = enemy.Health;
                slot.fields["visible"] = enemy.Visible;
                // the native trace reports the raw unsigned memory byte, not its signed countdown.
                slot.fields["invincibility_counter"] = unchecked((byte)enemy.InvincibilityCounter);
                slot.fields["knockback_angle"] = enemy.KnockbackAngle;
                slot.fields["knockback_counter"] = enemy.KnockbackCounter;
                slot.fields["hit_pending"] = enemy.NativeHitPending;
                // Only publish the actual live contact radii after the native
                // property-loading visit for source-proven common handlers.
                if (!enemy.InitializationPending && enemy is (KeeseCharacter or GhiniCharacter or TargetGhiniCharacter or ArrowMoblinCharacter or OctorokCharacter or
                    TektiteCharacter or WaterTektiteCharacter or GopongaFlowerCharacter or ZolCharacter or StalfosCharacter or PeahatCharacter or
                    RopeCharacter or LeeverCharacter or SwordEnemyCharacter or BoomerangMoblinCharacter))
                {
                    slot.fields["collision_radius_y"] = enemy.NativeCollisionRadiusY;
                    slot.fields["collision_radius_x"] = enemy.NativeCollisionRadiusX;
                    if (actor is ITasEnemySlotIdentity { NativeCollisionTypeByte: int type })
                        slot.fields["collision_type"] = type;
                }
                // enemyLoadGraphicsAndProperties clears bit7 in mode when
                // reading the definition; these adapters expose the exact
                // live collision table row, including dynamic flip/block.
                if (!enemy.InitializationPending && actor is IDimitriMouthTarget collision &&
                    enemy is (KeeseCharacter or GhiniCharacter or TargetGhiniCharacter or ArrowMoblinCharacter or
                        CrowCharacter or SpikedBeetleCharacter or SwordEnemyCharacter or OctorokCharacter or
                        TektiteCharacter or WaterTektiteCharacter or GopongaFlowerCharacter or ZolCharacter or StalfosCharacter or PeahatCharacter))
                    slot.fields["collision_mode"] = collision.DimitriCollisionMode;
                if (enemy is ArmosWarriorActor armosActor)
                {
                    slot.fields["id"] = armosActor.Record.Id;
                    slot.fields["subid"] = armosActor.SubId;
                    // Allocation clears the physical health byte; the managed
                    // actor already has its imported record, but native
                    // enemyStandardUpdate only installs health on state zero.
                    slot.fields["health"] = armosActor.InitializationPending ? 0 : armosActor.Health;
                    if (armosActor.SubId == 0) slot.fields["state"] = armosActor.State;
                }
                if (enemy is ArmosWarriorActor armosBody && armosBody.SubId == 1)
                {
                    slot.fields["id"] = armosBody.Record.Id;
                    slot.fields["subid"] = armosBody.SubId;
                    slot.fields["state"] = armosBody.State;
                    SetPosition(slot, armosBody.Position);
                    slot.fields["z_fixed"] = armosBody.ZFixed;
                    if (!armosBody.InitializationPending)
                    {
                        slot.fields["speed"] = armosBody.Speed;
                        if (armosBody.State >= 9)
                        {
                            if (armosBody.State == 9 && armosBody.Substate != 0 || armosBody.State is 11 or 12 or 13 or 14)
                                slot.fields["counter1"] = armosBody.Counter;
                            if (armosBody.State == 9 && armosBody.Substate == 4 || armosBody.State is 10 or 11 or 12 or 15 or 16)
                                slot.fields["angle"] = armosBody.Angle;
                            if (armosBody.State == 9)
                                slot.fields["substate"] = armosBody.Substate;
                            if (armosBody.State >= 10 && armosBody.State <= 12)
                                slot.fields["var30"] = unchecked((byte)armosBody.Turn);
                            if (armosBody.State == 16 || armosBody.State == 9 && armosBody.Substate == 0)
                                slot.fields["speed_z"] = armosBody.SpeedZ;
                        }
                    }
                }
                if (enemy is VireCharacter vire)
                {
                    slot.fields["id"] = vire.Record.Id;
                    slot.fields["subid"] = vire.Record.SubId;
                    slot.fields["state"] = vire.State;
                    SetPosition(slot, vire.Position);
                    slot.fields["z_fixed"] = vire.ZFixed;
                    if (!vire.MainForm)
                    {
                        slot.fields["var30"] = vire.OrbitOffset;
                        if (vire.ParentSlot >= 0)
                            slot.fields["related_obj1"] = 0xd080 + vire.ParentSlot * 256;
                    }
                    // ROM loads the configured health on its state-zero visit;
                    // a pending Godot actor already has its imported definition.
                    if (vire.InitializationPending)
                        slot.fields.Remove("health");
                    else
                    {
                        slot.fields["counter1"] = vire.Counter1;
                        slot.fields["angle"] = vire.Angle;
                        slot.fields["speed"] = vire.Speed;
                        slot.fields["anim_counter"] = vire.Animation.RemainingUpdates;
                        slot.fields["anim_parameter"] = vire.AnimationParameter;
                        if (vire.MainForm)
                        {
                            slot.fields["substate"] = vire.Substate;
                            slot.fields["counter2"] = vire.Counter2;
                            slot.fields["direction"] = vire.Direction;
                            slot.fields["var30"] = vire.OrbitOffset;
                            slot.fields["var32"] = vire.FireAnimationCounter;
                            slot.fields["var33"] = vire.PreviousHealth;
                            slot.fields["var34"] = vire.ChildrenAlive;
                            slot.fields["var37"] = vire.HealthText;
                            slot.fields["var38"] = vire.FairySpawned;
                            if (vire.State == 8 && vire.Substate == 1 && vire.PuffSlot >= 0)
                                slot.fields["related_obj2"] = 0xd040 + vire.PuffSlot * 256;
                        }
                        else if (vire.State == 12)
                        {
                            slot.fields["var35"] = (int)vire.BatTarget.Y;
                            slot.fields["var36"] = (int)vire.BatTarget.X;
                        }
                    }
                }
                if (enemy is OctogonCharacter octogon)
                {
                    slot.fields["id"] = octogon.Record.Id;
                    slot.fields["subid"] = octogon.Record.SubId;
                    slot.fields["collision_type"] = octogon.CollisionType;
                    slot.fields["state"] = octogon.State;
                    slot.fields["var03"] = octogon.Depth;
                    slot.fields["counter1"] = octogon.Counter1;
                    slot.fields["counter2"] = octogon.Counter2;
                    slot.fields["direction"] = octogon.Direction;
                    slot.fields["angle"] = octogon.Angle;
                    slot.fields["speed"] = octogon.Speed;
                    slot.fields["z_fixed"] = octogon.ZFixed;
                    slot.fields["var30"] = octogon.TargetIndex;
                    if (octogon.RelatedSlot >= 0)
                        slot.fields["related_obj1"] = 0xd080 + octogon.RelatedSlot * 256;
                    if (!octogon.InitializationPending)
                    {
                        slot.fields["collision_radius_y"] = octogon.RadiusY;
                        slot.fields["collision_radius_x"] = octogon.RadiusX;
                        if (octogon.Visible && !octogon.ShellForm)
                        {
                            slot.fields["visible_flags"] = 0x80 | ObjectDrawPriority.ToVisibleBucket(octogon.ZIndex);
                            if (octogon.NativeOctogonOamFlags is int octogonColors)
                                slot.fields["oam_flags"] = octogonColors;
                        }
                        slot.fields["anim_parameter"] = octogon.AnimationParameter;
                        slot.fields["damage"] = octogon.Record.RawDamage;
                        slot.fields["var33"] = (int)octogon.Origin.Y;
                        slot.fields["var34"] = (int)octogon.Origin.X;
                        if (!octogon.ShellForm)
                        {
                            slot.fields["var35"] = octogon.SwimCounter;
                            slot.fields["var36"] = octogon.AttackCounter;
                            slot.fields["var37"] = octogon.EntryHealth;
                        }
                    }
                }
                // These original table bytes are the actual damage inputs
                // retained by the contact and Somaria collision handlers.
                if (!enemy.InitializationPending)
                {
                    int? rawDamage = enemy switch
                    {
                        KeeseCharacter keeseDamage => keeseDamage.Record.RawDamage,
                        GhiniCharacter ghiniDamage => ghiniDamage.Record.RawDamage,
                        TargetGhiniCharacter targetDamage => targetDamage.Record.RawDamage,
                        ArrowMoblinCharacter archerDamage => archerDamage.Record.RawDamage,
                        OctorokCharacter octorokDamage => octorokDamage.Record.RawDamage,
                        TektiteCharacter tektiteDamage => tektiteDamage.Record.RawDamage,
                        WaterTektiteCharacter waterDamage => waterDamage.Record.RawDamage,
                        GopongaFlowerCharacter flowerDamage => flowerDamage.Record.RawDamage,
                        ZolCharacter zolDamage => zolDamage.Record.RawDamage,
                        PeahatCharacter peahatDamage => peahatDamage.Record.RawDamage,
                        RopeCharacter ropeDamage => ropeDamage.Record.RawDamage,
                        LeeverCharacter leeverDamage => leeverDamage.Record.RawDamage,
                        SwordEnemyCharacter swordsmanDamage => swordsmanDamage.Record.RawDamage,
                        BoomerangMoblinCharacter boomerangDamage => boomerangDamage.Record.RawDamage,
                        // The Stalfos source record stores the actual contact
                        // damage in quarters rather than the signed ROM byte.
                        StalfosCharacter stalfosDamage => unchecked((byte)(-2 * stalfosDamage.Record.DamageQuarters)),
                        _ => null
                    };
                    if (rawDamage is int damage) slot.fields["damage"] = damage;
                }
                // These shared source handlers use the common native animation
                // clock directly (including its deferred state-zero publication).
                if (enemy is ZolCharacter or TektiteCharacter or WaterTektiteCharacter or GopongaFlowerCharacter or
                    StalfosCharacter or ArrowMoblinCharacter or RopeCharacter or LeeverCharacter or
                    HardhatBeetleCharacter or SpikedBeetleCharacter or WhispCharacter or SwordEnemyCharacter or OctorokCharacter or
                    WizzrobeCharacter or SpinyBeetleCharacter or BubbleCharacter or CandleCharacter)
                {
                    slot.fields["anim_counter"] = enemy.Animation.RemainingUpdates;
                    slot.fields["anim_parameter"] = enemy.AnimationParameter;
                }
                // Only source-reviewed handlers use the shared live combat
                // reaction flags here; these are consumed by item damage and
                // contact, not inferred from the native slot's raw contents.
                if (!enemy.InitializationPending && enemy is (KeeseCharacter or OctorokCharacter or BladeTrapCharacter or RopeCharacter or
                    GhiniCharacter or TargetGhiniCharacter or ArrowMoblinCharacter or StalfosCharacter or
                    TektiteCharacter or WaterTektiteCharacter or PeahatCharacter) &&
                    actor is ITasEnemySlotIdentity { NativeItemReactionByte: int reaction })
                    slot.fields["var3e"] = reaction;
                if (!enemy.InitializationPending && enemy.Animation?.NativeAnimationPointer is int nativeCursor)
                    slot.fields["animation_pointer"] = nativeCursor;
                // The shared enemyStandardUpdate status dispatcher consumes
                // the source stun byte. These handlers retain and advance
                // that actual countdown; no placeholder zero is inferred.
                int? combatStun = enemy switch
                {
                    SwordEnemyCharacter swordsman => swordsman.StunCounter,
                    TektiteCharacter landTektite => landTektite.StunCounter,
                    PeahatCharacter peahatStun => peahatStun.StunCounter,
                    WaterTektiteCharacter swimmer => swimmer.StunCounter,
                    BuzzBlobCharacter blob => blob.StunCounter,
                    PiranhaCharacter fish => fish.StunCounter,
                    BoomerangMoblinCharacter boomerang => boomerang.StunCounter,
                    LynelCharacter lynel => lynel.StunCounter,
                    FireKeeseCharacter fireKeese => fireKeese.StunCounter,
                    IronMaskCharacter ironMask => ironMask.StunCounter,
                    _ => null
                };
                if (!enemy.InitializationPending && combatStun is int stunCounter)
                    slot.fields["stun_counter"] = stunCounter;
                if (enemy is BuzzBlobCharacter buzz && actor is BuzzBlobRoomEntity { GaleCaught: false } &&
                    !buzz.IsDead && buzz.DeathHazard == HazardType.None)
                {
                    slot.fields["state"] = buzz.State;
                    if (!buzz.InitializationPending)
                    {
                        slot.fields["speed"] = buzz.NativeSpeed;
                        slot.fields["var30"] = buzz.NativeFormAnimation;
                        slot.fields["z_fixed"] = buzz.BurnZFixed;
                        if (buzz.State is 9 or 0x0a) slot.fields["counter1"] = buzz.Counter;
                        if (buzz.State is 4 or 9) slot.fields["angle"] = buzz.Angle;
                    }
                }
                // boomerangMoblin.s retains the selected route during common
                // recoil and status updates; only the real AI owns these fields.
                if (enemy is BoomerangMoblinCharacter boomerangBody &&
                    actor is BoomerangMoblinRoomEntity { GaleCaught: false } &&
                    !boomerangBody.IsDead && boomerangBody.DeathHazard == HazardType.None)
                {
                    slot.fields["state"] = (int)boomerangBody.State;
                    if (!boomerangBody.InitializationPending)
                    {
                        slot.fields["speed"] = boomerangBody.NativeSpeed;
                        slot.fields["angle"] = boomerangBody.Angle;
                        if (boomerangBody.State is BoomerangMoblinCharacterMoblinState.Moving or
                            BoomerangMoblinCharacterMoblinState.Deciding or
                            BoomerangMoblinCharacterMoblinState.WaitingForBoomerang)
                            slot.fields["counter1"] = boomerangBody.Counter;
                    }
                }
                if (enemy is SwordEnemyCharacter swordBody && actor is SwordEnemyRoomEntity { GaleCaught: false } &&
                    !swordBody.IsDead && swordBody.DeathHazard == HazardType.None)
                {
                    var state = swordBody.State;
                    slot.fields["state"] = (int)state;
                    if (!swordBody.InitializationPending)
                    {
                        slot.fields["z_fixed"] = swordBody.ZFixed;
                        if (state is SwordEnemyState.Wandering or SwordEnemyState.PreparingChase or SwordEnemyState.Chasing)
                            slot.fields["counter1"] = swordBody.Counter1;
                        if (state == SwordEnemyState.Wandering) slot.fields["counter2"] = swordBody.Counter2;
                        if (state is SwordEnemyState.FollowingScentSeed or SwordEnemyState.Wandering or SwordEnemyState.Chasing)
                            slot.fields["speed"] = swordBody.NativeSpeed;
                        if (state is SwordEnemyState.FollowingScentSeed or SwordEnemyState.Wandering or SwordEnemyState.PreparingChase or SwordEnemyState.Chasing)
                            slot.fields["angle"] = swordBody.Angle;
                        if (state == SwordEnemyState.SwitchHook) slot.fields["substate"] = swordBody.SwitchHookSubstate;
                    }
                }
                if (enemy is IronMaskCharacter iron && actor is IronMaskRoomEntity { GaleCaught: false })
                {
                    slot.fields["id"] = iron.Record.Id;
                    slot.fields["subid"] = iron.Record.SubId;
                    // During shared hazard dispatch the local AI state and
                    // timer are suspended; the shared owner below publishes
                    // the actual falling timer instead.
                    if (iron.NativeHoleFallCounter is null)
                    {
                        slot.fields["state"] = iron.State;
                        if (!iron.InitializationPending)
                        {
                            if (iron.State == 3)
                                slot.fields["substate"] = iron.Substate;
                            if (iron.State is 8 or 9 or 10)
                                slot.fields["visible_flags"] = iron.NativeVisibleFlags;
                            slot.fields["counter1"] = iron.Counter1;
                            slot.fields["collision_mode"] = iron.CollisionMode;
                            slot.fields["z_fixed"] = iron.ZFixed;
                            slot.fields["anim_counter"] = iron.Animation.RemainingUpdates;
                            slot.fields["anim_parameter"] = iron.AnimationParameter;
                            if (iron.Animation.NativeAnimationPointer is int cursor)
                                slot.fields["animation_pointer"] = cursor;
                            if (iron.State is 8 or 9)
                            {
                                slot.fields["speed"] = iron.Speed;
                                slot.fields["angle"] = iron.Angle;
                                if (iron.Record.SubId == 0)
                                    slot.fields["direction"] = iron.Direction;
                            }
                        }
                    }
                }
                if (enemy is FireKeeseCharacter fireBat && actor is FireKeeseRoomEntity { GaleCaught: false })
                {
                    slot.fields["id"] = fireBat.Record.Id;
                    slot.fields["subid"] = fireBat.Record.SubId;
                    slot.fields["state"] = fireBat.State;
                    if (!fireBat.InitializationPending)
                    {
                        slot.fields["visible_flags"] = fireBat.NativeVisibleFlags;
                        slot.fields["angle"] = fireBat.Angle;
                        slot.fields["speed"] = fireBat.Speed;
                        slot.fields["z_fixed"] = fireBat.ZFixed;
                        slot.fields["anim_counter"] = fireBat.Animation.RemainingUpdates;
                        slot.fields["anim_parameter"] = fireBat.AnimationParameter;
                        if (fireBat.Animation.NativeAnimationPointer is int cursor)
                            slot.fields["animation_pointer"] = cursor;
                        // Actual retained fire state selects contact damage,
                        // animation, and whether to scan for a new torch.
                        slot.fields["var33"] = fireBat.Lit ? 0 : 2;
                        slot.fields["oam_flags_backup"] = fireBat.NativePaletteBackup;
                        if (fireBat.Visible) slot.fields["oam_flags"] = fireBat.NativeFlameOamFlags;
                        slot.fields["damage"] = unchecked((byte)(-2 * fireBat.DamageQuarters));
                        slot.fields["var35"] = unchecked((byte)fireBat.NativeTurnDirection);
                        if (fireBat.State is 10 or 11 or 12)
                            slot.fields["counter1"] = fireBat.Counter;
                        if (!fireBat.Lit && fireBat.State >= 11)
                            slot.fields["var34"] = fireBat.ScanPosition;
                        if (fireBat.State == 9)
                        {
                            slot.fields["var31"] = OracleObjectPosition.HighByte(fireBat.TorchPosition.Y);
                            slot.fields["var32"] = OracleObjectPosition.HighByte(fireBat.TorchPosition.X);
                        }
                    }
                }
                if (enemy is KingMoblinBoss king)
                {
                    slot.fields["state"] = king.State;
                    if (!king.InitializationPending)
                    {
                        slot.fields["visible_flags"] = king.NativeVisibleFlags;
                        if (king.Visible && king.NativeRenderOamFlags(0x7f,0) is int kingPalette)
                            slot.fields["oam_flags"] = kingPalette;
                        if (actor is ITasEnemySlotIdentity { NativeCollisionTypeByte: int kingType })
                            slot.fields["collision_type"] = kingType;
                        if (actor is IDimitriMouthTarget kingCollision)
                            slot.fields["collision_mode"] = kingCollision.DimitriCollisionMode;
                        slot.fields["collision_radius_x"] = king.NativeCollisionRadiusX;
                        slot.fields["collision_radius_y"] = king.NativeCollisionRadiusY;
                        slot.fields["var2a"] = king.HitStatus;
                        // The boss alternates between two source countdowns.
                        // Counter1 owns the intro and defeat wait; counter2
                        // owns the bomb sequence and final warp delay.
                        if (king.State is 9 or 0x14)
                            slot.fields["counter1"] = king.Counter;
                        if (king.State is 0x0b or 0x0c or 0x0d or 0x0e or 0x15)
                            slot.fields["counter2"] = king.Counter;
                        // The lethal bomb hit indexes the six-entry speed
                        // table with health-1=$ff. No movement consumes that
                        // incidental byte: the dead handler waits for
                        // collision admission, then replaces it before moving.
                        if (king.Health != 0)
                            slot.fields["speed"] = king.Speed;
                        slot.fields["angle"] = king.Angle;
                        slot.fields["z_fixed"] = king.ZFixed;
                        if (king.State == 0x13)
                            slot.fields["speed_z"] = king.SpeedZ;
                        slot.fields["anim_counter"] = king.Animation.RemainingUpdates;
                        slot.fields["anim_parameter"] = king.AnimationParameter;
                        // Actual bomb target is consumed by the movement handler.
                        if (king.State == 0x11)
                            slot.fields["var32"] = king.BombTargetX;
                        // The minions write the parent's actual escape latch
                        // to $01 when retiring; state14 consumes that latch.
                        slot.fields["var33"] = king.EscapeSignal ? 1 : 0;
                        // The source stores the two enemy-page indices
                        // before the boss begins the fight. Derive only
                        // currently bound children from the real allocator.
                        if (king.State is 8 or 9 or 0x0a)
                        {
                            foreach (var binding in entities.EnemySlots.OccupiedSlots())
                                for (int minionIndex = 0; minionIndex < king.Minions.Length; minionIndex++)
                                    if (ReferenceEquals(binding.Entity.PresentationNode, king.Minions[minionIndex]))
                                        slot.fields[minionIndex == 0 ? "var30" : "var31"] = 0xd0 + binding.Index;
                        }
                        if (king.NativeBombAddress is int bombAddress && king.State is 0x0c or 0x0d or 0x0e or 0x0f or 0x11)
                            slot.fields["related_obj2"] = bombAddress;
                    }
                }
                if (enemy is KingMoblinMinion minion)
                {
                    slot.fields["id"] = 0x56;
                    slot.fields["subid"] = minion.SubId;
                    slot.fields["state"] = minion.State;
                    SetPosition(slot, minion.Position);
                    foreach (var binding in entities.EnemySlots.OccupiedSlots())
                        if (ReferenceEquals(binding.Entity.PresentationNode, minion.Boss))
                            slot.fields["related_obj1"] = 0xd080 + binding.Index * 0x100;
                    if (!minion.InitializationPending)
                    {
                        slot.fields["visible_flags"] = minion.NativeVisibleFlags;
                        // The collision-disabled minion never changes its
                        // imported palette; the renderer consumes this value.
                        slot.fields["oam_flags"] = minion.Animation.BasePalette;
                        CaptureSpriteTileSelection(slot, entities, actor,
                            EnemyDefinitionDatabase.For(minion.AssetRoot).GraphicsHeader(0x56), minion.Boss.Data.Actor(0x56, minion.SubId).TileBase);
                        if (minion.State is 1 or 2 or 3 or 4 or 6 or 8 or 10)
                            slot.fields["counter1"] = minion.Counter;
                        if (minion.State is 3 or 10)
                            slot.fields["counter2"] = minion.Counter2;
                        if (minion.State is >= 1 and <= 6)
                            slot.fields["direction"] = minion.Direction;
                        slot.fields["z_fixed"] = minion.ZFixed;
                        if (minion.State is 5 or 9)
                            slot.fields["speed_z"] = minion.SpeedZ;
                        if (minion.State == 10)
                        {
                            slot.fields["speed"] = minion.EscapeSpeed;
                            slot.fields["angle"] = minion.EscapeAngle;
                        }
                        slot.fields["anim_counter"] = minion.Animation.RemainingUpdates;
                        slot.fields["anim_parameter"] = minion.AnimationParameter;
                        if (minion.Bomb is { } held && minion.State is 4 or 5 or 7)
                            foreach (var binding in entities.PartSlots.OccupiedSlots())
                                if (ReferenceEquals(binding.Entity.PresentationNode, held))
                                    slot.fields["related_obj2"] = 0xd0c0 + binding.Index * 0x100;
                    }
                }
                if (enemy is ShadowHagBoss or KingMoblinBoss or KingMoblinMinion or PossessedNayruCharacter)
                {
                    // The native slot is reserved before enemyStandardUpdate loads its HP.
                    slot.fields["health"] = enemy.InitializationPending ? 0 : enemy.Health;
                }
                if (enemy is ShadowHagBug hagBug)
                {
                    slot.fields["state"] = hagBug.NativeState;
                    slot.fields["counter1"] = hagBug.NativeCounter1;
                    slot.fields["counter2"] = hagBug.NativeCounter2;
                    slot.fields["angle"] = hagBug.NativeAngle;
                    slot.fields["speed"] = hagBug.NativeSpeed;
                    slot.fields["z_fixed"] = hagBug.ZFixed;
                }
                if (actor is BeamosRoomEntity beamosRoom && enemy is BeamosCharacter beamos)
                {
                    slot.fields["id"] = EnemyId.Beamos;
                    slot.fields["subid"] = beamosRoom.NativeSubId;
                    slot.fields["state"] = beamos.State;
                    slot.fields["counter1"] = beamos.Counter;
                    slot.fields["counter2"] = beamos.Cooldown;
                    slot.fields["angle"] = beamos.Angle;
                }
                if(enemy is BubbleCharacter bubble)
                {
                    slot.fields["id"]=bubble.Record.Id;
                    slot.fields["subid"]=bubble.Record.SubId;
                    slot.fields["state"]=bubble.State;
                    slot.fields["angle"]=bubble.Angle;
                    slot.fields["speed"]=bubble.NativeSpeed;
                }
                if (enemy is MoldormSpawnerCharacter moldormSpawner)
                {
                    slot.fields["id"] = EnemyId.Moldorm;
                    slot.fields["subid"] = 0;
                    slot.fields["state"] = moldormSpawner.State;
                }
                if (enemy is MoldormCharacter moldormHead)
                {
                    slot.fields["state"] = moldormHead.State;
                    slot.fields["counter1"] = moldormHead.TurnCounter;
                    slot.fields["angle"] = moldormHead.Angle;
                    slot.fields["anim_counter"] = moldormHead.Animation.RemainingUpdates;
                    slot.fields["anim_parameter"] = moldormHead.AnimationParameter;
                    if (moldormHead.Tail1Slot >= 0)
                        slot.fields["var30"] = 0xd0 + moldormHead.Tail1Slot;
                    if (moldormHead.State == 9)
                    {
                        slot.fields["speed"] = moldormHead.SpeedRaw;
                        slot.fields["var33"] = moldormHead.AngularSpeed & 255;
                    }
                }
                if (enemy is MoldormTailCharacter moldormTail)
                {
                    slot.fields["state"] = moldormTail.State;
                    slot.fields["anim_counter"] = moldormTail.Animation.RemainingUpdates;
                    slot.fields["anim_parameter"] = moldormTail.AnimationParameter;
                    slot.fields["var30"] = moldormTail.NativeOffsetIndex;
                    slot.fields["var33"] = moldormTail.NativeFirstOffset;
                    if (moldormTail.ParentSlot >= 0) slot.fields["related_obj1"] = 0xd080 + moldormTail.ParentSlot * 256;
                }
                if (enemy is KeeseCharacter keese)
                {
                    slot.fields["id"] = keese.Record.Id;
                    slot.fields["subid"] = keese.Record.SubId;
                    slot.fields["state"] = (int)keese.State;
                    if (actor is KeeseRoomEntity { GaleCaught: false } && !keese.IsDead)
                        slot.fields["visible_flags"] = (int)keese.NativeVisibleFlags;
                    slot.fields["counter1"] = keese.Counter1;
                    slot.fields["counter2"] = keese.Counter2;
                    slot.fields["angle"] = keese.Angle;
                    slot.fields["speed"] = keese.Speed;
                    slot.fields["z_fixed"] = keese.ZFixed;
                    // Allocation initializes the actual combat countdown;
                    // enemyStandardUpdate retains that byte before state8.
                    slot.fields["stun_counter"] = keese.StunCounter;
                    if (!keese.InitializationPending)
                    {
                        if (actor is KeeseRoomEntity { GaleCaught: false })
                        {
                            slot.fields["oam_flags_backup"] = keese.NativePaletteBackup;
                            slot.fields["oam_flags"] = keese.NativeDrawPalette;
                            CaptureSpriteTileSelection(slot, entities, actor,
                            EnemyDefinitionDatabase.For(keese.AssetRoot).GraphicsHeader(keese.Record.Id), keese.Record.TileBase);
                        }
                        if (keese.StunCounter != 0) slot.fields["speed_z"] = keese.SpeedZ;
                    }
                    slot.fields["anim_counter"] = keese.Animation.RemainingUpdates;
                    slot.fields["anim_parameter"] = keese.AnimationParameter;
                    // The approaching variant owns a signed turning byte.
                    if (keese.Record.SubId == 1) slot.fields["var30"] = keese.TurnAmount & 255;
                }
                if (enemy is ZolCharacter zol)
                {
                    slot.fields["id"] = zol.Record.Id;
                    slot.fields["subid"] = zol.Record.SubId;
                    slot.fields["state"] = zol.NativeState;
                    slot.fields["counter1"] = zol.Counter1;
                    slot.fields["counter2"] = zol.Counter2;
                    slot.fields["angle"] = zol.NativeAngle;
                    slot.fields["speed"] = zol.NativeSpeed;
                    slot.fields["z_fixed"] = zol.ZFixed;
                    slot.fields["speed_z"] = zol.SpeedZ;
                    slot.fields["stun_counter"] = zol.StunCounter;
                    if (!zol.InitializationPending && zol.NativeHoleFallCounter is null &&
                        actor is ZolRoomEntity { GaleCaught: false } && !zol.IsDead)
                        slot.fields["visible_flags"] = zol.NativeVisibleFlags;
                    if (zol.Record.SubId == 0) slot.fields["var30"] = zol.NativeEmergenceLatch;
                }
                if (enemy is CandleCharacter candle)
                {
                    slot.fields["id"] = candle.Record.Id;
                    slot.fields["subid"] = candle.Record.SubId;
                    slot.fields["state"] = candle.State;
                    slot.fields["counter1"] = candle.Counter;
                    slot.fields["angle"] = candle.Angle;
                    slot.fields["speed"] = candle.Speed;
                    if (candle.ExplosionSlot >= 0) slot.fields["related_obj1"] = 0xd040 + candle.ExplosionSlot * 256;
                }
                if (enemy is FlyingTileCharacter flyingTile)
                {
                    slot.fields["id"] = flyingTile.Record.Id;
                    slot.fields["subid"] = flyingTile.Record.SubId;
                    slot.fields["state"] = (int)flyingTile.State;
                    slot.fields["counter1"] = flyingTile.Counter;
                    slot.fields["angle"] = flyingTile.Angle;
                    slot.fields["z_fixed"] = flyingTile.ZFixed;
                    slot.fields["speed"] = flyingTile.InitializationPending ? 0 : flyingTile.SpeedRaw;
                    slot.fields["anim_counter"] = flyingTile.InitializationPending ? 0 : flyingTile.Animation.RemainingUpdates;
                    slot.fields["anim_parameter"] = flyingTile.InitializationPending ? 0 : flyingTile.AnimationParameter;
                }
                if (enemy is BabyCuccoCharacter baby)
                {
                    slot.fields["id"] = baby.Record.Id;
                    slot.fields["subid"] = baby.Record.SubId;
                    slot.fields["state"] = baby.State == BabyCuccoState.Thrown ? 2 : (int)baby.State;
                    slot.fields["z_fixed"] = baby.ZFixed;
                    if (baby.State is BabyCuccoState.Uninitialized or BabyCuccoState.Following or BabyCuccoState.Hopping)
                    {
                        slot.fields["angle"] = baby.NativeAngle;
                        slot.fields["speed"] = baby.NativeSpeed;
                        slot.fields["anim_counter"] = baby.InitializationPending ? 0 : baby.Animation.RemainingUpdates;
                        slot.fields["anim_parameter"] = baby.InitializationPending ? 0 : baby.AnimationParameter;
                        slot.fields["visible_flags"] = baby.InitializationPending ? 0 : 0xc0 | ObjectDrawPriority.ToVisibleBucket(baby.ZIndex);
                    }
                }
                if (enemy is GibdoCharacter gibdo)
                {
                    slot.fields["state"] = gibdo.State;
                    if (gibdo.State == 3) slot.fields["substate"] = gibdo.SwitchHookSubstate;
                    slot.fields["counter1"] = gibdo.Counter;
                    slot.fields["angle"] = gibdo.Angle;
                    slot.fields["z_fixed"] = gibdo.ZFixed;
                    slot.fields["stun_counter"] = gibdo.StunCounter;
                    slot.fields["anim_counter"] = gibdo.InitializationPending ? 0 : gibdo.Animation.RemainingUpdates;
                    slot.fields["anim_parameter"] = gibdo.InitializationPending ? 0 : gibdo.AnimationParameter;
                }
                if (enemy is StalfosCharacter stalfos)
                {
                    slot.fields["state"] = (int)stalfos.State;
                    slot.fields["counter1"] = stalfos.Counter1;
                    slot.fields["angle"] = stalfos.Angle;
                    slot.fields["speed"] = stalfos.NativeSpeed;
                    slot.fields["z_fixed"] = stalfos.ZFixed;
                    slot.fields["speed_z"] = stalfos.SpeedZ;
                    slot.fields["stun_counter"] = stalfos.StunCounter;
                    if ((int)stalfos.State >= 8 && stalfos.NativeHoleFallCounter is null &&
                        actor is StalfosRoomEntity { GaleCaught: false } && !stalfos.IsDead ||
                        actor is StalfosRoomEntity { GaleCaught:true } && !stalfos.IsDead)
                        slot.fields["visible_flags"] = stalfos.NativeVisibleFlags;
                }
                if (enemy is SwoopBoss swoop)
                {
                    slot.fields["id"] = swoop.Record.Id;
                    slot.fields["subid"] = swoop.Record.SubId;
                    slot.fields["z_fixed"] = swoop.ZFixed;
                    if (!swoop.InitializationPending && swoop.Visible && !swoop.IsDead)
                        slot.fields["visible_flags"] = 0x80 | ObjectDrawPriority.ToVisibleBucket(swoop.ZIndex);
                    if (swoop.IntroNativeSubstate is int substate)
                    {
                        slot.fields["state"] = 8;
                        slot.fields["substate"] = substate;
                        slot.fields["counter1"] = swoop.IntroCounter1;
                        slot.fields["counter2"] = swoop.IntroCounter2;
                    }
                }
                if (enemy is SubterrorBoss subterror)
                {
                    // The boss now owns a native identity through the common boss
                    // adapter. Publish its actual handler state, including state zero.
                    bool pending = subterror.InitializationPending;
                    slot.fields["health"] = pending ? 0 : subterror.Health;
                    // The native death helper retains state/substate and replaces counter1.
                    if (!subterror.IsDead)
                    {
                        slot.fields["state"] = pending ? 0 : (int)subterror.State;
                        slot.fields["substate"] = subterror.Substate;
                        slot.fields["counter1"] = subterror.Counter1;
                        slot.fields["counter2"] = subterror.Counter2;
                        slot.fields["angle"] = subterror.NativeAngle;
                        slot.fields["speed"] = subterror.Speed;
                        slot.fields["z_fixed"] = subterror.ZFixed;
                        slot.fields["anim_counter"] = pending ? 0 : subterror.Animation.RemainingUpdates;
                        slot.fields["anim_parameter"] = pending ? 0 : subterror.AnimationParameter;
                    }
                }
                if (enemy is GiantGhiniBoss giant)
                {
                    slot.fields["subid"] = giant.NativeSubId;
                    slot.fields["state"] = giant.NativeState;
                    slot.fields["counter1"] = giant.NativeCounter1;
                    slot.fields["counter2"] = giant.NativeCounter2;
                    slot.fields["angle"] = giant.NativeAngle;
                    slot.fields["z_fixed"] = giant.NativeZFixed;
                    slot.fields["visible"] = giant.NativeBodyVisible;
                    slot.fields["anim_counter"] = giant.InitializationPending ? 0 : giant.Animation.RemainingUpdates;
                    slot.fields["anim_parameter"] = giant.InitializationPending ? 0 : giant.AnimationParameter;
                }
                if (enemy is GiantGhiniChild child)
                {
                    slot.fields["state"] = child.NativeState;
                    slot.fields["counter1"] = child.NativeCounter;
                    slot.fields["angle"] = child.NativeAngle;
                    slot.fields["z_fixed"] = child.ZHigh * 256;
                    slot.fields["anim_counter"] = child.InitializationPending ? 0 : child.Animation.RemainingUpdates;
                    slot.fields["anim_parameter"] = child.InitializationPending ? 0 : child.AnimationParameter;
                }
                if (enemy is GohmaCharacter gohma)
                {
                    slot.fields["z_fixed"] = gohma.ZFixed;
                    if (gohma.EyeNativeState is int state)
                    {
                        slot.fields["state"] = state;
                        slot.fields["substate"] = gohma.EyeNativeSubstate;
                        slot.fields["counter1"] = gohma.Counter;
                        slot.fields["angle"] = gohma.EyeNativeAngle;
                    }
                }
                if (enemy is GohmaGelCharacter gohmaGel)
                {
                    if (gohmaGel.NativeState is int state) slot.fields["state"] = state;
                    slot.fields["angle"] = gohmaGel.NativeAngle;
                    slot.fields["counter1"] = gohmaGel.NativeCounter1;
                    slot.fields["stun_counter"] = gohmaGel.StunCounter;
                    slot.fields["z_fixed"] = gohmaGel.ZFixed;
                }
                if (enemy is WizzrobeCharacter wizzrobe)
                {
                    slot.fields["state"] = wizzrobe.State;
                    slot.fields["substate"] = wizzrobe.SwitchHookSubstate;
                    slot.fields["counter1"] = wizzrobe.Counter1;
                    slot.fields["counter2"] = wizzrobe.Counter2;
                    slot.fields["angle"] = wizzrobe.Angle;
                    slot.fields["speed"] = wizzrobe.Speed;
                    slot.fields["z_fixed"] = wizzrobe.ZFixed;
                    slot.fields["stun_counter"] = wizzrobe.StunCounter;
                    if (wizzrobe.Record.SubId == 1) slot.fields["var30"] = wizzrobe.Reservation;
                }
                if (enemy is WhispCharacter whisp)
                {
                    slot.fields["state"] = whisp.Initialized ? whisp.TransformationState : 0;
                    slot.fields["counter1"] = whisp.Counter1;
                    slot.fields["angle"] = whisp.Angle;
                }
                if (enemy is RollingSpikeCharacter rollingSpike)
                    slot.fields["state"] = rollingSpike.NativeState;
                if (enemy is CarryableBossCharacter carryable)
                {
                    slot.fields["state"] = carryable.State;
                    slot.fields["substate"] = carryable.Substate;
                    slot.fields["z_fixed"] = carryable.ZFixed;
                }
                if (enemy is PincerCharacter pincer)
                {
                    slot.fields["state"] = pincer.State;
                    slot.fields["counter1"] = pincer.Counter1;
                    slot.fields["angle"] = pincer.Angle;
                    slot.fields["speed"] = pincer.Speed;
                    slot.fields["z_fixed"] = pincer.ZFixed;
                    slot.fields["var33"] = pincer.Extended;
                    slot.fields["stun_counter"] = pincer.StunCounter;
                    slot.fields["anim_counter"] = pincer.InitializationPending ? 0 : pincer.Animation.RemainingUpdates;
                    slot.fields["anim_parameter"] = pincer.InitializationPending ? 0 : pincer.AnimationParameter;
                }
                if (enemy is ArmosCharacter armos)
                {
                    slot.fields["state"] = (int)armos.State;
                    slot.fields["counter1"] = armos.Counter;
                    slot.fields["angle"] = armos.Angle;
                    slot.fields["speed"] = armos.InitializationPending ? 0 : armos.SpeedRaw;
                    // armos_uninitialized selects the live palette for the
                    // spawned $80 form, then shows $82 while activating and
                    // $c2 once its movement/collision handler is active.
                    if (!armos.InitializationPending && armos.Visible &&
                        armos.State is ArmosState.Flickering or ArmosState.ChoosingDirection or ArmosState.Moving)
                    {
                        slot.fields["visible_flags"] = 0x80 | (armos.State == ArmosState.Flickering ? 0 : 0x40) |
                            ObjectDrawPriority.ToVisibleBucket(armos.ZIndex);
                        if (armos.NativeRenderOamFlags(0x1d,0) is int armosPalette)
                            slot.fields["oam_flags"] = armosPalette;
                    }
                }
                if (enemy is TektiteCharacter tektite)
                {
                    slot.fields["state"] = (int)tektite.State;
                    slot.fields["substate"] = tektite.SwitchHookSubstate;
                    slot.fields["counter1"] = tektite.Counter1;
                    slot.fields["counter2"] = tektite.Counter2;
                    slot.fields["angle"] = tektite.Angle;
                    slot.fields["speed"] = tektite.NativeSpeed;
                    slot.fields["z_fixed"] = tektite.ZFixed;
                    slot.fields["speed_z"] = tektite.SpeedZ;
                    slot.fields["var30"] = tektite.Gravity;
                    slot.fields["var31"] = tektite.NativeMinimumWait;
                    if (!tektite.InitializationPending &&
                        tektite.State is TektiteState.Waiting or TektiteState.Crouching or TektiteState.Ready or TektiteState.Leaping or TektiteState.SwitchHook)
                        slot.fields["visible_flags"] = tektite.NativeVisibleFlags;
                }
                if (enemy is WaterTektiteCharacter waterTektite)
                {
                    slot.fields["state"] = waterTektite.State;
                    if (!waterTektite.InitializationPending)
                    {
                        slot.fields["counter1"] = waterTektite.Counter;
                        if (waterTektite.State == 8)
                        {
                            slot.fields["angle"] = waterTektite.Angle;
                            slot.fields["speed"] = waterTektite.Speed;
                        }
                        slot.fields["visible_flags"] = (int)waterTektite.NativeVisibleFlags;
                    }
                }
                if (enemy is CheepCheepCharacter cheep)
                {
                    slot.fields["state"] = cheep.State;
                    slot.fields["var03"] = cheep.NativeTravelCounter;
                    slot.fields["counter1"] = cheep.Counter;
                    slot.fields["angle"] = cheep.Angle;
                    slot.fields["direction"] = cheep.State == 0 ? 0 : cheep.AnimationIndex;
                    slot.fields["speed"] = cheep.NativeSpeed;
                    slot.fields["anim_counter"] = cheep.State == 0 ? 0 : cheep.Animation.RemainingUpdates;
                    slot.fields["anim_parameter"] = cheep.State == 0 ? 0 : cheep.AnimationParameter;
                }
                if (enemy is CrowCharacter crow)
                {
                    slot.fields["state"] = crow.SourceState;
                    slot.fields["counter1"] = crow.Counter1;
                    slot.fields["counter2"] = crow.Counter2;
                    slot.fields["angle"] = crow.Angle;
                    slot.fields["z_fixed"] = crow.ZFixed;
                    slot.fields["stun_counter"] = crow.StunCounter;
                    slot.fields["diagnostic_var3d"] = crow.NativeInitRandom;
                    slot.fields["anim_counter"] = crow.SourceState == 0 ? 0 : crow.Animation.RemainingUpdates;
                    slot.fields["anim_parameter"] = crow.SourceState == 0 ? 0 : crow.Animation.CurrentParameter;
                }
                if (enemy is SparkCharacter spark)
                {
                    slot.fields["state"] = spark.NativeState;
                    slot.fields["angle"] = spark.Angle;
                    slot.fields["anim_counter"] = spark.Animation.RemainingUpdates;
                    slot.fields["anim_parameter"] = spark.AnimationParameter;
                }
                if (enemy is FacadeCharacter facade)
                {
                    slot.fields["state"] = facade.State;
                    slot.fields["substate"] = facade.Substate;
                    slot.fields["var03"] = facade.Attack;
                    slot.fields["counter1"] = facade.Counter;
                    slot.fields["var30"] = facade.BeetleCount;
                    slot.fields["anim_counter"] = facade.Animation.RemainingUpdates;
                    slot.fields["anim_parameter"] = facade.AnimationParameter;
                }
                if (enemy is ThwompCharacter thwomp)
                {
                    slot.fields["state"] = thwomp.NativeState;
                    slot.fields["angle"] = thwomp.NativeAngle;
                    slot.fields["anim_counter"] = thwomp.Animation.RemainingUpdates;
                    slot.fields["anim_parameter"] = thwomp.AnimationParameter;
                }
                if (enemy is LikeLikeCharacter likeLike)
                {
                    slot.fields["state"] = likeLike.State;
                    slot.fields["counter1"] = likeLike.Counter1;
                    slot.fields["counter2"] = likeLike.Counter2;
                    slot.fields["angle"] = likeLike.Angle;
                    slot.fields["z_fixed"] = likeLike.ZFixed;
                    slot.fields["anim_counter"] = likeLike.Animation.RemainingUpdates;
                    slot.fields["anim_parameter"] = likeLike.AnimationParameter;
                    slot.fields["stun_counter"] = likeLike.StunCounter;
                    slot.fields["hit_pending"] = likeLike.PendingHit;
                }
                if (enemy is PeahatCharacter peahat)
                {
                    slot.fields["state"] = (int)peahat.State;
                    slot.fields["counter1"] = peahat.Counter;
                    slot.fields["angle"] = peahat.Angle;
                    slot.fields["speed"] = peahat.NativeSpeed;
                    slot.fields["z_fixed"] = peahat.ZFixed;
                    slot.fields["anim_counter"] = peahat.Animation.RemainingUpdates;
                    slot.fields["anim_parameter"] = peahat.AnimationParameter;
                    if (!peahat.InitializationPending)
                        slot.fields["visible_flags"] = peahat.NativeVisibleFlags;
                }
                if (enemy is WallmasterCharacter wallmaster)
                {
                    slot.fields["state"] = (int)wallmaster.State;
                    slot.fields["counter1"] = wallmaster.Counter;
                    slot.fields["z_fixed"] = wallmaster.ZFixed;
                    if (!wallmaster.GaleCollisionDisabled && wallmaster.NativeVisibleFlags is int wallmasterDraw)
                        slot.fields["visible_flags"] = wallmasterDraw;
                }
                if (enemy is FloormasterCharacter hand)
                {
                    slot.fields["state"] = hand.State;
                    slot.fields["counter1"] = hand.Counter;
                    slot.fields["angle"] = hand.Angle;
                    slot.fields["speed"] = hand.Speed;
                    slot.fields["z_fixed"] = hand.ZFixed;
                    slot.fields["anim_counter"] = hand.Animation.RemainingUpdates;
                    slot.fields["anim_parameter"] = hand.AnimationParameter;
                    slot.fields["stun_counter"] = hand.StunCounter;
                    if (hand.Record.SubId == 0)
                    {
                        slot.fields["var30"] = hand.LiveChildren;
                        slot.fields["var33"] = hand.RemainingChildren;
                    }
                }
                if (enemy is AquamentusCharacter aquamentus)
                {
                    slot.fields["state"] = aquamentus.State;
                    slot.fields["counter1"] = aquamentus.Counter;
                    slot.fields["counter2"] = aquamentus.Counter2;
                    slot.fields["angle"] = aquamentus.Angle;
                    slot.fields["speed"] = aquamentus.Speed;
                    slot.fields["z_fixed"] = aquamentus.ZFixed;
                    slot.fields["anim_counter"] = aquamentus.Animation.RemainingUpdates;
                    slot.fields["anim_parameter"] = aquamentus.AnimationParameter;
                }
                if (enemy is SpinyBeetleCharacter spiny)
                {
                    // The covered parent still collides while its own sprite is hidden.
                    slot.fields["visible"] = spiny.Visible && spiny.ParentVisible;
                    slot.fields["state"] = (int)spiny.State;
                    slot.fields["counter1"] = spiny.Counter1;
                    slot.fields["angle"] = spiny.Angle;
                    if (!spiny.InitializationPending && !spiny.IsDead && !spiny.IsFallingIntoHole && !spiny.GaleCollisionDisabled)
                        slot.fields["visible_flags"] = spiny.NativeParentVisibleFlags;
                }
                if (enemy is DodongoCharacter dodongo)
                {
                    slot.fields["direction"] = dodongo.Direction;
                    slot.fields["angle"] = dodongo.Angle;
                    slot.fields["counter1"] = dodongo.Counter;
                    slot.fields["counter2"] = dodongo.Counter2;
                    slot.fields["var33"] = dodongo.Lives;
                }
                // These shared source handlers retain the actual standard
                // initialization draw. Other owners may reuse $3d later.
                if (enemy.NativeStandardRandom is byte seed)
                {
                    slot.fields["diagnostic_var3d"] = seed;
                    if (enemy is KeeseCharacter or TektiteCharacter or ZolCharacter or WaterTektiteCharacter or
                        GopongaFlowerCharacter or GhiniCharacter or TargetGhiniCharacter)
                        slot.fields["var3d"] = (int)seed;
                }
                // enemyStandardUpdate owns the signed velocity and stun countdown;
                // each Ghini variant retains these live registers independently of draw height.
                if (enemy is GhiniCharacter ghini)
                {
                    slot.fields["speed_z"] = ghini.SpeedZ;
                    slot.fields["stun_counter"] = ghini.StunCounter;
                }
                if (enemy is TargetGhiniCharacter targetGhini)
                {
                    slot.fields["speed_z"] = targetGhini.SpeedZ;
                    slot.fields["stun_counter"] = targetGhini.StunCounter;
                }
                if (enemy is RopeCharacter rope)
                {
                    slot.fields["state"] = rope.NativeState;
                    slot.fields["counter1"] = rope.Counter;
                    slot.fields["counter2"] = rope.Cooldown;
                    slot.fields["angle"] = rope.Angle;
                    slot.fields["direction"] = rope.NativeDirection;
                    slot.fields["speed"] = rope.SpeedRaw;
                    slot.fields["z_fixed"] = rope.ZFixed;
                    slot.fields["stun_counter"] = rope.StunCounter;
                    if (rope.NativeVerticalSpeedApplicable) slot.fields["speed_z"] = rope.SpeedZ;
                    if (rope.NativeScentCounterApplicable) slot.fields["var3d"] = rope.ScentAttractionCounter;
                }
                if (enemy is ArrowMoblinCharacter moblin)
                {
                    slot.fields["state"] = (int)moblin.State;
                    slot.fields["angle"] = moblin.Angle;
                    slot.fields["speed"] = moblin.NativeSpeed;
                    slot.fields["counter1"] = moblin.Counter;
                    slot.fields["stun_counter"] = moblin.StunCounter;
                    slot.fields["var30"] = moblin.MoveCycles;
                    slot.fields["z_fixed"] = moblin.ZFixed;
                    slot.fields["speed_z"] = moblin.SpeedZ;
                    if (!moblin.InitializationPending) slot.fields["var3d"] = moblin.ScentAttractionCounter;
                }
                if (enemy is OctorokCharacter octorok)
                {
                    slot.fields["id"] = octorok.Record.Id;
                    slot.fields["subid"] = octorok.Record.SubId;
                    slot.fields["state"] = (int)octorok.State;
                    slot.fields["angle"] = octorok.Angle;
                    slot.fields["counter1"] = octorok.Counter1;
                    slot.fields["speed"] = octorok.NativeSpeedRaw;
                    slot.fields["stun_counter"] = octorok.StunCounter;
                    slot.fields["var30"] = octorok.WalkCounter;
                    // scent handling owns the current var3d after standard initialization.
                    if (!octorok.InitializationPending)
                    {
                        slot.fields["var3d"] = octorok.ScentAttractionCounter;
                        slot.fields["var32"] = octorok.Record.CounterMask;
                    }
                }
                // These source handlers leave the initialized OAM palette
                // to the shared updateEnemies status tail; each actor uses
                // that same live palette selection for its rendered sprite.
                if (!enemy.InitializationPending && enemy.Visible &&
                    slot.fields.TryGetValue("id",out var renderId) && renderId is int nativeRenderId &&
                    slot.fields.TryGetValue("subid",out var renderSub) && renderSub is int nativeRenderSub &&
                    (nativeRenderId is (
                        // Source handlers do not write Enemy.oamFlags/Backup:
                        // ordinary common enemies retain the descriptor + status tail.
                        0x08 or 0x09 or 0x0a or 0x0b or 0x0c or 0x0e or
                        0x10 or 0x12 or 0x13 or 0x14 or 0x15 or 0x16 or 0x17 or 0x18 or 0x19 or
                        0x1a or 0x1b or 0x20 or 0x21 or 0x22 or 0x23 or 0x24 or 0x25 or
                        0x28 or 0x2c or 0x2d or 0x2f or 0x30 or 0x31 or 0x33 or 0x34 or 0x35 or
                        0x3a or 0x3d or 0x3e or 0x40 or 0x41 or 0x43 or 0x49 or 0x4a or 0x4d or 0x4e or 0x4f or
                        0x52 or 0x58 or 0x5f or 0x75) ||
                    OracleAssetPack.GameFor(enemy.AssetRoot) == OracleGame.Ages && nativeRenderId is
                        (0x1c or 0x3c or 0x3f or 0x42 or 0x54 or 0x55 or 0x62 or 0x63 or 0x70 or 0x71 or 0x72 or 0x73 or 0x7a)) &&
                    enemy.NativeRenderOamFlags(nativeRenderId,nativeRenderSub) is int renderFlags)
                    slot.fields["oam_flags"] = renderFlags;
                // The native child tile and guard patrol subtypes retain
                // the admitted parent's graphics attributes; actual class
                // rendering owns the palette and the source bank is base 0.
                if (!enemy.InitializationPending && enemy.Visible &&
                    (enemy is FlyingTileCharacter && enemy.NativeRenderOamFlags(0x52,0) is int tilePalette))
                    slot.fields.TryAdd("oam_flags",tilePalette);
                if (!enemy.InitializationPending && enemy.Visible &&
                    (enemy is AmbiGuardCharacter && enemy.NativeRenderOamFlags(0x54,0) is int guardPalette))
                    slot.fields.TryAdd("oam_flags",guardPalette);
                // Actual source objectSetVisiblec2 (archers/Moldorm body)
                // and objectSetVisible82 (Whisp/Moldorm spawner). Native
                // draw priority and terrain effects remain renderer-owned.
                if (enemy is SpinyBeetleCoverCharacter { NativeAttached:true, Visible:true } cover &&
                    // enemyCode58 dispatches state8 on JUST_HIT, and
                    // retains its preceding priority through stun returns.
                    cover.ZIndex is ObjectDrawPriority.FixedHighPriorityZIndex or ObjectDrawPriority.InFrontOfLinkZIndex or ObjectDrawPriority.BehindLinkZIndex or ObjectDrawPriority.FixedLowPriorityZIndex)
                {
                    slot.fields["state"] = 8; // actual attached cover lifecycle
                    slot.fields["visible_flags"] = 0x80 | ObjectDrawPriority.ToVisibleBucket(cover.ZIndex);
                    slot.fields["oam_flags"] = cover.NativeCoverOamFlags;
                }
                if (!enemy.InitializationPending && enemy.Visible && !enemy.IsFallingIntoHole && !enemy.GaleCollisionDisabled &&
                    enemy.ZIndex is ObjectDrawPriority.FixedHighPriorityZIndex or ObjectDrawPriority.InFrontOfLinkZIndex or ObjectDrawPriority.BehindLinkZIndex or ObjectDrawPriority.FixedLowPriorityZIndex &&
                    enemy is (ArrowMoblinCharacter or MoldormCharacter or MoldormTailCharacter or MoldormSpawnerCharacter or WhispCharacter or
                        RopeCharacter or LikeLikeCharacter or GibdoCharacter or BubbleCharacter or WizzrobeCharacter or
                        FlyingTileCharacter or SpikedBeetleCharacter or PolsVoiceCharacter or SwordEnemyCharacter or CrowCharacter or
                        OctorokCharacter or RiverZoraCharacter or CandleCharacter or HardhatBeetleCharacter or BuzzBlobCharacter or
                        AmbiGuardCharacter or BladeTrapCharacter or GelCharacter or FloormasterCharacter or BeamosCharacter or ArmMimicCharacter { Record.Id: 0x4e } or
                        BoomerangMoblinCharacter or SandCrabCharacter or GopongaFlowerCharacter or CheepCheepCharacter or VireCharacter or
                        ShadowHagBug or ShadowHagBoss or ArmosWarriorActor))
                {
                    if (enemy is not WhispCharacter { TransformationState: not 8 })
                    {
                        bool terrainEffects = enemy is ITerrainShadowSource { TerrainShadowZHigh: not null };
                        slot.fields["visible_flags"] = 0x80 | (terrainEffects ? 0x40 : 0) |
                            ObjectDrawPriority.ToVisibleBucket(enemy.ZIndex);
                    }
                }
                // These source handlers select a fixed visibility bucket
                // and use objectSetInvisible / bit7 only for later hides.
                // The beetle's parent sprite is distinct from its cover.
                if (!enemy.InitializationPending && enemy.Visible && !enemy.IsDead &&
                    !enemy.IsFallingIntoHole && !enemy.GaleCollisionDisabled)
                {
                    if (enemy is ThwompCharacter thwompDraw)
                        slot.fields.TryAdd("visible_flags",(thwompDraw.Small ? 0xc0 : 0x80) |
                            ObjectDrawPriority.ToVisibleBucket(enemy.ZIndex));
                    if (enemy is PodobooTowerCharacter)
                        slot.fields.TryAdd("visible_flags",0x80 | ObjectDrawPriority.ToVisibleBucket(enemy.ZIndex));
                    if (enemy is GiantGhiniChild)
                        slot.fields.TryAdd("visible_flags",0xc0 | ObjectDrawPriority.ToVisibleBucket(enemy.ZIndex));
                    if (enemy is SparkCharacter or GiantGhiniBoss { NativeBodyVisible:true })
                        slot.fields.TryAdd("visible_flags", 0x80 | ObjectDrawPriority.ToVisibleBucket(enemy.ZIndex));
                    if (enemy is LeeverCharacter or BariCharacter or SubterrorBoss ||
                        enemy is SpinyBeetleCharacter { ParentVisible:true, State:not SpinyBeetleState.CoveredWaiting })
                        slot.fields.TryAdd("visible_flags", 0xc0 | ObjectDrawPriority.ToVisibleBucket(enemy.ZIndex));
                }
                // ghini.s state0 sets c1; the spawn flicker changes bit7
                // only. The real sprite's priority remains in front of Link.
                if (enemy is (GhiniCharacter or TargetGhiniCharacter) &&
                    !enemy.InitializationPending && !enemy.IsDead && !enemy.GaleCollisionDisabled)
                    slot.fields.TryAdd("visible_flags", (enemy.Visible ? 0x80 : 0) | 0x40 |
                        ObjectDrawPriority.ToVisibleBucket(enemy.ZIndex));
                if (enemy is GelCharacter { InitializationPending:false,Visible:true } gelDraw &&
                    !gelDraw.IsFallingIntoHole && !gelDraw.GaleCollisionDisabled)
                    slot.fields["visible_flags"] = gelDraw.NativeVisibleFlags;
                // objectMimicBgTile selects the actual cover texture bank
                // and palette, which persist through hit and stun dispatch.
                if (enemy is SpinyBeetleCoverCharacter { InitializationPending:false,Visible:true } mimickedCover)
                    slot.fields["oam_flags"] = mimickedCover.NativeCoverOamFlags;
                if (enemy.NativeHoleFallCounter is int hazardCounter)
                {
                    // ecom_checkHazards disables collisions and advances the
                    // sucked-in animation, but never changes the existing
                    // visibility/terrain byte before deleting the enemy.
                    if (enemy is RopeCharacter or ArrowMoblinCharacter or HardhatBeetleCharacter &&
                        !enemy.InitializationPending && enemy.Visible && !enemy.IsDead && !enemy.GaleCollisionDisabled &&
                        enemy.ZIndex is ObjectDrawPriority.FixedHighPriorityZIndex or ObjectDrawPriority.InFrontOfLinkZIndex or
                            ObjectDrawPriority.BehindLinkZIndex or ObjectDrawPriority.FixedLowPriorityZIndex)
                        slot.fields.TryAdd("visible_flags",0xc0 | ObjectDrawPriority.ToVisibleBucket(enemy.ZIndex));
                    slot.fields["counter1"] = hazardCounter;
                    slot.fields["counter2"] = enemy.NativeHoleFallAnimationFlag;
                }
                if (actor is INativeGaleMotionSource { NativeGaleMotion: { } gale })
                {
                    // collisionEffect29 transfers physical state to the shared
                    // Gale controller until the enemy leaves the camera window.
                    SetPosition(slot, gale.PrecisePosition);
                    slot.fields["state"] = 5;
                    slot.fields["counter2"] = gale.Counter;
                    slot.fields["angle"] = gale.Angle;
                    slot.fields["z_fixed"] = gale.ZFixed;
                    slot.fields["speed_z"] = gale.SpeedZ;
                    slot.fields["speed"] = 5;
                }
            }),
            ["part"] = Pages(0, 16, 0xc0, (i, slot) =>
            {
                var actor = entities.PartSlots.Resolve(i);
                slot.occupied = actor is not null;
                slot.owner = actor?.GetType().Name;
                if (actor is null) return;
                if (entities.PartSlots.NativeEnabledKnown(i)) slot.fields["enabled"] = Byte(slot, 0);
                if (actor.PresentationNode is ZoraFireProjectile fire)
                {
                    // Both fire handlers use ecom_spawnProjectile; the
                    // actual source part type and subtype select its aim.
                    slot.fields["id"] = fire.PartId;
                    slot.fields["subid"] = fire.SubId;
                    slot.fields["state"] = fire.State;
                    slot.fields["counter1"] = fire.Counter;
                    slot.fields["angle"] = fire.Angle;
                    slot.fields["visible"] = fire.Visible;
                    slot.fields["visible_flags"] = fire.NativeVisibleFlags;
                    if (fire.State != 0 && fire.Visible)
                        slot.fields["oam_flags"] = fire.NativeRenderOamFlags;
                }
                else if (actor.PresentationNode is BeamosBeamPart beam)
                {
                    // beamos.s calls ecom_spawnProjectile; the source
                    // counter1 low bit selects the actual segment subtype.
                    slot.fields["id"] = 0x29;
                    slot.fields["subid"] = beam.SubId;
                    slot.fields["state"] = beam.State;
                    slot.fields["counter1"] = beam.Counter;
                    slot.fields["angle"] = beam.Angle;
                    slot.fields["visible"] = beam.Visible;
                    slot.fields["visible_flags"] = beam.NativeVisibleFlags;
                    if (beam.State != 0 && beam.Visible)
                        slot.fields["oam_flags"] = beam.NativeRenderOamFlags;
                    SetPosition(slot, beam.NativePrecisePosition);
                }
                else if (actor.PresentationNode is StalfosBoneProjectile bone)
                {
                    // stalfos_state0c calls ecom_spawnProjectile with $1c.
                    slot.fields["id"] = 0x1c;
                    slot.fields["subid"] = 0; // source ecom_spawnProjectile allocates a cleared subtype.
                    slot.fields["visible"] = bone.Visible;
                    slot.fields["visible_flags"] = bone.NativeVisibleFlags;
                    if (bone.State != HostileProjectileState.Initializing && bone.Visible)
                        slot.fields["oam_flags"] = bone.NativeRenderOamFlags;
                    slot.fields["state"] = bone.State == HostileProjectileState.Bouncing ? 2 : (int)bone.State;
                    slot.fields["counter1"] = bone.Counter;
                }
                else if(actor.PresentationNode is ShootingGalleryBall ball)
                {
                    slot.fields["id"]=0x38;
                    slot.fields["subid"]=0;
                    slot.fields["state"]=ball.NativeState;
                    slot.fields["angle"]=ball.NativeAngle;
                    slot.fields["speed"]=ball.Speed;
                    slot.fields["counter1"]=ball.CollisionCounter;
                    slot.fields["visible"]=ball.NativeState!=0;
                    slot.fields["visible_flags"]=ball.NativeVisibleFlags;
                    if (ball.NativeState != 0 && (ball.NativeVisibleFlags & 0x80) != 0)
                        slot.fields["oam_flags"]=ball.NativeRenderOamFlags;
                    if(ball.NativeState<3)
                    {
                        slot.fields["hit_pending"]=ball.State==ShootingGalleryBallState.DeflectionPending;
                    }
                    SetPosition(slot,ball.PrecisePosition);
                }
                else if (actor is GoronBombRoomEntity waveSpawner)
                {
                    // The wave controller and the actual children use the
                    // same native part ID but have distinct allocated subids.
                    slot.fields["id"] = 0x49;
                    slot.fields["subid"] = waveSpawner.NativeSubId;
                    if (waveSpawner.NativeSubId == 0xff)
                        slot.fields["state"] = waveSpawner.State;
                    else if (waveSpawner.State != 0 && waveSpawner.Node.Visible)
                    {
                        slot.fields["visible"] = true;
                        if (waveSpawner.NativeVisibleFlags is int flags) slot.fields["visible_flags"] = flags;
                        slot.fields["oam_flags"] = waveSpawner.NativeRenderOamFlags;
                    }
                    if (waveSpawner.State == 5 && !waveSpawner.Finished)
                    {
                        slot.fields["counter1"] = waveSpawner.Wave;
                        slot.fields["var30"] = waveSpawner.Counter;
                        slot.fields["var35"] = waveSpawner.NativeWaveCount;
                    }
                }
                else if (actor is VolcanoRockRoomEntity && actor.PresentationNode is VolcanoRock volcanoRock)
                {
                    // Ages volcanoHandler, Seasons smallVolcano and Facade's
                    // ecom_spawnProjectile all allocate actual PART $11.
                    slot.fields["id"] = 0x11;
                    slot.fields["subid"] = (int)volcanoRock.Kind;
                    slot.fields["state"] = volcanoRock.State;
                    SetPosition(slot, volcanoRock.Position);
                    if (volcanoRock.State != 0)
                    {
                        slot.fields["angle"] = volcanoRock.Angle;
                        slot.fields["speed"] = volcanoRock.Speed;
                        slot.fields["z_fixed"] = volcanoRock.ZFixed;
                        slot.fields["speed_z"] = volcanoRock.SpeedZ;
                        slot.fields["visible"] = volcanoRock.Visible;
                        if (volcanoRock.Visible)
                        {
                            slot.fields["visible_flags"] = volcanoRock.NativeRenderVisibleFlags;
                            slot.fields["oam_flags"] = volcanoRock.NativeRenderOamFlags;
                        }
                        if (volcanoRock.Kind == VolcanoRockKind.Falling && volcanoRock.State == 2)
                            slot.fields["counter1"] = volcanoRock.Counter;
                    }
                }
                else if (actor.PresentationNode is FallingBoulder fallingBoulder)
                {
                    slot.fields["id"] = 0x45;
                    slot.fields["subid"] = fallingBoulder.SubId;
                    slot.fields["state"] = fallingBoulder.State;
                    slot.fields["visible_flags"] = fallingBoulder.NativeVisibleFlags;
                    if (fallingBoulder.State != 0 && fallingBoulder.Visible)
                        slot.fields["oam_flags"] = fallingBoulder.NativeRenderOamFlags;
                    slot.fields["x_fixed"] = fallingBoulder.FixedPosition.XFixed;
                    slot.fields["y_fixed"] = fallingBoulder.FixedPosition.YFixed;
                    if (fallingBoulder.State != 0)
                    {
                        if (fallingBoulder.State == 1)
                            slot.fields["counter1"] = fallingBoulder.Counter;
                        slot.fields["speed"] = FallingBoulder.PlanarSpeed;
                        slot.fields["var30"] = (int)fallingBoulder.NativeOrigin.Y;
                        slot.fields["var31"] = (int)fallingBoulder.NativeOrigin.X;
                        slot.fields["z_fixed"] = fallingBoulder.ZFixed;
                        slot.fields["visible"] = fallingBoulder.Visible;
                        if (fallingBoulder.State == 2)
                        {
                            slot.fields["angle"] = fallingBoulder.Angle;
                            slot.fields["speed_z"] = fallingBoulder.SpeedZ;
                        }
                    }
                }
                else if (actor is DungeonSwitchRoomEntity dungeonSwitch)
                {
                    slot.fields["id"] = PartId.Switch;
                    slot.fields["subid"] = dungeonSwitch.SwitchMask;
                    slot.fields["state"] = dungeonSwitch.NativeInitialized ? 1 : 0;
                    SetPosition(slot, dungeonSwitch.Position);
                    if (dungeonSwitch.NativeInitialized)
                    {
                        slot.fields["z_fixed"] = dungeonSwitch.CollisionZ << 8;
                        slot.fields["var30"] = dungeonSwitch.PackedPosition;
                        slot.fields["hit_pending"] = dungeonSwitch.NativeHitPending;
                        slot.fields["invincibility_counter"] = dungeonSwitch.NativeInvincibility;
                        slot.fields["collision_radius_x"] = dungeonSwitch.NativeCollisionRadii.X;
                        slot.fields["collision_radius_y"] = dungeonSwitch.NativeCollisionRadii.Y;
                    }
                }
                else if (actor is MoonlitGrottoCrystalRoomEntity crystal)
                {
                    slot.fields["id"] = MoonlitGrottoCrystalRoomEntity.NativePartId;
                    slot.fields["subid"] = crystal.SwitchMask;
                    slot.fields["state"] = crystal.NativeInitialized ? 1 : 0;
                    SetPosition(slot, crystal.Position);
                    if (crystal.NativeInitialized)
                    {
                        slot.fields["visible"] = crystal.Visible;
                        slot.fields["visible_flags"] = crystal.NativeVisibleFlags;
                        if (crystal.Visible) slot.fields["oam_flags"] = crystal.NativeRenderOamFlags;
                        slot.fields["collision_type"] = crystal.NativeCollisionType;
                        slot.fields["collision_mode"] = MoonlitGrottoCrystalRoomEntity.NativeCollisionMode;
                        slot.fields["collision_radius_y"] = crystal.NativeCollisionRadii.Y;
                        slot.fields["collision_radius_x"] = crystal.NativeCollisionRadii.X;
                        slot.fields["hit_pending"] = crystal.BreakPending;
                    }
                }
                else if (actor is DungeonOrbRoomEntity orb)
                {
                    slot.fields["id"] = PartId.Orb;
                    // Retain original placement subtype, not a reconstruction
                    // from the mask (the source masks off its upper bits).
                    if (orb.NativeSubId is int subid)
                        slot.fields["subid"] = subid;
                    slot.fields["state"] = orb.Initialized ? 1 : 0;
                    SetPosition(slot, orb.Position);
                    if (orb.Initialized)
                    {
                        slot.fields["var03"] = orb.ToggleMask;
                        slot.fields["visible"] = orb.Visible;
                        slot.fields["visible_flags"] = orb.NativeVisibleFlags;
                        // The source writes both palette registers on state
                        // zero and every actual toggle, from the same owner.
                        slot.fields["oam_flags"] = orb.Palette;
                        slot.fields["oam_flags_backup"] = orb.Palette;
                    }
                }
                else if (actor.PresentationNode is CandleFlame flame)
                {
                    slot.fields["id"] = PartId.CandleFlame;
                    // ecom_spawnProjectile fills ID and its parent on a
                    // cleared PART page; the flame has no subtype variants.
                    slot.fields["subid"] = 0;
                    slot.fields["state"] = flame.State;
                    if (flame.State != 0)
                    {
                        SetPosition(slot, flame.Position);
                        slot.fields["z_fixed"] = flame.ZHigh << 8;
                        slot.fields["visible"] = flame.Visible;
                        slot.fields["visible_flags"] = (flame.Visible ? 0x80 : 0) | ObjectDrawPriority.ToVisibleBucket(flame.ZIndex);
                        if (flame.Visible) slot.fields["oam_flags"] = flame.NativeRenderOamFlags;
                        slot.fields["anim_counter"] = flame.AnimationCounter;
                        slot.fields["anim_parameter"] = flame.AnimationParameter;
                    }
                }
                else if (actor is WallArrowShooterRoomEntity shooter)
                {
                    slot.fields["id"] = PartId.WallArrowShooter;
                    slot.fields["subid"] = shooter.SubId;
                    slot.fields["state"] = shooter.State;
                    slot.fields["counter1"] = shooter.Counter;
                    slot.fields["angle"] = shooter.Angle;
                    slot.fields["visible"] = shooter.Visible;
                    SetPosition(slot, shooter.Position);
                }
                else if (actor is RotatableSeedThingRoomEntity reflector)
                {
                    slot.fields["id"] = PartId.RotatableSeedThing;
                    slot.fields["subid"] = reflector.NativeSubId;
                    slot.fields["state"] = reflector.Initialized ? 1 : 0;
                    if ((reflector.NativeSubId & 3) == 2)
                        slot.fields["var03"] = reflector.ToggleMask;
                    slot.fields["visible"] = reflector.Visible;
                    SetPosition(slot, reflector.Position);
                    if (reflector.NativePropertiesLoaded)
                    {
                        slot.fields["visible_flags"] = reflector.NativeVisibleFlags;
                        if (reflector.Visible) slot.fields["oam_flags"] = reflector.NativeRenderOamFlags;
                        slot.fields["direction"] = reflector.Orientation;
                        slot.fields["anim_parameter"] = reflector.SeedBounceOrientation;
                        slot.fields["collision_radius_y"] = (int)reflector.CollisionRadii.Y;
                        slot.fields["collision_radius_x"] = (int)reflector.CollisionRadii.X;
                        slot.fields["var31"] = unchecked((byte)reflector.NativeRotationStep);
                        if ((reflector.NativeSubId & 3) == 0)
                        {
                            slot.fields["counter1"] = reflector.Counter;
                            slot.fields["var30"] = reflector.NativePeriod;
                        }
                        else if (reflector.Initialized)
                        {
                            slot.fields["var32"] = reflector.NativeMaskedTrigger;
                            slot.fields["related_obj2"] = reflector.NativeTriggerSourceAddress;
                        }
                    }
                }
                else if (actor is SeedReflectorChildRoomEntity reflectorChild)
                {
                    slot.fields["id"] = PartId.RotatableSeedThing;
                    slot.fields["subid"] = 3;
                    slot.fields["state"] = reflectorChild.Initialized ? 1 : 0;
                    int parentIndex = entities.PartSlots.IndexOf(reflectorChild.Parent);
                    if (parentIndex >= 0)
                        slot.fields["related_obj1"] = 0xd0c0 + parentIndex * 0x100;
                    if (reflectorChild.Initialized)
                    {
                        slot.fields["z_fixed"] = reflectorChild.NativeZFixed;
                        SetPosition(slot, reflectorChild.Position);
                        slot.fields["visible"] = reflectorChild.Visible;
                        slot.fields["anim_parameter"] = reflectorChild.SeedBounceOrientation;
                        slot.fields["collision_radius_y"] = (int)reflectorChild.CollisionRadii.Y;
                        slot.fields["collision_radius_x"] = (int)reflectorChild.CollisionRadii.X;
                    }
                }
                else if (actor is KingMoblinBombRoomEntity { Node: KingMoblinBomb bomb })
                {
                    slot.fields["id"] = bomb.NativePartId;
                    slot.fields["subid"] = 0;
                    slot.fields["state"] = bomb.State;
                    slot.fields["angle"] = bomb.NativeAngle;
                    slot.fields["speed"] = bomb.NativeSpeed;
                    slot.fields["z_fixed"] = bomb.ZFixed;
                    SetPosition(slot, bomb.Position);
                    var bombParent = (EnemyCharacter?)bomb.Minion ?? bomb.Boss;
                    foreach (var binding in entities.EnemySlots.OccupiedSlots())
                        if (ReferenceEquals(binding.Entity.PresentationNode, bombParent))
                            slot.fields["related_obj1"] = 0xd080 + binding.Index * 0x100;
                    if (bomb.Minion is null)
                    {
                        slot.fields["counter1"] = bomb.Fuse;
                        slot.fields["counter2"] = bomb.Flashes;
                        if (bomb.State is >= 1 and <= 4)
                            slot.fields["var31"] = bomb.FlashLimit;
                        if (bomb.State == 3)
                            slot.fields["speed_z"] = bomb.SpeedZ;
                        if (bomb.State == 5)
                        {
                            slot.fields["var30"] = bomb.DamagedLink ? 1 : 0;
                            slot.fields["damage"] = bomb.NativeContactDamage;
                            // The large explosion only updates/consumes its
                            // geometry when the source frame parameter is
                            // nonzero. Its old radius on zero frames is idle.
                            if (bomb.Radius != 0)
                            {
                                slot.fields["collision_radius_y"] = bomb.Radius;
                                slot.fields["collision_radius_x"] = bomb.Radius;
                            }
                        }
                    }
                    else if (bomb.State is 1 or 2)
                        slot.fields["speed_z"] = bomb.SpeedZ;
                    else if (bomb.State == 3)
                    {
                        slot.fields["damage"] = bomb.NativeContactDamage;
                        slot.fields["collision_radius_y"] = bomb.Radius;
                        slot.fields["collision_radius_x"] = bomb.Radius;
                    }
                    if (bomb.Minion is not null && bomb.State != 0)
                    {
                        slot.fields["collision_type"] = bomb.NativeSmallBombCollisionType;
                        slot.fields["collision_mode"] = bomb.NativeSmallBombCollisionMode;
                    }
                    // state0 has not yet selected the physical visibility byte
                    // or published its initial graphics/animation.
                    if (bomb.State != 0)
                    {
                        slot.fields["visible"] = bomb.Visible;
                        slot.fields["visible_flags"] = bomb.NativeVisibleFlags;
                        if (bomb.Visible) slot.fields["oam_flags"] = bomb.NativePartOamFlags;
                        slot.fields["anim_counter"] = bomb.Animation.RemainingUpdates;
                        slot.fields["anim_parameter"] = bomb.AnimationParameter;
                        if (bomb.Animation.NativeAnimationPointer is int bombCursor)
                            slot.fields["animation_pointer"] = bombCursor;
                    }
                }
                else if (actor is BlueEnergyBeadRoomEntity bead)
                {
                    slot.fields["enabled"] = Byte(slot, 0);
                    slot.fields["id"] = PartId.BlueEnergyBead;
                    slot.fields["subid"] = 0;
                    slot.fields["var03"] = bead.Index;
                    slot.fields["state"] = bead.Initialized ? 1 : 0;
                    slot.fields["substate"] = bead.FlightActive ? 1 : 0;
                    slot.fields["counter1"] = (int)bead.Duration;
                    slot.fields["counter2"] = bead.Delay;
                    slot.fields["var30"] = bead.NativeCenterY;
                    slot.fields["var31"] = bead.NativeCenterX;
                    slot.fields["var32"] = bead.NativeSwirlDirection;
                    if (bead.Initialized)
                    {
                        slot.fields["angle"] = bead.NativeAngle;
                        slot.fields["speed"] = bead.NativeSpeed;
                    }
                    slot.fields["visible"] = bead.Visible;
                    slot.fields["visible_flags"] = bead.NativeVisibleFlags;
                    if (bead.Initialized && bead.Visible) slot.fields["oam_flags"] = bead.NativeRenderOamFlags;
                    slot.fields["direction"] = bead.NativeDirection;
                    slot.fields["anim_counter"] = bead.NativeAnimationCounter;
                    slot.fields["anim_parameter"] = bead.NativeAnimationParameter;
                    if (bead.NativeAnimationPointer is int cursor)
                        slot.fields["animation_pointer"] = cursor;
                    SetPosition(slot, bead.PrecisePosition);
                }
                else if (actor is SuctionPitRoomEntity sea)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(sea) ? 2 : 1;
                    slot.fields["id"] = 0x2e;
                    slot.fields["subid"] = 0;
                    slot.fields["state"] = sea.State;
                    slot.fields["counter1"] = sea.Counter;
                    slot.fields["visible"] = false;
                }
                else if (actor is BurningEnemyRoomEntity && actor.PresentationNode is BurningEnemyPart burn)
                {
                    // collisionEffects.s:createFlamePart and flame.s own this native producer and lifetime.
                    slot.fields["id"] = 0x12;
                    slot.fields["subid"] = 0;
                    slot.fields["state"] = burn.InitializationPending ? 0 : 1;
                    slot.fields["counter1"] = burn.Counter;
                    if (!burn.InitializationPending)
                    {
                        slot.fields["visible"] = burn.Visible;
                        slot.fields["visible_flags"] = burn.Visible ? 0x80 : 0;
                        if (burn.Visible) slot.fields["oam_flags"] = burn.NativeRenderOamFlags;
                    }
                }
                else if (actor is TingleBalloonPartRoomEntity balloon)
                {
                    slot.fields["id"] = PartId.TingleBalloon;
                    slot.fields["subid"] = 0;
                    slot.fields["state"] = balloon.State;
                    slot.fields["counter1"] = balloon.Counter;
                    slot.fields["counter2"] = balloon.State == 0 ? 0 : 0xff;
                    slot.fields["visible"] = balloon.Visible;
                    slot.fields["visible_flags"] = balloon.VisibleFlags;
                    if (balloon.State != 0 && balloon.Visible) slot.fields["oam_flags"] = balloon.NativeRenderOamFlags;
                    slot.fields["z_fixed"] = balloon.ZFixed;
                    slot.fields["anim_counter"] = balloon.AnimationCounter;
                    slot.fields["hit_pending"] = balloon.HitPending;
                    SetPosition(slot, balloon.Position);
                }
                else if (actor is LightableTorchRoomEntity torch)
                {
                    slot.fields["id"] = PartId.LightableTorch;
                    slot.fields["subid"] = torch.NativeSubId;
                    slot.fields["state"] = torch.NativeState;
                    slot.fields["counter1"] = torch.NativeCounter1;
                    slot.fields["counter2"] = torch.NativeCounter2;
                    slot.fields["hit_pending"] = torch.HitPending;
                    slot.fields["z_fixed"] = 0;
                    slot.fields["visible"] = false; // the part changes a background tile, not a sprite.
                    SetPosition(slot, torch.Position);
                }
                else if (actor is GashaTreePart tree)
                {
                    // Shared gashaSpot.s allocates this physical, invisible
                    // part through getFreePartSlot; partCode17 owns its state.
                    slot.fields["id"] = PartId.GashaTree;
                    slot.fields["subid"] = (int)tree.Variant;
                    slot.fields["state"] = tree.State;
                    slot.fields["substate"] = tree.Substate;
                }
                else if (actor is TriforceStonePlacedRoomEntity stone)
                {
                    slot.fields["id"] = stone.Id;
                    slot.fields["subid"] = stone.SubId;
                    slot.fields["state"] = stone.State;
                    slot.fields["visible"] = stone.Npc.Visible;
                    if (stone.State == 1 && stone.Npc.Visible)
                    {
                        if (stone.Npc.NativeDrawFlags is int flags) slot.fields["visible_flags"] = flags;
                        // partData $5a has bank zero; actual stone uses OBJ6.
                        slot.fields["oam_flags"] = stone.Npc.Record.Palette;
                    }
                    SetPosition(slot, stone.Npc.Position);
                }
                else if (actor is TimeWarpParticleRoomEntity timeWarpParticle)
                {
                    slot.fields["enabled"] = timeWarpParticle.State == 0 ? 1 : 0x81;
                    slot.fields["id"] = 0x2b;
                    slot.fields["subid"] = timeWarpParticle.Subid;
                    slot.fields["state"] = timeWarpParticle.State;
                    slot.fields["angle"] = 0;
                    slot.fields["speed"] = timeWarpParticle.Speed;
                    slot.fields["z_fixed"] = 0;
                    slot.fields["visible"] = timeWarpParticle.Visible;
                    slot.fields["visible_flags"] = timeWarpParticle.VisibleFlags;
                    if (timeWarpParticle.State != 0 && timeWarpParticle.Visible)
                        slot.fields["oam_flags"] = timeWarpParticle.NativeRenderOamFlags;
                    SetPosition(slot, timeWarpParticle.PrecisePosition);
                }
                else if (actor is LightningRoomEntity lightning)
                {
                    slot.fields["id"] = PartId.Lightning;
                    if (lightning.NativeSubId is int subId) slot.fields["subid"] = subId;
                    if (lightning.NativeVar03 is int var03) slot.fields["var03"] = var03;
                    slot.fields["state"] = lightning.State;
                    slot.fields["anim_counter"] = lightning.AnimationCounter;
                    slot.fields["anim_parameter"] = lightning.AnimationParameter;
                    slot.fields["var30"] = lightning.RandomOffset;
                    slot.fields["z_fixed"] = lightning.ZFixed;
                    slot.fields["visible"] = lightning.Node.Visible;
                    if (lightning.State == 2 && lightning.Node.Visible) slot.fields["oam_flags"] = lightning.NativeRenderOamFlags;
                    if (lightning.VisibleFlags is int flags) slot.fields["visible_flags"] = flags;
                    SetPosition(slot, lightning.Node.Position);
                }
                else if (actor is RespawnableBushRoomEntity bush)
                {
                    slot.fields["id"] = PartId.RespawnableBush;
                    slot.fields["subid"] = bush.DropSubId;
                    slot.fields["state"] = bush.NativeState;
                    slot.fields["counter1"] = bush.Counter;
                    slot.fields["hit_pending"] = bush.NativeHitPending;
                    slot.fields["visible"] = false; // the part changes a background tile.
                    SetPosition(slot, bush.Position);
                }
                else if (actor.PresentationNode is EnemyDeathPuffEffect puff)
                {
                    slot.fields["id"] = PartId.EnemyDestroyed;
                    if (puff.EnemyId >= 0) slot.fields["subid"] = puff.EnemyId;
                    slot.fields["state"] = puff.NativeState;
                    slot.fields["z_fixed"] = puff.ZHigh << 8;
                    SetPosition(slot, puff.Position);
                    // the source initializes the animation and visible bit on
                    // the first PART visit, not when the effect is allocated.
                    if (puff.NativeState != 0)
                    {
                        slot.fields["anim_counter"] = puff.NativeAnimationCounter;
                        slot.fields["visible"] = puff.Visible;
                        if (puff.Visible)
                        {
                            slot.fields["visible_flags"] = 0x80 | ObjectDrawPriority.ToVisibleBucket(puff.ZIndex);
                            slot.fields["oam_flags"] = 8 | puff.CurrentPalette; // source common bank1, live flicker palette
                        }
                    }
                }
                else if (actor is BossDeathExplosionRoomEntity { AllocatedByGetFreePartSlot: true } &&
                    actor.PresentationNode is BossDeathExplosionEffect explosion)
                {
                    // enemyBoss_dead writes the actual defeated enemy ID; the
                    // retained allocation is transferred by objectReplaceWithID.
                    slot.fields["id"] = 0x04;
                    slot.fields["subid"] = explosion.NativeSubid;
                    slot.fields["visible"] = explosion.Visible;
                    if (explosion.Visible)
                    {
                        slot.fields["visible_flags"] = explosion.NativeRenderVisibleFlags;
                        slot.fields["oam_flags"] = explosion.NativeRenderOamFlags;
                    }
                }
                else if (actor?.PresentationNode is ItemDropEffect drop)
                {
                    slot.fields["id"] = PartId.ItemDrop;
                    slot.fields["subid"] = drop.SubId;
                    slot.fields["var03"] = drop.NativeVar03;
                    slot.fields["state"] = (int)drop.State;
                    if (drop.RelatedItemAddress is int carrier) slot.fields["related_obj1"] = carrier;
                    if (drop.State == DropState.Attached && drop.NativeAttachedItemId is int itemId)
                    {
                        slot.fields["substate"] = 1;
                        slot.fields["var30"] = itemId;
                    }
                    slot.fields["counter1"] = drop.Counter;
                    slot.fields["angle"] = drop.Angle;
                    slot.fields["speed"] = drop.Speed;
                    slot.fields["speed_z"] = drop.SpeedZ;
                    slot.fields["z_fixed"] = drop.ZFixed;
                    slot.fields["health"] = drop.NativeHealth;
                    slot.fields["hit_pending"] = drop.NativeHitPending;
                    slot.fields["invincibility_counter"] = unchecked((byte)drop.InvincibilityCounter);
                    slot.fields["visible"] = drop.Visible;
                    if (drop.State != DropState.Initializing && drop.Visible)
                    {
                        slot.fields["visible_flags"] = drop.NativeRenderVisibleFlags;
                        slot.fields["oam_flags"] = drop.NativeRenderOamFlags;
                    }
                    SetPosition(slot, drop.PrecisePosition);
                }
                else if (actor?.PresentationNode is WizzrobeProjectile projectile)
                {
                    slot.fields["id"] = PartId.WizzrobeProjectile;
                    slot.fields["subid"] = 0;
                    slot.fields["state"] = projectile.State;
                    slot.fields["angle"] = projectile.Angle;
                    slot.fields["z_fixed"] = projectile.ZHigh << 8;
                    slot.fields["visible"] = projectile.Visible;
                    if (projectile.State != 0 && projectile.Visible)
                    {
                        slot.fields["visible_flags"] = projectile.NativeRenderVisibleFlags;
                        slot.fields["oam_flags"] = projectile.NativeRenderOamFlags;
                    }
                    slot.fields["hit_pending"] = projectile.PendingCollision;
                    slot.fields["invincibility_counter"] = unchecked((byte)projectile.InvincibilityCounter);
                    if (projectile.NativeReactionMask is int reactionMask) slot.fields["var3e"] = reactionMask;
                    SetPosition(slot, projectile.Position);
                }
                else if (actor?.PresentationNode is OctorokRockProjectile rock)
                {
                    slot.fields["id"] = PartId.OctorokProjectile;
                    slot.fields["subid"] = 0;
                    slot.fields["state"] = rock.State switch
                    {
                        HostileProjectileState.Initializing => 0,
                        HostileProjectileState.Flying => 1,
                        HostileProjectileState.CollisionPending => 2,
                        _ => 3
                    };
                    slot.fields["counter1"] = rock.Counter;
                    slot.fields["angle"] = rock.Angle;
                    slot.fields["z_fixed"] = rock.ZFixed;
                    slot.fields["speed"] = rock.NativeSpeedRaw;
                    slot.fields["speed_z"] = rock.NativeSpeedZ;
                    slot.fields["collision_type"] = rock.NativeCollisionTypeByte;
                    slot.fields["visible"] = rock.Visible;
                    if (rock.State != HostileProjectileState.Initializing && rock.Visible)
                    {
                        slot.fields["visible_flags"] = rock.NativeRenderVisibleFlags;
                        slot.fields["oam_flags"] = rock.NativeRenderOamFlags;
                    }
                    slot.fields["hit_pending"] = rock.NativeHitPending;
                    if (rock.NativeActiveCollisionRadii is { } radii)
                    {
                        slot.fields["collision_radius_y"] = radii.Y;
                        slot.fields["collision_radius_x"] = radii.X;
                    }
                    if (rock.NativeActiveReactionMask is int reactionMask)
                        slot.fields["var3e"] = reactionMask;
                    if (rock.NativeActiveDamage is int damage)
                        slot.fields["damage"] = damage;
                    SetPosition(slot, rock.Position);
                }
                else if (actor?.PresentationNode is EnemyArrowProjectile arrow)
                {
                    slot.fields["id"] = PartId.EnemyArrow;
                    slot.fields["subid"] = arrow.SubId;
                    slot.fields["state"] = arrow.NativeState;
                    slot.fields["counter1"] = arrow.Counter;
                    slot.fields["angle"] = arrow.Angle;
                    slot.fields["z_fixed"] = arrow.ZFixed;
                    slot.fields["speed"] = arrow.NativeSpeedRaw;
                    slot.fields["speed_z"] = arrow.NativeSpeedZ;
                    slot.fields["collision_type"] = arrow.NativeCollisionTypeByte;
                    slot.fields["hit_pending"] = arrow.NativeHitPending;
                    slot.fields["visible"] = arrow.Visible;
                    if (arrow.NativeState != 0 && arrow.Visible)
                    {
                        slot.fields["visible_flags"] = arrow.NativeRenderVisibleFlags;
                        slot.fields["oam_flags"] = arrow.NativeRenderOamFlags;
                    }
                    slot.fields["collision_radius_y"] = (int)arrow.CollisionBounds.Size.Y / 2;
                    slot.fields["collision_radius_x"] = (int)arrow.CollisionBounds.Size.X / 2;
                    if (arrow.NativeActiveReactionMask is int reactionMask)
                        slot.fields["var3e"] = reactionMask;
                    if (arrow.NativeActiveDamage is int damage)
                        slot.fields["damage"] = damage;
                    if (arrow.NativeState != 0)
                    {
                        slot.fields["anim_counter"] = arrow.AnimationCounter;
                        slot.fields["anim_parameter"] = arrow.AnimationParameter;
                    }
                    SetPosition(slot, arrow.Position);
                }
                else if (actor?.PresentationNode is MoblinBoomerangProjectile boomerang)
                {
                    slot.fields["id"] = PartId.MoblinBoomerang;
                    slot.fields["subid"] = 0;
                    slot.fields["state"] = boomerang.NativeState;
                    slot.fields["counter1"] = boomerang.Counter;
                    slot.fields["counter2"] = boomerang.NativeCounter2;
                    slot.fields["angle"] = boomerang.NativeAngle;
                    slot.fields["speed"] = boomerang.SpeedRaw;
                    slot.fields["anim_counter"] = boomerang.NativeAnimationCounter;
                    slot.fields["anim_parameter"] = boomerang.NativeAnimationParameter;
                    slot.fields["hit_pending"] = boomerang.NativeHitPending;
                    slot.fields["invincibility_counter"] = unchecked((byte)boomerang.NativeInvincibility);
                    slot.fields["visible"] = boomerang.Visible;
                    slot.fields["visible_flags"] = boomerang.NativeVisibleFlags;
                    if (!boomerang.InitializationPending && boomerang.Visible)
                        slot.fields["oam_flags"] = boomerang.NativeRenderOamFlags;
                    if (boomerang.NativeParentAddress is int parentAddress)
                        slot.fields["related_obj1"] = parentAddress;
                    if (boomerang.NativeCollisionRadius is int radius)
                    {
                        slot.fields["collision_radius_y"] = radius;
                        slot.fields["collision_radius_x"] = radius;
                    }
                    if (boomerang.NativeReactionMask is int reactionMask)
                        slot.fields["var3e"] = reactionMask;
                    if (boomerang.NativeDamage is int damage)
                        slot.fields["damage"] = damage;
                    SetPosition(slot, boomerang.Position);
                }
                else if (actor is OwlStatueRoomEntity owl)
                {
                    slot.fields["id"] = PartId.OwlStatue;
                    slot.fields["subid"] = owl.NativeSubId;
                    slot.fields["state"] = owl.NativeState;
                    slot.fields["counter1"] = owl.Counter;
                    slot.fields["visible"] = owl.Visible;
                    if (owl.NativeState != 0 && owl.Visible)
                    {
                        slot.fields["visible_flags"] = owl.NativeRenderVisibleFlags;
                        slot.fields["oam_flags"] = owl.NativeRenderOamFlags;
                    }
                    SetPosition(slot, owl.Position);
                }
                else if (actor is SeedOnTreeRoomEntity seedOwner && seedOwner.Node is SeedOnTree treeSeed)
                {
                    slot.fields["id"] = PartId.SeedOnTree;
                    slot.fields["subid"] = treeSeed.SeedType;
                    slot.fields["angle"] = treeSeed.Angle;
                    slot.fields["z_fixed"] = treeSeed.ZFixed;
                    slot.fields["visible"] = treeSeed.Visible;
                    if (treeSeed.NativeInitialized && treeSeed.Visible)
                    {
                        slot.fields["visible_flags"] = treeSeed.NativeRenderVisibleFlags;
                        slot.fields["oam_flags"] = treeSeed.NativeRenderOamFlags;
                    }
                    SetPosition(slot, treeSeed.PrecisePosition);
                }
                else if (actor is DarkRoomHandlerRoomEntity darkHandler)
                {
                    slot.fields["id"] = PartId.DarkRoomHandler;
                    slot.fields["subid"] = darkHandler.NativeSubId;
                    slot.fields["state"] = darkHandler.Initialized ? 1 : 0;
                }
                else if (actor is GroundButtonRoomEntity button)
                {
                    slot.fields["id"] = PartId.Button;
                    slot.fields["subid"] = button.SubId;
                    slot.fields["state"] = button.NativeState;
                    slot.fields["counter1"] = button.ReleaseCounter;
                    slot.fields["var30"] = button.Pressed ? 1 : 0;
                    slot.fields["visible"] = button.Visible;
                    if (button.NativeTriggerBit is int bit) slot.fields["var03"] = bit;
                    SetPosition(slot, button.Position);
                }
                else if (actor is EnemySwordRoomEntity blade)
                {
                    slot.fields["id"] = PartId.EnemySword;
                    slot.fields["subid"] = 0;
                    slot.fields["state"] = blade.NativeState;
                    slot.fields["visible"] = blade.Node.Visible;
                    slot.fields["invincibility_counter"] = unchecked((byte)blade.InvincibilityCounter);
                    slot.fields["knockback_angle"] = blade.KnockbackAngle;
                    slot.fields["knockback_counter"] = blade.KnockbackCounter;
                    if (blade.NativeParentAddress is int parentAddress)
                        slot.fields["related_obj1"] = parentAddress;
                    if (blade.NativeParentId is int parentId)
                    {
                        slot.fields["var30"] = parentId;
                        SetPosition(slot, blade.Node.Position);
                    }
                    if (blade.NativeCollisionType is int collisionType) slot.fields["collision_type"] = collisionType;
                    if (blade.NativeCollisionMode is int collisionMode) slot.fields["collision_mode"] = collisionMode;
                    if (blade.NativeDamage is int damage) slot.fields["damage"] = damage;
                    if (blade.NativeReactionMask is int reactionMask) slot.fields["var3e"] = reactionMask;
                    if (blade.NativeCollisionRadii is { } radii)
                    {
                        slot.fields["collision_radius_y"] = radii.Y;
                        slot.fields["collision_radius_x"] = radii.X;
                    }
                }
                else if (actor is DetectionHelperRoomEntity detector)
                {
                    slot.fields["id"] = PartId.DetectionHelper;
                    slot.fields["subid"] = detector.SubId;
                    slot.fields["var03"] = detector.Var03;
                    slot.fields["state"] = detector.State;
                    slot.fields["counter1"] = detector.Counter1;
                    slot.fields["counter2"] = detector.Counter2;
                    slot.fields["angle"] = detector.Angle;
                    slot.fields["speed"] = detector.NativeSpeed;
                    slot.fields["health"] = detector.Health;
                    slot.fields["anim_counter"] = detector.NativeAnimationCounter;
                    slot.fields["visible_flags"] = 0;
                    slot.fields["visible"] = detector.Node.Visible;
                    SetPosition(slot, detector.Node.Position);
                }
                else if (actor is MovingOrbRoomEntity movingOrb)
                {
                    slot.fields["id"] = PartId.MovingOrb;
                    slot.fields["subid"] = 0;
                    slot.fields["var03"] = movingOrb.NativeToggleMask;
                    slot.fields["state"] = movingOrb.State;
                    SetPosition(slot, movingOrb.Position);
                    slot.fields["visible"] = movingOrb.Visible;
                    if (movingOrb.State != 0)
                    {
                        slot.fields["oam_flags"] = movingOrb.Palette;
                        slot.fields["visible_flags"] = movingOrb.NativeVisibleFlags;
                        slot.fields["hit_pending"] = movingOrb.PendingHit;
                        slot.fields["invincibility_counter"] = unchecked((byte)-movingOrb.HitLockout);
                    }
                }
                else if (actor?.PresentationNode is SubterrorDirtEffect dirt)
                {
                    slot.fields["id"] = 0x32;
                    slot.fields["subid"] = 0;
                    slot.fields["state"] = dirt.NativeState;
                    if (dirt.NativeState == 1)
                    {
                        slot.fields["anim_counter"] = dirt.NativeAnimationCounter;
                        slot.fields["anim_parameter"] = dirt.NativeAnimationParameter;
                        // partCode32 copies the actual displayed animation parameter.
                        slot.fields["visible_flags"] = dirt.NativeAnimationParameter;
                        slot.fields["visible"] = dirt.Visible;
                        if (dirt.Visible) slot.fields["oam_flags"] = dirt.NativeRenderOamFlags;
                    }
                }
                else if (actor?.PresentationNode is ShadowHagShadowEffect hagShadow)
                {
                    slot.fields["id"] = PartId.ShadowHagShadow;
                    // ecom_spawnProjectile allocates the ID; Shadow Hag's
                    // loop supplies the angle index, not a subid.
                    slot.fields["subid"] = 0;
                    slot.fields["state"] = hagShadow.NativeState;
                    slot.fields["counter1"] = hagShadow.NativeCounter;
                    slot.fields["angle"] = hagShadow.NativeAngle;
                    slot.fields["speed"] = hagShadow.NativeSpeed;
                    slot.fields["visible"] = hagShadow.Visible;
                    if (hagShadow.NativeState != 0 && hagShadow.Visible)
                    {
                        slot.fields["visible_flags"] = hagShadow.NativeRenderVisibleFlags;
                        slot.fields["oam_flags"] = hagShadow.NativeRenderOamFlags;
                    }
                    SetPosition(slot, hagShadow.Position);
                }
                else if (actor?.PresentationNode is BossShadowEffect shadow)
                {
                    slot.fields["id"] = PartId.Shadow;
                    slot.fields["subid"] = shadow.Size;
                    slot.fields["var03"] = shadow.YOffset;
                    slot.fields["state"] = shadow.NativeState;
                    if (shadow.NativeState == 1) slot.fields["z_fixed"] = shadow.GroundZFixed;
                    slot.fields["visible"] = shadow.Visible;
                    slot.fields["visible_flags"] = shadow.NativeVisibleFlags;
                    if (shadow.NativeOamFlags is int palette)
                    {
                        slot.fields["oam_flags"] = palette;
                        CaptureSpriteTileSelection(slot, entities, actor,
                            PartGraphicsHeaders.For(shadow.AssetRoot).Get(PartId.Shadow), shadow.NativeTileOffset);
                    }
                    if (shadow.NativeParentAddress is int parentAddress)
                        slot.fields["related_obj1"] = parentAddress;
                    if (shadow.NativeParentId is int parentId)
                        slot.fields["var30"] = parentId;
                    SetPosition(slot, shadow.Position);
                }
            })
        });
    }

    // The source graphics loaders add the physical 32-tile residency block
    // to the asset-relative index. Relocation changes only the block:
    // loadGraphics.s:updateTileIndexBaseForAllObjects masks $1f before
    // adding the new address. Godot selects the real source sheet and tile
    // independently of the Game Boy's VRAM placement.
    private static void CaptureSpriteTileSelection(TasObjectSlot slot, RoomEntityManager entities,
        IRoomEntity owner, byte header, int tileOffset)
    {
        if (entities.ObjectGraphics.ObjectTileIndexBase(owner, header, tileOffset) is not int tileBase)
            return;
        if (header == 0)
            slot.fields["oam_tile_base"] = tileBase; // fixed common sheet, no dynamic placement.
        else if (tileOffset is >= 0 and < 32)
            slot.fields["sprite_tile_offset"] = tileOffset;
    }

    private static void SetPosition(TasObjectSlot slot, Vector2 position)
    {
        var converted = OracleObjectPosition.FromPixels(position);
        slot.fields["x_fixed"] = converted.XFixed;
        slot.fields["y_fixed"] = converted.YFixed;
    }

    private static readonly (string Name, int Offset)[] CommonBytes =
    [
        ("enabled", 0x00), ("id", 0x01), ("subid", 0x02), ("var03", 0x03),
        ("state", 0x04), ("substate", 0x05), ("counter1", 0x06), ("counter2", 0x07),
        ("direction", 0x08), ("angle", 0x09), ("speed", 0x10),
        ("visible_flags", 0x1a), ("anim_counter", 0x20), ("anim_parameter", 0x21),
    ];
}

internal sealed record TasPatrolTrace(int command, int active_counter, int patrol_counter, int native_counter1);

internal sealed record TasObjectSlot(int address, string raw)
{
    public bool? occupied { get; set; }
    public string? owner { get; set; }
    // Bounded diagnostics for a source wait discrepancy; never part of the coverage schema.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public TasPatrolTrace? patrol_trace { get; set; }
    private Dictionary<string, object>? _fields;
    public Dictionary<string, object> fields => _fields ??= new();

    internal bool SameSnapshot(TasObjectSlot other)
    {
        if (ReferenceEquals(this, other)) return true;
        if (address != other.address || raw != other.raw || occupied != other.occupied || owner != other.owner || patrol_trace != other.patrol_trace)
            return false;
        int count = _fields?.Count ?? 0;
        if (count != (other._fields?.Count ?? 0)) return false;
        if (count == 0) return true;
        foreach (var (key, value) in _fields!)
            if (!other._fields!.TryGetValue(key, out var previous) || !Equals(value, previous)) return false;
        return true;
    }
}


/// <summary>Reuses immutable raw-slot strings only for byte-identical consecutive snapshots.</summary>
internal sealed class TasRawSlotCache
{
    private const int BaseAddress = 0xd000, SlotBytes = 0x40, SlotCount = 64;
    private static readonly string EmptyRawSlot = new('0', SlotBytes * 2);
    private readonly byte[] _previous = new byte[SlotCount * SlotBytes];
    private readonly string?[] _raw = new string?[SlotCount];

    internal static string Encode(ReadOnlySpan<byte> bytes) =>
        bytes.IndexOfAnyExcept((byte)0) < 0 ? EmptyRawSlot : Convert.ToHexStringLower(bytes);

    internal string Get(ReadOnlySpan<byte> bytes, int address)
    {
        int offset = address - BaseAddress;
        int slot = offset / SlotBytes;
        var previous = _previous.AsSpan(offset, SlotBytes);
        var prior = _raw[slot];
        if (prior is not null && bytes.SequenceEqual(previous)) return prior;
        var raw = Encode(bytes);
        bytes.CopyTo(previous);
        return _raw[slot] = raw;
    }
}
