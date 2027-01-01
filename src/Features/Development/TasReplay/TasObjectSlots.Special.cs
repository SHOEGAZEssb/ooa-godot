namespace Oracles;

internal sealed partial record TasObjectSlots
{
    private sealed partial class CaptureContext
    {
        private void CaptureSpecial(int i, TasObjectSlot slot)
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
                    slot.SetCollisionRadii((int)player.NativeLinkCollisionRadii.Y, (int)player.NativeLinkCollisionRadii.X);
                }
                slot.fields["direction"] = OracleObjectMath.StrictCardinalDirectionIndex(player.FacingVector);
                // Link's live height is owned by the active movement handler. The
                // animation bytes are the actual shared runtime registers read by
                // item, collision and animation handlers, not presentation frames.
                slot.fields["z_fixed"] = unchecked((short)player.ObjectZFixed);
                slot.SetAnimation(Byte(slot, 0x20), Byte(slot, 0x21));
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
                        slot.SetAnimation(Byte(slot, 0x20), Byte(slot, 0x21));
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
        }
    }
}
