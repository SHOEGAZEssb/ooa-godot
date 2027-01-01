namespace Oracles;

internal sealed partial record TasObjectSlots
{
    private sealed partial class CaptureContext
    {
        private void CaptureItem(int i, TasObjectSlot slot)
        {
            if (i == 6 && player.NativeSwordChildAllocated)
            {
                slot.occupied = true;
                slot.owner = nameof(Player);
                slot.SetIdentity(TreasureId.Sword, 0);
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
                    slot.SetCollisionRadii(arc.Geometry.RadiusY, arc.Geometry.RadiusX);
                }
                if (player.NativeSwordContactPosition is { } contact)
                {
                    slot.SetFixedXY(contact.X, contact.Y);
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
                slot.SetAllocatedState(3, ItemId.CaneOfSomaria, 0, cane.State);
                slot.fields["collision_type"] = cane.Collision;
                if (cane.NativeArcIndex is int arc)
                {
                    slot.fields["var30"] = arc;
                    slot.SetCollisionRadii(cane.Radius.Y, cane.Radius.X);
                }
                slot.fields["visible"] = cane.Visible;
                if (cane.State != 0 && cane.Visible)
                {
                    slot.SetRenderFlags(cane.NativeRenderVisibleFlags, cane.NativeRenderOamFlags);
                }
            }
            else if (i == 6 && player.IsUsingSlingshot)
            {
                // Seasons' generic seed parent owns the reserved
                // ITEM $13 weapon for its live animation lifetime.
                slot.occupied = true;
                slot.owner = nameof(Player);
                slot.SetIdentity(TreasureId.Slingshot, 0);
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
                slot.SetCollisionRadii(Byte(slot, 0x26), Byte(slot, 0x27));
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
                slot.SetCollisionRadii(Byte(slot, 0x26), Byte(slot, 0x27));
                foreach (var (name, offset) in CommonBytes)
                    if (name is "enabled" or "id" or "subid" or "state" or "counter1" or "direction" or "angle")
                        slot.fields[name] = Byte(slot, offset);
                slot.fields["health"] = Byte(slot, 0x29);
                slot.SetFixedXY(Word(slot, 0x0c), Word(slot, 0x0a));
                slot.fields["z_fixed"] = unchecked((short)Word(slot, 0x0e));
                slot.fields["visible"] = false;
            }
            else if (i == 6 && entities.SwitchHook?.Item is { Finished: false } hook)
            {
                slot.occupied = true;
                slot.owner = nameof(SwitchHookItem);
                slot.SetAllocatedState(3, 0x0a, hook.NativeSubId, hook.State);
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
                    slot.SetFixedXY(Word(slot, 0x0c), Word(slot, 0x0a));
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
                        slot.SetAnimation(block.NativeAnimationCounter, block.NativeAnimationParameter);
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
                    slot.SetAnimation(bomb.NativeAnimationCounter, bomb.NativeAnimationParameter);
                    if (bomb.State == BombState.Thrown)
                    {
                        slot.fields["speed"] = bomb.SpeedRaw;
                        slot.fields["speed_z"] = bomb.SpeedZ;
                    }
                    if (bomb.NativeThrownAngle is int angle) slot.fields["angle"] = angle;
                    if (bomb.NativeCollisionRadii is { } radii)
                    {
                        slot.SetCollisionRadii(radii.Y, radii.X);
                    }
                    if (bomb.NativeExplosionCollisionType is int collisionType)
                        slot.fields["collision_type"] = collisionType;
                    if (bomb.NativeDamage is int damage) slot.fields["damage"] = damage;
                    // Held / terminal speedZ retention is not yet a known register.
                    slot.fields["diagnostic_speed_z"] = bomb.SpeedZ;
                    slot.fields["throw_direction"] = bomb.ThrowDirection == Vector2I.Zero ? 0xff :
                        OracleObjectMath.StrictCardinalDirectionIndex(bomb.ThrowDirection) * 8;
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
                        slot.SetAnimation(seed.NativeAnimationCounter, seed.NativeAnimationParameter);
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
                slot.SetAllocatedIdentity(Byte(slot, 0), ItemId.Bracelet, (int)bracelet.LiftedTileId);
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
                    slot.SetPlanarMotion(tile.Angle, tile.SpeedRaw);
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
                slot.SetIdentity(ItemId.Bracelet, 0);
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
                        slot.SetPlanarMotion(motion.Angle, motion.Speed);
                        slot.fields["speed_z"] = motion.SpeedZ;
                        slot.fields["var39"] = motion.Gravity;
                    }
                }
            }
            else if (i == 15 && entities.ReservedPegasusDust is { } dust)
            {
                slot.occupied = true;
                slot.owner = nameof(PegasusDustRoomEntity);
                slot.SetAllocatedState(3, ItemId.Dust, dust.NativeSubid, 0);
                slot.fields["substate"] = dust.Substate;
                slot.fields["counter1"] = dust.NativeCounter;
                slot.fields["z_fixed"] = dust.NativeZFixed;
                slot.SetVisibility(dust.Visible, dust.NativeVisibleFlags);
                slot.fields["oam_flags"] = dust.OamFlags;
                slot.fields["oam_tile_base"] = dust.TileBase;
                slot.SetAnimation(dust.NativeAnimationCounter, dust.NativeAnimationParameter);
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
        }
    }
}
