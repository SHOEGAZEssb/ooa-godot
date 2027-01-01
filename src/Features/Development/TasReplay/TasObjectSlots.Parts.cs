namespace Oracles;

internal sealed partial record TasObjectSlots
{
    private sealed partial class CaptureContext
    {
        private void CapturePart(int i, TasObjectSlot slot)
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
                slot.SetIdentityAndState(fire.PartId, fire.SubId, fire.State);
                slot.fields["counter1"] = fire.Counter;
                slot.fields["angle"] = fire.Angle;
                slot.SetVisibility(fire.Visible, fire.NativeVisibleFlags);
                if (fire.State != 0 && fire.Visible)
                    slot.fields["oam_flags"] = fire.NativeRenderOamFlags;
            }
            else if (actor.PresentationNode is BeamosBeamPart beam)
            {
                // beamos.s calls ecom_spawnProjectile; the source
                // counter1 low bit selects the actual segment subtype.
                slot.SetIdentityAndState(0x29, beam.SubId, beam.State);
                slot.fields["counter1"] = beam.Counter;
                slot.fields["angle"] = beam.Angle;
                slot.SetVisibility(beam.Visible, beam.NativeVisibleFlags);
                if (beam.State != 0 && beam.Visible)
                    slot.fields["oam_flags"] = beam.NativeRenderOamFlags;
                SetPosition(slot, beam.NativePrecisePosition);
            }
            else if (actor.PresentationNode is StalfosBoneProjectile bone)
            {
                // stalfos_state0c calls ecom_spawnProjectile with $1c.
                slot.fields["id"] = 0x1c;
                slot.fields["subid"] = 0; // source ecom_spawnProjectile allocates a cleared subtype.
                slot.SetVisibility(bone.Visible, bone.NativeVisibleFlags);
                if (bone.State != HostileProjectileState.Initializing && bone.Visible)
                    slot.fields["oam_flags"] = bone.NativeRenderOamFlags;
                slot.fields["state"] = bone.State == HostileProjectileState.Bouncing ? 2 : (int)bone.State;
                slot.fields["counter1"] = bone.Counter;
            }
            else if(actor.PresentationNode is ShootingGalleryBall ball)
            {
                slot.SetIdentity(0x38, 0);
                slot.fields["state"]=ball.NativeState;
                slot.fields["angle"]=ball.NativeAngle;
                slot.fields["speed"]=ball.Speed;
                slot.fields["counter1"]=ball.CollisionCounter;
                slot.SetVisibility(ball.NativeState!=0, ball.NativeVisibleFlags);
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
                slot.SetIdentity(0x49, waveSpawner.NativeSubId);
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
                slot.SetIdentityAndState(0x11, (int)volcanoRock.Kind, volcanoRock.State);
                SetPosition(slot, volcanoRock.Position);
                if (volcanoRock.State != 0)
                {
                    slot.SetPlanarMotion(volcanoRock.Angle, volcanoRock.Speed);
                    slot.fields["z_fixed"] = volcanoRock.ZFixed;
                    slot.fields["speed_z"] = volcanoRock.SpeedZ;
                    slot.fields["visible"] = volcanoRock.Visible;
                    if (volcanoRock.Visible)
                    {
                        slot.SetRenderFlags(volcanoRock.NativeRenderVisibleFlags, volcanoRock.NativeRenderOamFlags);
                    }
                    if (volcanoRock.Kind == VolcanoRockKind.Falling && volcanoRock.State == 2)
                        slot.fields["counter1"] = volcanoRock.Counter;
                }
            }
            else if (actor.PresentationNode is FallingBoulder fallingBoulder)
            {
                slot.SetIdentityAndState(0x45, fallingBoulder.SubId, fallingBoulder.State);
                slot.fields["visible_flags"] = fallingBoulder.NativeVisibleFlags;
                if (fallingBoulder.State != 0 && fallingBoulder.Visible)
                    slot.fields["oam_flags"] = fallingBoulder.NativeRenderOamFlags;
                slot.SetFixedXY(fallingBoulder.FixedPosition.XFixed, fallingBoulder.FixedPosition.YFixed);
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
                slot.SetIdentityAndState(PartId.Switch, dungeonSwitch.SwitchMask, dungeonSwitch.NativeInitialized ? 1 : 0);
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
                slot.SetIdentityAndState(MoonlitGrottoCrystalRoomEntity.NativePartId, crystal.SwitchMask,
                    crystal.NativeInitialized ? 1 : 0);
                SetPosition(slot, crystal.Position);
                if (crystal.NativeInitialized)
                {
                    slot.SetVisibility(crystal.Visible, crystal.NativeVisibleFlags);
                    if (crystal.Visible) slot.fields["oam_flags"] = crystal.NativeRenderOamFlags;
                    slot.fields["collision_type"] = crystal.NativeCollisionType;
                    slot.fields["collision_mode"] = MoonlitGrottoCrystalRoomEntity.NativeCollisionMode;
                    slot.SetCollisionRadii(crystal.NativeCollisionRadii.Y, crystal.NativeCollisionRadii.X);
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
                    slot.SetVisibility(orb.Visible, orb.NativeVisibleFlags);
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
                    slot.SetVisibility(flame.Visible, (flame.Visible ? 0x80 : 0) | ObjectDrawPriority.ToVisibleBucket(flame.ZIndex));
                    if (flame.Visible) slot.fields["oam_flags"] = flame.NativeRenderOamFlags;
                    slot.SetAnimation(flame.AnimationCounter, flame.AnimationParameter);
                }
            }
            else if (actor is WallArrowShooterRoomEntity shooter)
            {
                slot.SetIdentityAndState(PartId.WallArrowShooter, shooter.SubId, shooter.State);
                slot.fields["counter1"] = shooter.Counter;
                slot.fields["angle"] = shooter.Angle;
                slot.fields["visible"] = shooter.Visible;
                SetPosition(slot, shooter.Position);
            }
            else if (actor is RotatableSeedThingRoomEntity reflector)
            {
                slot.SetIdentityAndState(PartId.RotatableSeedThing, reflector.NativeSubId, reflector.Initialized ? 1 : 0);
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
                    slot.SetCollisionRadii((int)reflector.CollisionRadii.Y, (int)reflector.CollisionRadii.X);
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
                slot.SetIdentityAndState(PartId.RotatableSeedThing, 3, reflectorChild.Initialized ? 1 : 0);
                int parentIndex = entities.PartSlots.IndexOf(reflectorChild.Parent);
                if (parentIndex >= 0)
                    slot.fields["related_obj1"] = NativeObjectSlotBytes.AddressForPool(NativeObjectPool.Part, parentIndex);
                if (reflectorChild.Initialized)
                {
                    slot.fields["z_fixed"] = reflectorChild.NativeZFixed;
                    SetPosition(slot, reflectorChild.Position);
                    slot.fields["visible"] = reflectorChild.Visible;
                    slot.fields["anim_parameter"] = reflectorChild.SeedBounceOrientation;
                    slot.SetCollisionRadii((int)reflectorChild.CollisionRadii.Y, (int)reflectorChild.CollisionRadii.X);
                }
            }
            else if (actor is KingMoblinBombRoomEntity { Node: KingMoblinBomb bomb })
            {
                slot.SetIdentityAndState(bomb.NativePartId, 0, bomb.State);
                slot.SetPlanarMotion(bomb.NativeAngle, bomb.NativeSpeed);
                slot.fields["z_fixed"] = bomb.ZFixed;
                SetPosition(slot, bomb.Position);
                var bombParent = (EnemyCharacter?)bomb.Minion ?? bomb.Boss;
                foreach (var binding in entities.EnemySlots.OccupiedSlots())
                    if (ReferenceEquals(binding.Entity.PresentationNode, bombParent))
                        slot.fields["related_obj1"] = NativeObjectSlotBytes.AddressForPool(NativeObjectPool.Enemy, binding.Index);
                if (bomb.Minion is null)
                {
                    slot.SetCounters(bomb.Fuse, bomb.Flashes);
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
                            slot.SetCollisionRadii(bomb.Radius, bomb.Radius);
                        }
                    }
                }
                else if (bomb.State is 1 or 2)
                    slot.fields["speed_z"] = bomb.SpeedZ;
                else if (bomb.State == 3)
                {
                    slot.fields["damage"] = bomb.NativeContactDamage;
                    slot.SetCollisionRadii(bomb.Radius, bomb.Radius);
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
                    slot.SetVisibility(bomb.Visible, bomb.NativeVisibleFlags);
                    if (bomb.Visible) slot.fields["oam_flags"] = bomb.NativePartOamFlags;
                    slot.SetAnimation(bomb.Animation.RemainingUpdates, bomb.AnimationParameter);
                    if (bomb.Animation.NativeAnimationPointer is int bombCursor)
                        slot.fields["animation_pointer"] = bombCursor;
                }
            }
            else if (actor is BlueEnergyBeadRoomEntity bead)
            {
                slot.SetAllocatedIdentity(Byte(slot, 0), PartId.BlueEnergyBead, 0);
                slot.fields["var03"] = bead.Index;
                slot.fields["state"] = bead.Initialized ? 1 : 0;
                slot.fields["substate"] = bead.FlightActive ? 1 : 0;
                slot.SetCounters((int)bead.Duration, bead.Delay);
                slot.fields["var30"] = bead.NativeCenterY;
                slot.fields["var31"] = bead.NativeCenterX;
                slot.fields["var32"] = bead.NativeSwirlDirection;
                if (bead.Initialized)
                {
                    slot.SetPlanarMotion(bead.NativeAngle, bead.NativeSpeed);
                }
                slot.SetVisibility(bead.Visible, bead.NativeVisibleFlags);
                if (bead.Initialized && bead.Visible) slot.fields["oam_flags"] = bead.NativeRenderOamFlags;
                slot.fields["direction"] = bead.NativeDirection;
                slot.SetAnimation(bead.NativeAnimationCounter, bead.NativeAnimationParameter);
                if (bead.NativeAnimationPointer is int cursor)
                    slot.fields["animation_pointer"] = cursor;
                SetPosition(slot, bead.PrecisePosition);
            }
            else if (actor is SuctionPitRoomEntity sea)
            {
                slot.SetAllocatedState(entities.IsOutgoingEntity(sea) ? 2 : 1, 0x2e, 0, sea.State);
                slot.fields["counter1"] = sea.Counter;
                slot.fields["visible"] = false;
            }
            else if (actor is BurningEnemyRoomEntity && actor.PresentationNode is BurningEnemyPart burn)
            {
                // collisionEffects.s:createFlamePart and flame.s own this native producer and lifetime.
                slot.SetIdentityAndState(0x12, 0, burn.InitializationPending ? 0 : 1);
                slot.fields["counter1"] = burn.Counter;
                if (!burn.InitializationPending)
                {
                    slot.SetVisibility(burn.Visible, burn.Visible ? 0x80 : 0);
                    if (burn.Visible) slot.fields["oam_flags"] = burn.NativeRenderOamFlags;
                }
            }
            else if (actor is TingleBalloonPartRoomEntity balloon)
            {
                slot.SetIdentityAndState(PartId.TingleBalloon, 0, balloon.State);
                slot.SetCounters(balloon.Counter, balloon.State == 0 ? 0 : 0xff);
                slot.SetVisibility(balloon.Visible, balloon.VisibleFlags);
                if (balloon.State != 0 && balloon.Visible) slot.fields["oam_flags"] = balloon.NativeRenderOamFlags;
                slot.fields["z_fixed"] = balloon.ZFixed;
                slot.fields["anim_counter"] = balloon.AnimationCounter;
                slot.fields["hit_pending"] = balloon.HitPending;
                SetPosition(slot, balloon.Position);
            }
            else if (actor is LightableTorchRoomEntity torch)
            {
                slot.SetIdentityAndState(PartId.LightableTorch, torch.NativeSubId, torch.NativeState);
                slot.SetCounters(torch.NativeCounter1, torch.NativeCounter2);
                slot.fields["hit_pending"] = torch.HitPending;
                slot.fields["z_fixed"] = 0;
                slot.fields["visible"] = false; // the part changes a background tile, not a sprite.
                SetPosition(slot, torch.Position);
            }
            else if (actor is GashaTreePart tree)
            {
                // Shared gashaSpot.s allocates this physical, invisible
                // part through getFreePartSlot; partCode17 owns its state.
                slot.SetIdentityAndState(PartId.GashaTree, (int)tree.Variant, tree.State);
                slot.fields["substate"] = tree.Substate;
            }
            else if (actor is TriforceStonePlacedRoomEntity stone)
            {
                slot.SetIdentityAndState(stone.Id, stone.SubId, stone.State);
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
                slot.SetAllocatedState(timeWarpParticle.State == 0 ? 1 : 0x81, 0x2b, timeWarpParticle.Subid, timeWarpParticle.State);
                slot.SetPlanarMotion(0, timeWarpParticle.Speed);
                slot.fields["z_fixed"] = 0;
                slot.SetVisibility(timeWarpParticle.Visible, timeWarpParticle.VisibleFlags);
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
                slot.SetAnimation(lightning.AnimationCounter, lightning.AnimationParameter);
                slot.fields["var30"] = lightning.RandomOffset;
                slot.fields["z_fixed"] = lightning.ZFixed;
                slot.fields["visible"] = lightning.Node.Visible;
                if (lightning.State == 2 && lightning.Node.Visible) slot.fields["oam_flags"] = lightning.NativeRenderOamFlags;
                if (lightning.VisibleFlags is int flags) slot.fields["visible_flags"] = flags;
                SetPosition(slot, lightning.Node.Position);
            }
            else if (actor is RespawnableBushRoomEntity bush)
            {
                slot.SetIdentityAndState(PartId.RespawnableBush, bush.DropSubId, bush.NativeState);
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
                slot.SetIdentity(0x04, explosion.NativeSubid);
                slot.fields["visible"] = explosion.Visible;
                if (explosion.Visible)
                {
                    slot.SetRenderFlags(explosion.NativeRenderVisibleFlags, explosion.NativeRenderOamFlags);
                }
            }
            else if (actor?.PresentationNode is ItemDropEffect drop)
            {
                slot.SetIdentity(PartId.ItemDrop, drop.SubId);
                slot.fields["var03"] = drop.NativeVar03;
                slot.fields["state"] = (int)drop.State;
                if (drop.RelatedItemAddress is int carrier) slot.fields["related_obj1"] = carrier;
                if (drop.State == DropState.Attached && drop.NativeAttachedItemId is int itemId)
                {
                    slot.fields["substate"] = 1;
                    slot.fields["var30"] = itemId;
                }
                slot.fields["counter1"] = drop.Counter;
                slot.SetPlanarMotion(drop.Angle, drop.Speed);
                slot.fields["speed_z"] = drop.SpeedZ;
                slot.fields["z_fixed"] = drop.ZFixed;
                slot.fields["health"] = drop.NativeHealth;
                slot.fields["hit_pending"] = drop.NativeHitPending;
                slot.fields["invincibility_counter"] = unchecked((byte)drop.InvincibilityCounter);
                slot.fields["visible"] = drop.Visible;
                if (drop.State != DropState.Initializing && drop.Visible)
                {
                    slot.SetRenderFlags(drop.NativeRenderVisibleFlags, drop.NativeRenderOamFlags);
                }
                SetPosition(slot, drop.PrecisePosition);
            }
            else if (actor?.PresentationNode is WizzrobeProjectile projectile)
            {
                slot.SetIdentityAndState(PartId.WizzrobeProjectile, 0, projectile.State);
                slot.fields["angle"] = projectile.Angle;
                slot.fields["z_fixed"] = projectile.ZHigh << 8;
                slot.fields["visible"] = projectile.Visible;
                if (projectile.State != 0 && projectile.Visible)
                {
                    slot.SetRenderFlags(projectile.NativeRenderVisibleFlags, projectile.NativeRenderOamFlags);
                }
                slot.fields["hit_pending"] = projectile.PendingCollision;
                slot.fields["invincibility_counter"] = unchecked((byte)projectile.InvincibilityCounter);
                if (projectile.NativeReactionMask is int reactionMask) slot.fields["var3e"] = reactionMask;
                SetPosition(slot, projectile.Position);
            }
            else if (actor?.PresentationNode is OctorokRockProjectile rock)
            {
                slot.SetIdentity(PartId.OctorokProjectile, 0);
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
                    slot.SetRenderFlags(rock.NativeRenderVisibleFlags, rock.NativeRenderOamFlags);
                }
                slot.fields["hit_pending"] = rock.NativeHitPending;
                if (rock.NativeActiveCollisionRadii is { } radii)
                {
                    slot.SetCollisionRadii(radii.Y, radii.X);
                }
                if (rock.NativeActiveReactionMask is int reactionMask)
                    slot.fields["var3e"] = reactionMask;
                if (rock.NativeActiveDamage is int damage)
                    slot.fields["damage"] = damage;
                SetPosition(slot, rock.Position);
            }
            else if (actor?.PresentationNode is EnemyArrowProjectile arrow)
            {
                slot.SetIdentityAndState(PartId.EnemyArrow, arrow.SubId, arrow.NativeState);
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
                    slot.SetRenderFlags(arrow.NativeRenderVisibleFlags, arrow.NativeRenderOamFlags);
                }
                slot.SetCollisionRadii((int)arrow.CollisionBounds.Size.Y / 2, (int)arrow.CollisionBounds.Size.X / 2);
                if (arrow.NativeActiveReactionMask is int reactionMask)
                    slot.fields["var3e"] = reactionMask;
                if (arrow.NativeActiveDamage is int damage)
                    slot.fields["damage"] = damage;
                if (arrow.NativeState != 0)
                {
                    slot.SetAnimation(arrow.AnimationCounter, arrow.AnimationParameter);
                }
                SetPosition(slot, arrow.Position);
            }
            else if (actor?.PresentationNode is MoblinBoomerangProjectile boomerang)
            {
                slot.SetIdentityAndState(PartId.MoblinBoomerang, 0, boomerang.NativeState);
                slot.SetCounters(boomerang.Counter, boomerang.NativeCounter2);
                slot.SetPlanarMotion(boomerang.NativeAngle, boomerang.SpeedRaw);
                slot.SetAnimation(boomerang.NativeAnimationCounter, boomerang.NativeAnimationParameter);
                slot.fields["hit_pending"] = boomerang.NativeHitPending;
                slot.fields["invincibility_counter"] = unchecked((byte)boomerang.NativeInvincibility);
                slot.SetVisibility(boomerang.Visible, boomerang.NativeVisibleFlags);
                if (!boomerang.InitializationPending && boomerang.Visible)
                    slot.fields["oam_flags"] = boomerang.NativeRenderOamFlags;
                if (boomerang.NativeParentAddress is int parentAddress)
                    slot.fields["related_obj1"] = parentAddress;
                if (boomerang.NativeCollisionRadius is int radius)
                {
                    slot.SetCollisionRadii(radius, radius);
                }
                if (boomerang.NativeReactionMask is int reactionMask)
                    slot.fields["var3e"] = reactionMask;
                if (boomerang.NativeDamage is int damage)
                    slot.fields["damage"] = damage;
                SetPosition(slot, boomerang.Position);
            }
            else if (actor is OwlStatueRoomEntity owl)
            {
                slot.SetIdentityAndState(PartId.OwlStatue, owl.NativeSubId, owl.NativeState);
                slot.fields["counter1"] = owl.Counter;
                slot.fields["visible"] = owl.Visible;
                if (owl.NativeState != 0 && owl.Visible)
                {
                    slot.SetRenderFlags(owl.NativeRenderVisibleFlags, owl.NativeRenderOamFlags);
                }
                SetPosition(slot, owl.Position);
            }
            else if (actor is SeedOnTreeRoomEntity seedOwner && seedOwner.Node is SeedOnTree treeSeed)
            {
                slot.SetIdentity(PartId.SeedOnTree, treeSeed.SeedType);
                slot.fields["angle"] = treeSeed.Angle;
                slot.fields["z_fixed"] = treeSeed.ZFixed;
                slot.fields["visible"] = treeSeed.Visible;
                if (treeSeed.NativeInitialized && treeSeed.Visible)
                {
                    slot.SetRenderFlags(treeSeed.NativeRenderVisibleFlags, treeSeed.NativeRenderOamFlags);
                }
                SetPosition(slot, treeSeed.PrecisePosition);
            }
            else if (actor is DarkRoomHandlerRoomEntity darkHandler)
            {
                slot.SetIdentityAndState(PartId.DarkRoomHandler, darkHandler.NativeSubId, darkHandler.Initialized ? 1 : 0);
            }
            else if (actor is GroundButtonRoomEntity button)
            {
                slot.SetIdentityAndState(PartId.Button, button.SubId, button.NativeState);
                slot.fields["counter1"] = button.ReleaseCounter;
                slot.fields["var30"] = button.Pressed ? 1 : 0;
                slot.fields["visible"] = button.Visible;
                if (button.NativeTriggerBit is int bit) slot.fields["var03"] = bit;
                SetPosition(slot, button.Position);
            }
            else if (actor is EnemySwordRoomEntity blade)
            {
                slot.SetIdentityAndState(PartId.EnemySword, 0, blade.NativeState);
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
                    slot.SetCollisionRadii(radii.Y, radii.X);
                }
            }
            else if (actor is DetectionHelperRoomEntity detector)
            {
                slot.SetIdentity(PartId.DetectionHelper, detector.SubId);
                slot.fields["var03"] = detector.Var03;
                slot.fields["state"] = detector.State;
                slot.SetCounters(detector.Counter1, detector.Counter2);
                slot.SetPlanarMotion(detector.Angle, detector.NativeSpeed);
                slot.fields["health"] = detector.Health;
                slot.fields["anim_counter"] = detector.NativeAnimationCounter;
                slot.fields["visible_flags"] = 0;
                slot.fields["visible"] = detector.Node.Visible;
                SetPosition(slot, detector.Node.Position);
            }
            else if (actor is MovingOrbRoomEntity movingOrb)
            {
                slot.SetIdentity(PartId.MovingOrb, 0);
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
                slot.SetIdentityAndState(0x32, 0, dirt.NativeState);
                if (dirt.NativeState == 1)
                {
                    slot.SetAnimation(dirt.NativeAnimationCounter, dirt.NativeAnimationParameter);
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
                slot.SetPlanarMotion(hagShadow.NativeAngle, hagShadow.NativeSpeed);
                slot.fields["visible"] = hagShadow.Visible;
                if (hagShadow.NativeState != 0 && hagShadow.Visible)
                {
                    slot.SetRenderFlags(hagShadow.NativeRenderVisibleFlags, hagShadow.NativeRenderOamFlags);
                }
                SetPosition(slot, hagShadow.Position);
            }
            else if (actor?.PresentationNode is BossShadowEffect shadow)
            {
                slot.SetIdentity(PartId.Shadow, shadow.Size);
                slot.fields["var03"] = shadow.YOffset;
                slot.fields["state"] = shadow.NativeState;
                if (shadow.NativeState == 1) slot.fields["z_fixed"] = shadow.GroundZFixed;
                slot.SetVisibility(shadow.Visible, shadow.NativeVisibleFlags);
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
        }
    }
}
