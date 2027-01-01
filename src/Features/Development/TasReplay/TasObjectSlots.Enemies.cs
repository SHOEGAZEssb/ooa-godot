namespace Oracles;

internal sealed partial record TasObjectSlots
{
    private sealed partial class CaptureContext
    {
        private void CaptureEnemy(int i, TasObjectSlot slot)
        {
            slot.occupied = entities.EnemySlots.IsReserved(i);
            var actor = entities.EnemySlots.At(i);
            slot.owner = actor?.GetType().Name;
            if (actor is null) return;
            if (entities.EnemySlots.NativeEnabledKnown(i))
                slot.fields["enabled"] = Byte(slot, 0);
            if (actor is INativeEnemySlotIdentity { Source: { } source })
            {
                slot.SetIdentity(source.Id, source.SubId);
            }
            if (actor is ArmosSpawnerRoomEntity armosSpawner)
            {
                slot.fields["id"] = EnemyId.Armos;
                slot.fields["subid"] = armosSpawner.SubId;
                slot.fields["state"] = armosSpawner.State;
            }
            if (actor is SeedTreeControllerRoomEntity seedTree)
            {
                slot.SetIdentityAndState(0x5a, seedTree.NativeSubId, seedTree.NativeState);
            }
            if (actor is ItemDropProducerRoomEntity && actor.PresentationNode is ItemDropProducer producer)
            {
                // enemyCode59 retains the source subtype, position, state,
                // untouched counter1 and the captured metatile at var30.
                slot.SetAllocatedState(Byte(slot, 0), EnemyId.ItemDropProducer, producer.SubId, producer.Initialized ? 1 : 0);
                slot.fields["counter1"] = producer.Counter1;
                slot.fields["visible"] = producer.Visible;
                SetPosition(slot, producer.Position);
                slot.fields["z_fixed"] = producer.ZFixed;
                if (producer.NativeCapturedTile is byte tile) slot.fields["var30"] = (int)tile;
                if (producer.NativeStandardRandom is byte producerSeed) slot.fields["var3d"] = (int)producerSeed;
            }
            if (actor is FireballShooterRoomEntity fireballShooter)
            {
                slot.SetIdentityAndState(EnemyId.FireballShooter, fireballShooter.SubId, fireballShooter.State);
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
                slot.SetIdentityAndState(AgesEnemyId.TargetCartCrystal, crystal.SubId, crystal.NativeState);
                slot.fields["counter1"] = crystal.NativeCounter;
                slot.fields["var03"] = crystal.NativeBehaviour;
                slot.SetPlanarMotion(crystal.NativeAngle, crystal.NativeSpeed);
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
                slot.SetIdentityAndState(0x61, possessed.SubId, possessed.State);
                slot.fields["substate"] = possessed.Substate;
                slot.SetCounters(possessed.Counter, possessed.Counter2);
                if (possessed.SubId == 2 && possessed.NativeParent is { } parent)
                    foreach (var binding in entities.EnemySlots.OccupiedSlots())
                        if (ReferenceEquals(binding.Entity?.PresentationNode, parent))
                            slot.fields["related_obj1"] = NativeObjectSlotBytes.AddressForPool(NativeObjectPool.Enemy, binding.Index);
                if (possessed.SubId == 2 || possessed.SubId <= 1 && possessed.State >= 9)
                    slot.fields["var33"] = possessed.RemainingHits;
                if (possessed.State != 0)
                {
                    SetPosition(slot, possessed.Position);
                    slot.fields["z_fixed"] = possessed.ZFixed;
                    slot.SetPlanarMotion(possessed.Angle, possessed.Speed);
                    slot.fields["oam_flags_backup"] = possessed.NativePaletteBackup;
                    slot.SetVisibility(possessed.Visible, possessed.NativePossessionVisibleFlags);
                    if (possessed.Visible) slot.fields["oam_flags"] = possessed.NativePossessionOamFlags;
                    slot.fields["collision_type"] = 0x61 | (possessed.CollisionEnabled ? 0x80 : 0);
                    slot.fields["collision_mode"] = possessed.CollisionMode;
                    slot.SetAnimation(possessed.Animation.RemainingUpdates, possessed.AnimationParameter);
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
                slot.SetIdentityAndState(AgesEnemyId.VineSprout, vine.NativeSubId, vine.NativeState);
                slot.fields["substate"] = vine.NativeSubstate;
                slot.fields["counter1"] = vine.NativeCounter;
                slot.fields["z_fixed"] = vine.NativeZFixed;
                if (vine.NativeState != 0)
                {
                    SetPosition(slot, vine.Position);
                    slot.SetVisibility(vine.Visible, vine.NativeRenderVisibleFlags);
                    if (vine.Visible && vine.NativeRenderOamFlags is int colors) slot.fields["oam_flags"] = colors;
                }
            }
            if (actor is FlyingTileSpawnerRoomEntity tileSpawner)
            {
                slot.SetIdentityAndState(tileSpawner.Definition.Id, tileSpawner.NativeSubId,
                    tileSpawner.State == FlyingTileSpawnerState.Uninitialized ? 0 : 1);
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
                    slot.SetAnimation(boss.BodyAnimationCounter, boss.BodyAnimationParameter);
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
                        slot.SetAnimation(encounter.FollowerAnimationCounter(subId), encounter.FollowerAnimationParameter(subId));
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
                    slot.SetAnimation(encounter.FollowerAnimationCounter(subId), encounter.FollowerAnimationParameter(subId));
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
                slot.SetCollisionRadii(enemy.NativeCollisionRadiusY, enemy.NativeCollisionRadiusX);
                if (actor is INativeEnemyCombatState { NativeCollisionTypeByte: int type })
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
                slot.SetIdentity(armosActor.Record.Id, armosActor.SubId);
                // Allocation clears the physical health byte; the managed
                // actor already has its imported record, but native
                // enemyStandardUpdate only installs health on state zero.
                slot.fields["health"] = armosActor.InitializationPending ? 0 : armosActor.Health;
                if (armosActor.SubId == 0) slot.fields["state"] = armosActor.State;
            }
            if (enemy is ArmosWarriorActor armosBody && armosBody.SubId == 1)
            {
                slot.SetIdentityAndState(armosBody.Record.Id, armosBody.SubId, armosBody.State);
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
                slot.SetIdentityAndState(vire.Record.Id, vire.Record.SubId, vire.State);
                SetPosition(slot, vire.Position);
                slot.fields["z_fixed"] = vire.ZFixed;
                if (!vire.MainForm)
                {
                    slot.fields["var30"] = vire.OrbitOffset;
                    if (vire.ParentSlot >= 0)
                        slot.fields["related_obj1"] = NativeObjectSlotBytes.AddressForPool(NativeObjectPool.Enemy, vire.ParentSlot);
                }
                // ROM loads the configured health on its state-zero visit;
                // a pending Godot actor already has its imported definition.
                if (vire.InitializationPending)
                    slot.fields.Remove("health");
                else
                {
                    slot.fields["counter1"] = vire.Counter1;
                    slot.SetPlanarMotion(vire.Angle, vire.Speed);
                    slot.SetAnimation(vire.Animation.RemainingUpdates, vire.AnimationParameter);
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
                            slot.fields["related_obj2"] = NativeObjectSlotBytes.AddressForPool(NativeObjectPool.Interaction, vire.PuffSlot);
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
                slot.SetIdentity(octogon.Record.Id, octogon.Record.SubId);
                slot.fields["collision_type"] = octogon.CollisionType;
                slot.fields["state"] = octogon.State;
                slot.fields["var03"] = octogon.Depth;
                slot.SetCounters(octogon.Counter1, octogon.Counter2);
                slot.fields["direction"] = octogon.Direction;
                slot.SetPlanarMotion(octogon.Angle, octogon.Speed);
                slot.fields["z_fixed"] = octogon.ZFixed;
                slot.fields["var30"] = octogon.TargetIndex;
                if (octogon.RelatedSlot >= 0)
                    slot.fields["related_obj1"] = NativeObjectSlotBytes.AddressForPool(NativeObjectPool.Enemy, octogon.RelatedSlot);
                if (!octogon.InitializationPending)
                {
                    slot.SetCollisionRadii(octogon.RadiusY, octogon.RadiusX);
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
                slot.SetAnimation(enemy.Animation.RemainingUpdates, enemy.AnimationParameter);
            }
            // Only source-reviewed handlers use the shared live combat
            // reaction flags here; these are consumed by item damage and
            // contact, not inferred from the native slot's raw contents.
            if (!enemy.InitializationPending && enemy is (KeeseCharacter or OctorokCharacter or BladeTrapCharacter or RopeCharacter or
                GhiniCharacter or TargetGhiniCharacter or ArrowMoblinCharacter or StalfosCharacter or
                TektiteCharacter or WaterTektiteCharacter or PeahatCharacter) &&
                actor is INativeEnemyCombatState { NativeItemReactionByte: int reaction })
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
                slot.SetIdentity(iron.Record.Id, iron.Record.SubId);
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
                        slot.SetAnimation(iron.Animation.RemainingUpdates, iron.AnimationParameter);
                        if (iron.Animation.NativeAnimationPointer is int cursor)
                            slot.fields["animation_pointer"] = cursor;
                        if (iron.State is 8 or 9)
                        {
                            slot.fields["speed"] = iron.Speed;
                            slot.fields["angle"] = iron.Angle;
                            if (iron.Record.SubId == 0)
                            {
                                slot.fields["direction"] = iron.Direction;
                                if (iron.Record.AssetRoot == SeasonsGameContent.AssetRoot)
                                    slot.fields["var31"] = iron.AnimationDirection;
                            }
                        }
                    }
                }
            }
            if (enemy is FireKeeseCharacter fireBat && actor is FireKeeseRoomEntity { GaleCaught: false })
            {
                slot.SetIdentityAndState(fireBat.Record.Id, fireBat.Record.SubId, fireBat.State);
                if (!fireBat.InitializationPending)
                {
                    slot.fields["visible_flags"] = fireBat.NativeVisibleFlags;
                    slot.SetPlanarMotion(fireBat.Angle, fireBat.Speed);
                    slot.fields["z_fixed"] = fireBat.ZFixed;
                    slot.SetAnimation(fireBat.Animation.RemainingUpdates, fireBat.AnimationParameter);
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
                    if (actor is INativeEnemyCombatState { NativeCollisionTypeByte: int kingType })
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
                    slot.SetAnimation(king.Animation.RemainingUpdates, king.AnimationParameter);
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
                slot.SetIdentityAndState(0x56, minion.SubId, minion.State);
                SetPosition(slot, minion.Position);
                foreach (var binding in entities.EnemySlots.OccupiedSlots())
                    if (ReferenceEquals(binding.Entity.PresentationNode, minion.Boss))
                        slot.fields["related_obj1"] = NativeObjectSlotBytes.AddressForPool(NativeObjectPool.Enemy, binding.Index);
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
                    slot.SetAnimation(minion.Animation.RemainingUpdates, minion.AnimationParameter);
                    if (minion.Bomb is { } held && minion.State is 4 or 5 or 7)
                        foreach (var binding in entities.PartSlots.OccupiedSlots())
                            if (ReferenceEquals(binding.Entity.PresentationNode, held))
                                slot.fields["related_obj2"] = NativeObjectSlotBytes.AddressForPool(NativeObjectPool.Part, binding.Index);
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
                slot.SetCounters(hagBug.NativeCounter1, hagBug.NativeCounter2);
                slot.SetPlanarMotion(hagBug.NativeAngle, hagBug.NativeSpeed);
                slot.fields["z_fixed"] = hagBug.ZFixed;
            }
            if (actor is BeamosRoomEntity beamosRoom && enemy is BeamosCharacter beamos)
            {
                slot.SetIdentityAndState(EnemyId.Beamos, beamosRoom.NativeSubId, beamos.State);
                slot.SetCounters(beamos.Counter, beamos.Cooldown);
                slot.fields["angle"] = beamos.Angle;
            }
            if(enemy is BubbleCharacter bubble)
            {
                slot.SetIdentity(bubble.Record.Id, bubble.Record.SubId);
                slot.fields["state"]=bubble.State;
                slot.fields["angle"]=bubble.Angle;
                slot.fields["speed"]=bubble.NativeSpeed;
            }
            if (enemy is MoldormSpawnerCharacter moldormSpawner)
            {
                slot.SetIdentityAndState(EnemyId.Moldorm, 0, moldormSpawner.State);
            }
            if (enemy is MoldormCharacter moldormHead)
            {
                slot.fields["state"] = moldormHead.State;
                slot.fields["counter1"] = moldormHead.TurnCounter;
                slot.fields["angle"] = moldormHead.Angle;
                slot.SetAnimation(moldormHead.Animation.RemainingUpdates, moldormHead.AnimationParameter);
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
                slot.SetAnimation(moldormTail.Animation.RemainingUpdates, moldormTail.AnimationParameter);
                slot.fields["var30"] = moldormTail.NativeOffsetIndex;
                slot.fields["var33"] = moldormTail.NativeFirstOffset;
                if (moldormTail.ParentSlot >= 0) slot.fields["related_obj1"] = NativeObjectSlotBytes.AddressForPool(NativeObjectPool.Enemy, moldormTail.ParentSlot);
            }
            if (enemy is KeeseCharacter keese)
            {
                slot.SetIdentityAndState(keese.Record.Id, keese.Record.SubId, (int)keese.State);
                if (actor is KeeseRoomEntity { GaleCaught: false } && !keese.IsDead)
                    slot.fields["visible_flags"] = (int)keese.NativeVisibleFlags;
                slot.SetCounters(keese.Counter1, keese.Counter2);
                slot.SetPlanarMotion(keese.Angle, keese.Speed);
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
                slot.SetAnimation(keese.Animation.RemainingUpdates, keese.AnimationParameter);
                // The approaching variant owns a signed turning byte.
                if (keese.Record.SubId == 1) slot.fields["var30"] = keese.TurnAmount & 255;
            }
            if (enemy is ZolCharacter zol)
            {
                slot.SetIdentityAndState(zol.Record.Id, zol.Record.SubId, zol.NativeState);
                slot.SetCounters(zol.Counter1, zol.Counter2);
                slot.SetPlanarMotion(zol.NativeAngle, zol.NativeSpeed);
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
                slot.SetIdentityAndState(candle.Record.Id, candle.Record.SubId, candle.State);
                slot.fields["counter1"] = candle.Counter;
                slot.SetPlanarMotion(candle.Angle, candle.Speed);
                if (candle.ExplosionSlot >= 0) slot.fields["related_obj1"] = NativeObjectSlotBytes.AddressForPool(NativeObjectPool.Interaction, candle.ExplosionSlot);
            }
            if (enemy is FlyingTileCharacter flyingTile)
            {
                slot.SetIdentityAndState(flyingTile.Record.Id, flyingTile.Record.SubId, (int)flyingTile.State);
                slot.fields["counter1"] = flyingTile.Counter;
                slot.fields["angle"] = flyingTile.Angle;
                slot.fields["z_fixed"] = flyingTile.ZFixed;
                slot.fields["speed"] = flyingTile.InitializationPending ? 0 : flyingTile.SpeedRaw;
                slot.SetAnimation(flyingTile.InitializationPending ? 0 : flyingTile.Animation.RemainingUpdates,
                    flyingTile.InitializationPending ? 0 : flyingTile.AnimationParameter);
            }
            if (enemy is BabyCuccoCharacter baby)
            {
                slot.SetIdentityAndState(baby.Record.Id, baby.Record.SubId, baby.State == BabyCuccoState.Thrown ? 2 : (int)baby.State);
                slot.fields["z_fixed"] = baby.ZFixed;
                if (baby.State is BabyCuccoState.Uninitialized or BabyCuccoState.Following or BabyCuccoState.Hopping)
                {
                    slot.SetPlanarMotion(baby.NativeAngle, baby.NativeSpeed);
                    slot.SetAnimation(baby.InitializationPending ? 0 : baby.Animation.RemainingUpdates,
                        baby.InitializationPending ? 0 : baby.AnimationParameter);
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
                slot.SetAnimation(gibdo.InitializationPending ? 0 : gibdo.Animation.RemainingUpdates,
                    gibdo.InitializationPending ? 0 : gibdo.AnimationParameter);
            }
            if (enemy is StalfosCharacter stalfos)
            {
                slot.fields["state"] = (int)stalfos.State;
                slot.fields["counter1"] = stalfos.Counter1;
                slot.SetPlanarMotion(stalfos.Angle, stalfos.NativeSpeed);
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
                slot.SetIdentity(swoop.Record.Id, swoop.Record.SubId);
                slot.fields["z_fixed"] = swoop.ZFixed;
                if (!swoop.InitializationPending && swoop.Visible && !swoop.IsDead)
                    slot.fields["visible_flags"] = 0x80 | ObjectDrawPriority.ToVisibleBucket(swoop.ZIndex);
                if (swoop.IntroNativeSubstate is int substate)
                {
                    slot.fields["state"] = 8;
                    slot.fields["substate"] = substate;
                    slot.SetCounters(swoop.IntroCounter1, swoop.IntroCounter2);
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
                    slot.SetCounters(subterror.Counter1, subterror.Counter2);
                    slot.SetPlanarMotion(subterror.NativeAngle, subterror.Speed);
                    slot.fields["z_fixed"] = subterror.ZFixed;
                    slot.SetAnimation(pending ? 0 : subterror.Animation.RemainingUpdates, pending ? 0 : subterror.AnimationParameter);
                }
            }
            if (enemy is GiantGhiniBoss giant)
            {
                slot.fields["subid"] = giant.NativeSubId;
                slot.fields["state"] = giant.NativeState;
                slot.SetCounters(giant.NativeCounter1, giant.NativeCounter2);
                slot.fields["angle"] = giant.NativeAngle;
                slot.fields["z_fixed"] = giant.NativeZFixed;
                slot.fields["visible"] = giant.NativeBodyVisible;
                slot.SetAnimation(giant.InitializationPending ? 0 : giant.Animation.RemainingUpdates,
                    giant.InitializationPending ? 0 : giant.AnimationParameter);
            }
            if (enemy is GiantGhiniChild child)
            {
                slot.fields["state"] = child.NativeState;
                slot.fields["counter1"] = child.NativeCounter;
                slot.fields["angle"] = child.NativeAngle;
                slot.fields["z_fixed"] = child.ZHigh * 256;
                slot.SetAnimation(child.InitializationPending ? 0 : child.Animation.RemainingUpdates,
                    child.InitializationPending ? 0 : child.AnimationParameter);
            }
            if (enemy is DigdoggerCharacter digdogger)
            {
                slot.fields["state"] = digdogger.State;
                slot.fields["z_fixed"] = digdogger.ZFixed;
                slot.SetAnimation(digdogger.InitializationPending ? 0 : digdogger.Animation.RemainingUpdates,
                    digdogger.InitializationPending ? 0 : digdogger.AnimationParameter);
                if (digdogger.Visible)
                    slot.fields["visible_flags"] = (digdogger.Kind == 0 ? 0xc0 : 0x80) |
                        ObjectDrawPriority.ToVisibleBucket(digdogger.ZIndex);
            }
            if (enemy is SygerCharacter syger)
            {
                slot.fields["state"] = syger.State;
                slot.fields["substate"] = syger.Substate;
                slot.fields["counter1"] = syger.Counter1;
                slot.fields["counter2"] = syger.Counter2;
                slot.fields["z_fixed"] = syger.ZFixed;
                slot.fields["speed_z"] = syger.SpeedZ;
                slot.fields["var35"] = syger.Pattern;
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
                slot.SetCounters(wizzrobe.Counter1, wizzrobe.Counter2);
                slot.SetPlanarMotion(wizzrobe.Angle, wizzrobe.Speed);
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
                slot.SetPlanarMotion(pincer.Angle, pincer.Speed);
                slot.fields["z_fixed"] = pincer.ZFixed;
                slot.fields["var33"] = pincer.Extended;
                slot.fields["stun_counter"] = pincer.StunCounter;
                slot.SetAnimation(pincer.InitializationPending ? 0 : pincer.Animation.RemainingUpdates,
                    pincer.InitializationPending ? 0 : pincer.AnimationParameter);
            }
            if (enemy is ArmosCharacter armos)
            {
                slot.fields["state"] = (int)armos.State;
                slot.fields["counter1"] = armos.Counter;
                slot.SetPlanarMotion(armos.Angle, armos.InitializationPending ? 0 : armos.SpeedRaw);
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
                slot.SetCounters(tektite.Counter1, tektite.Counter2);
                slot.SetPlanarMotion(tektite.Angle, tektite.NativeSpeed);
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
                        slot.SetPlanarMotion(waterTektite.Angle, waterTektite.Speed);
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
                slot.SetAnimation(cheep.State == 0 ? 0 : cheep.Animation.RemainingUpdates,
                    cheep.State == 0 ? 0 : cheep.AnimationParameter);
            }
            if (enemy is CrowCharacter crow)
            {
                slot.fields["state"] = crow.SourceState;
                slot.SetCounters(crow.Counter1, crow.Counter2);
                slot.fields["angle"] = crow.Angle;
                slot.fields["z_fixed"] = crow.ZFixed;
                slot.fields["stun_counter"] = crow.StunCounter;
                slot.fields["diagnostic_var3d"] = crow.NativeStandardRandom ?? (byte)0;
                slot.SetAnimation(crow.SourceState == 0 ? 0 : crow.Animation.RemainingUpdates,
                    crow.SourceState == 0 ? 0 : crow.Animation.CurrentParameter);
            }
            if (enemy is SparkCharacter spark)
            {
                slot.fields["state"] = spark.NativeState;
                slot.fields["angle"] = spark.Angle;
                slot.SetAnimation(spark.Animation.RemainingUpdates, spark.AnimationParameter);
            }
            if (enemy is FacadeCharacter facade)
            {
                slot.fields["state"] = facade.State;
                slot.fields["substate"] = facade.Substate;
                slot.fields["var03"] = facade.Attack;
                slot.fields["counter1"] = facade.Counter;
                slot.fields["var30"] = facade.BeetleCount;
                slot.SetAnimation(facade.Animation.RemainingUpdates, facade.AnimationParameter);
            }
            if (enemy is ThwompCharacter thwomp)
            {
                slot.fields["state"] = thwomp.NativeState;
                slot.fields["angle"] = thwomp.NativeAngle;
                slot.SetAnimation(thwomp.Animation.RemainingUpdates, thwomp.AnimationParameter);
            }
            if (enemy is LikeLikeCharacter likeLike)
            {
                slot.fields["state"] = likeLike.State;
                slot.SetCounters(likeLike.Counter1, likeLike.Counter2);
                slot.fields["angle"] = likeLike.Angle;
                slot.fields["z_fixed"] = likeLike.ZFixed;
                slot.SetAnimation(likeLike.Animation.RemainingUpdates, likeLike.AnimationParameter);
                slot.fields["stun_counter"] = likeLike.StunCounter;
                slot.fields["hit_pending"] = likeLike.PendingHit;
            }
            if (enemy is PeahatCharacter peahat)
            {
                slot.fields["state"] = (int)peahat.State;
                slot.fields["counter1"] = peahat.Counter;
                slot.SetPlanarMotion(peahat.Angle, peahat.NativeSpeed);
                slot.fields["z_fixed"] = peahat.ZFixed;
                slot.SetAnimation(peahat.Animation.RemainingUpdates, peahat.AnimationParameter);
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
                slot.SetPlanarMotion(hand.Angle, hand.Speed);
                slot.fields["z_fixed"] = hand.ZFixed;
                slot.SetAnimation(hand.Animation.RemainingUpdates, hand.AnimationParameter);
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
                slot.SetCounters(aquamentus.Counter, aquamentus.Counter2);
                slot.SetPlanarMotion(aquamentus.Angle, aquamentus.Speed);
                slot.fields["z_fixed"] = aquamentus.ZFixed;
                slot.SetAnimation(aquamentus.Animation.RemainingUpdates, aquamentus.AnimationParameter);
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
                slot.SetCounters(dodongo.Counter, dodongo.Counter2);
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
                slot.SetCounters(rope.Counter, rope.Cooldown);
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
                slot.SetPlanarMotion(moblin.Angle, moblin.NativeSpeed);
                slot.fields["counter1"] = moblin.Counter;
                slot.fields["stun_counter"] = moblin.StunCounter;
                slot.fields["var30"] = moblin.MoveCycles;
                slot.fields["z_fixed"] = moblin.ZFixed;
                slot.fields["speed_z"] = moblin.SpeedZ;
                if (!moblin.InitializationPending) slot.fields["var3d"] = moblin.ScentAttractionCounter;
            }
            if (enemy is OctorokCharacter octorok)
            {
                slot.SetIdentityAndState(octorok.Record.Id, octorok.Record.SubId, (int)octorok.State);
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
                slot.SetRenderFlags(0x80 | ObjectDrawPriority.ToVisibleBucket(cover.ZIndex), cover.NativeCoverOamFlags);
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
                slot.SetCounters(hazardCounter, enemy.NativeHoleFallAnimationFlag);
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
        }
    }
}
