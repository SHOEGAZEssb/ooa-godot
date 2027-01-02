namespace Oracles;

internal sealed partial record TasObjectSlots
{
    private sealed partial class CaptureContext
    {
        private void CaptureInteraction(int i, TasObjectSlot slot)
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
                slot.SetPlanarMotion(block.NativeAngle, block.NativeSpeed);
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
            // Ordinary allocation admission belongs to the slot's
            // actual room-stream owner, regardless of which typed
            // projection below recognizes it. Raw/retained/always-update
            // flags remain independently selected by each source handler.
            bool outgoing = entities.IsOutgoingEntity(actor);
            int ordinaryEnabled = outgoing ? 2 : 1;
            if (actor is SeasonsWitchesCutscene or CloakedWitch)
            {
                slot.SetAllocatedState(Byte(slot, 0), Byte(slot, 1), Byte(slot, 2), Byte(slot, 4));
                slot.SetFixedXY(Word(slot, 0x0c), Word(slot, 0x0a));
                slot.fields["substate"] = Byte(slot, 5);
                slot.fields["counter1"] = Byte(slot, 6);
                slot.fields["visible"] = actor is CloakedWitch { Visible: true };
            }
            if (actor is FallingDownHoleRoomEntity && actor.PresentationNode is FallingDownHoleEffect fall)
            {
                slot.SetAllocatedState((ordinaryEnabled) | (fall.Initialized ? 0x80 : 0), 0x0f,
                    fall.NativeSubId, fall.NativeState);
                slot.SetVisibility(fall.Visible, fall.NativeVisibilityFlags);
                if (fall.Initialized && fall.Visible) slot.fields["oam_flags"] = fall.NativeRenderOamFlags;
                slot.SetAnimation(fall.NativeAnimationCounter, fall.NativeAnimationParameter);
                slot.fields["speed"] = fall.NativeSpeed;
                SetPosition(slot, fall.PrecisePosition);
            }
            if (actor is RalphAfterRaftonRoomEntity raftonRalph)
            {
                // ralphState0 initializes the same placed actor before
                // running subid03; neither handler changes its admission bits.
                slot.SetAllocatedState(ordinaryEnabled, raftonRalph.Npc.Record.Id,
                    raftonRalph.Npc.Record.SubId, raftonRalph.NativeInitializationPending ? 0 : 1);
            }
            if (actor is WaterPushblockRoomEntity waterBlock)
            {
                slot.SetAllocatedState(ordinaryEnabled, waterBlock.Record.Id, waterBlock.Record.SubId,
                    waterBlock.State);
                slot.fields["substate"] = waterBlock.Substate;
                slot.fields["counter1"] = waterBlock.Counter;
                if (waterBlock.State != 0)
                {
                    slot.SetNpcVisibility(waterBlock);
                    if (waterBlock.Visible)
                        slot.fields["oam_flags"] = InteractionGraphicsHeaders.For(waterBlock.AssetRoot).GetRenderOamFlags(waterBlock.Record.Id,waterBlock.Record.SubId, waterBlock.Record.Palette);
                    var radii = waterBlock.LiveCollisionRadii;
                    slot.SetCollisionRadii((int)radii.Y, (int)radii.X);
                }
            }
            if (actor is DungeonPatternTriggerRoomEntity patternTrigger)
            {
                slot.SetAllocatedIdentity(ordinaryEnabled, 0x21, 0x0f);
                slot.fields["state"] = 0; // source verifies tiles without incrementing state.
            }
            if (actor is PortalRevealRoomEntity portalReveal)
            {
                slot.SetAllocatedState(ordinaryEnabled, 0xdc, portalReveal.Record.SubId,
                    portalReveal.NativeState);
                SetPosition(slot, portalReveal.Node.Position);
                if (portalReveal.NativeState == 1) slot.fields["var03"] = portalReveal.Record.RoomFlag;
            }
            if (actor is KeyholeControllerRoomEntity keyhole)
            {
                // The imported controller record owns the native placed slot;
                // miscPuzzles_setScriptAndIncState sets the always-update bit.
                slot.SetAllocatedState((ordinaryEnabled) | (keyhole.Initialized ? 0x80 : 0),
                    keyhole.Record.Id, keyhole.Record.SubId, keyhole.Initialized ? 1 : 0);
            }
            if (actor is DungeonRoomFlagMirrorRoomEntity roomFlagMirror)
            {
                slot.SetAllocatedIdentity(ordinaryEnabled, roomFlagMirror.Record.Id,
                    roomFlagMirror.Record.SubId);
                slot.fields["state"] = 0; // source never increments state before deleting itself.
            }
            if (actor is MermaidBossKeyRoomEntity bossKeyLeverController)
            {
                slot.SetAllocatedState(ordinaryEnabled, 0x90, 0,
                    bossKeyLeverController.State);
                if (bossKeyLeverController.State != 0)
                    slot.fields["counter2"] = bossKeyLeverController.NativeFirstFailure;
            }
            if (actor is WaterfallWarpRoomEntity waterfallWarp)
            {
                slot.fields["enabled"] = (ordinaryEnabled) |
                    (waterfallWarp.Record.Subid == 2 && waterfallWarp.State != 0 ? 0x80 : 0);
                slot.SetIdentityAndState(0x1f, waterfallWarp.Record.Subid, waterfallWarp.State);
                if (waterfallWarp.Record.Subid == 1)
                {
                    SetPosition(slot, waterfallWarp.Record.Position);
                    if (waterfallWarp.State != 0)
                    {
                        slot.SetCollisionRadii((int)waterfallWarp.Record.Radii.Y, (int)waterfallWarp.Record.Radii.X);
                    }
                }
            }
            if (actor is ConditionalEventOwnedNpcRoomEntity standingEscort &&
                standingEscort.Npc.Record is { Id: AgesInteractionId.Soldier, SubId: 0x0b })
            {
                slot.SetAllocatedState(ordinaryEnabled, standingEscort.Npc.Record.Id,
                    standingEscort.Npc.Record.SubId, standingEscort.NativeInitializationPending ? 0 : 1);
            }
            if (actor is InitialVisitEventOwnedNpcRoomEntity arrivalGuard &&
                arrivalGuard.Npc.Record is { Id: 0x58, SubId: 2 })
            {
                slot.SetAllocatedState(ordinaryEnabled, arrivalGuard.Npc.Record.Id,
                    arrivalGuard.Npc.Record.SubId, arrivalGuard.NativeInitializationPending ? 0 : 1);
            }
            if (actor is TileFillerRoomEntity tileFiller)
            {
                slot.SetAllocatedState(ordinaryEnabled, 0x25, 0, tileFiller.NativeState);
                SetPosition(slot, tileFiller.Position);
                if (tileFiller.NativeState == 1) slot.fields["var30"] = tileFiller.Endpoint;
            }
            if (actor is MoonlitGrottoArmosEventRoomEntity moonlit)
            {
                slot.SetAllocatedState(ordinaryEnabled, 0x21, moonlit.NativeSubId, moonlit.NativeState);
            }
            if (actor is MermaidChangingFloorRoomEntity changingFloor)
            {
                slot.SetAllocatedState(ordinaryEnabled, 0x90, 4, changingFloor.NativeState);
                if (changingFloor.NativeState == 1)
                {
                    slot.SetCounters(changingFloor.NativePattern, changingFloor.NativeLastToggle);
                }
            }
            if (actor is TorchTriggerTranslatorRoomEntity translator)
            {
                slot.SetAllocatedState(ordinaryEnabled, 0x24, 2, 0);
                // The source uses its position high bytes as the actual
                // required torch count and trigger mask, not a coordinate.
                slot.fields["y_fixed"] = translator.RequiredCount << 8;
                slot.fields["x_fixed"] = (1 << translator.TriggerBit) << 8;
            }
            if (actor is DimitriRescueScriptRoomEntity dimitriRescueController)
            {
                slot.SetAllocatedState(ordinaryEnabled, 0x71, 7,
                    dimitriRescueController.NativeState);
            }
            if (actor is AccessoryRoomEntity accessory && accessory.Node is NpcCharacter accessoryNpc)
            {
                slot.SetAllocatedIdentity(ordinaryEnabled, accessoryNpc.Record.Id,
                    accessoryNpc.Record.SubId);
                slot.fields["var03"] = 1; // this adapter executes the parent-animation attachment path.
                slot.fields["state"] = accessory.State;
            }
            if (actor is DungeonEntranceRoomEntity entrance)
            {
                slot.SetAllocatedState(ordinaryEnabled, InteractionId.DungeonStuff, 0, entrance.NativeState);
                SetPosition(slot, entrance.Node.Position);
                if (entrance.NativeState == 1)
                {
                    slot.SetCollisionRadii(entrance.EntryRadius, entrance.EntryRadius);
                }
            }
            if (actor is DungeonBossKeyMirrorRoomEntity)
            {
                // Ages DC:$11 is a persistent state-zero room-stream
                // worker; it never sets the always-update bit.
                slot.SetAllocatedState(ordinaryEnabled, AgesInteractionId.Miscellaneous2, 0x11, 0);
            }
            if (actor is TokayNpcRoomEntity tokay && tokay.NativeEnabled is int tokayEnabled)
            {
                slot.SetAllocatedIdentity(tokayEnabled, tokay.Npc.Record.Id, tokay.Npc.Record.SubId);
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
                slot.SetAllocatedState(ordinaryEnabled, 0x22, 0, colorChanger.Initialized ? 1 : 0);
                SetPosition(slot, colorChanger.Position);
                if (colorChanger.Initialized) slot.fields["var03"] = colorChanger.LastControlTile;
            }
            else if (actor is FloorColorWorkerRoomEntity colorWorker)
            {
                slot.SetAllocatedState(ordinaryEnabled, 0x22, 1, colorWorker.Initialized ? 1 : 0);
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
                slot.SetAllocatedState(ordinaryEnabled, 0x15, 0, toggle.Initialized ? 1 : 0);
                if (toggle.Initialized) slot.fields["var30"] = toggle.LastTilePosition;
            }
            else if (actor is ToggleFloorTileRoomEntity toggleTile)
            {
                slot.SetAllocatedIdentity(ordinaryEnabled, 0x15, 1);
                // The pending landing handler always runs in state zero.
                slot.fields["state"] = 0;
                slot.fields["var03"] = toggleTile.TilePosition;
                slot.fields["var30"] = toggleTile.TakeoffPosition;
            }
            if (actor is MinibossPortalRoomEntity { NativeSubId: 0 } minibossPortal &&
                actor.PresentationNode is MinibossPortal minibossVisual)
            {
                slot.SetAllocatedIdentity(ordinaryEnabled, InteractionId.MinibossPortal,
                    minibossPortal.NativeSubId);
                int portalState = minibossPortal.NativeState;
                slot.fields["state"] = portalState;
                if (portalState != 0)
                {
                    SetPosition(slot, minibossVisual.Position);
                    slot.SetVisibility(minibossVisual.Visible, minibossVisual.NativeVisibleFlags);
                    if (minibossVisual.Visible)
                        slot.fields["oam_flags"] = minibossVisual.NativeRenderOamFlags;
                    slot.SetCollisionRadii(minibossPortal.NativeRadius, minibossPortal.NativeRadius);
                    slot.SetAnimation(minibossVisual.AnimationCounter, minibossVisual.AnimationParameter);
                    if (portalState == 3)
                        slot.fields["counter1"] = minibossPortal.NativeSpinCounter;
                }
            }
            if (actor is MovingSideScrollPlatformRoomEntity sidePlatform)
            {
                slot.SetAllocatedState(ordinaryEnabled, sidePlatform.NativeId,
                    sidePlatform.MovementRecord.SubId, sidePlatform.NativeState);
                SetPosition(slot, sidePlatform.PrecisePosition);
                slot.fields["var34"] = sidePlatform.LinkRiding ? 1 : 0;
                if (sidePlatform.NativeState != 0)
                {
                    var record = sidePlatform.MovementRecord;
                    slot.SetVisibility(sidePlatform.Visible, sidePlatform.Visible
                        ? 0x80 | ObjectDrawPriority.ToVisibleBucket(sidePlatform.ZIndex) : 0);
                    slot.fields["direction"] = record.Direction;
                    slot.fields["speed"] = record.Speed;
                    slot.SetCollisionRadii(record.RadiusY, record.RadiusX);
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
                slot.SetAllocatedState(ordinaryEnabled, InteractionId.MovingPlatform, platform.NativeSubId,
                    platform.Initialized ? 1 : 0);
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
                    slot.SetCollisionRadii((int)platform.CollisionRadii.Y, (int)platform.CollisionRadii.X);
                    slot.SetVisibility(platform.Visible, platform.NativeVisibleFlags);
                }
            }
            if (actor.PresentationNode is OverworldKeyUseEffect key)
            {
                // createKeySpriteInteraction checks getFreeInteractionSlot;
                // interactionCode18 sets bit7 on its actual state0 visit.
                slot.SetAllocatedState((ordinaryEnabled) | (key.State != 0 ? 0x80 : 0),
                    InteractionId.OverworldKeySprite, key.SubId, key.State);
                slot.fields["counter1"] = key.Counter;
                slot.fields["z_fixed"] = key.ZFixed;
                if (key.State != 0) slot.fields["speed_z"] = key.SpeedZ;
                slot.SetVisibility(key.Visible, key.Visible ? 0x80 : 0);
                if (key.State != 0 && key.Visible) slot.fields["oam_flags"] = key.NativeRenderOamFlags;
                SetPosition(slot, key.Position);
            }
            if (actor is TuniNutRoomEntity nut)
            {
                slot.SetAllocatedState(ordinaryEnabled, 0xb1, 0, nut.State);
                SetPosition(slot, nut.PrecisePosition);
                slot.fields["z_fixed"] = nut.Height;
                slot.SetVisibility(nut.Visible, nut.NativeVisibleFlags);
                if (nut.State != 0 && nut.Visible)
                    slot.fields["oam_flags"] = nut.NativeRenderOamFlags;
                if (nut.State == 3)
                    slot.fields["substate"] = nut.Substate;
                if (nut.State == 2 || nut.State == 3 && nut.Substate is 0 or 1 or 4)
                    slot.fields["counter1"] = nut.Counter;
            }
            if (actor is TuniNutSparkleRoomEntity nutSparkle)
            {
                slot.fields["enabled"] = (ordinaryEnabled) |
                    (nutSparkle.State == 1 ? 0x80 : 0);
                slot.SetIdentityAndState(InteractionId.Sparkle, 7, nutSparkle.State);
                slot.SetVisibility(nutSparkle.Visible, nutSparkle.NativeVisibleFlags);
                if (nutSparkle.State != 0 && nutSparkle.Visible)
                    slot.fields["oam_flags"] = nutSparkle.NativeRenderOamFlags;
            }
            if (actor is InteractionSparkleRoomEntity { Sparkle: { Subid: 0 } terminalSparkle } &&
                OracleAssetPack.GameFor(terminalSparkle.AssetRoot) == OracleGame.Ages)
            {
                // Ages $84:$00 uses the actual terminal animation; Seasons
                // subid zero instead owns a separate flicker/countdown handler.
                slot.fields["enabled"] = (ordinaryEnabled) |
                    (terminalSparkle.NativeState == 1 ? 0x80 : 0);
                slot.SetIdentityAndState(InteractionId.Sparkle, terminalSparkle.Subid, terminalSparkle.NativeState);
                slot.fields["var03"] = terminalSparkle.NativeVar03;
                slot.SetVisibility(terminalSparkle.Visible, terminalSparkle.NativeVisibleFlags);
                slot.SetAnimation(terminalSparkle.NativeAnimationCounter, terminalSparkle.AnimationParameter);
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
                slot.SetAllocatedIdentity((ordinaryEnabled) | (sparkle.NativeState == 1 ? 0x80 : 0),
                    InteractionId.Sparkle, sparkle.Subid);
                slot.fields["var03"] = sparkle.NativeVar03;
                slot.fields["state"] = sparkle.NativeState;
                // A terminal $84:$01 is allocated clear and never writes
                // these movement/substate or countdown fields in either ROM.
                slot.fields["substate"] = 0;
                slot.SetCounters(0, 0);
                slot.fields["direction"] = 0;
                slot.SetPlanarMotion(0, sparkle.Subid == 2 ? sparkle.NativeSpeedY & 0xff : 0);
                if (sparkle.Subid == 2)
                {
                    slot.fields["speed_tmp"] = (sparkle.NativeSpeedY >> 8) & 0xff;
                    slot.fields["var12"] = sparkle.NativeSpeedX & 0xff;
                    slot.fields["var13"] = (sparkle.NativeSpeedX >> 8) & 0xff;
                }
                slot.SetAnimation(sparkle.NativeAnimationCounter, sparkle.AnimationParameter);
                if (sparkle.NativeAnimationPointer is int cursor)
                    slot.fields["animation_pointer"] = cursor;
                slot.SetVisibility(sparkle.Visible, sparkle.NativeVisibleFlags);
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
                slot.SetAllocatedState(ordinaryEnabled, gloves.NativeId, gloves.NativeSubId, gloves.State);
            }
            else if (actor is FairyHidingMinigameRoomEntity fairyParent)
            {
                var record = fairyParent.Record;
                slot.SetAllocatedState(ordinaryEnabled, record.Id, record.SubId, fairyParent.State);
                if (record.SubId is 1 or 2) SetPosition(slot, new Vector2(record.X, record.Y));
                if (record.SubId == 0 ? fairyParent.State == 2 : fairyParent.State != 0)
                    slot.fields["counter1"] = fairyParent.Counter;
                if (fairyParent.NativeHiddenFairy is int hidden) slot.fields["var03"] = hidden;
                if (fairyParent.NativeOriginalTile is int tile) slot.fields["var38"] = tile;
                if (fairyParent.NativeExitRadii is { } radii)
                {
                    slot.SetCollisionRadii(radii.Y, radii.X);
                }
            }
            else if (actor.PresentationNode is InteractionExplosionEffect explosion)
            {
                slot.SetAllocatedIdentity(ordinaryEnabled, 0x56, 0);
                slot.fields["var03"] = explosion.NativeVar03;
                slot.fields["state"] = explosion.NativeInitialized ? 1 : 0;
                SetPosition(slot, explosion.Position);
                if (explosion.NativeInitialized)
                {
                    slot.SetAnimation(explosion.AnimationCounter, explosion.AnimationParameter);
                    slot.SetVisibility(explosion.Visible, (explosion.Visible ? 0x80 : 0) |
                        ObjectDrawPriority.ToVisibleBucket(explosion.ZIndex));
                    if (explosion.Visible) slot.fields["oam_flags"] = explosion.NativeRenderOamFlags;
                }
            }
            else if (actor is BlackTowerPatrollingWorkerRoomEntity patrolWorker)
            {
                var patrolNpc = patrolWorker.Npc;
                slot.SetAllocatedIdentity(ordinaryEnabled, patrolNpc.Record.Id, patrolNpc.Record.SubId);
                slot.fields["var03"] = patrolNpc.Record.Var03;
                slot.fields["state"] = patrolWorker.Initialized ? 1 : 0;
                if (patrolWorker.Initialized && patrolWorker.Script is { } patrolScript)
                {
                    slot.SetFixedXY(patrolWorker.PrecisePosition.XFixed, patrolWorker.PrecisePosition.YFixed);
                    slot.fields["counter1"] = patrolScript.NativeCounter1;
                    slot.patrol_trace = new(patrolScript.CurrentCommandIndex, patrolScript.Counter,
                        patrolWorker.PatrolCounter, patrolScript.NativeCounter1);
                    slot.fields["var3f"] = patrolWorker.PatrolMode;
                    slot.fields["var3e"] = patrolWorker.PatrolDirection;
                    slot.fields["var31"] = patrolScript.ButtonPending ? 1 : 0;
                    slot.fields["angle"] = patrolNpc.NativeAngle;
                    slot.fields["var32"] = patrolNpc.TextId & 0xff;
                    slot.fields["var33"] = patrolNpc.TextId >> 8;
                    slot.SetAnimation(patrolNpc.CurrentAnimationCounter, patrolNpc.CurrentAnimationParameter);
                    slot.SetNpcVisibility(patrolNpc);
                }
                else SetPosition(slot, patrolNpc.Position);
            }
            else if (actor is BlackTowerSoldierRoomEntity towerSoldier)
            {
                var soldierNpc = towerSoldier.Npc;
                slot.SetAllocatedState(ordinaryEnabled, soldierNpc.Record.Id, soldierNpc.Record.SubId,
                    towerSoldier.Initialized ? 1 : 0);
                SetPosition(slot, soldierNpc.Position);
                if (towerSoldier.Initialized)
                {
                    slot.fields["angle"] = soldierNpc.NativeAngle;
                    slot.fields["invincibility_counter"] = soldierNpc.NativeFacingCooldown;
                    slot.SetAnimation(soldierNpc.CurrentAnimationCounter, soldierNpc.CurrentAnimationParameter);
                    slot.SetNpcVisibility(soldierNpc);
                    slot.SetCollisionRadii((int)soldierNpc.LiveCollisionRadii.Y, (int)soldierNpc.LiveCollisionRadii.X);
                }
            }
            else if (actor is MooshRescueGhiniRoomEntity ghini && !ghini.Finished && ghini.Node is NpcCharacter rescueGhini)
            {
                // interactionCode73 sets bit7 only after the actual
                // state-zero admission predicate and graphics init.
                slot.SetAllocatedState((ordinaryEnabled) | (ghini.State == 0 ? 0 : 0x80),
                    rescueGhini.Record.Id, rescueGhini.Record.SubId, ghini.State);
            }
            else if (actor is MooshRescueControllerRoomEntity rescueController && !rescueController.Finished)
            {
                // companionScript_subid00 has ordinary enabled1
                // admission, including throughout its source script.
                slot.SetAllocatedState(ordinaryEnabled, 0x71, 0, rescueController.State);
            }
            else if (actor is CompanionForestControllerRoomEntity forestController)
            {
                var record = forestController.Record;
                slot.SetAllocatedState(ordinaryEnabled, record.Id, record.SubId,
                    forestController.State);
                if (record.SubId is 9 or 10 && forestController.State != 0)
                    slot.fields["counter1"] = forestController.Counter;
                if (forestController.NativeFluteCompanionIndex is int index)
                    slot.fields["var39"] = index;
                if (record.SubId == 10 && forestController.State == 3 &&
                    forestController.PresentationNode is NpcCharacter flute)
                {
                    slot.SetNpcVisibility(flute);
                    if (flute.Visible)
                    {
                        SetPosition(slot, flute.Position);
                        slot.fields["oam_flags"] = flute.Record.Palette;
                    }
                }
            }
            else if (actor is DiscoveredForestFairyRoomEntity foundFairy)
            {
                slot.SetAllocatedIdentity(ordinaryEnabled, AgesInteractionId.ForestFairy,
                    foundFairy.Actor.Record.SubId);
                slot.fields["var03"] = foundFairy.NativeIndex;
                slot.fields["state"] = foundFairy.NativeState;
                if (foundFairy.NativeState != 0)
                {
                    SetPosition(slot, foundFairy.Actor.Position);
                    slot.fields["z_fixed"] = foundFairy.NativeZFixed;
                    slot.SetCollisionRadii((int)foundFairy.Actor.LiveCollisionRadii.Y, (int)foundFairy.Actor.LiveCollisionRadii.X);
                    slot.fields["oam_flags"] = foundFairy.Actor.Record.Palette;
                    slot.SetNpcVisibility(foundFairy.Actor);
                }
            }
            else if (actor is ForestFairyFlight flight)
            {
                slot.SetAllocatedIdentity(ordinaryEnabled, AgesInteractionId.ForestFairy, flight.NativeSubId);
                slot.fields["var03"] = flight.PresetIndex;
                slot.fields["state"] = flight.NativeState;
                if (!flight.NativeInitializationPending)
                {
                    slot.SetFixedXY(unchecked((ushort)flight.XFixed), unchecked((ushort)flight.YFixed));
                    slot.fields["z_fixed"] = flight.NativeZFixed;
                    slot.fields["angle"] = flight.Angle;
                    slot.fields["direction"] = flight.NativeDirection;
                    slot.fields["speed"] = ForestFairyFlight.NativeSpeed;
                    slot.SetCounters(flight.Counter1, flight.Counter2);
                    slot.fields["var38"] = flight.NativeTargetY;
                    slot.fields["var39"] = flight.NativeTargetX;
                    slot.fields["var3a"] = flight.SparkleCounter;
                    slot.fields["oam_flags"] = flight.Actor.Record.Palette;
                    slot.SetNpcVisibility(flight.Actor);
                }
            }
            else if (actor is CompanionBarrierRoomEntity barrier)
            {
                slot.SetAllocatedState(ordinaryEnabled, barrier.Record.Id, barrier.Record.SubId,
                    barrier.State);
                if (barrier.NativeCompanionIndex is int companionIndex)
                    slot.fields["var30"] = companionIndex;
                SetPosition(slot, barrier.Position);
            }
            else if (actor is DungeonPatternHintRoomEntity hint)
            {
                slot.SetAllocatedIdentity(ordinaryEnabled, AgesInteractionId.DungeonEvents, 0x16);
                // The state is the actual trigger latch; the original never
                // reads object coordinates or draws a sprite for this handler.
                slot.fields["state"] = hint.Showing ? 1 : 0;
            }
            else if (actor is ColoredCubeRoomEntity cube)
            {
                slot.SetAllocatedState(ordinaryEnabled, 0x19, cube.NativeSubId, cube.NativeState);
                SetPosition(slot, cube.Position);
                if (cube.NativeState != 0)
                {
                    slot.fields["direction"] = cube.Orientation;
                    slot.SetCounters(cube.NativePushCounter, cube.NativeHoleCounter);
                    slot.fields["anim_counter"] = cube.NativeAnimationCounter;
                    slot.fields["visible"] = cube.Visible;
                    if (cube.Visible)
                    {
                        slot.SetRenderFlags(0x80 | ObjectDrawPriority.ToVisibleBucket(cube.ZIndex), InteractionGraphicsHeaders.For(cube.AssetRoot).GetRenderOamFlags(0x19,cube.NativeSubId, cube.RenderBasePalette));
                    }
                }
            }
            else if (actor is DungeonStateController stateController)
            {
                slot.SetAllocatedState(ordinaryEnabled, stateController.Record.Id,
                    stateController.Record.SubId, stateController.NativeState);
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
                slot.SetAllocatedState(ordinaryEnabled, AgesInteractionId.ExtendableBridge,
                    bridge.NativeSubId, bridge.NativeState);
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
                slot.SetAllocatedState(ordinaryEnabled, 0x21, 9, 0);
                SetPosition(slot, tileKey.Position);
            }
            else if (actor is VolcanoEruptionRoomEntity eruption)
            {
                // Ages allocates volcanoHandler $b2:$01; Seasons places
                // smallVolcano $51 with the source rock subtype.
                slot.SetAllocatedState(ordinaryEnabled,
                    session.Inventory.RuntimeState.Game == OracleGame.Ages ? 0xb2 : 0x51, (int)eruption.Kind, eruption.State);
                slot.fields["counter1"] = eruption.Counter;
                SetPosition(slot, eruption.Node.Position);
            }
            else if (actor is TokayRescueEmberRoomEntity rescueEmber)
            {
                // tokayCutsceneEmberSeed.s sets the always-update bit
                // on its first source visit, after graphics initialization.
                slot.fields["enabled"] = (ordinaryEnabled) |
                    (rescueEmber.Phase != 0 ? 0x80 : 0);
                slot.SetIdentityAndState(AgesInteractionId.TokayCutsceneEmberSeed, 0, rescueEmber.Phase);
                slot.fields["counter1"] = rescueEmber.Counter;
                slot.fields["z_fixed"] = rescueEmber.ZFixed;
                if (rescueEmber.Phase != 0)
                {
                    slot.SetVisibility(rescueEmber.Visible, rescueEmber.NativeVisibleFlags);
                    slot.fields["oam_flags"] = rescueEmber.NativeRenderOamFlags;
                }
                SetPosition(slot, rescueEmber.Position);
            }
            else if (actor is DungeonPatternKeyRoomEntity patternKey)
            {
                slot.SetAllocatedIdentity(ordinaryEnabled, patternKey.Record.Id, patternKey.Record.SubId);
                // dungeonEvents subids 01/05/10 stay in state zero until retirement.
                slot.fields["state"] = 0;
                SetPosition(slot, patternKey.Record.Position);
            }
            else if (actor is ColoredCubeSensorRoomEntity { IsLightSensor: false } triggerSensor)
            {
                slot.SetAllocatedState(ordinaryEnabled, triggerSensor.Record.Id,
                    triggerSensor.Record.SubId, triggerSensor.NativeState);
            }
            else if (actor is ColoredCubeSensorRoomEntity { IsLightSensor: true } sensor)
            {
                slot.SetAllocatedState(ordinaryEnabled, sensor.Record.Id, sensor.Record.SubId,
                    sensor.NativeState);
                if (sensor.NativeState != 0)
                    slot.fields["var03"] = sensor.NativeLastPosition;
                // objectGetTileAtPosition consumes the placed sensor's
                // native coordinates, not its invisible scene transform.
                SetPosition(slot, sensor.Record.Position);
            }
            else if (actor is ColoredCubeFlameRoomEntity flame)
            {
                slot.SetAllocatedState(Byte(slot, 0), 0x1a, 0, flame.Initialized ? 1 : 0);
                slot.SetVisibility(flame.Visible, flame.NativeVisibleFlags);
                slot.SetAnimation(flame.NativeAnimationCounter, flame.NativeAnimationParameter);
                if (flame.Initialized && flame.Visible) slot.fields["oam_flags"] = flame.NativeRenderOamFlags;
                SetPosition(slot, flame.Position);
            }
            else if (actor is MoonlitGrottoFallingKeyRoomEntity fallingKey)
            {
                slot.SetAllocatedIdentity(ordinaryEnabled, AgesInteractionId.DungeonEvents, 0x0e);
                // The predicate stays in state zero until checked treasure allocation deletes it.
                slot.fields["state"] = 0;
                SetPosition(slot, fallingKey.NativeSpawnPosition);
            }
            else if (actor is DungeonPuzzleChestRoomEntity puzzleChest)
            {
                slot.SetAllocatedIdentity(ordinaryEnabled, puzzleChest.Record.Id,
                    puzzleChest.Record.SubId);
                // Every represented predicate stays in state00; the source
                // reads this actual position for the chest tile and puff before deletion.
                slot.fields["state"] = 0;
                SetPosition(slot, puzzleChest.Position);
            }
            else if (actor is MinecartGateRoomEntity minecartGate)
            {
                slot.SetAllocatedState(ordinaryEnabled, 0x1b, minecartGate.NativeSubId,
                    minecartGate.NativeState);
                SetPosition(slot, minecartGate.Position);
                if (minecartGate.NativeState != 0)
                {
                    slot.fields["var03"] = minecartGate.NativeSwitchMask;
                    slot.fields["var30"] = minecartGate.NativeAnimationTarget;
                    slot.SetAnimation(minecartGate.NativeAnimationCounter, minecartGate.NativeAnimationParameter);
                    slot.SetVisibility(minecartGate.Visible, minecartGate.NativeVisibleFlags);
                }
            }
            else if (actor is TingleRoomEntity tingle)
            {
                if (tingle.NativeEnabled is int enabled) slot.fields["enabled"] = enabled;
                slot.SetIdentityAndState(tingle.Npc.Record.Id, tingle.Npc.Record.SubId, tingle.State);
                SetPosition(slot, tingle.Npc.Position);
                if (tingle.State != 0)
                {
                    slot.fields["z_fixed"] = tingle.ZFixed;
                    slot.fields["visible"] = tingle.Npc.Visible;
                    if (tingle.Npc.Visible)
                        slot.fields["oam_flags"] = InteractionGraphicsHeaders.For(tingle.Npc.AssetRoot).GetRenderOamFlags(tingle.Npc.Record.Id,tingle.Npc.Record.SubId, tingle.Npc.Record.Palette);
                    if (tingle.Npc.NativeDrawFlags is int flags) slot.fields["visible_flags"] = flags;
                    slot.SetAnimation(tingle.Npc.CurrentAnimationCounter, tingle.Npc.CurrentAnimationParameter);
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
                            slot.SetPlanarMotion(Byte(slot, 9), Byte(slot, 0x10));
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
                slot.SetIdentityAndState(InteractionId.Treasure, groundTreasure.NativeSubId, (int)pickup.State);
                if (!groundTreasure.NativeInitializationPending && pickup.Visible)
                {
                    slot.SetVisibility(true, pickup.NativeRenderVisibleFlags);
                    slot.fields["oam_flags"] = pickup.NativeRenderOamFlags(groundTreasure.NativeSubId);
                }
                if (pickup.State == PickupState.Initializing && groundTreasure.NativeBirthParameterOverride is int ring)
                    slot.fields["var38"] = ring;
                if (pickup.State is PickupState.Spawning or PickupState.Waiting or PickupState.Collected)
                {
                    slot.fields["var30"] = groundTreasure.NativeTreasureId;
                    slot.fields["var31"] = pickup.Record.SpawnMode;
                    slot.fields["var32"] = pickup.Record.GrabMode;
                    slot.SetCollisionRadii(pickup.CurrentCollisionRadius, pickup.CurrentCollisionRadius);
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
                        slot.SetVisibility(pickup.Visible, pickup.Visible ? 0x80 : 0);
                    }
                }
            }
            else if (actor is EnemyClearChestRoomEntity enemyChest)
            {
                slot.SetAllocatedState(ordinaryEnabled, InteractionId.DungeonStuff, 2,
                    enemyChest.NativeState);
                SetPosition(slot, enemyChest.Position);
                if (enemyChest.NativeState != 0)
                    slot.fields["counter1"] = enemyChest.Counter;
                if (enemyChest.NativeRadii is { } radii)
                {
                    slot.SetCollisionRadii(radii.Y, radii.X);
                }
            }
            else if (actor is DungeonKeyUseRoomEntity && actor.PresentationNode is DungeonKeyUseEffect keySprite)
            {
                slot.fields["enabled"] = ordinaryEnabled;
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
                slot.SetAllocatedState(ordinaryEnabled, InteractionId.PushBlockTrigger, 1,
                    pushTrigger.NativeState);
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
                slot.SetAllocatedState(ordinaryEnabled, InteractionId.DungeonStuff, 1,
                    keyWatcher.NativeState);
                SetPosition(slot, keyWatcher.Position);
            }
            else if (actor is DungeonTriggerChestScriptRoomEntity triggerChest)
            {
                slot.SetAllocatedState(ordinaryEnabled, triggerChest.Id, triggerChest.SubId,
                    triggerChest.Initialized ? 1 : 0);
                if (triggerChest.Initialized)
                {
                    slot.SetCounters(triggerChest.NativeCounter1, triggerChest.Counter2Alias);
                }
                SetPosition(slot, triggerChest.Position);
            }
            else if (actor is SpiritsGraveMovingPlatformSpawner platformSpawner)
            {
                slot.SetAllocatedState(ordinaryEnabled, InteractionId.DungeonScript, 5,
                    platformSpawner.Initialized ? 1 : 0);
                if (platformSpawner.Initialized)
                {
                    slot.SetCounters(platformSpawner.NativeCounter1, platformSpawner.Counter2Alias);
                }
                SetPosition(slot, platformSpawner.Position);
            }
            else if (actor is CompanionPresetSpawnerRoomEntity preset)
            {
                // Both source room parsers allocate the placed preset
                // with ordinary enabled bits. companionSpawner only
                // dispatches its subid and deletes; it has no live state1.
                slot.SetAllocatedState(ordinaryEnabled, preset.Id, preset.SubId, 0);
            }
            else if (actor is DungeonOrbChestRoomEntity orbChest)
            {
                slot.SetAllocatedState(ordinaryEnabled, orbChest.Record.Id, orbChest.Record.SubId,
                    orbChest.Initialized ? 1 : 0);
                slot.SetCounters(orbChest.NativeCounter1, orbChest.Counter2Alias);
                SetPosition(slot, orbChest.Position);
            }
            else if (actor is DungeonTileScriptRoomEntity tileScript)
            {
                slot.SetAllocatedState(ordinaryEnabled, tileScript.Record.Id, tileScript.Record.SubId,
                    tileScript.Initialized ? 1 : 0);
                slot.fields["counter1"] = tileScript.Counter;
                if (tileScript.UsesTilePosition)
                    SetPosition(slot, tileScript.Position);
            }
            else if (actor is DungeonSignalScriptRoomEntity signalScript)
            {
                slot.SetAllocatedState(ordinaryEnabled, signalScript.Record.Id,
                    signalScript.Record.SubId, signalScript.Initialized ? 1 : 0);
                // Preserve the conjunction's already-verified
                // allocation-time wait register as well as live waits.
                if (signalScript.Initialized || signalScript.UsesWaitCounter)
                    slot.fields["counter1"] = signalScript.Counter;
                if (signalScript.Initialized)
                    slot.fields["counter2"] = signalScript.Counter2Alias;
            }
            else if (actor is SharedDungeonScriptRoomEntity sharedScript)
            {
                slot.SetAllocatedState(ordinaryEnabled, sharedScript.Record.Id,
                    sharedScript.Record.SubId, sharedScript.Initialized ? 1 : 0);
                if (sharedScript.Initialized)
                {
                    slot.SetCounters(sharedScript.NativeCounter1, sharedScript.NativeCounter2);
                }
                SetPosition(slot, sharedScript.Position);
            }
            else if (actor is DungeonScriptRoomEntity)
            {
                // The common invisible interpreter owns a real bound
                // page; wait and alias counters are the live registers.
                slot.SetAllocatedState(Byte(slot, 0), Byte(slot, 1), Byte(slot, 2), Byte(slot, 4));
                slot.SetCounters(Byte(slot, 6), Byte(slot, 7));
                slot.SetFixedXY(Word(slot, 0x0c), Word(slot, 0x0a));
                slot.fields["visible"] = (Byte(slot, 0x1a) & 0x80) != 0;
            }
            else if (actor is MinecartInteractionRoomEntity)
            {
                // INTERAC $16 owns its actual bound native structure,
                // including the static animation selected only at state0.
                // Publish those registers, not unrelated cleared memory.
                slot.SetAllocatedState(Byte(slot, 0x00), Byte(slot, 0x01), Byte(slot, 0x02), Byte(slot, 0x04));
                slot.fields["counter1"] = Byte(slot, 0x06);
                slot.fields["direction"] = Byte(slot, 0x08);
                slot.fields["angle"] = Byte(slot, 0x09);
                slot.fields["y_fixed"] = Word(slot, 0x0a);
                slot.fields["x_fixed"] = Word(slot, 0x0c);
                slot.fields["z_fixed"] = unchecked((short)Word(slot, 0x0e));
                slot.fields["visible_flags"] = Byte(slot, 0x1a);
                slot.fields["visible"] = (Byte(slot, 0x1a) & 0x80) != 0;
                slot.SetAnimation(Byte(slot, 0x20), Byte(slot, 0x21));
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
                slot.fields["enabled"] = (ordinaryEnabled) |
                    (dirt.StateInitialized ? 0x80 : 0);
                slot.SetIdentity(0x92, 6);
                slot.fields["var03"] = dirt.Palette;
                slot.fields["state"] = dirt.StateInitialized ? 1 : 0;
                slot.fields["substate"] = 0;
                slot.SetCounters(0, dirt.NativeCounter2);
                slot.fields["direction"] = 0;
                slot.SetPlanarMotion(dirt.NativeAngle, dirt.NativeSpeed);
                slot.fields["z_fixed"] = dirt.ZFixed;
                slot.SetVisibility(dirt.Visible, dirt.NativeVisibleFlags);
                if (dirt.StateInitialized && dirt.Visible)
                    slot.fields["oam_flags"] = dirt.NativeRenderOamFlags;
                slot.SetAnimation(dirt.NativeAnimationCounter, 0);
                SetPosition(slot, dirt.PrecisePosition);
            }
            else if (actor is MoonlitGrottoCrystalEventRoomEntity crystalEvent)
            {
                slot.SetAllocatedState(ordinaryEnabled, AgesInteractionId.DungeonEvents, 0x0d,
                    crystalEvent.NativeState);
                slot.SetCounters(crystalEvent.NativeCounter1, crystalEvent.NativeCounter2);
            }
            else if (actor is SwitchTileTogglerRoomEntity toggler)
            {
                slot.SetAllocatedState(ordinaryEnabled, InteractionId.SwitchTileToggler,
                    toggler.Record.SubId, toggler.NativeState);
                slot.fields["var03"] = toggler.LastSwitchState;
                slot.SetFixedXY(toggler.Record.X * 256, toggler.Record.Y * 256);
                slot.fields["visible"] = false;
            }
            else if (actor is TimeWarpInteractionRoomEntity timeWarp)
            {
                slot.SetAllocatedIdentity(1, 0xdd, timeWarp.Subid);
                slot.fields["var03"] = timeWarp.Var03;
                slot.fields["state"] = timeWarp.State;
                slot.fields["counter1"] = timeWarp.Counter1;
                slot.fields["substate"] = 0;
                slot.fields["counter2"] = 0;
                slot.fields["direction"] = 0;
                slot.SetPlanarMotion(0, 0);
                slot.fields["z_fixed"] = 0;
                slot.SetVisibility(timeWarp.Visible, timeWarp.VisibleFlags);
                if (timeWarp.State != 0 && timeWarp.Visible) slot.fields["oam_flags"] = timeWarp.NativeRenderOamFlags;
                slot.SetAnimation(timeWarp.AnimationCounter, timeWarp.AnimationParameter);
                SetPosition(slot, timeWarp.Position);
            }
            else if (actor?.PresentationNode is DecorationRoomEntity flag && flag.NativeId is int flagId)
            {
                // Both actual Moblin flag handlers retain ordinary
                // parser allocation bits until their source deletion.
                if (flagId == 0x80 && flag.NativeSubId == 1 || flagId == 0x74 && flag.NativeSubId == 0x0c)
                    slot.fields["enabled"] = ordinaryEnabled;
                slot.SetIdentityAndState(flagId, flag.NativeSubId, flag.NativeState);
                slot.fields["visible"] = flag.Visible;
                if (flag.NativeState != 0 && flag.Visible &&
                    (flagId == 0x80 && flag.NativeSubId == 1 || flagId == 0x74 && flag.NativeSubId == 0x0c))
                {
                    slot.SetRenderFlags(0x80 | ObjectDrawPriority.ToVisibleBucket(flag.ZIndex), InteractionGraphicsHeaders.For(flag.AssetRoot).GetRenderOamFlags(flagId,flag.NativeSubId, flag.RenderBasePalette));
                }
                slot.SetAnimation(flag.NativeAnimationCounter, flag.NativeAnimationParameter);
                SetPosition(slot, flag.Position);
            }
            else if (actor?.PresentationNode is EraOrSeasonInfoDisplay banner)
            {
                slot.fields["enabled"] = (ordinaryEnabled) |
                    (banner.Stage != EraOrSeasonInfoStage.Initializing ? 0x80 : 0);
                slot.SetIdentityAndState(InteractionId.EraOrSeasonInfo, banner.SubId, (int)banner.Stage);
                slot.fields["counter1"] = banner.Counter;
                // The native banner starts zeroed and neither its state
                // machine nor animation initialization writes movement data.
                slot.fields["var03"] = 0;
                slot.fields["substate"] = 0;
                slot.fields["counter2"] = 0;
                slot.fields["direction"] = 0;
                slot.SetPlanarMotion(0, 0);
                slot.fields["z_fixed"] = 0;
                slot.SetVisibility(banner.Visible, banner.Visible ? 0x80 : 0);
                if (banner.Visible && banner.NativeRenderPalette is int bannerPalette)
                    slot.fields["oam_flags"] = bannerPalette;
                slot.SetAnimation(banner.NativeAnimationCounter, banner.NativeAnimationParameter);
                SetPosition(slot, banner.Position);
            }
            else if (actor is ExclamationMarkRoomEntity mark && mark.Node is NpcCharacter markNpc)
            {
                slot.SetIdentity(InteractionId.ExclamationMark, 0);
                slot.fields["enabled"] = (ordinaryEnabled) | (mark.Initialized ? 0x80 : 0);
                slot.fields["state"] = mark.Initialized ? 1 : 0;
                slot.fields["counter1"] = mark.Counter;
                slot.fields["visible"] = markNpc.Visible;
                // Both source $9f:$00 descriptors use bank zero and the
                // actor's actual imported palette; the handler never rewrites it.
                if (mark.Initialized && markNpc.Visible) slot.fields["oam_flags"] = markNpc.Record.Palette;
                if (!mark.Initialized) slot.fields["visible_flags"] = 0;
                else if (markNpc.NativeDrawFlags is int flags) slot.fields["visible_flags"] = flags;
                slot.SetAnimation(mark.Initialized ? markNpc.CurrentAnimationCounter : 0,
                    mark.Initialized ? markNpc.CurrentAnimationParameter : 0);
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
                slot.SetFixedXY(Word(slot, 0x0c), Word(slot, 0x0a));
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
                slot.SetAllocatedState(ordinaryEnabled, 0x95, ball.SubId, ballOwner.State);
                slot.fields["substate"] = ball.Stopped ? 2 : ball.Idle ? 0 : 1;
                slot.fields["z_fixed"] = ball.ZFixed;
                slot.fields["speed_z"] = ball.SpeedZ;
                if (ballOwner.State != 0 && ball.Active && ball.Visible)
                {
                    slot.SetVisibility(ball.Visible, 0x80 | ObjectDrawPriority.ToVisibleBucket(ball.ZIndex));
                    slot.fields["oam_flags"] = ball.NativeRenderOamFlags;
                }
            }
            else if (actor is LynnaShopItemRoomEntity { NativeStock: true } && actor.PresentationNode is ShopItem stock)
            {
                // shopItem.s retains the actual placement admission until
                // checkout deletes the slot, including source substitutions.
                slot.SetAllocatedIdentity((ordinaryEnabled) | (stock.NativeGrabReservation ? 2 : 0),
                    InteractionId.ShopItem, stock.Record.SubId);
                if (stock.Initialized && stock.Visible)
                {
                    slot.SetVisibility(stock.Visible, 0x80 | ObjectDrawPriority.ToVisibleBucket(stock.ZIndex));
                    slot.fields["oam_flags"] = InteractionGraphicsHeaders.For(stock.AssetRoot).GetRenderOamFlags(InteractionId.ShopItem,stock.Record.SubId, stock.Record.Palette);
                }
            }
            else if (actor is LynnaShopkeeperRoomEntity keeper)
            {
                // shopkeeperState0 sets the always-update bit on its visit.
                slot.fields["enabled"] = (ordinaryEnabled) | (keeper.NativeInitialized ? 0x80 : 0);
                slot.fields["id"] = InteractionId.Shopkeeper;
                // Source only alters subtype 1 for the chest-game flag.
                // Ordinary $00 and $02 retain their actual placement.
                if (keeper.Npc.Record.SubId is 0 or 2)
                {
                    slot.fields["subid"] = keeper.Npc.Record.SubId;
                    if (keeper.NativeInitialized && keeper.Npc.NativeDrawFlags is int keeperFlags)
                    {
                        slot.SetVisibility(keeper.Npc.Visible, keeperFlags);
                        if (keeper.Npc.Visible)
                            slot.fields["oam_flags"] = InteractionGraphicsHeaders.For(keeper.Npc.AssetRoot).GetRenderOamFlags(InteractionId.Shopkeeper,keeper.Npc.Record.SubId, keeper.Npc.Record.Palette);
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
                slot.SetAllocatedState(ordinaryEnabled, 0xdc, 0, 0);
            }
            else if (actor is GashaSpotRoomEntity && actor.PresentationNode is GashaSpotInteraction gasha)
            {
                // Real interaction record, not inferred from the soil tile.
                // Nut/reward animation is presentation-owned and unmeasured.
                foreach (var (name, offset) in CommonBytes)
                    if (name is "enabled" or "id" or "subid" or "var03" or "state" or "visible_flags")
                        slot.fields[name] = Byte(slot, offset);
                slot.SetFixedXY(Word(slot, 0x0c), Word(slot, 0x0a));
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
                slot.SetAnimation(note.NativeAnimationCounter, note.NativeAnimationParameter);
                if (note.NativePalette is int palette)
                {
                    slot.fields["oam_flags"] = palette;
                    var noteActor = (NpcCharacter)note.Node;
                    var noteRecord = noteActor.Record;
                    CaptureSpriteTileSelection(slot, entities, note,
                        InteractionGraphicsHeaders.For(noteActor.AssetRoot).Get(noteRecord.Id, noteRecord.SubId), noteRecord.TileBase);
                }
                slot.SetFixedXY(Word(slot, 0x0c), Word(slot, 0x0a));
                slot.fields["z_fixed"] = unchecked((short)Word(slot, 0x0e));
                slot.fields["var30"] = Byte(slot, 0x30);
                slot.fields["visible"] = (Byte(slot, 0x1a) & 0x80) != 0;
            }
            else if(actor?.PresentationNode is ShootingGalleryGameController gallery)
            {
                slot.SetIdentity(AgesInteractionId.ShootingGallery, 3);
                slot.fields["enabled"]=ordinaryEnabled;
                slot.fields["state"]=gallery.State;
                slot.fields["counter1"]=gallery.Counter;
                if (gallery.State != 0) slot.fields["var3f"]=gallery.NativeRound;
                slot.fields["visible"]=false;
                SetPosition(slot,gallery.Position);
            }
            else if (actor is PalacePossessionRoomEntity palace)
            {
                slot.SetIdentityAndState(palace.Id, palace.SubId, palace.State);
                slot.fields["z_fixed"] = palace.ZFixed;
                SetPosition(slot, palace.PrecisePosition);
                // possessedNayru.s and nayruSavedCutscene.s use ordinary
                // allocation; neither sets the always-update enabled bit.
                slot.fields["enabled"] = ordinaryEnabled;
                if (palace.Id == 0x6d)
                {
                    slot.fields["visible"] = palace.Node.Visible;
                    if (palace.NativeVisibleFlags is int flags) slot.fields["visible_flags"] = flags;
                    if (palace.State != 0 && palace.Node.Visible)
                        slot.fields["oam_flags"] = palace.NativePossessionRenderOamFlags;
                    if (palace.SubId == 0)
                        slot.fields["var37"] = palace.GhostSignal;
                    else if (palace.NativeParent is { } parent && entities.InteractionSlots.IndexOf(parent) is int parentIndex && parentIndex >= 0)
                        slot.fields["related_obj1"] = NativeObjectSlotBytes.AddressForPool(NativeObjectPool.Interaction, parentIndex);
                    if (palace.SubId == 2 && palace.State == 2)
                    {
                        slot.fields["speed"] = palace.NativeSpeed;
                        slot.fields["angle"] = palace.NativeAngle;
                        slot.SetCounters(palace.ScriptWaitCounter, palace.ScriptMotionCounter);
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
                slot.SetIdentityAndState(rescue.Id, rescue.SubId, rescue.State);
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
                    slot.fields["enabled"] = ordinaryEnabled;
                if (rescue.Id == 0x87 && rescue.SubId == 3)
                {
                    // makuTree.s @setVisibleAndSpawnFlower sets enabled
                    // bit 7 after state-zero initialization. The actual
                    // rescue owner keeps executing during dialogue.
                    slot.fields["enabled"] = (ordinaryEnabled) |
                        (rescue.State != 0 ? 0x80 : 0);
                }
                if (rescue.RescueMonkey)
                {
                    slot.fields["var03"] = rescue.NativeMonkeyIndex;
                    slot.SetCounters(rescue.NativeMonkeyCounter1, rescue.NativeMonkeyCounter2);
                    slot.fields["enabled"] = ordinaryEnabled;
                    slot.SetAnimation(rescue.NativeMonkeyAnimationCounter, rescue.NativeMonkeyAnimationParameter);
                    if (rescue.NativeMonkeyVisibleFlags is int flags) slot.fields["visible_flags"] = flags;
                    if (rescue.NativeMonkeyPalette is int palette) slot.fields["oam_flags"] = palette;
                    if (rescue.NativeMonkeySpeedZ is int velocity) slot.fields["speed_z"] = velocity;
                }
            }
            else if (actor is LeverLavaFillerRoomEntity lava)
            {
                slot.SetAllocatedState(ordinaryEnabled, 0xd8, lava.NativeSubId, lava.State);
                if (lava.State != 0)
                    slot.fields["counter2"] = lava.NativeInterval;
                if (lava.State is 2 or 3 or 4)
                    slot.fields["counter1"] = lava.Counter;
            }
            else if (actor is LeverRoomEntity lever)
            {
                slot.SetAllocatedState(lever.NativeGrabRetained ? 3 : ordinaryEnabled, 0x61,
                    lever.NativeSubid, lever.NativeLeverState);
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
                        slot.fields["oam_flags"] = InteractionGraphicsHeaders.For(lever.AssetRoot).GetRenderOamFlags(lever.Record.Id,lever.Record.SubId, lever.Record.Palette);
                    slot.fields["var30"] = lever.BaseY;
                    slot.fields["var31"] = lever.NativePullLength;
                    slot.fields["var32"] = lever.NativePullAddress & 0xff;
                    slot.fields["var33"] = lever.NativePullAddress >> 8;
                    slot.fields["var34"] = lever.NativeLinkYOffset;
                    slot.fields["collision_radius_x"] = lever.NativeLeverRadii.X;
                    slot.fields["collision_radius_y"] = lever.NativeLeverRadii.Y;
                    slot.SetAnimation(lever.CurrentAnimationCounter, lever.CurrentAnimationParameter);
                }
                var linkedConnection = entities.InteractionSlots.OccupiedSlots().FirstOrDefault(
                    pair => pair.Entity is LeverConnectionRoomEntity link && ReferenceEquals(link.NativeParent, lever));
                if (linkedConnection.Entity is not null) slot.fields["related_obj1"] = 0x40 | ((0xd0 + linkedConnection.Index) << 8);
            }
            else if (actor is LeverConnectionRoomEntity connection)
            {
                slot.SetAllocatedState(ordinaryEnabled, 0x61, 0x80, connection.NativeInitialized ? 1 : 0);
                slot.SetNpcVisibility(connection);
                if (connection.NativeInitialized)
                {
                    SetPosition(slot, connection.Position);
                    slot.SetAnimation(connection.CurrentAnimationCounter, connection.CurrentAnimationParameter);
                }
                int parentSlot = entities.InteractionSlots.IndexOf(connection.NativeParent);
                if (parentSlot >= 0) slot.fields["related_obj1"] = 0x40 | ((0xd0 + parentSlot) << 8);
            }
            else if (actor is DungeonEssence essence)
            {
                slot.SetAllocatedIdentity(ordinaryEnabled, InteractionId.Essence, 0);
                if (essence.NativeMotionState is int state) slot.fields["state"] = state;
                if (essence.NativeMotionCounter is int counter) slot.fields["counter1"] = counter;
                if (essence.NativeApproachAngle is int angle) slot.fields["angle"] = angle;
                if (essence.NativeApproachSpeed is int speed) slot.fields["speed"] = speed;
                if (essence.NativeSpeedZ is int velocity) slot.fields["speed_z"] = velocity;
                if (essence.NativeCollisionRadiusX is int xRadius) slot.fields["collision_radius_x"] = xRadius;
                if (essence.NativeCollisionRadiusY is int yRadius) slot.fields["collision_radius_y"] = yRadius;
                if (essence.Initialized) slot.fields["var03"] = essence.EssenceIndex;
                slot.SetVisibility(essence.Visible, essence.NativeVisibleFlags);
                if (essence.Initialized && essence.Visible) slot.fields["oam_flags"] = essence.NativeRenderOamFlags;
                slot.fields["z_fixed"] = essence.NativeZFixed;
                slot.SetAnimation(essence.NativeAnimationCounter, essence.NativeAnimationParameter);
                SetPosition(slot, essence.NativePosition);
            }
            else if (actor is DungeonEssencePedestal pedestal)
            {
                slot.SetAllocatedState(ordinaryEnabled, InteractionId.Essence, 1,
                    pedestal.Initialized ? 1 : 0);
                slot.SetVisibility(pedestal.Visible, pedestal.NativeVisibleFlags);
                if (pedestal.Initialized && pedestal.Visible)
                    slot.fields["oam_flags"] = InteractionGraphicsHeaders.For(pedestal.AssetRoot).GetRenderOamFlags(InteractionId.Essence,1, pedestal.RenderBasePalette);
                slot.SetAnimation(pedestal.NativeAnimationCounter, pedestal.NativeAnimationParameter);
                if (pedestal.Initialized)
                {
                    slot.SetCollisionRadii(DungeonEssencePedestal.CollisionRadiusY, DungeonEssencePedestal.CollisionRadiusX);
                }
                SetPosition(slot, pedestal.Position);
            }
            else if (actor is DungeonEssenceGlow glow)
            {
                slot.SetAllocatedState(glow.NativeEnabled, InteractionId.Essence, 2, glow.Initialized ? 1 : 0);
                slot.fields["related_obj1"] = glow.NativeParentAddress;
                slot.SetVisibility(glow.Visible, glow.NativeVisibleFlags);
                if (glow.Initialized && glow.Visible) slot.fields["oam_flags"] = glow.NativeRenderOamFlags;
                slot.SetAnimation(glow.NativeAnimationCounter, glow.NativeAnimationParameter);
                slot.fields["z_fixed"] = glow.Z << 8;
                SetPosition(slot, glow.Position);
            }
            else if (actor is RoomTileChangeWatcherRoomEntity watcher)
            {
                slot.SetAllocatedState(ordinaryEnabled, 0xdc, 8, watcher.Initialized ? 1 : 0);
                // $dc:$08 consumes the native yh/xh as packed layout
                // address and room-flag mask, not screen coordinates.
                slot.fields["y_fixed"] = watcher.Record.Position << 8;
                slot.fields["x_fixed"] = watcher.Record.RoomFlag << 8;
                if (watcher.NativeInitialTile is int tile) slot.fields["var03"] = tile;
            }
            else if (actor is TimePortalRoomEntity && actor.PresentationNode is TimePortal portal)
            {
                slot.SetIdentityAndState(portal.NativeId, portal.NativeSubId, portal.NativeState);
                slot.SetVisibility(portal.Visible, portal.NativeVisibleFlags);
                slot.fields["enabled"] = Byte(slot, 0x00);
                slot.SetAnimation(portal.NativeAnimationCounter, portal.NativeAnimationParameter);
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
                    slot.SetCollisionRadii(radius, radius);
                }
            }
            else if (actor is MinecartShutterRoomEntity minecartShutter)
            {
                slot.SetAllocatedState(ordinaryEnabled, InteractionId.DoorController,
                    minecartShutter.NativeSubId, minecartShutter.NativeState);
                slot.fields["substate"] = minecartShutter.NativeSubstate;
                if (minecartShutter.NativeSubstate == 1)
                    slot.fields["counter1"] = minecartShutter.NativeCounter;
                if (minecartShutter.NativeAngle is int angle)
                    slot.fields["angle"] = angle;
                if (minecartShutter.NativeRadii is { } radii)
                {
                    slot.SetCollisionRadii(radii.Y, radii.X);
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
                slot.SetAllocatedState(Byte(slot, 0), InteractionId.DoorController, shutter.SubId, shutter.NativeState);
                slot.fields["substate"] = shutter.NativeSubstate;
                slot.SetCounters(shutter.NativeCounter, (int)shutter.Counter2Alias);
                slot.SetPlanarMotion(shutter.NativeAngle, shutter.NativeSpeed);
                if (shutter.NativeDoorCollisionRadii is Vector2I radii)
                {
                    slot.SetCollisionRadii(radii.Y, radii.X);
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
                slot.SetVisibility(eye.Visible, (int)eye.NativeVisibleFlags);
                slot.SetAnimation(eye.NativeAnimationCounter, eye.NativeAnimationParameter);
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
                slot.SetAllocatedState(ordinaryEnabled, InteractionId.CreateObjectAtEachTileIndex,
                    scanner.NativeSubId, 0);
            }
            else if (actor is StatueEyeballSpawnerRoomEntity eyeSpawner)
            {
                // The placed scanner has ordinary admission until its
                // source dispatch has attempted the children and deletes.
                slot.SetAllocatedState(ordinaryEnabled, InteractionId.StatueEyeball,
                    eyeSpawner.NativeSubid, 0);
                slot.fields["visible"] = false;
            }
            else if (actor is EyePuzzleStatueRoomEntity puzzleEye && actor.PresentationNode is StatueEyeball puzzle)
            {
                slot.SetIdentityAndState(InteractionId.StatueEyeball, 4, puzzleEye.NativeState);
                slot.fields["substate"] = puzzleEye.NativeSubstate;
                slot.fields["counter1"] = puzzleEye.NativeCounter;
                slot.fields["visible"] = puzzle.Visible;
                slot.SetAnimation(puzzle.NativeAnimationCounter, puzzle.NativeAnimationParameter);
                if (puzzle.NativePalette is int palette) slot.fields["oam_flags"] = palette;
                SetPosition(slot, puzzle.Position);
            }
            else if (actor is GoronCaveRoomEntity { NativeInitializationPending:true } goron &&
                goron.Npc.Record is {Id:AgesInteractionId.GoronElder,SubId:2})
            {
                slot.SetIdentity(AgesInteractionId.GoronElder, 2);
                if (goron.NativeEnabledKnown) slot.fields["enabled"] = goron.NativeEnabled;
                slot.fields["state"]=0;
                slot.SetVisibility(false, 0);
                SetPosition(slot,goron.Npc.Position);
            }
            else if (actor is GoronCaveRoomEntity caveGoron)
            {
                var record = caveGoron.Npc.Record;
                slot.SetIdentity(record.Id, record.SubId);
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
                    slot.SetNpcVisibility(caveGoron.Npc);
                    if (caveGoron.Npc.Visible)
                        slot.fields["oam_flags"] = InteractionGraphicsHeaders.For(caveGoron.Npc.AssetRoot).GetRenderOamFlags(record.Id,record.SubId, record.Palette);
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
                                slot.SetCollisionRadii((int)radii.Y, (int)radii.X);
                                slot.SetAnimation(caveGoron.Npc.CurrentAnimationCounter, caveGoron.Npc.CurrentAnimationParameter);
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
                slot.SetIdentity(opening.Id, opening.Subid);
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
                            slot.SetCollisionRadii((int)radii.Y, (int)radii.X);
                        }
                        if (opening.Subid is >= 0 and <= 4 && opening.State == 3 ||
                            opening.Subid == 6 && opening.State == 6)
                        {
                            slot.SetPlanarMotion(opening.TroupeMotionAngle, opening.TroupeMotionSpeed);
                        }
                        if (opening.Subid is >= 0 and <= 7)
                        {
                            // interactionInitGraphics installs the imported
                            // palette/bank attribute; troupe scripts only
                            // select animation frames, not this register.
                            if (opening.Node.Visible) slot.fields["oam_flags"] = opening.NativeOamFlags;
                            slot.SetNpcVisibility(opening.Node);
                            SetPosition(slot, opening.Node.Position);
                            slot.SetAnimation(opening.Node.CurrentAnimationCounter, opening.Node.CurrentAnimationParameter);
                            if (opening.Node.CurrentNativeAnimationPointer is int cursor)
                                slot.fields["animation_pointer"] = cursor;
                        }
                    }
                }
                else if (opening.Id == 0xa5 && opening.Subid is 6 or 9)
                {
                    slot.fields["enabled"] = ordinaryEnabled;
                    slot.fields["state"] = opening.Initialized ? 1 : 0;
                    if (opening.Initialized)
                    {
                        SetPosition(slot, opening.Node.Position);
                        slot.fields["z_fixed"] = opening.ZFixed;
                        slot.fields["visible"] = opening.Node.Visible;
                        if (opening.Node.Visible) slot.fields["oam_flags"] = opening.NativeOamFlags;
                        if (opening.Node.NativeDrawFlags is int flags)
                            slot.fields["visible_flags"] = flags;
                        slot.SetAnimation(opening.Node.CurrentAnimationCounter, opening.Node.CurrentAnimationParameter);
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
                                slot.SetPlanarMotion(opening.Runner.ActorAngle("Self"), opening.Runner.ActorSpeed("Self"));
                            }
                            if (opening.ZFixed != 0)
                                slot.fields["speed_z"] = opening.SpeedZ;
                        }
                    }
                }
                else if (opening.Id == 0x88)
                {
                    slot.fields["enabled"] = (ordinaryEnabled) |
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
                                slot.SetAnimation(opening.Node.CurrentAnimationCounter, opening.Node.CurrentAnimationParameter);
                                if (opening.Node.CurrentNativeAnimationPointer is int cursor)
                                    slot.fields["animation_pointer"] = cursor;
                            }
                        }
                    }
                }
                else if (opening.Id == 0x77)
                {
                    slot.fields["enabled"] = ordinaryEnabled;
                    slot.fields["state"] = opening.Initialized ? 1 : 0;
                    if (opening.Initialized)
                    {
                        // The imported graphic attribute includes the native source bank and palette.
                        slot.fields["oam_flags"] = opening.NativeOamFlags;
                        CaptureSpriteTileSelection(slot, entities, opening,
                            InteractionGraphicsHeaders.For(opening.Node.AssetRoot).Get(opening.Id, opening.Subid),
                            opening.Node.Record.TileBase);
                        slot.SetNpcVisibility(opening.Node);
                        if (opening.Node.Visible)
                            SetPosition(slot, opening.Node.Position);
                    }
                }
                else if (opening.Id == 0x86)
                {
                    slot.fields["enabled"] = ordinaryEnabled;
                    slot.fields["state"] = opening.Initialized ? 1 : 0;
                    if (opening.Initialized)
                    {
                        // The imported graphic attribute includes the native source bank and palette.
                        slot.fields["oam_flags"] = opening.NativeOamFlags;
                        slot.fields["var03"] = opening.ExplosionSceneLatch;
                        SetPosition(slot, opening.Node.Position);
                        slot.SetNpcVisibility(opening.Node);
                        // INTERAC $86 uses common graphics index zero,
                        // so its actual render tile base has no VRAM slot offset.
                        slot.fields["oam_tile_base"] = opening.Node.Record.TileBase;
                        slot.SetAnimation(opening.Node.CurrentAnimationCounter, opening.Node.CurrentAnimationParameter);
                        if (opening.ExplosionAnimationPointer is int cursor)
                            slot.fields["animation_pointer"] = cursor;
                    }
                }
                else if (opening.Id == 0x85)
                {
                    // introSceneMusic.s uses only its physical lifecycle
                    // and the retained actual requested volume ($77).
                    slot.fields["enabled"] = ordinaryEnabled;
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
                            slot.SetPlanarMotion(opening.ImprisonmentAngle, opening.ImprisonmentSpeed);
                        }
                        if (opening.Subid == 0)
                            slot.fields["z_fixed"] = opening.ZFixed;
                        // dinImprisonedEvent initializes the same source
                        // attribute; only publish actual visible objects.
                        if (opening.Node.Visible && opening.Subid is >= 0 and <= 5)
                            slot.fields["oam_flags"] = opening.NativeOamFlags;
                        SetPosition(slot, opening.Node.Position);
                        slot.SetAnimation(opening.Node.CurrentAnimationCounter, opening.Node.CurrentAnimationParameter);
                        if ((opening.Subid is 0 or 5 || opening.Subid == 1 && opening.State == 0 || opening.Subid == 3 && opening.State == 1) &&
                            opening.Node.CurrentNativeAnimationPointer is int cursor)
                            slot.fields["animation_pointer"] = cursor;
                        slot.SetNpcVisibility(opening.Node);
                    }
                }
            }
            else if (actor is ShootingGalleryTargetDebrisRoomEntity && actor.PresentationNode is ShootingGalleryTargetDebris fragment)
            {
                // ball.s func_6bca uses checked objectCreateInteraction;
                // fallingRock_subid04/05 sets bit7 on state0.
                slot.SetAllocatedState((ordinaryEnabled) | (fragment.State != 0 ? 0x80 : 0), 0x92,
                    fragment.SubId, fragment.State);
                slot.fields["counter1"] = fragment.Counter;
                slot.fields["angle"] = fragment.Angle;
                if (fragment.State != 0) slot.fields["speed"] = fragment.Speed;
                slot.SetVisibility(fragment.Visible, fragment.Visible ? 0xc1 : 0);
                if (fragment.State != 0 && fragment.Visible)
                    slot.fields["oam_flags"] =
                        InteractionGraphicsHeaders.For(fragment.AssetRoot).GetRenderOamFlags(0x92,fragment.SubId, fragment.Palette);
                SetPosition(slot,fragment.PrecisePosition);
            }
            else if (actor is FallingRockRoomEntity rock)
            {
                slot.fields["id"] = 0x92;
                // The rock spawner and falling rock keep ordinary room
                // admission; debris and twinkles set the always-update bit.
                slot.fields["enabled"] = (ordinaryEnabled) | (rock.AlwaysUpdates ? 0x80 : 0);
                if(rock.SubId==3)
                {
                    slot.SetAnimation(rock.AnimationCounter, rock.AnimationParameter);
                }
                slot.fields["subid"] = rock.SubId;
                slot.fields["var03"] = rock.Var03;
                slot.fields["state"] = rock.State;
                slot.SetCounters(rock.Counter, rock.Counter2);
                slot.SetPlanarMotion(rock.Angle, rock.Speed);
                slot.fields["z_fixed"] = rock.ZFixed;
                slot.fields["visible"] = rock.Visible;
                if (rock.VisibleFlags is int flags) slot.fields["visible_flags"] = flags;
                if (rock.Visible && rock.NativeRenderOamFlags is int rockColors)
                    slot.fields["oam_flags"] = rockColors;
                SetPosition(slot, rock.PrecisePosition);
            }
            else if (actor is KillPuffRoomEntity && actor.PresentationNode is KillEnemyPuffEffect killPuff)
            {
                slot.SetIdentity(InteractionId.KillEnemyPuff, 0);
                slot.fields["enabled"] = (ordinaryEnabled) |
                    (killPuff.Initialized ? 0x80 : 0);
                slot.fields["state"] = killPuff.Initialized ? 1 : 0;
                slot.fields["anim_parameter"] = killPuff.AnimationParameter;
                if (killPuff.NativeAnimationCounter is int counter)
                    slot.fields["anim_counter"] = counter;
                slot.SetVisibility(killPuff.Visible, killPuff.NativeVisibleFlags);
                if (killPuff.Initialized && killPuff.Visible) slot.fields["oam_flags"] = killPuff.NativeRenderOamFlags;
                slot.fields["z_fixed"] = killPuff.ZHigh * 256;
                SetPosition(slot, killPuff.Position);
            }
            else if (actor is SarcophagusRoomEntity sarcophagus)
            {
                slot.SetAllocatedState((ordinaryEnabled) | sarcophagus.NativeGrabEnabled, 0x82,
                    sarcophagus.NativeSubId, sarcophagus.State);
                slot.fields["substate"] = sarcophagus.Substate;
                if (sarcophagus.State == 3)
                {
                    slot.fields["counter1"] = sarcophagus.Counter;
                    slot.fields["visible"] = sarcophagus.Visible;
                    if (sarcophagus.Visible)
                    {
                        slot.SetRenderFlags(sarcophagus.NativeBreakDrawFlags, sarcophagus.NativeBreakOamFlags);
                    }
                }
                SetPosition(slot, sarcophagus.Position);
            }
            else if (actor is RaftInteractionRoomEntity waitingRaft && Byte(slot,0) != 0)
            {
                // The actor binds and updates its actual native
                // physical INTERAC page, independent of mounted D1.
                slot.SetAllocatedState(Byte(slot,0), Byte(slot,1), Byte(slot,2), Byte(slot,4));
                slot.fields["direction"] = Byte(slot,8);
                slot.fields["visible_flags"] = Byte(slot,0x1a);
                if (waitingRaft.State != 0)
                {
                    slot.fields["visible"] = waitingRaft.Visible;
                    if (waitingRaft.Visible) slot.fields["oam_flags"] = waitingRaft.NativeRenderOamFlags;
                    slot.SetAnimation(Byte(slot,0x20), Byte(slot,0x21));
                }
                SetPosition(slot,waitingRaft.PrecisePosition);
            }
            else if (actor is ShovelDebrisRoomEntity && actor.PresentationNode is ShovelDebrisEffect chips)
            {
                // breakTileDebris.s:$0a state0 initializes the speed and
                // always-update flag. Actual outgoing slots retain bit7.
                slot.SetAllocatedState((ordinaryEnabled) | (chips.Initialized ? 0x80 : 0), 0x0a, 0,
                    chips.Initialized ? 1 : 0);
                slot.SetVisibility(chips.Visible, chips.NativeVisibleFlags);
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
                slot.SetAllocatedState(ordinaryEnabled, 0x21, 0x17, 0);
                slot.fields["y_fixed"] = chest.PackedPosition * 256;
                slot.fields["x_fixed"] = chest.NativeTriggerMask * 256;
            }
            else if (actor is OctogonInteractionRoomEntity octogonSplash && octogonSplash.NativeId == 0x8e)
            {
                // octogon.s allocates an ordinary slot and writes its
                // direction (not subid). State0 loads the splash animation.
                slot.SetAllocatedIdentity(ordinaryEnabled, octogonSplash.NativeId,
                    octogonSplash.NativeSubId);
                slot.fields["visible"] = octogonSplash.Visible;
                if (octogonSplash.State != 0 && octogonSplash.Visible)
                    slot.fields["oam_flags"] = octogonSplash.NativeRenderOamFlags;
                slot.fields["state"] = octogonSplash.State;
                slot.fields["direction"] = octogonSplash.NativeSplashDirection;
                slot.fields["visible_flags"] = octogonSplash.NativeVisibleFlags;
                if (octogonSplash.State == 1)
                {
                    slot.SetAnimation(octogonSplash.NativeSplashAnimationCounter, octogonSplash.NativeSplashAnimationParameter);
                }
            }
            else if (actor is MermaidTorchOrderRoomEntity torchOrder)
            {
                // miscPuzzles_subid07 keeps the original ordinary slot.
                // Counter1 caches the actual four-torch layout mask and
                // substate selects the next valid sequence entry.
                slot.SetAllocatedState(ordinaryEnabled, 0x90, 7, torchOrder.Initialized ? 1 : 0);
                slot.fields["substate"] = torchOrder.Step;
                slot.fields["counter1"] = torchOrder.LastLitMask;
            }
            else if (actor is OctogonInteractionRoomEntity octogonBubble && octogonBubble.NativeId == 0x91)
            {
                slot.SetAllocatedState(ordinaryEnabled, octogonBubble.NativeId,
                    octogonBubble.NativeSubId, octogonBubble.State);
                SetPosition(slot, octogonBubble.Position);
                slot.fields["z_fixed"] = octogonBubble.NativeZFixed;
                if (octogonBubble.NativeSubId == 1)
                {
                    if (octogonBubble.NativeParentSlot >= 0)
                        slot.fields["related_obj1"] = NativeObjectSlotBytes.AddressForPool(NativeObjectPool.Enemy, octogonBubble.NativeParentSlot);
                    if (octogonBubble.State == 1)
                        slot.fields["counter1"] = octogonBubble.Counter1;
                }
                else
                {
                    slot.SetVisibility(octogonBubble.Visible, octogonBubble.NativeVisibleFlags);
                    if (octogonBubble.State == 1 && octogonBubble.Visible)
                        slot.fields["oam_flags"] = octogonBubble.NativeRenderOamFlags;
                    if (octogonBubble.State == 1)
                    {
                        slot.SetCounters(octogonBubble.Counter1, octogonBubble.Counter2);
                        slot.SetPlanarMotion(octogonBubble.Angle, octogonBubble.NativeBubbleSpeed);
                        slot.fields["var30"] = unchecked((byte)octogonBubble.TurnStep);
                        slot.fields["var31"] = octogonBubble.Turns;
                    }
                }
            }
            else if (actor is SideScrollBubbleRoomEntity bubble)
            {
                slot.SetAllocatedState(ordinaryEnabled, 0x91, 0, bubble.Initialized ? 1 : 0);
                SetPosition(slot, bubble.PrecisePosition);
                slot.SetVisibility(bubble.Visible, bubble.NativeVisibleFlags);
                if (bubble.Initialized)
                {
                    if (bubble.Visible) slot.fields["oam_flags"] = bubble.NativeRenderOamFlags;
                    slot.fields["counter1"] = bubble.TurnCounter;
                    slot.SetPlanarMotion(bubble.Angle, bubble.NativeSpeed);
                    slot.fields["var30"] = bubble.NativeTurnStep;
                    slot.fields["var31"] = bubble.TurnsRemaining;
                }
            }
            else if (actor is PatchRoomEntity patchBody && patchBody.Npc.Record.SubId is 0 or 1)
            {
                if (patchBody.NativeEnabled is int enabled) slot.fields["enabled"] = enabled;
                slot.SetIdentityAndState(patchBody.Npc.Record.Id, patchBody.Npc.Record.SubId, patchBody.NativePatchState);
                slot.fields["visible"] = patchBody.Npc.Visible;
                if (!patchBody.NativeInitializationPending && patchBody.Npc.NativeDrawFlags is int flags)
                    slot.fields["visible_flags"] = flags;
                if (!patchBody.NativeInitializationPending && patchBody.Npc.Visible)
                {
                    var npc = patchBody.Npc;
                    slot.fields["oam_flags"] = InteractionGraphicsHeaders.For(npc.AssetRoot).GetRenderOamFlags(npc.Record.Id,npc.Record.SubId, npc.Record.Palette);
                }
            }
            else if (actor is PatchBeetleManagerRoomEntity manager)
            {
                slot.SetAllocatedState(ordinaryEnabled, 0x94, 3, manager.NativeState);
                if (manager.NativeState != 0) slot.fields["counter1"] = manager.NativeCounter;
                if (manager.SourceNpc is { } parent && entities.InteractionSlots.OccupiedSlots()
                    .FirstOrDefault(pair => ReferenceEquals(pair.Entity?.PresentationNode, parent)) is { Entity: not null } binding)
                    slot.fields["related_obj1"] = NativeObjectSlotBytes.AddressForPool(NativeObjectPool.Interaction, binding.Index);
            }
            else if (actor is PatchRoomEntity brokenPatchItem && brokenPatchItem.Npc.Record.SubId is 4 or 5)
            {
                // patch_subid02 allocates the real child and relatedObj1.
                slot.SetAllocatedIdentity(ordinaryEnabled, brokenPatchItem.Npc.Record.Id,
                    brokenPatchItem.Npc.Record.SubId);
                if (brokenPatchItem.BrokenItemState is int brokenState)
                {
                    slot.fields["state"] = brokenState;
                    if (brokenState != 0)
                    {
                        var npc = brokenPatchItem.Npc;
                        slot.SetNpcVisibility(npc);
                        if (npc.Visible) slot.fields["oam_flags"] = InteractionGraphicsHeaders.For(npc.AssetRoot).GetRenderOamFlags(npc.Record.Id,npc.Record.SubId, npc.Record.Palette);
                    }
                }
                if (brokenPatchItem.BrokenItemCart is { } cartOwner)
                {
                    int cartIndex = entities.InteractionSlots.IndexOf(cartOwner);
                    if (cartIndex >= 0) slot.fields["related_obj1"] = NativeObjectSlotBytes.AddressForPool(NativeObjectPool.Interaction, cartIndex);
                }
            }
            else if (actor is PatchRoomEntity fixedPatchItem && fixedPatchItem.Npc.Record.SubId is 6 or 7 &&
                fixedPatchItem.FixedItemState is int fixedState)
            {
                // patch_subid01's successful objectCreateInteraction
                // allocates the repaired item with a live parent pointer.
                slot.SetAllocatedState(ordinaryEnabled, fixedPatchItem.Npc.Record.Id,
                    fixedPatchItem.Npc.Record.SubId, fixedState);
                if (fixedState != 0)
                {
                    var npc = fixedPatchItem.Npc;
                    slot.SetNpcVisibility(npc);
                    if (npc.Visible) slot.fields["oam_flags"] = npc.NativeExplicitOamFlags ??
                        (InteractionGraphicsHeaders.For(npc.AssetRoot).GetRenderOamFlags(npc.Record.Id,npc.Record.SubId, npc.Record.Palette));
                }
                if (fixedPatchItem.FixedItemCounter is int fixedCounter)
                    slot.fields["counter1"] = fixedCounter;
                if (fixedPatchItem.FixedItemParent is { } fixedParent && entities.InteractionSlots.OccupiedSlots()
                    .FirstOrDefault(pair => ReferenceEquals(pair.Entity?.PresentationNode, fixedParent)) is { Entity: not null } parentBinding)
                    slot.fields["related_obj1"] = NativeObjectSlotBytes.AddressForPool(NativeObjectPool.Interaction, parentBinding.Index);
            }
            else if (actor is PatchRoomEntity patchCart && patchCart.Npc.Record.SubId == 2)
            {
                slot.SetAllocatedState(ordinaryEnabled, patchCart.Npc.Record.Id, 2, patchCart.CartState);
                SetPosition(slot, patchCart.CartPosition);
                slot.fields["visible"] = patchCart.Npc.Visible;
                if (patchCart.CartState != 0)
                {
                    slot.SetPlanarMotion(patchCart.CartAngle, patchCart.CartSpeed);
                    slot.SetCollisionRadii((int)patchCart.Npc.LiveCollisionRadii.Y, (int)patchCart.Npc.LiveCollisionRadii.X);
                    slot.SetAnimation(patchCart.Npc.CurrentAnimationCounter, patchCart.Npc.CurrentAnimationParameter);
                    if (patchCart.Npc.NativeDrawFlags is int flags)
                        slot.fields["visible_flags"] = flags;
                    if (patchCart.Npc.Visible)
                        slot.fields["oam_flags"] = InteractionGraphicsHeaders.For(patchCart.Npc.AssetRoot).GetRenderOamFlags(patchCart.Npc.Record.Id,2, patchCart.Npc.Record.Palette);
                }
            }
            else if (actor is MakuLinkStatueRoomEntity { Initialized: false, Finished: false } pendingStatue &&
                pendingStatue.Node is NpcCharacter statueNpc && statueNpc.Record.SubId == 0x15)
            {
                // $6b:$15's finished-game predicate is its state-zero
                // handler, not a room parser condition.
                slot.SetAllocatedState(ordinaryEnabled, statueNpc.Record.Id, statueNpc.Record.SubId,
                    0);
            }
            else if (actor is MakuPortalDecorationRoomEntity { Finished: false } portalSpawner)
            {
                // $dc:$14 is the ordinary placed one-visit producer.
                slot.SetAllocatedState(ordinaryEnabled, AgesInteractionId.Miscellaneous2, 0x14, 0);
            }
            else if (actor is TriforceStonePlacedRoomEntity stone)
            {
                slot.SetAllocatedState(ordinaryEnabled, stone.Id, stone.SubId, stone.State);
                SetPosition(slot, stone.PrecisePosition);
                slot.fields["visible"] = stone.Npc.Visible;
                if (stone.State == 1)
                {
                    slot.fields["substate"] = stone.Substate;
                    if (stone.Npc.NativeDrawFlags is int flags)
                        slot.fields["visible_flags"] = flags;
                    if (stone.Npc.Visible) slot.fields["oam_flags"] =
                        InteractionGraphicsHeaders.For(stone.Npc.AssetRoot).GetRenderOamFlags(stone.Id,stone.SubId, stone.Npc.Record.Palette);
                    if (stone.Substate < 2)
                    {
                        slot.SetCollisionRadii((int)stone.Npc.LiveCollisionRadii.Y, (int)stone.Npc.LiveCollisionRadii.X);
                    }
                    if (stone.NativeCounter1 is int counter) slot.fields["counter1"] = counter;
                    if (stone.Substate == 1)
                    {
                        slot.SetPlanarMotion(stone.Angle, stone.Speed);
                    }
                }
            }
            else if (actor is NativeSplashRoomEntity && actor.PresentationNode is SplashEffect splash)
            {
                slot.SetIdentity(splash.NativeId, splash.NativeSubId);
                slot.fields["enabled"] = (ordinaryEnabled) | (splash.Initialized ? 0x80 : 0);
                slot.fields["state"] = splash.Initialized ? 1 : 0;
                slot.SetVisibility(splash.Visible, splash.NativeVisibleFlags);
                if (splash.Initialized && splash.Visible) slot.fields["oam_flags"] = splash.NativeRenderOamFlags;
                SetPosition(slot, splash.Position);
                if (splash.Initialized)
                {
                    slot.SetAnimation(splash.AnimationCounter, splash.CurrentParameter);
                }
            }
            else if (actor is SwordBeamClinkRoomEntity clink)
            {
                slot.fields["id"] = 7;
                slot.fields["enabled"] = clink.NativeEnabled(outgoing);
                slot.fields["state"] = clink.NativeState;
                var clinkVisual = (ClinkEffect)clink.Node;
                slot.fields["subid"] = clinkVisual.NativeSubId;
                slot.SetVisibility(clinkVisual.Visible, clinkVisual.NativeVisibleFlags);
                if (clink.NativeState != 0 && clinkVisual.Visible)
                    slot.fields["oam_flags"] = clinkVisual.NativeRenderOamFlags;
            }
            else if (actor is StationaryDebrisRoomEntity && actor.PresentationNode is StationaryDebrisEffect debris)
            {
                slot.SetIdentity(debris.InteractionId, debris.NativeSubId);
                slot.fields["enabled"] = (ordinaryEnabled) |
                    (debris.Initialized && debris.AlwaysUpdates ? 0x80 : 0);
                slot.fields["state"] = debris.Initialized ? 1 : 0;
                slot.SetAnimation(debris.NativeAnimationCounter, debris.Initialized ? debris.CurrentParameter : 0);
                slot.SetVisibility(debris.Visible, debris.NativeVisibleFlags);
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
                slot.SetAllocatedIdentity(ordinaryEnabled, pastBipin.Npc.Record.Id,
                    pastBipin.Npc.Record.SubId);
                if (pastBipin.NativePresentationInitialized && pastBipin.Npc.NativeDrawFlags is int flags)
                {
                    slot.SetVisibility(pastBipin.Npc.Visible, flags);
                    if (pastBipin.Npc.Visible)
                        slot.fields["oam_flags"] = InteractionGraphicsHeaders.For(pastBipin.Npc.AssetRoot).GetRenderOamFlags(InteractionId.Bipin,0x0a, pastBipin.Npc.Record.Palette);
                }
            }
            else if (actor is NpcTalkRoomEntity { Npc: ComedianCharacter } comedian)
            {
                // interactionCode65 is an ordinary source-placed
                // interaction; the actual comedian script never sets bit7.
                slot.SetAllocatedIdentity(ordinaryEnabled, comedian.Npc.Record.Id,
                    comedian.Npc.Record.SubId);
                if (comedian.Npc is ComedianCharacter { NativePresentationInitialized:false })
                {
                    slot.SetVisibility(false, 0);
                }
                else if (comedian.Npc is ComedianCharacter performer &&
                    performer.NativeDrawFlags is int flags)
                {
                    slot.SetVisibility(performer.Visible, flags);
                    if (performer.Visible)
                        slot.fields["oam_flags"] = InteractionGraphicsHeaders.For(performer.AssetRoot).GetRenderOamFlags(AgesInteractionId.Comedian,performer.Record.SubId, performer.Record.Palette);
                }
            }
            else if (actor is INativeNpcObservationSource npcState && actor.PresentationNode is NpcCharacter cutsceneNpc &&
                npcState.CaptureNativeNpcSlot() is NativeNpcObservation snapshot)
            {
                slot.SetIdentity(cutsceneNpc.Record.Id, snapshot.NativeSubid ?? cutsceneNpc.Record.SubId);
                if (actor is PhysicalCutsceneNpcRoomEntity physical)
                {
                    // state zero already wrote the physical header. Ghost Veran's
                    // always-update owner retains the room admission bits; the
                    // human form's ordinary allocation is never rewritten by its script.
                    slot.fields["enabled"] = physical.UpdatesDuringDialogue
                        ? ordinaryEnabled | (Byte(slot, 0) & 0x80) : Byte(slot, 0);
                }
                else if (snapshot.Enabled is int enabled) slot.fields["enabled"] = enabled;
                if (actor is PirateShipRoomEntity)
                {
                    // checkLoadPirateShip writes enabled=$01 to reserved
                    // D140; the placed departure variants use the ordinary
                    // parser and no pirateShip handler sets bit7.
                    slot.fields["enabled"] = ordinaryEnabled;
                }
                if (actor is PirateShipRoomEntity { State: not 0 } && cutsceneNpc.Visible)
                    slot.fields["oam_flags"] = InteractionGraphicsHeaders.For(cutsceneNpc.AssetRoot).GetRenderOamFlags(cutsceneNpc.Record.Id,cutsceneNpc.Record.SubId, cutsceneNpc.Record.Palette);
                if (actor is LinkedSwordRoomEntity)
                {
                    // ralph_createLinkedSwordAnimation uses the ordinary
                    // interaction allocator. The sword handler retains
                    // the room admission bits until parent retirement.
                    slot.fields["enabled"] = ordinaryEnabled;
                }
                if (actor is ForestNpcRoomEntity forestNpc)
                {
                    // The native placed forest NPC never sets always-update.
                    slot.fields["enabled"] = ordinaryEnabled;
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
                if (actor is PhysicalCutsceneNpcRoomEntity) slot.fields["state"] = Byte(slot, 4);
                else if (snapshot.State is int state) slot.fields["state"] = state;
                if (snapshot.Substate is int substate) slot.fields["substate"] = substate;
                if (snapshot.Counter1 is int counter) slot.fields["counter1"] = counter;
                if (snapshot.ScriptCommandIndex is int command) slot.fields["script_command_index"] = command;
                // The owner retains actual logical position and animation
                // rather than fabricating a full native WRAM mirror.
                if (snapshot.Position is OracleObjectPosition logicalPosition)
                {
                    slot.SetFixedXY(logicalPosition.XFixed, logicalPosition.YFixed);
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
                            (InteractionGraphicsHeaders.For(cutsceneNpc.AssetRoot).GetRenderOamFlags(cutsceneNpc.Record.Id,cutsceneNpc.Record.SubId, cutsceneNpc.Record.Palette));
                    slot.SetAnimation(cutsceneNpc.CurrentAnimationCounter, cutsceneNpc.CurrentAnimationParameter);
                    if (cutsceneNpc.NativeDrawFlags is int flags)
                        slot.fields["visible_flags"] = flags;
                }
            }
            else if (actor is DimitriDepartureRoomEntity && Byte(slot,0) != 0)
            {
                // The actual native interaction owner writes these live
                // physical identity and dispatch registers. It never has
                // a visible NPC body, so do not infer presentation bytes.
                slot.SetAllocatedState(Byte(slot,0), Byte(slot,1), Byte(slot,2), Byte(slot,4));
            }
            else if (actor is ConditionalEventOwnedNpcRoomEntity nayruConditional &&
                nayruConditional.Npc.Record is { Id: AgesInteractionId.Nayru, SubId: 1 } && Byte(slot,0) == 0)
            {
                // nayruState0/@init01 admits or deletes this real placed
                // event NPC. The source hides the sprite, not its slot.
                slot.SetAllocatedState(ordinaryEnabled, nayruConditional.Npc.Record.Id,
                    nayruConditional.Npc.Record.SubId, nayruConditional.NativeInitializationPending ? 0 : 1);
            }
            else if (actor is SymmetryCompanionBarrierRoomEntity symmetryBarrier && Byte(slot, 0) == 0)
            {
                // Ordinary source placement; companionScript_subid0d
                // never changes state or the ordinary enable bits.
                // The live physical owner can survive an unavailable
                // raw mirror during room-transition capture.
                slot.SetAllocatedState(ordinaryEnabled, symmetryBarrier.NativePlacement.Id,
                    symmetryBarrier.NativePlacement.SubId, 0);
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
                if (actor.PresentationNode is NpcCharacter { NativeState: { } observedState } observedNpc)
                {
                    // Source writes, not provisional allocation geometry.
                    if (observedState.HasPublished(NativeInteractionObservation.CollisionRadii))
                        slot.SetCollisionRadii(Byte(slot, 0x26), Byte(slot, 0x27));
                    if (observedState.HasPublished(NativeInteractionObservation.Button))
                        slot.fields["var31"] = Byte(slot, 0x31);
                    if (observedState.HasPublished(NativeInteractionObservation.TextId))
                    {
                        slot.fields["var32"] = Byte(slot, 0x32);
                        slot.fields["var33"] = Byte(slot, 0x33);
                    }
                    if (observedNpc.NativeFacingCooldownPublished)
                        slot.fields["invincibility_counter"] = Byte(slot, 0x2b);
                }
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
                    slot.SetAnimation(npc.CurrentAnimationCounter, npc.CurrentAnimationParameter);
                    if (npc.NativeDrawFlags is int flags) slot.fields["visible_flags"] = flags;
                    else slot.fields.Remove("visible_flags");
                    if (actor is AttachedInteractionSparkleRoomEntity && npc.Visible)
                        slot.fields["oam_flags"] = InteractionGraphicsHeaders.For(npc.AssetRoot).GetRenderOamFlags(npc.Record.Id,npc.Record.SubId, npc.Record.Palette);
                }
            }
            if (actor is VasuShopNpcRoomEntity vasu && vasu.NativeEnabled is int vasuEnabled)
            {
                // The actual scroll owner supplies the low allocation
                // phase; bit7 is published by the handler and read by dispatch.
                slot.SetAllocatedIdentity((vasuEnabled & 0x80) | (ordinaryEnabled), vasu.Npc.Record.Id,
                    vasu.Npc.Record.SubId);
                if (!vasu.NativeInitializationPending)
                {
                    slot.SetNpcVisibility(vasu.Npc);
                    if (vasu.Npc.Visible)
                        slot.fields["oam_flags"] = vasu.Npc.NativeExplicitOamFlags ??
                            (InteractionGraphicsHeaders.For(vasu.Npc.AssetRoot).GetRenderOamFlags(vasu.Npc.Record.Id, vasu.Npc.Record.SubId, vasu.Npc.Record.Palette));
                }
            }
            if (actor is Room149NpcRoomEntity family && family.Node is NpcCharacter familyNpc)
            {
                slot.SetAllocatedState(ordinaryEnabled, familyNpc.Record.Id, familyNpc.Record.SubId,
                    family.NativeInitializationPending ? 0 : 1);
            }
            if (actor is WaitingNayruAnimalRoomEntity waitingAnimal)
            {
                slot.SetAllocatedState(ordinaryEnabled, waitingAnimal.Npc.Record.Id,
                    waitingAnimal.Npc.Record.SubId, waitingAnimal.NativeState);
                if (waitingAnimal.Npc.Record.Id != 0x4b)
                    slot.fields["var03"] = waitingAnimal.Npc.Record.Var03;
                SetPosition(slot, waitingAnimal.Npc.Position);
            }
            if (actor is BusinessScrubRoomEntity scrub)
            {
                slot.SetAllocatedState(Byte(slot, 0), Byte(slot, 1), Byte(slot, 2), scrub.NativeState);
            }
            if (actor is BusinessScrubBushRoomEntity bush)
            {
                slot.SetAllocatedState(Byte(slot, 0), Byte(slot, 1), Byte(slot, 2), bush.NativeState);
                slot.fields["var18"] = Byte(slot, 0x18);
                if (bush.NativeVisibleFlags is int bushFlags)
                {
                    slot.SetVisibility((bushFlags & 0x80) != 0, bushFlags);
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
                slot.fields.TryAdd("oam_flags", InteractionGraphicsHeaders.For(treeNpc.AssetRoot).GetRenderOamFlags(0x87,treeNpc.Record.SubId, treeNpc.Record.Palette));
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
                slot.fields.TryAdd("oam_flags", InteractionGraphicsHeaders.For(slidingBlock.AssetRoot).GetRenderOamFlags(0x6b,0x0d, slidingBlock.Record.Palette));
            if (actor is GoronBombStatueRoomEntity statue)
            {
                slot.SetAllocatedState(ordinaryEnabled, statue.Npc.Record.Id, statue.Npc.Record.SubId,
                    statue.NativeState);
                if (statue.NativeState != 0 && statue.Npc.NativeDrawFlags is int statueFlags)
                {
                    slot.SetVisibility(statue.Npc.Visible, statueFlags);
                    if (statue.Npc.Visible) slot.fields["oam_flags"] =
                        InteractionGraphicsHeaders.For(statue.Npc.AssetRoot).GetRenderOamFlags(statue.Npc.Record.Id,statue.Npc.Record.SubId, statue.Npc.Record.Palette);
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
                slot.SetAllocatedState(ordinaryEnabled, villager.Npc.Record.Id, villager.Npc.Record.SubId,
                    villager.NativeGenericHandlerState);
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
                slot.TryAddUninitializedAllocation(ordinaryEnabled, pendingOrdinary.Npc.Record.Id, pendingOrdinary.Npc.Record.SubId);
            }
            if (actor is MonkeyRoomEntity savedMonkey)
            {
                // INTERAC$39:$05 uses the placed or getFreeInteractionSlot
                // page, with ordinary enable bits throughout its source
                // admission, child initialization and active script.
                slot.SetAllocatedIdentity(ordinaryEnabled, 0x39, 5);
                slot.fields["var03"] = savedMonkey.Index;
                slot.fields["state"] = savedMonkey.NativeState;
            }
            if (actor is AgesScriptNpcRoomEntity { NativePendingPostgamePlacement: true } postgame)
            {
                // The five placed postgame actors reserve actual pages
                // before their original state-zero predicates run.
                slot.SetAllocatedIdentity(ordinaryEnabled, postgame.Npc.Record.Id,
                    postgame.Npc.Record.SubId);
                slot.fields["var03"] = postgame.Npc.Record.Var03;
                slot.fields["state"] = 0;
                SetPosition(slot,postgame.Npc.Position);
            }
            if (actor is MamamuRoamingDogRoomEntity { State: 0, Finished: false } pendingDog &&
                pendingDog.Node is NpcCharacter dogNpc)
            {
                // dog_subid01 checks the quest and current room selector
                // only after ordinary allocation.
                slot.TryAddUninitializedAllocation(ordinaryEnabled, dogNpc.Record.Id, dogNpc.Record.SubId);
            }
            if (actor is StoneRabbitRoomEntity { ReservesInitializationSlot: true } pendingRabbit)
            {
                // rabbitMain.s initializes graphics before the actual
                // stone predicate. The original page remains allocated
                // until that state-zero visit decides to delete.
                slot.TryAddUninitializedAllocation(ordinaryEnabled, pendingRabbit.Npc.Record.Id, pendingRabbit.Npc.Record.SubId);
            }
            if (actor is ConditionalEventOwnedNpcRoomEntity { NativeInitializationPending: true } pendingActor)
            {
                // This adapter is created exclusively from a placed native
                // interaction. All its source predicates run after the
                // ordinary allocation, before any handler sets bit7.
                slot.TryAddUninitializedAllocation(ordinaryEnabled, pendingActor.Npc.Record.Id, pendingActor.Npc.Record.SubId);
            }
            if (actor is NayruHouseNpcRoomEntity house)
            {
                // impaNpc.s subid00, nayru.s subid0b and zelda.s
                // subid07 reject state0 or keep the actual placed slot.
                slot.SetAllocatedState(ordinaryEnabled, house.Npc.Record.Id, house.Npc.Record.SubId,
                    house.NativeGenericHandlerState);
                if (house.NativeGenericHandlerState == 1 && house.Npc.Record.Id == AgesInteractionId.ImpaNpc)
                    slot.fields["var03"] = house.Npc.Record.Var03;
            }
            if (actor is OldManRupeesRoomEntity rupeeMan)
            {
                // oldManWithRupees.s has ordinary source placement
                // and never sets the always-update bit.
                slot.SetAllocatedState(ordinaryEnabled, rupeeMan.Npc.Record.Id, rupeeMan.Npc.Record.SubId,
                    rupeeMan.NativeInitializationPending ? 0 : 1);
                slot.SetNpcVisibility(rupeeMan.Npc);
                if (!rupeeMan.NativeInitializationPending && rupeeMan.Npc.Visible)
                    slot.fields["oam_flags"] = InteractionGraphicsHeaders.For(rupeeMan.Npc.AssetRoot).GetRenderOamFlags(rupeeMan.Npc.Record.Id,rupeeMan.Npc.Record.SubId, rupeeMan.Npc.Record.Palette);
            }
            if (actor is NpcRoomEntity ordinary && ordinary.NativeGenericScriptCursor is int genericCursor)
            {
                // The actual bound ordinary host reached the shared ROM
                // interpreter. The synthetic $97 transfer has no cursor
                // in genericNpcScript and is deliberately not exposed.
                slot.SetIdentity(ordinary.Npc.Record.Id, ordinary.Npc.Record.SubId);
                slot.fields["related_obj2"] = genericCursor;
            }
            if (actor is SwitchTriggerTranslatorRoomEntity switchTranslator)
            {
                // Ages triggerTranslator.s never advances state0.
                // Ordinary placement retains enabled1 until the common
                // outgoing mark enables bit1 and the handler deletes.
                slot.SetAllocatedState(ordinaryEnabled, 0x24, switchTranslator.NativeSubId, 0);
            }
            if (actor is CollapsingFloorRoomEntity collapsingFloor)
            {
                slot.SetAllocatedState(ordinaryEnabled, 0xdc, 0x0b, collapsingFloor.State);
                SetPosition(slot, collapsingFloor.Node.Position);
                if (collapsingFloor.State is 2 or 3) slot.fields["counter1"] = collapsingFloor.Counter;
            }
            if (actor is CompanionTutorialRoomEntity tutorial)
            {
                slot.SetAllocatedState(ordinaryEnabled, tutorial.Record.Id, tutorial.Record.SubId,
                    tutorial.State);
                slot.fields["visible"] = false;
                SetPosition(slot, tutorial.Position);
            }
            if (actor is TrampolineRoomEntity trampoline)
            {
                slot.SetIdentityAndState(0x7c, trampoline.NativeSubId, trampoline.NativeState);
                slot.fields["counter1"] = trampoline.NativeCounter1;
                slot.fields["angle"] = trampoline.NativeAngle;
                slot.fields["visible"] = trampoline.Visible;
                SetPosition(slot, trampoline.Position);
            }
            if (actor is DungeonSpinnerRoomEntity spinner)
            {
                slot.SetAllocatedState(ordinaryEnabled, InteractionId.Spinner, spinner.NativeSubid,
                    spinner.NativeState);
                slot.fields["counter1"] = spinner.NativeCounter1;
                slot.SetVisibility(spinner.Visible, spinner.NativeVisibleFlags);
                if (spinner.NativeState != 0 && spinner.Visible) slot.fields["oam_flags"] = spinner.NativeRenderOamFlags;
                slot.SetAnimation(spinner.NativeAnimationCounter, spinner.NativeAnimationParameter);
                SetPosition(slot, spinner.NativePosition);
                if (spinner.NativeState != 0) slot.fields["angle"] = spinner.NativeAngle;
                if (spinner.NativeCollisionRadius is int radius)
                {
                    slot.SetCollisionRadii(radius, radius);
                }
            }
            if (actor is DungeonSpinnerArrowRoomEntity arrow)
            {
                slot.SetAllocatedState(ordinaryEnabled, InteractionId.Spinner, 2, arrow.NativeState);
                slot.fields["angle"] = arrow.NativeAngle;
                slot.SetAnimation(arrow.NativeAnimationCounter, arrow.NativeAnimationParameter);
                slot.SetVisibility(arrow.Visible, arrow.NativeVisibleFlags);
                if (arrow.NativeState != 0 && arrow.Visible) slot.fields["oam_flags"] = arrow.NativeRenderOamFlags;
                SetPosition(slot, arrow.Position);
            }
            if (actor is DungeonRollerRoomEntity roller)
            {
                slot.SetIdentityAndState(InteractionId.Roller, roller.NativeSubId, roller.State);
                slot.SetCounters(roller.PushWait, roller.ReturnWait);
                slot.fields["angle"] = roller.NativeAngle;
                slot.SetAnimation(roller.NativeAnimationCounter, roller.NativeAnimationParameter);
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
            if (pendingPlaced && actor is not null && entities.ObjectGraphics.DeclaredIdentityOf(actor) is { } placed)
            {
                slot.TryAddUninitializedAllocation(ordinaryEnabled, placed.Id, placed.SubId);
            }
        }
    }
}
