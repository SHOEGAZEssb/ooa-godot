"""Diagnostic-only native field applicability, never a strict-gate exemption.

Rules are positive source evidence for one native identity/lifecycle. A field
without a rule is unclassified, not unused. This counts every occupied native
slot even when the ordinary comparison has no differences or missing fields.
For source-proven relocatable sprite sheets, the renderer's relative tile
selection is relevant; the high VRAM placement bits are not an independent
rendering field. Fixed-sheet absolute tile selections retain their own rule.
This audit never removes or changes an existing strict comparison bit.
"""
from collections import Counter
from dataclasses import dataclass

from slot_state import FIELDS, FIELD_NAMES, IDENTITY_FIELDS, SEED_ORIGIN_FIELD, semantic_seed_origin_admitted, equal

BLOCKED_PAYLOAD = FIELD_NAMES - frozenset(IDENTITY_FIELDS)

GAMES = frozenset(("ages", "seasons"))
CATEGORIES = ("verified_applicable", "applicable_missing",
              "applicable_identity_blocked", "proven_inapplicable",
              "unclassified", "identity_blocked_unclassified")


@dataclass(frozen=True)
class Rule:
    fields: frozenset
    applicable: bool
    source: str
    subids: frozenset | None = None
    states: frozenset | None = None
    substates: frozenset | None = None
    mode: int | None = None
    initialized: bool = False
    visible: bool | None = None
    spawn_modes: frozenset | None = None

    def matches(self, values):
        return ((not self.initialized or values["state"] != 0) and
                (self.subids is None or values["subid"] in self.subids) and
                (self.states is None or values["state"] in self.states) and
                (self.substates is None or values["substate"] in self.substates) and
                (self.mode is None or values["var30"] == self.mode) and
                (self.visible is None or bool(values["visible_flags"] & 0x80) == self.visible) and
                (self.spawn_modes is None or values["var31"] in self.spawn_modes))


def rule(fields, source, *, applicable=True, subids=None, states=None, substates=None, mode=None, initialized=False, visible=None, spawn_modes=None):
    return Rule(frozenset(fields.split()), applicable, source,
                None if subids is None else frozenset(subids),
                None if states is None else frozenset(states),
                None if substates is None else frozenset(substates), mode, initialized, visible,
                None if spawn_modes is None else frozenset(spawn_modes))


# Both original games use these shared handlers in the pinned disassembly.
# Do not generalize a field's meaning to another identity merely because it
# has the same physical address. Keep source paths/labels alongside the rule.
SHARED_RULES = {
    ("interaction", 0xce): (
        rule("subid state", "object_code/common/interactions/businessScrub.s:interactionCodece,@state0,@state1,@state2"),
        rule("var18", "object_code/common/interactions/businessScrub.s:@state0,@subid80State1", subids=(0x80,)),
    ),
    ("part", 0x17): (
        rule("subid state", "object_code/common/parts/gashaTree.s:partCode17,@normalStatus; object_code/common/interactions/gashaSpot.s:@killedEnoughEnemies"),
        rule("substate", "object_code/common/parts/gashaTree.s:@state2,@substate0,@substate1,@substate2", states=(2,)),
    ),
    ("part", 0x0b): (
        rule("subid var03 state x_fixed y_fixed", "object_code/common/parts/movingOrb.s:partCode0b,@normalStatus,@state0To7,@state9_right,@stateB_left"),
        rule("visible visible_flags oam_flags hit_pending invincibility_counter", "object_code/common/parts/movingOrb.s:@state0To7,@normalStatus; code/updateParts.s:updateParts; object_code/common/parts/commonCode.s:partCommon_standardUpdate", initialized=True),
    ),
    ("interaction", 0x78): (
        rule("subid state var03 x_fixed y_fixed", "object_code/common/interactions/switchTileToggler.s:interactionCode78,@state0,@state1"),
    ),
    ("interaction", 0x0f): (
        rule("subid state x_fixed y_fixed", "object_code/common/interactions/fallDownHole.s:@interac0f_state0,@interac0f_state1; code/bank0.s:objectCreateFallingDownHoleInteraction,breakCrackedFloor", subids=(0, 0x80)),
        rule("speed anim_counter anim_parameter visible visible_flags", "object_code/common/interactions/fallDownHole.s:@interac0f_state0,@interac0f_state1", subids=(0, 0x80), states=(1, 0x81)),
    ),
    ("enemy", 0x5a): (
        rule("subid state", "object_code/common/enemies/seedsOnTree.s:enemyCode5a,@state0,@state1"),
    ),
    ("interaction", 0xA1): (
        rule("subid state x_fixed y_fixed var34",
             "object_code/common/interactions/movingSidescrollPlatform.s:interactionCodea1; object_code/ages/interactions/circularSidescrollPlatform.s:sidescrollPlatform_checkLinkOnPlatform; object_code/seasons/interactions/disappearingSidescrollPlatform.s:sidescrollPlatform_checkLinkOnPlatform"),
        rule("direction speed collision_radius_y collision_radius_x",
             "code/objectMovementScript.s:objectLoadMovementScript_body; object_code/common/interactions/movingSidescrollPlatform.s:@state0To7", states=(8, 9, 10, 11, 12)),
        rule("angle", "code/objectMovementScript.s:objectRunMovementScript_body", states=(8, 9, 10, 11)),
        rule("var32", "object_code/common/interactions/movingSidescrollPlatform.s:@state8,@stateA", states=(8, 10)),
        rule("var33", "object_code/common/interactions/movingSidescrollPlatform.s:@state9,@stateB", states=(9, 11)),
        rule("counter1", "object_code/common/interactions/movingSidescrollPlatform.s:movingPlatform_stateC", states=(12,)),
    ),
    ("item", 0x16): (
        rule("speed_z var39", "object_code/common/items/bracelet.s:itemCode16,@throwItem,@state3; object_code/common/items/commonBombAndBraceletCode.s:itemBeginThrow; object_code/common/items/commonCode1.s:itemUpdateThrowingVertically", states=(3,)),
    ),
    ("part", 0x05): (
        rule("subid state x_fixed y_fixed", "object_code/common/parts/switch.s:partCode05,@state0,@updateTile"),
        rule("z_fixed var30 collision_radius_x collision_radius_y invincibility_counter hit_pending",
             "object_code/common/parts/switch.s:partCode05,@state0,@updateTile; code/collisionEffects.s:checkEnemyAndPartCollisions,applyDamageToEnemyOrPart; code/updateParts.s:partCommon_standardUpdate", states=(1,)),
    ),
    ("interaction", 0x17): (
        rule("subid state x_fixed y_fixed", "code/interactableTiles.s:createKeySpriteInteraction; object_code/common/interactions/dungeonKeySprite.s:interactionCode17,@state0"),
        rule("counter1 z_fixed visible visible_flags anim_parameter",
             "object_code/common/interactions/dungeonKeySprite.s:@state0,@state1,@state2; code/bank0.s:interactionInitGraphics,drawAllSprites", subids=(0, 1), states=(1, 2)),
    ),
    ("interaction", 0x13): (
        rule("subid state x_fixed y_fixed", "object_code/common/interactions/pushblockTrigger.s:interactionCode13,@state0; code/bank0.s:objectGetShortPosition", subids=(1,)),
        rule("var18 var19", "object_code/common/interactions/pushblockTrigger.s:@state0,@state1,@state2", subids=(1,), states=(1, 2)),
        rule("counter1", "object_code/common/interactions/pushblockTrigger.s:@state2,@state3", subids=(1,), states=(3,)),
    ),
    ("interaction", 0x91): (
        rule("subid state x_fixed y_fixed", "object_code/common/interactions/bubble.s:interactionCode91,@subid00,@checkDelete; code/bank0.s:objectApplySpeed,objectCopyPosition", subids=(0,)),
        rule("counter1 angle speed var30 var31 visible visible_flags", "object_code/common/interactions/bubble.s:@subid00@@state0,@@state1; code/bank0.s:objectApplySpeed,drawAllSprites", subids=(0,), states=(1,)),
        rule("subid state related_obj1", "object_code/common/interactions/bubble.s:@subid01; object_code/ages/enemies/octogon.s:octogon_subid1", subids=(1,)),
        rule("counter1 x_fixed y_fixed z_fixed", "object_code/common/interactions/bubble.s:@subid01@@state1; code/bank0.s:objectTakePosition,objectCreateInteractionWithSubid00", subids=(1,), states=(1,)),
    ),
    ("interaction", 0x60): (
        rule("subid state", "object_code/common/interactions/treasure.s:interactionCode60,@state0; code/loadTreasureData.s:interactionLoadTreasureData"),
        rule("var38", "code/bank0.s:createRingTreasure; object_code/common/interactions/treasure.s:@state0", subids=(0x2d,), states=(0,)),
        rule("var30 var31 var32", "object_code/common/interactions/treasure.s:@state0,@state1,@state2,@state3,@giveTreasure; code/loadTreasureData.s:interactionLoadTreasureData", states=(1,2,3)),
        rule("var33 var34 var35", "object_code/common/interactions/treasure.s:@giveTreasure; code/loadTreasureData.s:interactionLoadTreasureData", states=(1,2), spawn_modes=(0,1,2,4,5)),
        rule("collision_radius_y collision_radius_x", "object_code/common/interactions/treasure.s:@checkLinkTouched", states=(2,3)),
        rule("collision_radius_y collision_radius_x", "object_code/common/interactions/treasure.s:@state1,@checkLinkTouched", states=(1,), spawn_modes=(0,1,2,4,5)),
        # Both chest modes grant without testing contact.
        rule("collision_radius_y collision_radius_x", "object_code/common/interactions/treasure.s:@spawnMode3,@spawnMode6", applicable=False, states=(1,), spawn_modes=(3,6)),
        rule("substate x_fixed y_fixed visible visible_flags", "object_code/common/interactions/treasure.s:@spawnMode3,@spawnMode6,@setLinkAnimationAndDeleteIfTextClosed", states=(1,), spawn_modes=(3,6)),
        rule("var33 var34 var35", "object_code/common/interactions/treasure.s:@m3State1,@m6State1,@giveTreasure", states=(1,), substates=(0,1), spawn_modes=(3,6)),
        # The grant has already been consumed; the text wait never reads it again.
        rule("var33 var34 var35", "object_code/common/interactions/treasure.s:@m3State2,@m6State2", applicable=False, states=(1,), substates=(2,), spawn_modes=(3,6)),
        rule("counter1", "object_code/common/interactions/treasure.s:@m6State0,@m6State1", states=(1,), substates=(1,), spawn_modes=(6,)),
        rule("counter1 angle speed", "object_code/common/interactions/treasure.s:@m3State1; code/bank0.s:objectApplySpeed", states=(1,), substates=(1,), spawn_modes=(3,)),
    ),
    ("interaction", 0x56): (
        rule("subid var03 state x_fixed y_fixed", "object_code/common/interactions/explosion.s:interactionCode56,@state0; code/bank0.s:drawObject", subids=(0,)),
        rule("anim_counter anim_parameter visible visible_flags", "object_code/common/interactions/explosion.s:@state0,@state1; code/bank0.s:interactionAnimate,objectSetVisible81,objectSetVisible82", subids=(0,), states=(1,)),
    ),
    ("interaction", 0x20): (
        rule("subid state", "object_code/ages/interactions/dungeonScript.s:interactionCode20; object_code/seasons/interactions/dungeonScript.s:interactionCode20"),
        rule("counter1 counter2", "object_code/ages/interactions/dungeonScript.s:@state1; object_code/seasons/interactions/dungeonScript.s:@state1; code/bank0.s:interactionRunScript", states=(1, 2)),
        rule("x_fixed y_fixed collision_radius_y collision_radius_x", "object_code/ages/interactions/dungeonScript.s:@state2; object_code/seasons/interactions/dungeonScript.s:@state2; code/bank0.s:objectPreventLinkFromPassing", states=(2,)),
    ),
    ("interaction", 0x08): (
        rule("subid state x_fixed y_fixed z_fixed visible visible_flags anim_parameter",
             "object_code/common/interactions/breakTileDebris.s:interactionCode08,@state0,@state1; code/bank0.s:objectCreateInteraction,interactionAnimate",
             subids=(0,), states=(1,)),
        # The kill puff is stationary, does not consume movement, combat
        # or relationship fields. Its counter2 can alias external writes
        # but the puff does not read it; leave that external owner unknown.
        rule("substate counter1 direction angle speed speed_z health hit_pending invincibility_counter knockback_angle knockback_counter stun_counter collision_type collision_mode collision_radius_y collision_radius_x damage related_obj1 related_obj2",
             "object_code/common/interactions/breakTileDebris.s:interactionCode08,@state0,@state1; code/bank0.s:updateInteraction",
             applicable=False, subids=(0,), states=(1,)),
    ),
    ("part", 0x07): (
        rule("related_obj1 var30", "object_code/common/enemies/commonBossCode.s:enemyBoss_spawnShadow; object_code/common/parts/shadow.s:partCode07,@initialize (parent identity and rendering position)", states=(1,)),
        rule("related_obj1", "object_code/common/enemies/commonBossCode.s:enemyBoss_spawnShadow", states=(0,)),
        rule("visible visible_flags x_fixed y_fixed subid var03 z_fixed", "object_code/common/parts/shadow.s:partCode07,@initialize",
             states=(1,)),
        rule("oam_flags sprite_tile_offset", "object_code/common/parts/shadow.s:partCode07; code/loadGraphics.s:partLoadGraphicsAndProperties,updateTileIndexBaseForAllObjects", states=(1,)),
        rule("oam_tile_base", "data/ages/partData.s:$07; data/seasons/partData.s:$07; code/loadGraphics.s:updateTileIndexBaseForAllObjects (relocatable residency, not a second rendering selection)", applicable=False, states=(1,)),
        # The shadow selects an OAM frame directly from the parent's Z.
        # It never calls partAnimate or consumes the saved animation
        # counter, next-frame pointer or parameter. Its collision is
        # disabled and the part handler does not use generic status.
        rule("anim_counter animation_pointer anim_parameter health hit_pending invincibility_counter knockback_angle knockback_counter stun_counter collision_type collision_mode collision_radius_y collision_radius_x damage related_obj2 speed_z var3e",
             "object_code/common/parts/shadow.s:partCode07; code/bank0.s:partSetAnimation,partAnimate; object_code/common/parts/commonCode.s:partCommon_standardUpdate; code/updateParts.s:func_11_5e8a; data/ages/partData.s:$07; data/seasons/partData.s:$07",
             applicable=False, states=(1,)),
    ),
    ("part", 0x25): (
        rule("subid state angle counter1 x_fixed y_fixed visible",
             "object_code/ages/parts/wallArrowShooter.s:partCode25; object_code/seasons/parts/arrowShooter.s:partCode25,func_6649",
             states=(1,)),
        # This producer never renders, ignores the common collision status,
        # and both part data records disable collision. The actual spawned
        # arrow owns animation, contact, movement and damage.
        rule("anim_counter animation_pointer anim_parameter oam_flags oam_flags_backup oam_tile_base health hit_pending invincibility_counter knockback_angle knockback_counter stun_counter collision_type collision_mode collision_radius_y collision_radius_x damage related_obj1 related_obj2 speed_z",
             "object_code/ages/parts/wallArrowShooter.s:partCode25; object_code/seasons/parts/arrowShooter.s:partCode25,func_6649; object_code/common/parts/commonCode.s:partCommon_standardUpdate; code/updateParts.s:func_11_5e8a; data/ages/partData.s:$25; data/seasons/partData.s:$25",
             applicable=False, states=(1,)),
    ),
    ("part", 0x18): (
        rule("collision_radius_y collision_radius_x damage collision_type", "object_code/common/parts/octorokProjectile.s:partCode18,@state0,@state1; data/ages/partData.s:$18; data/seasons/partData.s:$18; code/collisionEffects.s:partCheckCollisions", states=(1, 2)),
    ),
    ("part", 0x1A): (
        rule("collision_radius_y collision_radius_x damage collision_type", "object_code/common/parts/enemyArrow.s:partCode1a; data/ages/partData.s:$1a; data/seasons/partData.s:$1a; code/collisionEffects.s:partCheckCollisions", subids=(0,), states=(1,)),
        rule("collision_radius_y collision_radius_x damage collision_type", "object_code/common/parts/enemyArrow.s:partCode1a; data/ages/partData.s:$1a; data/seasons/partData.s:$1a; code/collisionEffects.s:partCheckCollisions", subids=(1,), states=(1, 2)),
    ),
    ("part", 0x1D): (
        rule("related_obj1", "object_code/common/enemies/swordEnemies.s:PART_ENEMY_SWORD allocation; object_code/common/parts/enemySword.s:partCode1d"),
        rule("var30 collision_radius_y collision_radius_x x_fixed y_fixed collision_type",
             "object_code/common/parts/enemySword.s:@func_521a,@table_525d,@func_5261,@func_5273", states=(1,)),
        rule("collision_mode damage", "data/ages/partData.s:$1d; data/seasons/partData.s:$1d; code/collisionEffects.s:checkEnemyAndPartCollisions", states=(1,)),
    ),
    ("part", 0x21): (
        rule("related_obj1", "object_code/common/enemies/boomerangMoblin.s; object_code/common/parts/moblinBoomerang.s:func_53f5"),
        rule("collision_radius_y collision_radius_x damage", "data/ages/partData.s:$21; data/seasons/partData.s:$21; code/collisionEffects.s:partCheckCollisions", states=(1, 2)),
    ),
    ("item", 0x03): (
        rule("angle speed speed_z", "object_code/common/items/bombs.s:@heldState2,@heldState3; object_code/common/items/commonBombAndBraceletCode.s:itemBeginThrow,itemUpdateThrowingLaterally", states=(2,), substates=(2, 3)),
        rule("collision_radius_y collision_radius_x", "object_code/common/items/bombs.s:bombInitializeIfNeeded; object_code/common/items/commonCode1.s:itemLoadAttributesAndGraphics; code/bank0.s:checkGrabbableObjects", states=(1,)),
        rule("collision_radius_y collision_radius_x", "object_code/common/items/bombs.s:@heldState2,@heldState3; code/bank0.s:checkGrabbableObjects", states=(2,), substates=(2, 3)),
        rule("collision_radius_y collision_radius_x collision_type damage counter1", "object_code/common/items/bombs.s:itemInitializeBombExplosion,itemUpdateExplosion,explosionCheckAndApplyLinkCollision,explosionTryToBreakNextTile", states=(0xff,)),
    ),
    ("item", 0x05): (
        rule("var2a", "object_code/common/itemParents/swordParent.s:@state6,@enemyContact,@checkAndRetForSwordPoke (consumes complete contact byte)", states=(1, 2, 3, 6)),
        # The source spin state never consumes the contact before deletion.
        # It is retained for strict continuity but not a meaningful gap.
        rule("var2a", "object_code/common/itemParents/swordParent.s:@state4,@deleteSelf", applicable=False, states=(4, 5)),
        rule("counter1", "object_code/common/items/sword.s:@state3 (flashes from actual child counter)", states=(3,)),
        rule("knockback_counter", "object_code/common/items/commonCode1.s:itemTransferKnockbackToLink; object_code/common/items/sword.s:itemCode05"),
        rule("var3a", "object_code/common/items/sword.s:@state0,@state6,@state2; object_code/common/itemParents/swordParent.s:spin doubles retained base; object_code/common/items/commonCode2.s:itemCalculateSwordDamage", states=(1, 2, 3, 4)),
        rule("var31", "object_code/common/items/sword.s:@state0,@state6,@state2 (retained level damage)", states=(1, 2, 3, 4)),
        rule("damage", "object_code/common/items/postUpdate.s:itemCode05Post; object_code/common/items/commonCode2.s:itemCalculateSwordDamage; code/collisionEffects.s:Item.damage",
             states=(1, 2, 3, 4)),
        rule("related_obj1", "object_code/common/items/postUpdate.s:itemCode05Post; code/bank0.s:cpRelatedObject1ID"),
        rule("var30 collision_radius_y collision_radius_x x_fixed y_fixed z_fixed", "object_code/common/items/postUpdate.s:itemCode05Post,updateSwingableItemAnimation,itemSetPositionInSwordArc; code/collisionEffects.s:object collision geometry", states=(1, 2, 3, 4)),
    ),
    ("interaction", 0x7e): (
        rule("subid state", "object_code/common/interactions/minibossPortal.s:@subid00,@minibossState0", subids=(0,)),
        rule("x_fixed y_fixed collision_radius_y collision_radius_x visible visible_flags anim_counter anim_parameter",
             "object_code/common/interactions/minibossPortal.s:@commonState0,@state1,@state2,@minibossState3,@spinLink",
             subids=(0,), states=(1, 2, 3)),
        rule("counter1", "object_code/common/interactions/minibossPortal.s:@state1,@spinLink", subids=(0,), states=(3,)),
    ),
    ("interaction", 0x12): (
        rule("subid state x_fixed y_fixed", "object_code/common/interactions/dungeonStuff.s:@subid00,@initialized", subids=(0,)),
        rule("collision_radius_y collision_radius_x", "object_code/common/interactions/dungeonStuff.s:@subid00,@initialized; code/bank0.s:objectSetCollideRadius,objectCheckCollidedWithLink_notDead", subids=(0,), states=(1,)),
        rule("subid state x_fixed y_fixed", "object_code/common/interactions/dungeonStuff.s:@subid02; scripts/common/commonScripts.s:createChestWhenNoEnemiesScript", subids=(2,)),
        rule("counter1", "scripts/common/commonScripts.s:createChestWhenNoEnemiesScript; code/bank0.s:interactionRunScript", subids=(2,), states=(1, 2)),
        rule("collision_radius_y collision_radius_x", "object_code/common/interactions/dungeonStuff.s:@@substate2; scripts/common/commonScripts.s:createChestWhenNoEnemiesScript", subids=(2,), states=(2,)),
    ),
    ("interaction", 0x79): (
        rule("subid state x_fixed y_fixed", "object_code/common/interactions/movingPlatform.s:interactionCode79,@state0,@state1; code/objectLoading.s:objectDataOp5"),
        rule("var32 substate counter1 speed collision_radius_y collision_radius_x visible visible_flags related_obj2",
             "object_code/common/interactions/movingPlatform.s:@state0,@state1; scripts/common/scriptHelper.s:movingPlatform_runScript", states=(1,)),
        rule("angle", "object_code/common/interactions/movingPlatform.s:@substate1; scripts/common/scriptHelper.s:movingPlatform_runScript", states=(1,), substates=(1,)),
    ),
    ("part", 0x03): (
        rule("subid state x_fixed y_fixed", "object_code/common/parts/orb.s:partCode03,@state0; code/objectLoading.s:objectDataOp8"),
        rule("var03 visible visible_flags oam_flags oam_flags_backup",
             "object_code/common/parts/orb.s:@state0,partCode03", states=(1,)),
    ),
    ("special", 0x00): (
        rule("var30 var31 anim_counter animation_pointer",
             "code/specialObjectAnimationsAndDamage.s:specialObjectNextAnimationFrame,func_4553"),
        rule("var3f", "code/specialObjectAnimationsAndDamage.s:func_4553 (Link's own frame priority)"),
        rule("state substate direction x_fixed y_fixed z_fixed",
             "object_code/common/specialObjects/link.s:specialObjectCode_link,linkState01,specialObjectUpdatePosition"),
        rule("health collision_mode invincibility_counter knockback_angle knockback_counter hit_pending",
             "code/specialObjectAnimationsAndDamage.s:linkUpdateDamageToApplyForRings,linkApplyDamage; code/specialObjects.s:updateSpecialObjects; object_code/common/specialObjects/link.s:linkState01"),
        rule("visible visible_flags oam_flags oam_tile_base",
             "code/specialObjectAnimationsAndDamage.s:loadLinkAndCompanionAnimationFrame_body; object_code/common/specialObjects/link.s:linkState01"),
        rule("collision_type", "object_code/common/specialObjects/link.s:linkState02@substate0,@substate1,@substate2,@substate3,@substate4,@substate5; code/collisionEffects.s:collision admission", states=(2,), substates=(1, 2, 3, 4, 5)),
        rule("var33", "object_code/common/specialObjects/link.s:linkState02@substate2,@substate3,specialObjectUpdateAdjacentWallsBitset", states=(2,), substates=(3,)),
        rule("angle", "code/bank0.s:specialObjectSetCoordinatesToRespawnYX; object_code/common/specialObjects/link.s:linkState02@respawn", states=(2,), substates=(2, 3)),
        rule("collision_type var33", "code/bank0.s:linkState07@substate0; object_code/common/specialObjects/link.s:linkCancelAllItemUsageAndClearAdjacentWallsBitset", states=(7,), substates=(1, 2)),
        rule("angle speed", "code/bank0.s:linkState07@substate0,clearVariousLinkVariables", states=(7,), substates=(1, 2)),
        rule("collision_type", "object_code/common/specialObjects/link.s:linkState0c@substate0,@substate1,@substate2", states=(0x0c,), substates=(1, 2)),
        rule("collision_type", "object_code/common/enemies/likelike.s:enemyCode24,likelike_releaseLink; object_code/common/specialObjects/link.s:linkState0d", states=(0x0d,), substates=(1, 4)),
        rule("speed_z", "object_code/common/specialObjects/link.s:warpTransition5_01; code/bank0.s:objectUpdateSpeedZ_paramC", states=(0x0a,), substates=(1,), mode=0x04),
        rule("counter1", "object_code/common/specialObjects/link.s:warpTransition7@linkCollapsed,warpTransition5_02", states=(0x0a,), substates=(2,), mode=0x02),
        rule("var37", "object_code/common/specialObjects/link.s:linkState0e@substate0,@substate2", states=(0x0E,), substates=(1, 2)),
        rule("angle speed speed_z", "object_code/common/specialObjects/link.s:linkState12@substate0,@substate1,@substate2,@substate3; code/bank0.s:objectApplySpeed,objectUpdateSpeedZ_paramC", states=(0x12,), substates=(1, 2, 3)),
        rule("angle speed var33 collision_type collision_radius_y collision_radius_x",
             "object_code/common/specialObjects/link.s:linkState01,specialObjectUpdateAdjacentWallsBitset,specialObjectUpdatePosition", states=(1, 8)),
    ),
    ("enemy", 0x50): (
        rule("subid state", "object_code/common/enemies/fireballShooter.s:enemyCode50,fireballShooter_state_uninitialized"),
        rule("y_fixed", "object_code/common/enemies/fireballShooter.s:fireballShooter_state1", subids=(0,1)),
        rule("var03 x_fixed y_fixed", "object_code/common/enemies/fireballShooter.s:fireballShooter_state1,fireballShooter_state8,fireballShooter_state9", subids=(0x80,0x81)),
        rule("counter1", "object_code/common/enemies/fireballShooter.s:fireballShooter_state8,fireballShooter_state9", subids=(0x80,0x81), states=(9,)),
    ),
    ("enemy", 0x59): (
        rule("id subid state x_fixed y_fixed", "object_code/common/enemies/itemDropProducer.s:enemyCode59"),
        rule("var30", "object_code/common/enemies/itemDropProducer.s:enemyCode59@state1", states=(1,)),
        rule("counter1", "object_code/common/enemies/itemDropProducer.s:enemyCode59; code/bank0.s:updateEnemy,enemyStandardUpdate",
             applicable=False, states=(1,)),
        # The source data clears the collisionType admission bit in both
        # originals. Geometry, mode, damage and the auxiliary contact
        # attribute cannot be consumed by the ordinary collision scanner.
        rule("collision_radius_x collision_radius_y collision_mode damage var3e",
             "data/ages/enemyData.s:$59; data/seasons/enemyData.s:$59; code/loadGraphics.s:enemyLoadGraphicsAndProperties; code/collisionEffects.s:checkEnemyAndPartCollisions; object_code/common/enemies/itemDropProducer.s:enemyCode59",
             applicable=False, states=(1,)),
        # The shared initialization RNG draw is gameplay-relevant, but its
        # saved random byte is never read by this source handler.
        rule("var3d", "code/bank0.s:enemyStandardUpdate@uninitialized; object_code/common/enemies/itemDropProducer.s:enemyCode59",
             applicable=False, states=(1,)),
        # The actual Z high byte is copied to the spawned item drop.
        rule("z_fixed", "object_code/common/enemies/itemDropProducer.s:@state1; code/bank0.s:objectCopyPosition",
             states=(1,)),
        # $59 never renders or animates, never uses direction/speed or a
        # relationship. Its collision type has bit 7 clear in both games.
        # Keep health, knockback and stun unclassified: generic update still
        # reads them and can alter physical motion before dispatch.
        rule("substate counter2 direction angle speed anim_counter anim_parameter animation_pointer oam_flags oam_flags_backup oam_tile_base related_obj1 related_obj2",
             "object_code/common/enemies/itemDropProducer.s:enemyCode59; code/bank0.s:enemyStandardUpdate,updateEnemy; data/ages/enemyData.s:$59; data/seasons/enemyData.s:$59",
             applicable=False, states=(1,)),
        # The complete producer handler only reads tile/subtype/position.
        # Neither the common status pass nor the $59 collision-disabled
        # initialization/retirement path reads these actor scratch bytes.
        # var2a, var3f and speed_z are deliberately not included because
        # the generic status path reads or writes them.
        rule("var03 var31 var32 var33 var34 var35 var36 var37 var38 var39 var3a speed_tmp var12 var13",
             "object_code/common/enemies/itemDropProducer.s:enemyCode59; code/objectLoading.s:objectDataOp7,objectDataOpA; code/loadGraphics.s:enemyLoadGraphicsAndProperties; code/bank0.s:enemyStandardUpdate,updateEnemies,enemyDelete,objectCopyPosition; data/ages/enemyData.s:$59; data/seasons/enemyData.s:$59",
             applicable=False, states=(1,)),
    ),
    ("enemy", 0x09): (
        rule("var3e", "code/bank0.s:enemyStandardUpdate@uninitialized; code/collisionEffects.s:label_07_027,label_07_028,applyDamageToLink",
             initialized=True),
    ),
    ("enemy", 0x0E): (
        rule("var3e", "object_code/common/enemies/bladeAndFlameTrap.s; code/collisionEffects.s:label_07_027,applyDamageToLink",
             initialized=True),
    ),
    ("enemy", 0x10): (
        rule("speed_z", "object_code/common/enemies/rope.s:rope_subid01@stateA", subids=(1,), states=(10,)),
        rule("speed_z", "object_code/common/enemies/rope.s:rope_subid03", subids=(3,), states=(9,)),
        rule("var3d", "object_code/common/enemies/rope.s:enemyCode10; object_code/common/enemies/commonCode.s:ecom_updateAngleToScentSeed", subids=(0,), states=(8, 9, 10)),
        rule("var3d", "object_code/common/enemies/rope.s:rope_subid01@stateA; object_code/common/enemies/commonCode.s:ecom_updateAngleToScentSeed", subids=(1,), states=(11, 12)),
    ),
    ("enemy", 0x30): (
        rule("subid state", "object_code/common/enemies/tektite.s:enemyCode30,@state_uninitialized"),
        rule("health hit_pending knockback_angle knockback_counter stun_counter invincibility_counter",
             "code/bank0.s:enemyStandardUpdate; object_code/common/enemies/tektite.s:enemyCode30; code/collisionEffects.s:checkEnemyAndPartCollisions",
             initialized=True),
        rule("collision_radius_y collision_radius_x collision_type collision_mode damage",
             "code/loadGraphics.s:enemyLoadGraphicsAndProperties; code/collisionEffects.s:checkEnemyAndPartCollisions,applyDamageToLink",
             initialized=True),
        rule("x_fixed y_fixed z_fixed visible visible_flags anim_counter anim_parameter animation_pointer",
             "object_code/common/enemies/tektite.s:@state_uninitialized,@state8,@state9,@stateA,@stateB,@gotoState8; code/bank0.s:drawAllSprites,_drawObjectTerrainEffects",
             states=(8, 9, 10, 11)),
        rule("counter1 var31", "object_code/common/enemies/tektite.s:@state8,@gotoState8", states=(8,)),
        rule("counter2", "object_code/common/enemies/tektite.s:@state9", states=(9,)),
        rule("angle speed speed_z var30 var31", "object_code/common/enemies/tektite.s:@stateB,@gotoState8; code/bank0.s:objectUpdateSpeedZ_paramC",
             states=(11,)),
        rule("substate", "object_code/common/enemies/tektite.s:@state_switchHook", states=(3,)),
        rule("z_fixed speed_z", "object_code/common/enemies/tektite.s:@substate3; object_code/common/enemies/commonCode.s:ecom_fallToGroundAndSetState",
             states=(3,), substates=(3,)),
    ),
    ("enemy", 0x31): (
        rule("visible visible_flags x_fixed y_fixed z_fixed",
             "object_code/common/enemies/stalfos.s:stalfos_state_uninitialized,stalfos_state0b,stalfos_state0f,stalfos_beginJumpAnimation; code/bank0.s:drawAllSprites,_drawObjectTerrainEffects",
             states=(8, 9, 11, 12, 13, 14, 15, 16)),
        rule("counter1", "object_code/common/enemies/stalfos.s:stalfos_state09,stalfos_state0e,stalfos_state10",
             states=(9, 14, 16)),
        rule("angle speed", "object_code/common/enemies/stalfos.s:stalfos_state09,stalfos_state0b,stalfos_state0d,stalfos_moveInRandomAngle",
             states=(9, 11, 13)),
        rule("speed_z", "object_code/common/enemies/stalfos.s:stalfos_state0b,stalfos_state0d",
             states=(11, 13)),
    ),
    ("enemy", 0x32): (
        rule("var3e", "code/bank0.s:enemyStandardUpdate@uninitialized; code/collisionEffects.s:label_07_027,label_07_028,applyDamageToLink",
             initialized=True),
        rule("subid state counter1", "object_code/common/enemies/keese.s:enemyCode32,keese_initializeSubid"),
        rule("visible_flags", "object_code/common/enemies/keese.s:keese_state_uninitialized; code/bank0.s:objectSetVisible82,drawObject", states=(8, 9, 10)),
        rule("oam_flags oam_flags_backup",
             "data/ages/enemyData.s:$32; data/seasons/enemyData.s:$32; code/loadGraphics.s:enemyLoadGraphicsAndProperties; code/bank0.s:updateEnemies,_updateEnemiesIfStateIsZero,drawAllSprites",
             states=(8, 9, 10)),
        rule("sprite_tile_offset", "data/ages/enemyData.s:$32; data/seasons/enemyData.s:$32; code/loadGraphics.s:enemyLoadGraphicsAndProperties,updateTileIndexBaseForAllObjects", subids=(0, 1), states=(8, 9, 10)),
        rule("oam_tile_base", "code/loadGraphics.s:updateTileIndexBaseForAllObjects (relocatable residency, not a second rendering selection)", applicable=False, subids=(0, 1), states=(8, 9, 10)),
        rule("angle speed x_fixed y_fixed anim_counter anim_parameter animation_pointer",
             "object_code/common/enemies/keese.s:keese_subid00_state8,keese_subid00_state9,keese_subid00_stateA,keese_subid01_state8,keese_subid02_state9",
             states=(8, 9, 10)),
        rule("health hit_pending knockback_angle knockback_counter stun_counter",
             "code/bank0.s:enemyStandardUpdate; object_code/common/enemies/keese.s:enemyCode32"),
        rule("counter2 var30", "object_code/common/enemies/keese.s:keese_subid01_state8,keese_subid02_state9",
             subids=(1,), states=(8, 9)),
        rule("counter2 var30", "object_code/common/enemies/keese.s:keese_subid00; code/bank0.s:enemyStandardUpdate",
             applicable=False, subids=(0,), states=(8, 9, 10)),
    ),
    ("enemy", 0x3a): (
        rule("subid state", "object_code/common/enemies/waterTektite.s:enemyCode3a,waterTektite_state_uninitialized"),
        rule("health hit_pending knockback_angle knockback_counter stun_counter invincibility_counter",
             "code/bank0.s:enemyStandardUpdate; object_code/common/enemies/waterTektite.s:enemyCode3a; code/collisionEffects.s:checkEnemyAndPartCollisions",
             initialized=True),
        rule("collision_radius_y collision_radius_x collision_type collision_mode damage",
             "code/loadGraphics.s:enemyLoadGraphicsAndProperties; code/collisionEffects.s:checkEnemyAndPartCollisions,applyDamageToLink",
             initialized=True),
        rule("counter1 visible visible_flags x_fixed y_fixed anim_counter anim_parameter animation_pointer",
             "object_code/common/enemies/waterTektite.s:waterTektite_state_uninitialized,waterTektike_decideNewAngle,waterTektike_state8,waterTektike_state9; code/bank0.s:drawAllSprites",
             states=(8, 9)),
        rule("angle speed", "object_code/common/enemies/waterTektite.s:waterTektike_state8,waterTektike_setSpeedFromCounter1",
             states=(8,)),
    ),
    ("enemy", 0x3e): (
        rule("subid state", "object_code/common/enemies/peahat.s:enemyCode3e,peahat_state_uninitialized"),
        rule("health hit_pending knockback_counter stun_counter invincibility_counter",
             "code/bank0.s:enemyStandardUpdate,updateEnemies; object_code/common/enemies/peahat.s:enemyCode3e",
             initialized=True),
        rule("collision_radius_y collision_radius_x collision_type collision_mode damage",
             "object_code/common/enemies/peahat.s:peahat_updateEnemyCollisionMode; code/loadGraphics.s:enemyLoadGraphicsAndProperties; code/collisionEffects.s:checkEnemyAndPartCollisions,applyDamageToLink",
             initialized=True),
        rule("counter1 visible visible_flags x_fixed y_fixed z_fixed anim_counter anim_parameter animation_pointer",
             "object_code/common/enemies/peahat.s:peahat_state8,peahat_state9,peahat_stateA,peahat_stateB,peahat_updatePosition; code/bank0.s:drawAllSprites,_drawObjectTerrainEffects",
             states=(8, 9, 10, 11)),
        rule("speed angle", "object_code/common/enemies/peahat.s:peahat_state9,peahat_stateA,peahat_stateB,peahat_updatePosition; code/bank0.s:objectApplySpeed",
             states=(9, 10, 11)),
    ),
    ("enemy", 0x34): (
        rule("visible visible_flags x_fixed y_fixed z_fixed",
             "object_code/common/enemies/zol.s:zol_state_uninitialized,zol_subid00_state8,zol_subid00_stateC,zol_subid01_stateA,zol_subid01_stateB,zol_subid01_stateC; code/bank0.s:drawAllSprites,objectSetVisiblec1,objectSetVisiblec2,objectSetInvisible",
             subids=(0, 1), states=(8, 9, 10, 11, 12, 13)),
        rule("var30", "object_code/common/enemies/zol.s:zol_subid00_state9,zol_subid00_stateC",
             subids=(0,), states=(9, 10, 11, 12)),
        rule("counter2", "object_code/common/enemies/zol.s:zol_subid00_stateB",
             subids=(0,), states=(9, 10, 11)),
        rule("counter2", "object_code/common/enemies/zol.s:zol_subid01_stateC,zol_subid01_stateD",
             subids=(1,), states=(13,)),
    ),
    ("part", 0x53): (
        rule("var03 state substate counter1 counter2 var30 var31 var32",
             "object_code/common/parts/blueEnergyBead.s:partCode53,createEnergySwirlGoingIn_body,func_5e1a"),
        # The producer never consumes the cleared motion bytes. State0
        # writes speed=$78 and angle=(var03*4)^$10 before the first flight.
        rule("angle speed", "object_code/common/parts/blueEnergyBead.s:partCode53@state0",
             applicable=False, states=(0,)),
        rule("angle speed", "object_code/common/parts/blueEnergyBead.s:partCode53,func_5e1a",
             states=(1,)),
        rule("x_fixed y_fixed visible visible_flags anim_counter anim_parameter animation_pointer",
             "object_code/common/parts/blueEnergyBead.s:partCode53,func_5e1a", states=(1,)),
        # The part has collision disabled in both ROM property tables. The
        # shared status helper reads HP/contact but partCode53 immediately
        # dispatches its own state instead of consuming that status. The
        # complete flight/reset handler does not use any combat or Z-speed
        # register or relationship; its rendering still uses an actual Z.
        rule("health hit_pending invincibility_counter knockback_angle knockback_counter stun_counter collision_type collision_mode collision_radius_y collision_radius_x damage related_obj1 related_obj2 speed_z var3e",
             "object_code/common/parts/blueEnergyBead.s:partCode53,createEnergySwirlGoingIn_body,func_5e1a; object_code/common/parts/commonCode.s:partCommon_standardUpdate; code/updateParts.s:func_11_5e8a; data/ages/partData.s:$53; data/seasons/partData.s:$53",
             applicable=False, states=(1,)),
    ),
    ("interaction", 0x7F): (
        rule("subid state x_fixed y_fixed", "object_code/common/interactions/essence.s:interaction7f_subid00,interaction7f_subid01,interaction7f_subid02"),
        rule("var03 z_fixed visible visible_flags anim_counter anim_parameter collision_radius_x collision_radius_y",
             "object_code/common/interactions/essence.s:interaction7f_subid00@state0,@state1,@state2,@state3,@state4",
             subids=(0,), states=(1, 2, 3, 4, 5, 6, 7)),
        rule("counter1", "object_code/common/interactions/essence.s:interaction7f_subid00@state1,@state4,@state7",
             subids=(0,), states=(1, 4, 7)),
        rule("counter1", "scripts/common/commonScripts.s:essenceScript_essenceGetCutscene; code/bank0.s:interactionRunScript", subids=(0,), states=(6,)),
        rule("angle speed", "object_code/common/interactions/essence.s:interaction7f_subid00@state1,@state2",
             subids=(0,), states=(2,)),
        rule("speed_z", "object_code/common/interactions/essence.s:interaction7f_subid00@state3",
             subids=(0,), states=(3,)),
        rule("collision_radius_x collision_radius_y visible visible_flags anim_counter anim_parameter",
             "object_code/common/interactions/essence.s:interaction7f_subid01", subids=(1,), states=(1,)),
        rule("related_obj1", "object_code/common/interactions/essence.s:interaction7f_subid00@state0,interaction7f_subid02@copyEssencePosition",
             subids=(2,)),
        rule("z_fixed visible visible_flags anim_counter anim_parameter",
             "object_code/common/interactions/essence.s:interaction7f_subid02@state0,@state1", subids=(2,), states=(1,)),
    ),
    ("interaction", 0x7D): (
        rule("subid state x_fixed y_fixed",
             "object_code/common/interactions/spinner.s:@state0,spinner_subid02 (packed entry aliases before initialization)"),
        rule("angle visible visible_flags anim_counter anim_parameter",
             "object_code/common/interactions/spinner.s:@state0,@state3,@state4,spinner_subid02",
             states=(1, 2, 3, 4)),
        rule("counter1", "scripts/common/commonScripts.s:spinnerScript_waitForLinkAfterDelay; object_code/common/interactions/spinner.s:@state4",
             subids=(0, 1), states=(1, 4)),
        rule("collision_radius_y collision_radius_x", "scripts/common/commonScripts.s:spinnerScript_initialization,spinnerScript_waitForLink",
             subids=(0, 1), states=(2, 3, 4)),
    ),
    ("interaction", 0xE2): (
        rule("subid state", "object_code/common/interactions/statueEyeball.s:interactionCodee2"),
        rule("x_fixed y_fixed visible visible_flags",
             "object_code/common/interactions/statueEyeball.s:@state0Common,@offsetPositionTowardLookingDirection",
             subids=(0, 2, 4), states=(1, 2)),
        rule("substate counter1", "object_code/common/interactions/statueEyeball.s:@subid4",
             subids=(4,), states=(1,)),
        rule("subid state", "object_code/common/interactions/statueEyeball.s:@subid1,@subid3,@spawnChildren",
             subids=(1, 3)),
        rule("oam_flags anim_parameter",
             "object_code/common/interactions/statueEyeball.s:@state0Common; code/loadGraphics.s:interactionLoadGraphics",
             subids=(0, 2, 4), states=(1, 2)),
        rule("sprite_tile_offset", "data/ages/interactionData.s:$e2; data/seasons/interactionData.s:$e2; code/loadGraphics.s:interactionLoadGraphics,updateTileIndexBaseForAllObjects", subids=(0, 2, 4), states=(1, 2)),
        rule("oam_tile_base", "code/loadGraphics.s:updateTileIndexBaseForAllObjects (relocatable residency, not a second rendering selection)", applicable=False, subids=(0, 2, 4), states=(1, 2)),
        rule("animation_pointer anim_counter", "object_code/common/interactions/statueEyeball.s:@state0Common,@subid0; code/bank0.s:interactionSetAnimation", subids=(0,), states=(1,)),
        # These static pupils select one frame at initialization; neither
        # handler calls interactionAnimate or uses the saved next-frame PC.
        rule("animation_pointer anim_counter", "object_code/common/interactions/statueEyeball.s:@subid2,@subid4,@offsetPositionTowardLookingDirection; code/bank0.s:updateInteraction,interactionAnimate,interactionSetAnimation",
             applicable=False, subids=(2, 4), states=(1, 2)),
        rule("health hit_pending invincibility_counter knockback_angle knockback_counter stun_counter collision_radius_y collision_radius_x collision_type collision_mode damage related_obj1 related_obj2 speed_z",
             "object_code/common/interactions/statueEyeball.s:@subid2,@centerOnTileAndGetDirectionToFace,@subid4; code/bank0.s:updateInteraction,interactionInitGraphics",
             applicable=False, subids=(2, 4), states=(1, 2)),
    ),
    ("interaction", 0xA0): (
        rule("state var03", "object_code/common/interactions/floatingImage.s:interactionCodea0@state0", states=(0,)),
        rule("state angle speed counter1 x_fixed y_fixed z_fixed visible visible_flags var30",
             "object_code/common/interactions/floatingImage.s:interactionCodea0@state1; code/bank0.s:objectApplySpeed", states=(1,)),
        rule("oam_flags anim_parameter",
             "object_code/common/interactions/floatingImage.s:interactionCodea0@state0; code/loadGraphics.s:interactionLoadGraphics", states=(1,)),
        rule("oam_tile_base", "data/ages/interactionData.s:interactiona0SubidData; data/seasons/interactionData.s:interactiona0SubidData (fixed common-sheet music note)", subids=(1,), states=(1,)),
        rule("sprite_tile_offset", "data/ages/interactionData.s:interactiona0SubidData; data/seasons/interactionData.s:interactiona0SubidData; code/loadGraphics.s:updateTileIndexBaseForAllObjects", subids=(0,), states=(1,)),
        rule("oam_tile_base", "code/loadGraphics.s:updateTileIndexBaseForAllObjects (relocatable snore residency, not a second rendering selection)", applicable=False, subids=(0,), states=(1,)),
        # Neither snore nor music note advances a selected static frame;
        # native drawing consumes the selected OAM, not the next-frame PC.
        rule("animation_pointer anim_counter", "object_code/common/interactions/floatingImage.s:interactionCodea0@state1; code/bank0.s:updateInteraction,interactionAnimate,interactionSetAnimation",
             applicable=False, subids=(0, 1), states=(1,)),
        # The complete floating-image handler only dispatches state, moving
        # XY/sway and static OAM. The interaction dispatcher has no generic
        # enemy damage phase and this helper never calls collision or
        # related-object handling, so these unused combat/relationship bytes
        # do not contribute to the meaningful target.
        rule("health hit_pending invincibility_counter knockback_angle knockback_counter stun_counter collision_radius_y collision_radius_x collision_type collision_mode damage related_obj1 related_obj2 speed_z",
             "object_code/common/interactions/floatingImage.s:interactionCodea0; code/bank0.s:updateInteraction,objectApplySpeed,interactionInitGraphics; code/loadGraphics.s:interactionLoadGraphics",
             applicable=False, subids=(0, 1), states=(1,)),
    ),
    ("interaction", 0x1E): (
        rule("subid state", "object_code/common/interactions/doorController.s:interactionCode1e,@state0"),
        # INTERAC +$18 is the interpreter's script address, not a related
        # object in this handler. callscript/ret use the $35/$36 return word.
        rule("related_obj2", "code/bank0.s:interactionSetScript,interactionRunScript; object_code/common/interactions/doorController.s:@state0,@state1", states=(1, 2, 3)),
        # Return address $35/$36 is used only while the call is outstanding;
        # leave it unclassified until the source script cursor is established.
        rule("speed", "scripts/common/commonScripts.s:doorController_shutUntilTorchesLit; scripts/common/scriptHelper.s:doorController_checkEnoughTorchesLit",
             subids=(0x14, 0x15, 0x16, 0x17), states=(1, 2, 3)),
        # The complete controller updates tiles, tests Link XY and triggers,
        # and runs scripts, but never initializes or draws a sprite, nor
        # participates in combat. Do not exclude the script-pointer alias,
        # return address, counter2, contact radii or visibility bit.
        rule("var03 direction anim_counter anim_parameter animation_pointer oam_flags oam_flags_backup oam_tile_base health hit_pending invincibility_counter knockback_angle knockback_counter stun_counter collision_type collision_mode damage related_obj1 speed_z",
             "object_code/common/interactions/doorController.s:interactionCode1e; scripts/common/commonScripts.s:doorOpenerScript,doorController_controlledByTriggers,doorController_minecart,doorController_shutUntilEnemiesDead,doorController_shutUntilTorchesLit; scripts/common/scriptHelper.s:doorController_updateLinkRespawn; code/bank0.s:interactionRunScript,updateInteraction",
             applicable=False, subids=(0, *range(4, 0x18)), states=(1, 2, 3)),
        rule("x_fixed y_fixed angle var3e",
             "object_code/common/interactions/doorController.s:@state0,@interleaveDoorTile,@setTileAndPlaySound,@checkRespawnLink",
             states=(1, 2, 3)),
        rule("var3d", "scripts/common/commonScripts.s:doorController_controlledByTriggers",
             subids=(4, 5, 6, 7), states=(1, 2, 3)),
        rule("var3d", "scripts/common/commonScripts.s:doorOpenerScript,doorController_shutUntilEnemiesDead,entry/torch scripts",
             applicable=False, subids=(0, 8, 9, 10, 11, 0x10, 0x11, 0x12, 0x13, 0x14, 0x15, 0x16, 0x17),
             states=(1, 2, 3)),
        rule("collision_radius_x collision_radius_y",
             "scripts/common/commonScripts.s:doorController_controlledByTriggers_up,doorController_shutUntilEnemiesDead_up,doorController_closeAfterLinkEnters_up,doorController_updateRespawnWhenLinkNotTouching,doorController_openWhenTorchesLit_up_2Torches",
             subids=(4, 5, 6, 7, 8, 9, 10, 11, 0x10, 0x11, 0x12, 0x13, 0x14, 0x15, 0x16, 0x17), states=(2, 3)),
        rule("collision_radius_x collision_radius_y",
             "scripts/common/commonScripts.s:doorController_minecartDoor_up,doorController_minecartDoor_right,doorController_minecartDoor_down,doorController_minecartDoor_left; scripts/common/scriptHelper.s:doorController_checkMinecartCollidedWithDoor",
             subids=(0x0c, 0x0d, 0x0e, 0x0f), states=(2, 3)),
        rule("substate counter1", "object_code/common/interactions/doorController.s:@state2Substate1,@state3Substate1",
             states=(2, 3)),
    ),
    ("item", 0x1A): (
        rule("substate state", "object_code/common/items/dust.s:itemCode1a; code/bank0.s:updateItems"),
        rule("subid", "object_code/common/specialObjects/link.s:animateLinkWalking; object_code/common/items/dust.s:@initializeNextDustCloud",
             substates=(1, 2)),
        rule("counter1 var30 var34",
             "object_code/common/items/dust.s:itemCode1a@substate2", substates=(2,)),
        rule("var31 var32 var33 var35 var36 var37",
             "object_code/common/items/dust.s:@substate2,@initializeNextDustCloud,@clearDustCloudVariables",
             substates=(2,)),
        rule("anim_counter anim_parameter animation_pointer",
             "object_code/common/items/dust.s:itemCode1a@substate1", substates=(1,)),
        # Foot clouds choose a fresh first animation frame every visible
        # visit; neither the retained countdown nor continuation pointer is
        # read by the foot-cloud handler. Strict prior checks stay intact.
        rule("anim_counter animation_pointer",
             "object_code/common/items/dust.s:@substate2; code/bank0.s:itemSetAnimation; code/updateItems.s:updateItemPost",
             applicable=False, substates=(2,)),
        rule("x_fixed y_fixed z_fixed anim_parameter",
             "object_code/common/items/dust.s:@substate2,@setOamTileIndexBaseFromAnimParameter; code/bank0.s:drawAllSprites",
             substates=(2,)),
        rule("visible visible_flags oam_flags oam_tile_base",
             "object_code/common/items/dust.s:itemCode1a@substate0,@substate1,@substate2",
             substates=(1, 2)),
        rule("x_fixed y_fixed z_fixed",
             "object_code/common/items/dust.s:@substate0,@substate1 (initial dust cloud position)",
             substates=(1,)),
        # ITEM_DUST never invokes damage processing, speed/angle motion or
        # related-object handling. The real source attribute row has collision
        # bit 7 clear in both games and updateItemPost dispatches to nil.
        rule("var03 counter2 direction angle speed speed_tmp var12 var13 speed_z related_obj1 related_obj2 health hit_pending invincibility_counter knockback_angle knockback_counter stun_counter collision_radius_y collision_radius_x collision_mode damage var3d oam_flags_backup var2a var3a var3e var3f var38",
             "object_code/common/items/dust.s:itemCode1a; data/ages/itemAttributes.s:ITEM_DUST; data/seasons/itemAttributes.s:ITEM_DUST; code/updateItems.s:updateItemPost; object_code/common/items/commonCode1.s:itemLoadAttributesAndGraphics; code/specialObjectAnimationsAndDamage.s:func_4553 (only parent pages); code/collisionEffects.s:checkEnemyAndPartCollisions",
             applicable=False, substates=(1, 2)),
    ),
}
AGES_RULES = {
    ("interaction", 0x37): (
        rule("subid state", "object_code/ages/interactions/ralph.s:interactionCode37,ralphState0,@initSubid03,ralphSubid03", subids=(3,)),
    ),
    ("part", 0x5a): (
        rule("subid state x_fixed y_fixed", "object_code/ages/parts/triforceStone.s:partCode5a"),
    ),
    ("interaction", 0x1f): (
        rule("subid state x_fixed y_fixed", "object_code/ages/interactions/specialWarp.s:@subid1,@subid1State0,@subid1State1,@subid1State2", subids=(1,)),
        rule("collision_radius_y collision_radius_x", "object_code/ages/interactions/specialWarp.s:@subid1State0,@subid1State1,@subid1State2", subids=(1,), initialized=True),
        rule("subid state", "object_code/ages/interactions/specialWarp.s:@subid2,@@initialize", subids=(2,)),
    ),
    ("interaction", 0x92): (
        rule("subid state", "object_code/ages/interactions/fallingRock.s:interactionCode92,fallingRock_subid00,fallingRock_subid01,fallingRock_subid02,fallingRock_subid03", subids=(0, 1, 2, 3)),
    ),
    ("interaction", 0x25): (
        rule("subid state x_fixed y_fixed", "object_code/ages/interactions/tileFiller.s:interactionCode25,@state0,@state1"),
        rule("var30", "object_code/ages/interactions/tileFiller.s:@state0,@state1,@updateFloor", states=(1,)),
    ),
    ("interaction", 0x24): (
        rule("subid state x_fixed y_fixed", "object_code/ages/interactions/triggerTranslator.s:interactionCode24,@subid2", subids=(2,)),
    ),
    ("interaction", 0x63): (
        rule("subid state var03", "object_code/ages/interactions/accessory.s:interactionCode63,@state0,@state1", subids=(0x3d, 0x3f)),
    ),
    ("part", 0x32): (
        rule("subid state", "object_code/ages/parts/subterrorDirt.s:partCode32,@state0,@state1; object_code/ages/enemies/subterror.s:subterror_spawnDirt"),
        rule("anim_counter anim_parameter visible visible_flags", "object_code/ages/parts/subterrorDirt.s:@state1; code/bank0.s:partAnimate", states=(1,)),
    ),
    ("interaction", 0xB1): (
        rule("subid state x_fixed y_fixed z_fixed visible", "object_code/ages/interactions/tuniNutMain.s:tuniNut_state0,tuniNut_state1,tuniNut_state2,tuniNut_state3,tuniNut_gotoState4"),
        rule("substate", "object_code/ages/interactions/tuniNutMain.s:tuniNut_state3", states=(3,)),
        rule("counter1", "object_code/ages/interactions/tuniNutMain.s:tuniNut_state2", states=(2,)),
        rule("counter1", "object_code/ages/interactions/tuniNutMain.s:tuniNut_state3@substate0,@substate1,@substate4", states=(3,), substates=(0, 1, 4)),
    ),
    ("item", 0x0b): (
        rule("subid", "object_code/ages/items/switchHook.s:@noCollisionWithTile; code/bank0.s:itemDelete"),
        rule("counter1 x_fixed y_fixed z_fixed visible",
             "object_code/ages/items/switchHook.s:itemCode0b,itemCode0bPost,@setPositionComponent", states=(1,)),
    ),
    ("item", 0x18): (
        rule("subid state visible", "object_code/ages/items/caneOfSomaria.s:itemCode18,@state0,@state1; code/updateItems.s:updateItems"),
        rule("x_fixed y_fixed z_fixed", "object_code/ages/items/caneOfSomaria.s:itemCode04@state1,itemCode18,@state0,@state3,@state4Substate1,@state2Substate2,@state2Substate3; code/bank0.s:objectApplySpeed"),
        rule("angle speed", "object_code/ages/items/caneOfSomaria.s:@state4Substate0,@state4Substate1; code/bank0.s:itemUpdateAngle,objectApplySpeed", states=(4,), substates=(1,)),
        rule("angle speed speed_z", "object_code/ages/items/caneOfSomaria.s:@state2Substate2,@state2Substate3; object_code/common/items/commonBombAndBraceletCode.s:bombUpdateThrowingLaterally; object_code/common/items/commonCode1.s:itemUpdateThrowingVerticallyAndCheckHazards", states=(2,), substates=(2,3)),
        rule("substate health collision_type collision_radius_x collision_radius_y anim_counter anim_parameter",
             "object_code/ages/items/caneOfSomaria.s:@state0,@state1,@state2,@state3,@state4; code/bank0.s:itemLoadAttributesAndGraphics,itemAnimate",
             initialized=True),
        rule("var32", "object_code/ages/items/caneOfSomaria.s:@state3,@createBlockIfNotOnHazard", states=(3,)),
        rule("counter1", "object_code/ages/items/caneOfSomaria.s:@state4Substate0,@state4Substate1", states=(4,), substates=(1,)),
    ),
    ("enemy", 0x73): (
        rule("subid state x_fixed y_fixed z_fixed", "object_code/ages/enemies/armosWarrior.s:armosWarrior_state_spawner,armosWarrior_parent; code/bank0.s:objectApplySpeed,objectUpdateSpeedZ_paramC", subids=(1,)),
        rule("speed", "object_code/ages/enemies/armosWarrior.s:armosWarrior_state_uninitialized,armosWarrior_parent_state8,armosWarrior_parent_stateC,armosWarrior_parent_stateF,armosWarrior_parent_state10", subids=(1,), states=tuple(range(8, 17))),
        rule("counter1", "object_code/ages/enemies/armosWarrior.s:armosWarrior_parent_state9@substate1,@substate2,@substate3,@substate4", subids=(1,), states=(9,), substates=(1, 2, 3, 4)),
        rule("counter1", "object_code/ages/enemies/armosWarrior.s:armosWarrior_parent_stateB,armosWarrior_parent_stateC,armosWarrior_parent_stateD,armosWarrior_parent_stateE", subids=(1,), states=(11, 12, 13, 14)),
        rule("angle", "object_code/ages/enemies/armosWarrior.s:armosWarrior_parent_state9@substate4", subids=(1,), states=(9,), substates=(4,)),
        rule("angle", "object_code/ages/enemies/armosWarrior.s:armosWarrior_parent_stateA,armosWarrior_parent_stateB,armosWarrior_parent_stateC,armosWarrior_parent_stateF,armosWarrior_parent_state10", subids=(1,), states=(10, 11, 12, 15, 16)),
        rule("substate", "object_code/ages/enemies/armosWarrior.s:armosWarrior_parent_state9", subids=(1,), states=(9,)),
        rule("var30", "object_code/ages/enemies/armosWarrior.s:armosWarrior_parent_stateA,armosWarrior_parent_stateB,armosWarrior_parent_stateC", subids=(1,), states=(10, 11, 12)),
        rule("speed_z", "object_code/ages/enemies/armosWarrior.s:armosWarrior_parent_state9@substate0,armosWarrior_parent_state10", subids=(1,), states=(9,), substates=(0,)),
        rule("speed_z", "object_code/ages/enemies/armosWarrior.s:armosWarrior_parent_state10", subids=(1,), states=(16,)),
    ),
    ("interaction", 0x94): (
        rule("subid state related_obj1", "object_code/ages/interactions/patch.s:patch_subid02@state1,patch_subid04,patch_subid05", subids=(4,5)),
        rule("subid state x_fixed y_fixed", "object_code/ages/interactions/patch.s:patch_subid02,@state0,@state1,@state2,@state3", subids=(2,)),
        rule("angle speed collision_radius_y collision_radius_x anim_counter anim_parameter visible visible_flags",
             "object_code/ages/interactions/patch.s:patch_subid02@state0,@gameStillGoing,@trackTable; code/bank0.s:objectApplySpeed,interactionAnimate,objectSetCollideRadius,drawAllSprites", subids=(2,), states=(1, 2, 3)),
    ),
    ("interaction", 0x34): (
        rule("subid state x_fixed y_fixed", "object_code/ages/interactions/triforceStone.s:interactionCode34,@checkPushedStoneLongEnough,@applySpeed,@setSolidTile", subids=(0,)),
        rule("substate visible visible_flags", "object_code/ages/interactions/triforceStone.s:@state0,@state1; code/bank0.s:drawAllSprites", subids=(0,), states=(1,)),
        rule("collision_radius_y collision_radius_x", "object_code/ages/interactions/triforceStone.s:@state0,@substate0,@substate1; code/bank0.s:objectMarkSolidPosition,objectPreventLinkFromPassing", subids=(0,), states=(1,), substates=(0, 1)),
        rule("counter1", "object_code/ages/interactions/triforceStone.s:@checkPushedStoneLongEnough,@substate1", subids=(0,), states=(1,), substates=(0, 1)),
        rule("angle speed", "object_code/ages/interactions/triforceStone.s:@substate0,@substate1,@applySpeed", subids=(0,), states=(1,), substates=(1,)),
    ),
    ("enemy", 0x75): (
        rule("subid state x_fixed y_fixed z_fixed", "object_code/common/enemies/vire.s:enemyCode75,vire_state_uninitialized,vire_mainForm_stateF; code/bank0.s:objectCopyPosition", subids=(0, 1)),
        rule("counter1 angle speed health visible anim_counter anim_parameter hit_pending invincibility_counter knockback_counter",
             "object_code/common/enemies/vire.s:enemyCode75,vire_mainForm,vire_batForm; code/bank0.s:enemyStandardUpdate,objectApplySpeed,enemyAnimate; code/collisionEffects.s:checkEnemyAndPartCollisions", subids=(0, 1), states=tuple(range(8, 16))),
        rule("substate direction var32", "object_code/common/enemies/vire.s:vire_mainForm", subids=(0,), states=tuple(range(8, 16))),
        rule("var33", "object_code/common/enemies/vire.s:enemyCode75,vire_mainForm_state8", subids=(0,), states=tuple(range(9, 16))),
        rule("var30", "object_code/common/enemies/vire.s:vire_mainForm_stateB,vire_mainForm_stateD,vire_mainForm_circleAroundScreen", subids=(0,), states=(11, 13), substates=(1,)),
        rule("counter2", "object_code/common/enemies/vire.s:vire_mainForm_stateF@substate2,vire_batForm_stateA,vire_batForm_gotoStateA", subids=(0,), states=(15,), substates=(2,)),
        rule("var34", "object_code/common/enemies/vire.s:vire_mainForm_stateF,@dead", subids=(0,), states=(15,), substates=(2,)),
        rule("var37", "object_code/common/enemies/vire.s:vire_mainForm_stateE", subids=(0,), states=(14,)),
        rule("var38", "object_code/common/enemies/vire.s:vire_mainForm_stateF", subids=(0,), states=(15,), substates=(5,)),
        rule("related_obj2", "object_code/common/enemies/vire.s:vire_mainForm_state8@substate1", subids=(0,), states=(8,), substates=(1,)),
        rule("var30 related_obj1", "object_code/common/enemies/vire.s:vire_mainForm_stateF@initBat,vire_batForm_state8,vire_batForm_stateA,@dead", subids=(1,)),
        rule("var35 var36", "object_code/common/enemies/vire.s:vire_batForm_stateB,vire_batForm_stateC", subids=(1,), states=(12,)),
    ),
    ("part", 0x41): (
        rule("subid state angle speed counter1 x_fixed y_fixed visible",
             "object_code/ages/parts/shadowHagShadow.s:partCode41,@state0,@state1,@state2; object_code/ages/enemies/shadowHag.s:@spawnShadows; code/bank0.s:objectApplySpeed"),
    ),
    ("part", 0x49): (
        rule("subid", "object_code/ages/parts/bigBangBombSpawner.s:func_7858,@state0"),
        rule("subid state", "object_code/ages/parts/bigBangBombSpawner.s:partCode49,@state0,@state5", subids=(0xff,)),
        rule("counter1 var30 var35", "object_code/ages/parts/bigBangBombSpawner.s:@state5,func_77f0,func_7805,func_7858", subids=(0xff,), states=(5,)),
    ),
    ("interaction", 0x40): (
        rule("subid state x_fixed y_fixed", "object_code/ages/interactions/soldier.s:soldierSubid0c,soldierInitGraphicsAndLoadScript; code/bank0.s:objectMarkSolidPosition", subids=(0x0c,)),
        rule("angle invincibility_counter anim_counter anim_parameter visible visible_flags collision_radius_y collision_radius_x", "object_code/ages/interactions/soldier.s:soldierSubid0c; scripts/ages/scripts.s:soldierSubid0cScript; code/bank0.s:npcFaceLinkAndAnimate,interactionAnimateAsNpc", subids=(0x0c,), states=(1,)),
    ),
    ("special", 0x08): (
        # The encounter and stone paths use actual source dispatcher and
        # countdown bytes, not the concurrent Impa interaction script's wait.
        rule("subid state", "object_code/ages/specialObjects/linkInCutscene.s:linkCutscene1,linkCutscene2", subids=(1, 2)),
        rule("substate", "object_code/ages/specialObjects/linkInCutscene.s:linkCutscene1@state1,linkCutscene2@state1", subids=(1, 2), states=(1,)),
        rule("counter1", "object_code/ages/specialObjects/linkInCutscene.s:linkCutscene1@substate0,@substate2,@substate3", subids=(1,), states=(1,), substates=(0, 2, 3)),
        rule("angle speed", "object_code/ages/specialObjects/linkInCutscene.s:linkCutscene1@substate1,@substate3; code/bank0.s:objectApplySpeed", subids=(1,), states=(1,), substates=(1, 3)),
        rule("counter1", "object_code/ages/specialObjects/linkInCutscene.s:linkCutscene2@substate2,@substate5,@substate7", subids=(2,), states=(1,), substates=(2, 5, 7)),
        rule("angle speed", "object_code/ages/specialObjects/linkInCutscene.s:linkCutscene2@substate1,@substate3,@substate4,@substate6; code/bank0.s:objectApplySpeed", subids=(2,), states=(1,), substates=(1, 3, 4, 6)),
        rule("visible_flags oam_flags oam_flags_backup", "object_code/ages/specialObjects/linkInCutscene.s:linkCutscene_initOam_setVisible_incState; object_code/common/specialObjects/commonCode.s:specialObjectSetOamVariables; code/specialObjects.s:updateSpecialObjects", subids=(1, 2, 3, 4, 5, 6, 7), states=(1,)),
        rule("subid state", "object_code/ages/specialObjects/linkInCutscene.s:linkCutscene7", subids=(7,)),
        rule("counter1", "object_code/ages/specialObjects/linkInCutscene.s:linkCutscene7@state1", subids=(7,), states=(1,)),
        rule("subid state", "object_code/ages/specialObjects/linkInCutscene.s:linkCutscene5", subids=(5,)),
        rule("var03 var3d direction angle speed", "object_code/ages/specialObjects/linkInCutscene.s:linkCutscene5@state1,linkCutscene_updateAngleOnPath; code/bank0.s:objectApplySpeed", subids=(5,), states=(1,)),
        rule("subid state", "object_code/ages/specialObjects/linkInCutscene.s:linkCutscene6", subids=(6,)),
        rule("substate", "object_code/ages/specialObjects/linkInCutscene.s:linkCutscene6@state1", subids=(6,), states=(1,)),
        rule("angle speed", "object_code/ages/specialObjects/linkInCutscene.s:linkCutscene6@substate0; code/bank0.s:objectApplySpeed", subids=(6,), states=(1,), substates=(0,)),
        rule("subid state", "object_code/ages/specialObjects/linkInCutscene.s:linkCutscene3,linkCutscene4", subids=(3, 4)),
        rule("substate", "object_code/ages/specialObjects/linkInCutscene.s:linkCutscene3@state1,linkCutscene4@state1", subids=(3, 4), states=(1,)),
        rule("counter1", "object_code/ages/specialObjects/linkInCutscene.s:linkCutscene3@substate2,@substate5,@substate6,@substate7", subids=(3,), states=(1,), substates=(2, 5, 6, 7)),
        rule("counter1", "object_code/ages/specialObjects/linkInCutscene.s:linkCutscene4@substate2,@substate3,@substate4,@substate5", subids=(4,), states=(1,), substates=(2, 3, 4, 5)),
        rule("angle speed", "object_code/ages/specialObjects/linkInCutscene.s:linkCutscene3@substate5,@substate7; code/bank0.s:objectApplySpeed", subids=(3,), states=(1,), substates=(5, 7)),
        rule("angle speed", "object_code/ages/specialObjects/linkInCutscene.s:linkCutscene4@substate3,@substate5; code/bank0.s:objectApplySpeed", subids=(4,), states=(1,), substates=(3, 5)),
    ),
    ("interaction", 0x30): (
        rule("subid state", "object_code/ages/interactions/shootingGallery.s:interactionCode30,shootingGalleryGame; scripts/ages/scriptHelper.s:shootingGallery_beginGame", subids=(3,)),
        rule("counter1", "object_code/ages/interactions/shootingGallery.s:shootingGalleryGame@state1,@state2,@state3,@state4,@state6", subids=(3,), states=(1, 2, 3, 4, 6)),
        rule("var3f", "object_code/ages/interactions/shootingGallery.s:shootingGalleryGame@state0,@state4,@state6", subids=(3,), states=(1, 2, 3, 4, 5, 6)),
    ),
    ("interaction", 0x23): (
        rule("subid state x_fixed y_fixed", "object_code/ages/interactions/extendableBridge.s:interactionCode23,@state0,@startLoadingBridgeData"),
        rule("substate var03 var30", "object_code/ages/interactions/extendableBridge.s:@state0,@checkSwitchStateChanged,@state1,@state2", states=(1, 2)),
        rule("counter1 var31", "object_code/ages/interactions/extendableBridge.s:@startLoadingBridgeData,@state1Substate1,@state2Substate1", states=(1, 2), substates=(1,)),
    ),
    ("part", 0x45): (
        rule("subid state x_fixed y_fixed", "object_code/ages/parts/fallingBoulderSpawner.s:partCode45,@state0,@state2"),
        rule("counter1", "object_code/ages/parts/fallingBoulderSpawner.s:@state0,@state1,@state2", states=(1,)),
        rule("speed var30 var31 z_fixed visible", "object_code/ages/parts/fallingBoulderSpawner.s:@state0,@state1,@state2; code/bank0.s:objectUpdateSpeedZ_paramC,objectApplySpeed,drawAllSprites", states=(1, 2)),
        rule("angle speed_z", "object_code/ages/parts/fallingBoulderSpawner.s:@bounceRandomlyDownwards,@state2", states=(2,)),
    ),
    ("interaction", 0x19): (
        rule("subid state x_fixed y_fixed", "object_code/ages/interactions/coloredCube.s:interactionCode19,@state0,@checkAnimParameter"),
        rule("direction counter1 counter2 anim_counter visible", "object_code/ages/interactions/coloredCube.s:@state0,@state1,@state2,@finishMovement; code/bank0.s:interactionAnimate,drawAllSprites", states=(1, 2)),
    ),
    ("interaction", 0x31): (
        rule("direction var37 var38 var39",
             "object_code/ages/interactions/impaInCutscene.s:impaSubid0@beginFollowingLink,@substate1,@substateD,@updateAnimationWhileFollowingLink,impaUpdateAnimationIfDirectionChanged; code/bank1.s:checkUpdateFollowingLinkObject",
             subids=(0,), states=(1,), substates=(1, 0x0d)),
    ),
    ("interaction", 0x6e): (
        rule("subid state", "object_code/ages/interactions/nayruSavedCutscene.s:interactionCode6e"),
        rule("counter1 counter2 angle speed", "object_code/ages/interactions/nayruSavedCutscene.s:interaction6e_subid00,interaction6e_subid01,interaction6e_subid03,interaction6e_subid04; scripts/ages/scripts.s:interaction6e_subid00Script,interaction6e_subid01Script_part1,interaction6e_subid03Script,interaction6e_guard0Script,interaction6e_guardCommon", subids=(0, 1, 3, 4), states=(1,)),
        rule("var03", "object_code/ages/interactions/nayruSavedCutscene.s:interaction6e_subid04", subids=(4,), states=(0, 1)),
    ),
    ("interaction", 0x21): (
        rule("subid state", "object_code/ages/interactions/dungeonEvents.s:interaction21_subid0a,interaction21_subid0c", subids=(0x0a,0x0c)),
        rule("subid state", "object_code/ages/interactions/dungeonEvents.s:interaction21_subid02,interaction21_subid04,interaction21_subid06,interaction21_subid07,interaction21_subid08; code/bank0.s:updateInteractions", subids=(2, 4, 6, 7, 8)),
        rule("x_fixed y_fixed", "object_code/ages/interactions/dungeonEvents.s:interaction21_subid04,interaction21_subid07", subids=(4, 7)),
        rule("x_fixed", "object_code/ages/interactions/dungeonEvents.s:interaction21_subid08,setSwitch,unsetSwitch", subids=(8,)),
        rule("var03", "object_code/ages/interactions/dungeonEvents.s:interaction21_subid04,@initialized", subids=(4,), states=(1,)),
        rule("subid state", "object_code/ages/interactions/dungeonEvents.s:interaction21_subid16,interaction21_subid16_state1", subids=(0x16,)),
        rule("subid state x_fixed y_fixed",
             "object_code/ages/interactions/dungeonEvents.s:interaction21_subid11,interaction21_subid12,interaction21_subid13,interaction21_subid14,interaction21_subid15,spawnChestAndDeleteSelf", subids=(0x11,0x12,0x13,0x14,0x15), states=(0,)),
        rule("subid state x_fixed y_fixed",
             "object_code/ages/interactions/dungeonEvents.s:interaction21_subid0e,spawnSmallKeyFromCeiling; code/bank0.s:objectCopyPosition,updateInteractions",
             subids=(0x0e,), states=(0,)),
        rule("subid state", "object_code/ages/interactions/dungeonEvents.s:interaction21_subid0d", subids=(0x0d,)),
        rule("counter2", "object_code/ages/interactions/dungeonEvents.s:interaction21_subid0d,@state0,@state1; scripts/ages/scriptHelper.s:moonlitGrotto_enableControlAfterBreakingCrystal", subids=(0x0d,), states=(1,)),
        rule("counter1", "object_code/ages/interactions/dungeonEvents.s:interaction21_subid0d,@state2; scripts/ages/dungeonScripts.s:moonlitGrottoScript_brokeCrystal,moonlitGrottoScript_brokeAllCrystals", subids=(0x0d,), states=(2,)),

        rule("subid state x_fixed y_fixed",
             "object_code/ages/interactions/dungeonEvents.s:interaction21_subid03,objectGetTileAtPosition",
             subids=(3,)),
        rule("var03", "object_code/ages/interactions/dungeonEvents.s:interaction21_subid03,@initialized,@lightCubeTorches",
             subids=(3,), states=(1,)),
        rule("substate counter1 counter2 direction angle speed speed_z anim_counter anim_parameter animation_pointer oam_flags oam_flags_backup oam_tile_base health hit_pending invincibility_counter knockback_angle knockback_counter stun_counter collision_type collision_mode collision_radius_y collision_radius_x damage related_obj1 related_obj2",
             "object_code/ages/interactions/dungeonEvents.s:interaction21_subid03 (invisible cube sensor only); code/bank0.s:updateInteraction",
             applicable=False, subids=(3,), states=(1,)),
    ),
    ("interaction", 0x90): (
        rule("subid state", "object_code/ages/interactions/miscPuzzles.s:miscPuzzles_subid00,miscPuzzles_subid08,miscPuzzles_subid09,miscPuzzles_subid11,miscPuzzles_subid12,miscPuzzles_subid13,miscPuzzles_setScriptAndIncState", subids=(0,8,9,0x11,0x12,0x13)),
        rule("counter2", "object_code/ages/interactions/miscPuzzles.s:miscPuzzles_subid00,@state1,@checkRng", subids=(0,), states=(1,2,3)),
        rule("subid state", "object_code/ages/interactions/miscPuzzles.s:miscPuzzles_subid04,@state0,@state1", subids=(4,)),
        rule("counter1 counter2", "object_code/ages/interactions/miscPuzzles.s:miscPuzzles_subid04,@state1,@state0", subids=(4,), states=(1,)),
        rule("subid state x_fixed y_fixed", "object_code/ages/interactions/miscPuzzles.s:miscPuzzles_subid01,miscPuzzles_subid03,miscPuzzles_subid1a; object_code/ages/interactions/dungeonEvents.s:spawnChestAndDeleteSelf", subids=(1,3,0x1a), states=(0,)),
    ),
    ("interaction", 0x1b): (
        rule("subid state x_fixed y_fixed", "object_code/ages/interactions/minecartGate.s:interactionCode1b,@state0,@setAnimationAndUpdateCollisions"),
        rule("var03 var30 anim_counter anim_parameter visible visible_flags", "object_code/ages/interactions/minecartGate.s:@state0,@setAnimationAndUpdateCollisions,@state1,@state2,@state3", subids=(0,2), states=(1,2,3)),
    ),
    ("interaction", 0xc8): (
        rule("subid state x_fixed y_fixed", "object_code/ages/interactions/tingle.s:interactionCodec8,@state0,@state1,@state2,@state3,@state4; object_code/ages/parts/tingleBalloon.s", subids=(0,)),
        rule("z_fixed visible visible_flags anim_counter anim_parameter", "object_code/ages/interactions/tingle.s:@state0,@state2,@state3,@state4; object_code/ages/parts/tingleBalloon.s", subids=(0,), states=(1,2,3,4)),
        rule("counter1 speed_z", "object_code/ages/interactions/tingle.s:@state2,@state3", subids=(0,), states=(3,)),
    ),
    ("part", 0x24): (
        rule("subid state x_fixed y_fixed", "object_code/ages/parts/grottoCrystal.s:partCode24,@normalStatus; code/bank0.s:objectMakeTileSolid,objectCreateInteraction", subids=(0x10,0x20,0x40,0x80)),
        rule("visible visible_flags collision_type collision_mode collision_radius_y collision_radius_x hit_pending", "object_code/ages/parts/grottoCrystal.s:partCode24,@normalStatus; object_code/common/parts/commonCode.s:partCommon_standardUpdate; data/ages/partData.s", subids=(0x10,0x20,0x40,0x80), states=(1,)),
    ),
    ("part", 0x33): (
        rule("subid state x_fixed y_fixed direction anim_parameter collision_radius_x collision_radius_y var31 visible visible_flags",
             "object_code/ages/parts/rotatableSeedThing.s:@subid0_state0,@subid2_state0,@func_6515,@func_657e,@func_6588",
             subids=(0x08, 0x88, 0x0a, 0x1a), states=(1,)),
        rule("counter1 var30", "object_code/ages/parts/rotatableSeedThing.s:@subid0_state0,@func_64f2",
             subids=(0x08, 0x88), states=(1,)),
        rule("var03 var32 related_obj2", "object_code/ages/parts/rotatableSeedThing.s:@func_6551,@subid2_state0,@subid2",
             subids=(0x0a, 0x1a), states=(1,)),
        rule("related_obj1", "object_code/ages/parts/rotatableSeedThing.s:@func_6515,@subid3,func_65d5", subids=(3,)),
        rule("subid state x_fixed y_fixed z_fixed anim_parameter collision_radius_x collision_radius_y",
             "object_code/ages/parts/rotatableSeedThing.s:@subid3,func_65d5; code/collisionEffects.s:collisionEffect2a",
             subids=(3,), states=(1,)),
    ),
    ("interaction", 0x6c): (
        rule("subid state", "object_code/ages/interactions/fairyHidingMinigame.s:interactionCode6c", subids=(0, 1, 2)),
        rule("x_fixed y_fixed", "object_code/ages/interactions/fairyHidingMinigame.s:fairyHidingMinigame_subid01; scripts/ages/scriptHelper.s:fairyHidingMinigame_subid02Script", subids=(1, 2)),
        rule("counter1", "scripts/ages/scriptHelper.s:fairyHidingMinigame_subid00Script", subids=(0,), states=(2,)),
        rule("counter1 var03 var38", "object_code/ages/interactions/fairyHidingMinigame.s:fairyHidingMinigame_subid01; scripts/ages/scriptHelper.s:fairyHidingMinigame_subid01Script", subids=(1,), initialized=True),
        rule("counter1", "scripts/ages/scriptHelper.s:fairyHidingMinigame_subid02Script", subids=(2,), states=(1,)),
    ),
    ("interaction", 0x49): (
        rule("subid state", "object_code/ages/interactions/forestFairy.s:forestFairy_subid05,forestFairy_subid08,forestFairy_subid0b,forestFairy_subid0c,forestFairy_subid0e", subids=tuple(range(5, 17))),
        rule("x_fixed y_fixed z_fixed visible visible_flags oam_flags anim_counter anim_parameter",
             "object_code/ages/interactions/forestFairy.s:forestFairy_initNpcFromData,forestFairy_subid0b,forestFairy_standardUpdate; code/bank0.s:objectMarkSolidPosition,objectPreventLinkFromPassing", subids=tuple(range(5, 17)), states=(1,)),
        rule("var32 var33", "object_code/ages/interactions/forestFairy.s:forestFairy_initNpcFromData; scripts/ages/scripts.s:forestFairyScript_genericNpc", subids=tuple(s for s in range(5, 17) if s != 11), states=(1,)),
        rule("subid var03 state", "object_code/ages/interactions/forestFairy.s:forestFairy_subid01", subids=(1,)),
        rule("x_fixed y_fixed z_fixed collision_radius_y collision_radius_x oam_flags visible visible_flags",
             "object_code/ages/interactions/forestFairy.s:forestFairy_subid01,forestFairy_initCollisionRadiusAndSetZAndIncState; code/bank0.s:preventObjectHFromPassingObjectD", subids=(1,), states=(1,)),
        rule("subid var03 state", "object_code/ages/interactions/forestFairy.s:forestFairy_subid00,forestFairy_subid03,forestFairy_subid04,forestFairy_loadMovementPreset", subids=(0, 3, 4)),
        rule("x_fixed y_fixed z_fixed angle direction speed counter1 counter2 var38 var39 var3a oam_flags visible visible_flags",
             "object_code/ages/interactions/forestFairy.s:forestFairy_initCollisionRadiusAndSetZAndIncState,forestFairy_loadMovementPreset,forestFairy_subid00State1,forestFairy_subid03State2,forestFairy_updateMovement", subids=(0, 3, 4), initialized=True),
    ),
    ("interaction", 0x71): (
        rule("subid state", "object_code/ages/interactions/companionScripts.s:companionScript_subid07", subids=(7,)),
        rule("subid state", "object_code/ages/interactions/companionScripts.s:companionScript_subid08,companionScript_subid09,companionScript_subid0a,companionScript_subid0b,companionScript_subid0c", subids=(8, 9, 10, 11, 12)),
        rule("counter1", "scripts/ages/scriptHelper.s:companionScript_subid09Script_body,companionScript_subid0aScript_body", subids=(9, 10), initialized=True),
        rule("var39", "object_code/ages/interactions/companionScripts.s:companionScript_subid0a,companionScript_subid0a_state2", subids=(10,), initialized=True),
        rule("visible visible_flags", "object_code/ages/interactions/companionScripts.s:companionScript_subid0a_state2,companionScript_subid0a_state3", subids=(10,), states=(3,)),
        rule("x_fixed y_fixed oam_flags", "object_code/ages/interactions/companionScripts.s:companionScript_subid0a_state2; code/bank0.s:objectTakePositionWithOffset", subids=(10,), states=(3,), visible=True),
        rule("subid state", "object_code/ages/interactions/companionScripts.s:companionScript_subid03", subids=(3,)),
        rule("subid state x_fixed y_fixed",
             "object_code/ages/interactions/companionScripts.s:companionScript_subid01,companionScript_subid02,companionScript_subid04,companionScript_subid05,companionScript_cpXToCompanion,companionScript_cpYToCompanion",
             subids=(1, 2, 4, 5), states=(0, 1)),
        rule("var30", "object_code/ages/interactions/companionScripts.s:companionScript_genericState0,companionScript_companionBarrierText",
             subids=(1, 2, 4, 5), states=(1,)),
        # This source only checks death, mount, completion, coordinate
        # and species text selector; it never initializes an NPC or sprite.
        rule("anim_counter animation_pointer anim_parameter oam_flags oam_flags_backup oam_tile_base health hit_pending invincibility_counter knockback_angle knockback_counter stun_counter collision_type collision_mode collision_radius_y collision_radius_x damage related_obj1 related_obj2 speed_z",
             "object_code/ages/interactions/companionScripts.s:companionScript_genericState0,companionScript_restrictHigherX,companionScript_restrictLowerX,companionScript_restrictHigherY,companionScript_restrictLowerY; code/bank0.s:updateInteraction",
             applicable=False, subids=(1, 2, 4, 5), states=(1,)),
    ),
    ("part", 0x3F): (
        rule("subid state related_obj1", "object_code/ages/enemies/kingMoblin.s:kingMoblin_stateB; object_code/ages/parts/kingMoblinBomb.s:partCode3f"),
        rule("x_fixed y_fixed z_fixed visible visible_flags anim_counter anim_parameter animation_pointer",
             "object_code/ages/parts/kingMoblinBomb.s:kingMoblinBomb_state0,common_kingMoblinBomb_state1,kingMoblinBomb_state5",
             states=(1, 2, 3, 4, 5)),
        rule("counter1 counter2 var31", "object_code/ages/parts/kingMoblinBomb.s:kingMoblinBomb_state0,common_kingMoblinBomb_state1",
             states=(1, 2, 3, 4)),
        rule("angle speed speed_z", "object_code/ages/parts/kingMoblinBomb.s:kingMoblinBomb_state3; code/bank0.s:objectApplySpeed,objectUpdateSpeedZAndBounce",
             states=(3,)),
        rule("var30 damage", "object_code/ages/parts/kingMoblinBomb.s:kingMoblinBomb_state5,kingMoblinBomb_checkCollisionWithLink", states=(5,)),
    ),
    ("part", 0x47): (
        rule("subid state related_obj1", "object_code/ages/enemies/kingMoblinMinionMain.s:kingMoblinMinion_state3; object_code/ages/parts/bomb.s:partCode47"),
        rule("x_fixed y_fixed z_fixed visible visible_flags anim_counter anim_parameter animation_pointer",
             "object_code/ages/parts/bomb.s:@state0,@state1,@state2,@state3", states=(1, 2, 3)),
        rule("speed_z", "object_code/ages/parts/bomb.s:@state0,@state2", states=(1, 2)),
        rule("angle speed", "object_code/ages/parts/bomb.s:@state2", states=(2,)),
        rule("collision_radius_x collision_radius_y collision_type collision_mode damage",
             "object_code/ages/parts/bomb.s:@state3; data/ages/partData.s:$47; code/collisionEffects.s:checkEnemyAndPartCollisions",
             states=(3,)),
    ),
    ("enemy", 0x1C): (
        rule("subid state", "object_code/ages/enemies/ironMask.s:enemyCode1c,@normalStatus,ironMask_state_uninitialized"),
        rule("substate", "object_code/ages/enemies/ironMask.s:ironMask_state_switchHook", states=(3,)),
        rule("counter1 collision_mode z_fixed visible visible_flags anim_counter anim_parameter animation_pointer",
             "object_code/ages/enemies/ironMask.s:ironMask_state_switchHook,ironMask_subid00,ironMask_subid01,ironMask_updateCollisionsFromLinkRelativeAngle",
             states=(3, 8, 9, 10)),
        rule("angle speed", "object_code/ages/enemies/ironMask.s:ironMask_state_uninitialized,ironMask_subid00,ironMask_subid01,ironMask_chooseRandomAngleAndCounter1", states=(8, 9)),
        rule("direction", "object_code/ages/enemies/ironMask.s:ironMask_chooseRandomAngleAndCounter1", subids=(0,), states=(8, 9)),
    ),
    ("enemy", 0x39): (
        rule("subid state", "object_code/common/enemies/fireKeese.s:enemyCode39,fireKeese_state_uninitialized", subids=(0,)),
        rule("angle speed z_fixed visible visible_flags anim_counter anim_parameter animation_pointer var33 var35 damage",
             "object_code/common/enemies/fireKeese.s:enemyCode39,fireKeese_state_uninitialized,fireKeese_subid0_stateB,fireKeese_subid0_stateC,fireKeese_subid0_stateD",
             subids=(0,), states=range(8, 14)),
        rule("oam_flags_backup", "object_code/common/enemies/fireKeese.s:enemyCode39,fireKeese_stateA; code/bank0.s:updateEnemies", subids=(0,), states=range(8, 14)),
        rule("counter1", "object_code/common/enemies/fireKeese.s:fireKeese_stateA,fireKeese_subid0_stateB,fireKeese_subid0_stateC", subids=(0,), states=(10, 11, 12)),
        rule("var31 var32", "object_code/common/enemies/fireKeese.s:fireKeese_state9,fireKeese_addCandidateTorch", subids=(0,), states=(9,)),
        # The nearest distance is consumed in the single dispatch searching
        # the room; each later search starts with $ff again.
        rule("var30", "object_code/common/enemies/fireKeese.s:fireKeese_state8,fireKeese_addCandidateTorch", applicable=False, subids=(0,), states=range(8, 14)),
    ),
    ("enemy", 0x61): (
        rule("oam_flags_backup collision_type collision_mode anim_counter anim_parameter",
             "object_code/ages/enemies/veranPossessionBoss.s:veranPossessionBoss_state_uninitialized,veranPossessionBoss_nayruAmbi_stateE,veranPossessionBoss_humanForm_state8; code/bank0.s:updateEnemies", subids=(0, 1, 2), states=(3, *range(8, 21))),
        rule("var33 var34", "object_code/ages/enemies/veranPossessionBoss.s:veranPossessionBoss_nayruAmbi_state8,veranPossessionBoss_nayruAmbi_state9,veranPossessionBoss_nayruAmbi_stateB", subids=(0, 1), states=range(9, 21)),
        rule("var33 related_obj1", "object_code/ages/enemies/veranPossessionBoss.s:veranPossessionBoss_nayruAmbi_stateE,veranPossessionBoss_humanForm_returnToHost", subids=(2,)),
        rule("var31 var32", "object_code/ages/enemies/veranPossessionBoss.s:veranPossessionBoss_nayruAmbi_stateA", subids=(0, 1), states=(10,)),
        rule("var31 var32", "object_code/ages/enemies/veranPossessionBoss.s:veranPossessionBoss_humanForm_stateD", subids=(2,), states=(13,)),
    ),
    ("enemy", 0x7F): (
        rule("subid state", "object_code/ages/enemies/kingMoblin.s:enemyCode7f,kingMoblin_state_uninitialized"),
        rule("x_fixed y_fixed z_fixed visible visible_flags anim_counter anim_parameter animation_pointer",
             "object_code/ages/enemies/kingMoblin.s:kingMoblin_state_uninitialized,kingMoblin_animate,kingMoblin_state10,kingMoblin_state11,kingMoblin_state12,kingMoblin_state13; code/bank0.s:enemySetAnimation,enemyAnimate,objectApplySpeed,objectUpdateSpeedZAndBounce",
             states=range(8, 0x16)),
        rule("health invincibility_counter var2a collision_type",
             "object_code/ages/enemies/kingMoblin.s:enemyCode7f,@dead,@normalStatus; data/ages/enemyData.s:$7f; code/collisionEffects.s:checkEnemyAndPartCollisions",
             states=range(8, 0x16)),
        rule("var30 var31", "object_code/ages/enemies/kingMoblin.s:kingMoblin_state_uninitialized,@spawnMinion,kingMoblin_stateA",
             states=(8, 9, 0x0a)),
        rule("counter1", "object_code/ages/enemies/kingMoblin.s:kingMoblin_state8,kingMoblin_state9,kingMoblin_state13,kingMoblin_state14",
             states=(9, 0x14)),
        rule("counter2", "object_code/ages/enemies/kingMoblin.s:kingMoblin_stateA,kingMoblin_stateB,kingMoblin_stateC,kingMoblin_stateD,kingMoblin_stateE,kingMoblin_state15",
             states=(0x0b, 0x0c, 0x0d, 0x0e, 0x15)),
        rule("speed angle", "object_code/ages/enemies/kingMoblin.s:enemyCode7f,kingMoblin_state_uninitialized,kingMoblin_state10,kingMoblin_state11,kingMoblin_state12,kingMoblin_state13",
             states=(0x10, 0x11, 0x12, 0x13)),
        rule("speed_z", "object_code/ages/enemies/kingMoblin.s:kingMoblin_state12,kingMoblin_state13", states=(0x13,)),
        rule("var32", "object_code/ages/enemies/kingMoblin.s:kingMoblin_stateF,kingMoblin_state11", states=(0x11,)),
        rule("var33", "object_code/ages/enemies/kingMoblinMinionMain.s:kingMoblinMinion_stateA@delete; object_code/ages/enemies/kingMoblin.s:kingMoblin_state14", states=(0x14,)),
        rule("related_obj2", "object_code/ages/enemies/kingMoblin.s:kingMoblin_stateB,kingMoblin_stateC,kingMoblin_stateD,kingMoblin_stateF,kingMoblin_state11,kingMoblin_checkMoveToCentre",
             states=(0x0c, 0x0d, 0x0f, 0x11)),
    ),
    ("enemy", 0x56): (
        rule("subid state related_obj1", "object_code/ages/enemies/kingMoblin.s:@spawnMinion; object_code/ages/enemies/kingMoblinMinionMain.s:enemyCode56_body,kingMoblinMinion_stateA"),
        rule("x_fixed y_fixed z_fixed anim_counter anim_parameter animation_pointer visible visible_flags",
             "object_code/ages/enemies/kingMoblinMinionMain.s:kingMoblinMinion_state0,kingMoblinMinion_state2,kingMoblinMinion_state3,kingMoblinMinion_state4,kingMoblinMinion_state5,kingMoblinMinion_state6,kingMoblinMinion_state7,kingMoblinMinion_state8,kingMoblinMinion_state9,kingMoblinMinion_stateA",
             states=(1, 2, 3, 4, 5, 6, 7, 8, 9, 10)),
        rule("counter1", "object_code/ages/enemies/kingMoblinMinionMain.s:kingMoblinMinion_state0,kingMoblinMinion_state4,kingMoblinMinion_state6,kingMoblinMinion_state8,kingMoblinMinion_stateA", states=(1, 2, 3, 4, 6, 8, 10)),
        rule("counter2", "object_code/ages/enemies/kingMoblinMinionMain.s:kingMoblinMinion_state2,kingMoblinMinion_state3,kingMoblinMinion_state9,kingMoblinMinion_stateA", states=(3, 10)),
        rule("direction", "object_code/ages/enemies/kingMoblinMinionMain.s:kingMoblinMinion_state0,kingMoblinMinion_state2", states=(1, 2, 3, 4, 5, 6)),
        rule("speed_z", "object_code/ages/enemies/kingMoblinMinionMain.s:kingMoblinMinion_state4,kingMoblinMinion_state5,kingMoblinMinion_state8,kingMoblinMinion_state9", states=(5, 9)),
        rule("related_obj2", "object_code/ages/enemies/kingMoblinMinionMain.s:kingMoblinMinion_state3,kingMoblinMinion_state5,kingMoblinMinion_state7", states=(4, 5, 7)),
        rule("angle speed", "object_code/ages/enemies/kingMoblinMinionMain.s:kingMoblinMinion_state0,kingMoblinMinion_stateA; code/bank0.s:objectApplySpeed", states=(10,)),
        rule("oam_flags sprite_tile_offset", "object_code/ages/enemies/kingMoblinMinionMain.s:kingMoblinMinion_state0; code/loadGraphics.s:enemyLoadGraphicsAndProperties,updateTileIndexBaseForAllObjects; code/bank0.s:enemyAnimate",
             states=range(1, 11)),
        rule("oam_tile_base", "data/ages/enemyData.s:$56; code/loadGraphics.s:updateTileIndexBaseForAllObjects (relocatable residency, not a second rendering selection)", applicable=False, states=range(1, 11)),
        # The $56 source record has collision admission disabled, and these
        # actors only interact with their parent and their own spawned bomb.
        # The generic RNG draw still affects the original global stream, but
        # the source handler never reads its saved random byte.
        rule("collision_radius_x collision_radius_y collision_mode damage var3e var3d",
             "data/ages/enemyData.s:$56; code/loadGraphics.s:enemyLoadGraphicsAndProperties; code/collisionEffects.s:checkEnemyAndPartCollisions; code/bank0.s:enemyStandardUpdate@uninitialized; object_code/ages/enemies/kingMoblinMinionMain.s:enemyCode56_body",
             applicable=False, states=range(1, 11)),
    ),
    ("interaction", 0x3B): (
        rule("related_obj2", "object_code/ages/interactions/femaleVillager.s:@initSubid01,@initSubid03,@initSubid05,@initSubid06,@initSubid07,@initSubid08,@state1; code/bank0.s:interactionSetScript,interactionRunScript",
             subids=(1, 2, 3, 4, 5, 6, 7, 8), states=(1,)),
    ),
    ("interaction", 0x4E): (
        rule("related_obj2", "object_code/ages/interactions/subrosian.s:subrosian_subid00,subrosian_subid02; code/bank0.s:interactionSetScript,interactionRunScript",
             subids=(0, 2), states=(1,)),
    ),
    ("interaction", 0x58): (
        rule("subid state", "object_code/ages/interactions/hardhatWorker.s:@subid02,@loadScriptAndInitGraphics", subids=(2,)),
        rule("subid var03 state x_fixed y_fixed", "object_code/ages/interactions/hardhatWorker.s:@subid03,@loadScriptAndInitGraphics; scripts/ages/scriptHelper.s:hardhatWorkerSubid03Script", subids=(3,)),
        rule("counter1 var3f var3e var31 angle var32 var33 anim_counter anim_parameter visible visible_flags",
             "object_code/ages/interactions/hardhatWorker.s:@subid03; scripts/ages/scripts.s:hardhatWorkerFunc_patrol; scripts/ages/scriptHelper.s:hardhatWorkerSubid03Script,hardhatWorker_chooseTextForPatroller,hardhatWorker_setPatrolDirection; code/bank0.s:interactionRunScript", subids=(3,), states=(1,)),
        rule("related_obj2", "object_code/ages/interactions/hardhatWorker.s:@subid01,@loadScriptAndInitGraphics; code/bank0.s:interactionSetScript,interactionRunScript",
             subids=(1,), states=(1,)),
    ),
    ("interaction", 0x68): (
        rule("related_obj2", "object_code/ages/interactions/rosa.s:@subid01,@loadScriptFromTableAndIncState; code/bank0.s:interactionSetScript,interactionRunScript",
             subids=(1,), states=(1,)),
    ),
    ("interaction", 0xd8): (
        rule("subid state", "object_code/ages/interactions/leverLavaFiller.s:interactionCoded8,@state0,@loadScriptForSubid"),
        rule("counter2", "object_code/ages/interactions/leverLavaFiller.s:@state0,@state2,@state4", states=(1, 2, 3, 4)),
        rule("counter1", "object_code/ages/interactions/leverLavaFiller.s:@state1,@state2,@state3,@state4", states=(2, 3, 4)),
    ),
    ("interaction", 0x61): (
        rule("subid state", "object_code/ages/interactions/lever.s:interactionCode61"),
        rule("x_fixed y_fixed var30 var31 var32 var33 var34 collision_radius_x collision_radius_y visible visible_flags anim_counter anim_parameter related_obj1",
             "object_code/ages/interactions/lever.s:@state0,@state1,@state2,@state3",
             subids=(0, 1), states=(1, 2, 3)),
        rule("related_obj1", "object_code/ages/interactions/lever.s:@state0,@updateLeverConnectionObject",
             subids=(0x80,)),
        rule("x_fixed y_fixed visible visible_flags anim_counter anim_parameter",
             "object_code/ages/interactions/lever.s:@updateLeverConnectionObject",
             subids=(0x80,), states=(1,)),
        rule("angle speed var35 substate",
             "object_code/ages/interactions/lever.s:@state2,@setSpeedAndAngle",
             subids=(0, 1), states=(2,)),
        rule("angle speed", "object_code/ages/interactions/lever.s:@state3",
             subids=(0, 1), states=(3,)),
    ),
    ("interaction", 0x38): (
        rule("subid state", "object_code/ages/interactions/pastGirl.s:@state0,@subid0Init,@state1", subids=(0,)),
    ),
    ("interaction", 0x3a): (
        rule("subid state", "object_code/ages/interactions/villager.s:@state0,@initSubid0c,@state1", subids=(0x0c,)),
    ),
    ("interaction", 0x3c): (
        rule("subid state", "object_code/ages/interactions/boy.s:@state0,@initSubid0e,@state1", subids=(0x0e,)),
        rule("subid state", "object_code/ages/interactions/boy.s:@state0,@initSubid02,boyRunSubid02; code/bank0.s:updateInteractions", subids=(2,)),
        rule("related_obj2", "object_code/ages/interactions/boy.s:@initSubid02,boyRunSubid02,boySubid02ScriptTable; code/bank0.s:interactionRunScript", subids=(2,), states=(1,)),
    ),
    ("interaction", 0x43): (
        rule("subid state", "object_code/ages/interactions/pastGuy.s:@subid6,@initialized", subids=(6,)),
    ),
    ("interaction", 0x4b): (
        rule("subid state x_fixed y_fixed", "object_code/ages/interactions/rabbitMain.s:@state0,@initSubid7,rabbitSubid7; code/bank0.s:objectMarkSolidPosition", subids=(7,)),
    ),
    ("interaction", 0x5d): (
        rule("subid state var03 x_fixed y_fixed", "object_code/ages/interactions/bear.s:bear_state0,@initSubid02,bear_state1; code/bank0.s:objectMarkSolidPosition", subids=(2,)),
    ),
    ("interaction", 0x39): (
        rule("subid state var03 x_fixed y_fixed", "object_code/ages/interactions/monkeyMain.s:@state0,@subid7Init,monkeyAnimateAndRunScript; code/bank0.s:objectMarkSolidPosition", subids=(7,)),
        rule("subid var03 state substate",
             "object_code/ages/interactions/monkeyMain.s:interactionCode39_body,@subid4Init,monkeySubid4State1",
             subids=(4,)),
        rule("x_fixed y_fixed z_fixed visible visible_flags oam_flags anim_counter anim_parameter",
             "object_code/ages/interactions/monkeyMain.s:@subid1Init,@subid4Init,monkeySubid4State1",
             subids=(4,), states=(1,)),
        rule("counter2", "object_code/ages/interactions/monkeyMain.s:monkeySubid4State1@substate0",
             subids=(4,), states=(1,), substates=(0,)),
        rule("counter1", "object_code/ages/interactions/monkeyMain.s:monkeySubid4State1@substate1,@substate2,@substate3",
             subids=(4,), states=(1,), substates=(1, 2, 3)),
    ),
    ("interaction", 0xDC): (
        rule("subid state x_fixed y_fixed", "object_code/ages/interactions/miscellaneous2.s:interactiondc_subid03,interactiondc_subid04,interactiondc_subid3And4_state1", subids=(3,4)),
        rule("var03", "object_code/ages/interactions/miscellaneous2.s:interactiondc_subid03,interactiondc_subid04,interactiondc_subid3And4_state1", subids=(3,4), states=(1,)),
        rule("subid state", "object_code/ages/interactions/miscellaneous2.s:interactiondc_subid01", subids=(1,)),
        rule("subid state", "object_code/ages/interactions/miscellaneous2.s:interactionCodedc,interactiondc_subid11", subids=(0x11,)),
        rule("subid state x_fixed y_fixed",
             "object_code/ages/interactions/miscellaneous2.s:interactiondc_subid08@state0,@state1 (packed position/flag aliases)",
             subids=(8,)),
        rule("var03", "object_code/ages/interactions/miscellaneous2.s:interactiondc_subid08@state0,@state1",
             subids=(8,), states=(1,)),
        rule("var03", "object_code/ages/interactions/miscellaneous2.s:interactiondc_subid08@state0 (captures tile before read)",
             applicable=False, subids=(8,), states=(0,)),
    ),
    ("interaction", 0x62): (
        rule("var37 counter1", "object_code/ages/interactions/makuConfetti.s:makuConfetti_subid0@state1,makuConfetti_subid1@state1", states=(1,)),
        rule("speed speed_tmp var12 var13 x_fixed y_fixed", "object_code/ages/interactions/makuConfetti.s:makuConfetti_subid0@state2,makuConfetti_subid1@state2; code/bank0.s:objectApplyComponentSpeed", states=(2,)),
        rule("var3d var3e", "object_code/ages/interactions/makuConfetti.s:makuConfetti_updateSpeedY,makuConfetti_updateSpeedX", subids=(0,), states=(2,)),
        rule("speed_z", "object_code/ages/interactions/makuConfetti.s:makuConfetti_updateSpeedXUsingSpeedZ", subids=(1,), states=(2,)),
    ),
    ("interaction", 0x8A): (
        rule("var3f", "object_code/ages/interactions/remoteMakuCutscene.s:@setTextForScript; scripts/ages/scriptHelper.s:makuTree_func_70a2", states=(1,)),
        rule("var3d", "object_code/ages/interactions/remoteMakuCutscene.s:interactionCode8a@state0; scripts/ages/scriptHelper.s:makuTree_checkLinkedAndUpdateMapText", states=(1,)),
        rule("related_obj2", "object_code/ages/interactions/remoteMakuCutscene.s:@loadScript,@state1; code/bank0.s:interactionRunScript", states=(1,)),
        rule("var3e", "object_code/ages/interactions/remoteMakuCutscene.s:interactionCode8a (explicitly unused); scripts/ages/scripts.s:remoteMakuCutsceneScript; scripts/ages/scriptHelper.s:makuTree_func_70a2", applicable=False, states=(1,)),
    ),
    ("interaction", 0x48): (
        rule("var3e", "object_code/ages/interactions/tokay.s:tokayRunStinkBagCutscene; scripts/ages/scriptHelper.s:tokayCookScript", subids=(5,), states=(1,)),
    ),
    ("interaction", 0x66): (
        rule("var3e", "object_code/ages/interactions/goron.s:goronSubid0b@state1; scripts/ages/scriptHelper.s:goron_bigBang_hideSelf,goron_bigBang_unhideSelf", subids=(0x0B,), states=(1,)),
        rule("subid state", "object_code/ages/interactions/goron.s:interactionCode66,goronSubid00,goronSubid01",
             subids=(0, 1)),
        rule("x_fixed y_fixed collision_radius_y collision_radius_x anim_counter anim_parameter animation_pointer visible visible_flags oam_flags oam_flags_backup",
             "object_code/ages/interactions/goron.s:goronSubid00@state1,goronSubid01@state1,@updateAnimation; code/bank0.s:npcFaceLinkAndAnimate",
             subids=(0, 1), states=(1, 2, 3, 4)),
        rule("angle invincibility_counter",
             "object_code/ages/interactions/goron.s:goronSubid00@state1,goronSubid01@state1; code/bank0.s:npcFaceLinkAndAnimate",
             subids=(0, 1), states=(1,)),
        rule("var31", "scripts/ages/scripts.s:goron_subid00Script,goron_subid01Script; code/scripting.s:scriptCmd_checkAButton",
             subids=(0, 1), states=(1, 2, 3, 4)),
        rule("var03", "scripts/ages/scripts.s:goron_subid01Script@showText",
             subids=(1,), states=(1, 2)),
        rule("var37", "code/bank0.s:npcFaceLinkAndAnimate (animation offset)", subids=(1,), states=(1,)),
        # The supporting dancer's only script is the A-button text loop;
        # movement is a copied Link height/animation, not ENEMY combat. It
        # uses physical contact radii and the repurposed facing cooldown.
        # Leave source-written scratch (including knockbackAngle) unknown
        # rather than treating it as an actual damage or recoil register.
        rule("related_obj2", "object_code/ages/interactions/goron.s:goronSubid01; code/bank0.s:interactionSetScript,interactionRunScript", subids=(1,), states=(1, 2)),
        rule("health hit_pending knockback_counter stun_counter collision_type collision_mode damage related_obj1 speed_z",
             "object_code/ages/interactions/goron.s:goronSubid01; scripts/ages/scripts.s:goron_subid01Script; scripts/ages/scriptHelper.s:goron_decideTextToShow_differentForLinkedInPast; code/bank0.s:npcFaceLinkAndAnimate,interactionPushLinkAwayAndUpdateDrawPriority,objectPreventLinkFromPassing",
             applicable=False, subids=(1,), states=(1, 2)),
        rule("z_fixed", "object_code/ages/interactions/goron.s:goronSubid01@updateAnimation",
             subids=(1,), states=(2,)),
        rule("substate counter1 z_fixed speed_z",
             "object_code/ages/interactions/goron.s:goronSubid00@state2,@state3,@state4",
             subids=(0,), states=(2, 3, 4)),
    ),
    ("enemy", 0x7d): (
        rule("var33 var34", "object_code/ages/enemies/octogon.s:enemyCode7d@normalStatus,octogon_subid1", initialized=True),
        rule("var35 var36 var37", "object_code/ages/enemies/octogon.s:octogon_state_uninitialized,enemyCode7d@justHit,octogon_subid0,octogon_subid1", subids=(0, 1), initialized=True),
    ),
    ("interaction", 0xE1): (
        rule("subid state x_fixed y_fixed",
             "object_code/ages/interactions/timeportalSpawner.s:interactionCodee1,@commonInit,@state3"),
        rule("collision_radius_y collision_radius_x",
             "object_code/ages/interactions/timeportalSpawner.s:@commonInit,@state3", states=(1, 2, 3)),
        rule("collision_radius_y collision_radius_x",
             "object_code/ages/interactions/timeportalSpawner.s:@commonInit (tile gate precedes objectSetCollideRadius)",
             applicable=False, states=(0,)),
        rule("visible visible_flags anim_counter anim_parameter animation_pointer oam_flags sprite_tile_offset z_fixed",
             "object_code/ages/interactions/timeportalSpawner.s:@state3; object_code/ages/interactions/timeportal.s:interactionBeginTimewarp; code/bank0.s:objectCheckCollidedWithLink,objectCopyPosition,drawAllSprites; code/loadGraphics.s:updateTileIndexBaseForAllObjects", states=(3,)),
        rule("oam_tile_base", "data/ages/interactionData.s:$e1; code/loadGraphics.s:updateTileIndexBaseForAllObjects (relocatable residency, not a second rendering selection)", applicable=False, states=(3,)),
        # A placed portal waits on song/room globals, not a local timer,
        # and its only collision is the explicit Link-overlap helper. It
        # never enters the enemy combat or scripted-motion dispatch.
        rule("var03 substate counter1 counter2 direction angle speed speed_z var12 var13 speed_tmp health hit_pending invincibility_counter knockback_angle knockback_counter stun_counter collision_type collision_mode damage related_obj1 related_obj2 var30 var31 var32 var33 var34 var35 var36 var37 var38 var3a var3d var3e var3f var2a",
             "object_code/ages/interactions/timeportalSpawner.s:interactionCodee1,@commonInit,@state1,@state2,@state3; object_code/ages/interactions/timeportal.s:interactionBeginTimewarp; code/bank0.s:updateInteraction,objectCheckCollidedWithLink,objectCopyPosition,interactionAnimate; code/loadGraphics.s:interactionLoadGraphics",
             applicable=False, states=(1, 2, 3)),
    ),
    ("interaction", 0xDE): (
        rule("state x_fixed y_fixed",
             "object_code/ages/interactions/timeportal.s:interactionCodede,@state0,@state2"),
        rule("var03 collision_radius_y collision_radius_x",
             "object_code/ages/interactions/timeportal.s:@state0,@state1,@state2", states=(1, 2)),
        rule("var03 collision_radius_y collision_radius_x",
             "object_code/ages/interactions/timeportal.s:@state0 (initializes position and radius before collision read)",
             applicable=False, states=(0,)),
        rule("visible visible_flags oam_flags oam_tile_base z_fixed anim_counter anim_parameter animation_pointer",
             "object_code/ages/interactions/timeportal.s:timeportal_updatePalette,@state1,@state2,interactionBeginTimewarp; code/bank0.s:objectCheckCollidedWithLink,objectCopyPosition,drawAllSprites", states=(1, 2)),
        # The temporary portal uses its packed position (var03), unlike
        # the placed actor. Both use native collision geometry, not the
        # generic combat or movement payload.
        rule("substate counter1 counter2 direction angle speed speed_z var12 var13 speed_tmp health hit_pending invincibility_counter knockback_angle knockback_counter stun_counter collision_type collision_mode damage related_obj1 related_obj2 var30 var31 var32 var33 var34 var35 var36 var37 var38 var3a var3d var3e var3f var2a",
             "object_code/ages/interactions/timeportal.s:interactionCodede,@state0,@state1,@state2,interactionBeginTimewarp,timeportal_updatePalette; code/bank0.s:updateInteraction,objectCheckCollidedWithLink,objectCopyPosition,interactionAnimate; code/loadGraphics.s:interactionLoadGraphics",
             applicable=False, states=(1, 2)),
    ),
    ("interaction", 0x84): (
        rule("subid state", "object_code/ages/interactions/sparkle.s:interactionCode84"),
        rule("var03 x_fixed y_fixed z_fixed visible visible_flags anim_counter anim_parameter oam_flags sprite_tile_offset",
             "object_code/ages/interactions/sparkle.s:@initSubid00,@runSubid00; code/loadGraphics.s:updateTileIndexBaseForAllObjects", subids=(0,), states=(1,)),
        rule("oam_tile_base", "data/ages/interactionData.s:interaction84SubidData; code/loadGraphics.s:updateTileIndexBaseForAllObjects (relocatable residency, not a second rendering selection)", applicable=False, subids=(0,), states=(1,)),
        rule("visible", "object_code/ages/interactions/sparkle.s:@initSubid07,@runSubid07,@animateAndFlicker", subids=(7,), states=(1,)),
        rule("x_fixed y_fixed speed speed_tmp var12 var13 anim_counter anim_parameter animation_pointer visible visible_flags",
             "object_code/ages/interactions/sparkle.s:@runSubid02,@runSubid03,@runSubid0b; code/bank0.s:objectApplyComponentSpeed",
             subids=(2, 3), states=(1,)),
        rule("z_fixed oam_flags sprite_tile_offset", "object_code/ages/interactions/sparkle.s:@state1; code/bank0.s:interactionAnimate,drawAllSprites@drawObject,_getObjectPositionOnScreen; code/loadGraphics.s:updateTileIndexBaseForAllObjects", subids=(1, 2, 3), states=(1,)),
        rule("oam_tile_base", "data/ages/interactionData.s:interaction84SubidData; code/loadGraphics.s:updateTileIndexBaseForAllObjects (relocatable residency, not a second rendering selection)", applicable=False, subids=(1, 2, 3), states=(1,)),
        # The terminal animations retire on animParameter $ff. These
        # variants do not execute the countdown, scalar movement, parent
        # tracking or collision paths of the other sparkle subtypes.
        rule("substate counter1 counter2 direction angle speed_z health hit_pending invincibility_counter knockback_angle knockback_counter stun_counter collision_type collision_mode collision_radius_y collision_radius_x damage related_obj1 related_obj2",
             "object_code/ages/interactions/sparkle.s:@runSubid01,@runSubid02,@runSubid03; code/bank0.s:objectApplyComponentSpeed,interactionAnimate,updateInteraction", applicable=False, subids=(1, 2, 3), states=(1,)),
        rule("speed speed_tmp var12 var13", "object_code/ages/interactions/sparkle.s:@runSubid01 (no component motion)", applicable=False, subids=(1,), states=(1,)),
    ),
}
# These combat handlers pass the native status dispatcher result to their
# active behavior and consume hit/HP, recoil and stun state. Restrict to
# initialized enemy visits; the initial property-load branch does not consume
# the prior stun byte. Keep the source handler for each species explicit.
for ident, source in (
    (0x0a, "boomerangMoblin.s"), (0x0d, "lynel.s"), (0x39, "fireKeese.s"),
    (0x18, "buzzblob.s"), (0x1e, "piranha.s"),
    (0x3d, "swordEnemies.s"), (0x48, "swordEnemies.s"),
    (0x49, "swordEnemies.s"), (0x4a, "swordEnemies.s"),
):
    SHARED_RULES[("enemy", ident)] = (
        rule("state health hit_pending knockback_angle knockback_counter stun_counter invincibility_counter",
             f"code/bank0.s:updateEnemy,enemyStandardUpdate,updateEnemies; object_code/common/enemies/{source}",
             initialized=True),
    )
for ident in (0x3d, 0x48, 0x49, 0x4a):
    SHARED_RULES[("enemy", ident)] += (
        rule("counter1", "object_code/common/enemies/swordEnemies.s:swordEnemy_state8,swordEnemy_state9,swordEnemy_stateA,swordDarknut_state8", states=(8, 9, 10)),
        rule("counter2", "object_code/common/enemies/swordEnemies.s:swordEnemy_checkLinkIsClose,swordDarknut_checkLinkIsClose", states=(8,)),
        rule("speed", "object_code/common/enemies/swordEnemies.s:swordEnemy_state_scentSeed,swordEnemy_state8,swordEnemy_stateA,swordDarknut_state8,swordDarknut_stateA", states=(4, 8, 10)),
        rule("angle", "object_code/common/enemies/swordEnemies.s:swordEnemy_state_scentSeed,swordEnemy_state8,swordEnemy_beginChasingLink,swordEnemy_stateA", states=(4, 8, 9, 10)),
        rule("substate", "object_code/common/enemies/swordEnemies.s:swordEnemy_state_switchHook", states=(3,)),
    )
SHARED_RULES[("enemy", 0x18)] += (
    rule("speed var30", "object_code/common/enemies/buzzblob.s:buzzblob_state_uninitialized,buzzblob_state9,buzzblob_stateA,@becomeCukeman", states=(4, 8, 9, 10)),
    rule("counter1", "object_code/common/enemies/buzzblob.s:buzzblob_state9,buzzblob_stateA", states=(9, 10)),
    rule("angle", "object_code/common/enemies/buzzblob.s:buzzblob_state_scentSeed,buzzblob_state9", states=(4, 9)),
)
# Common stationary breakTileDebris uses subid admission, flicker, graphics
# and terminal animation. Its generic SPEED80 write is only consumed by
# $0a's moving shovel-debris branch, never the stationary variants.
for ident in (0x00, 0x01, 0x05, 0x06, 0x09, 0x0c):
    SHARED_RULES[("interaction", ident)] = (
        rule("subid state", "object_code/common/interactions/breakTileDebris.s:@state0,@state1"),
        rule("visible visible_flags anim_counter anim_parameter",
             "object_code/common/interactions/breakTileDebris.s:@state0,@state1", states=(1,)),
        rule("speed counter2", "object_code/common/interactions/breakTileDebris.s:@state1 (only INTERAC$0a uses speed; no counter2 read)",
             applicable=False, states=(1,)),
    )
# The shared enemy initializer publishes the same reaction byte read by
# native item/body collision. These verified handlers retain it throughout
# their active states; each source is kept explicit instead of mapping every
# enemy's unrelated variable alias.
for ident, source in (
    (0x0C, "moblinsAndShroudedStalfos.s"), (0x20, "moblinsAndShroudedStalfos.s"),
    (0x22, "moblinsAndShroudedStalfos.s"), (0x10, "rope.s"), (0x17, "ghini.s"),
    (0x31, "stalfos.s"), (0x30, "tektite.s"), (0x3A, "waterTektite.s"),
    (0x3E, "peahat.s"),
):
    key = ("enemy", ident)
    SHARED_RULES[key] = (*SHARED_RULES.get(key, ()),
        rule("var3e",
             f"code/bank0.s:enemyStandardUpdate@uninitialized; code/collisionEffects.s:label_07_027,label_07_028,applyDamageToLink; object_code/common/enemies/{source}",
             initialized=True))
# These enemies' imported property bytes drive the live enemy collision scan.
# Retained values remain relevant while a lifecycle temporarily clears bit 7.
for ident, source in (
    (0x0a, "boomerangMoblin.s"), (0x0b, "leever.s"), (0x10, "rope.s"),
    (0x31, "stalfos.s"), (0x3d, "swordEnemies.s"), (0x48, "swordEnemies.s"),
    (0x49, "swordEnemies.s"), (0x4a, "swordEnemies.s"),
):
    key = ("enemy", ident)
    SHARED_RULES[key] = (*SHARED_RULES.get(key, ()),
        rule("collision_type collision_radius_y collision_radius_x damage",
             f"code/loadGraphics.s:enemyLoadGraphicsAndProperties; code/collisionEffects.s:checkEnemyAndPartCollisions,applyDamageToLink; object_code/common/enemies/{source}",
             initialized=True))
RULES = {(game, *identity): rules for game in GAMES for identity, rules in SHARED_RULES.items()}
for game in GAMES:
    RULES[(game, "enemy", 0x1c)] = (
        rule("state health hit_pending knockback_angle knockback_counter stun_counter invincibility_counter",
             f"code/bank0.s:updateEnemy,enemyStandardUpdate; object_code/{game}/enemies/ironMask.s:enemyCode1c",
             initialized=True),
    )
RULES.update({("ages", *identity): rules for identity, rules in AGES_RULES.items()})
RULES[("seasons", "special", 8)] = (
    rule("related_obj2_page", "object_code/seasons/interactions/dinDancingEvent.s:@@subid6,@@@substate2; object_code/seasons/specialObjects/linkInCutscene.s:linkCutscene1@substate0,animateRelatedObj2,setRelatedObj2Animation",
         subids=(1,), states=(1,), substates=tuple(range(7))),
    rule("visible_flags oam_flags oam_flags_backup", "object_code/seasons/specialObjects/linkInCutscene.s:linkCutscene_initOam_setVisible_incState; object_code/common/specialObjects/commonCode.s:specialObjectSetOamVariables; code/specialObjects.s:updateSpecialObjects", subids=(1, 2), states=(1,)),
    rule("subid state", "object_code/seasons/specialObjects/linkInCutscene.s:linkCutscene1,linkCutscene2", subids=(1, 2)),
    rule("substate", "object_code/seasons/specialObjects/linkInCutscene.s:linkCutscene1@state1,linkCutscene2@state1", subids=(1, 2), states=(1,)),
    rule("counter1", "object_code/seasons/specialObjects/linkInCutscene.s:linkCutscene1@substate1,@substate2,@substate3,@substate4,@substate5,@substate8,@substate9,@substateA,@substateC,@substateE,@substate11,@substate12,@substate13",
         subids=(1,), states=(1,), substates=(1, 2, 3, 4, 5, 8, 9, 10, 12, 14, 17, 18, 19)),
    rule("counter1", "object_code/seasons/specialObjects/linkInCutscene.s:linkCutscene2@substate2", subids=(2,), states=(1,), substates=(2,)),
    rule("angle speed", "object_code/seasons/specialObjects/linkInCutscene.s:linkCutscene1@substateC,@substateD,@substate11,@substate12,@substate13,@substate14; code/bank0.s:objectApplySpeed",
         subids=(1,), states=(1,), substates=(13, 18, 20)),
    rule("speed_z z_fixed", "object_code/seasons/specialObjects/linkInCutscene.s:linkCutscene1@substateD,@substate10; code/bank0.s:objectUpdateSpeedZ_paramC",
         subids=(1,), states=(1,), substates=(13, 16)),
    rule("speed_z z_fixed", "object_code/seasons/specialObjects/linkInCutscene.s:linkCutscene2@substate1,seasonsFunc_06_7178; code/bank0.s:objectUpdateSpeedZ_paramC",
         subids=(2,), states=(1,), substates=(1,)),
)
RULES[("seasons", "interaction", 0x4f)] = (
    rule("subid state", "object_code/seasons/interactions/dinImprisonedEvent.s:interactionCode4f_state0,interactionCode4f_state1", subids=tuple(range(6))),
    rule("visible visible_flags x_fixed y_fixed",
         "object_code/seasons/interactions/dinImprisonedEvent.s:interactionCode4f_state0,interactionCode4f_state1; code/bank0.s:drawAllSprites,objectSetVisible,objectSetInvisible",
         subids=tuple(range(6)), states=(1,)),
    rule("anim_counter anim_parameter animation_pointer", "object_code/seasons/interactions/dinImprisonedEvent.s:@subid0,@subid5; code/bank0.s:interactionAnimate",
         subids=(0, 5), states=(1,)),
    rule("anim_counter anim_parameter animation_pointer", "object_code/seasons/interactions/dinImprisonedEvent.s:@subid1; code/bank0.s:interactionAnimate",
         subids=(1,), states=(1,), substates=(0,)),
    rule("anim_counter anim_parameter animation_pointer", "object_code/seasons/interactions/dinImprisonedEvent.s:@subid3; code/bank0.s:interactionAnimate",
         subids=(3,), states=(1,), substates=(1,)),
    rule("substate counter1", "object_code/seasons/interactions/dinImprisonedEvent.s:interactionCode4f_state1,@@substate0,@@substate1,@@substate2,@@substate5,@@substate6,@@substate7; code/bank0.s:interactionRunScript",
         subids=(0, 1, 2, 3, 4), states=(1,)),
    rule("counter1", "object_code/seasons/interactions/dinImprisonedEvent.s:@subid5; code/bank0.s:interactionRunScript", subids=(5,), states=(1,)),
    rule("z_fixed", "object_code/seasons/interactions/dinImprisonedEvent.s:@subid0; code/bank0.s:objectOscillateZ", subids=(0,), states=(1,)),
    rule("counter2", "object_code/seasons/interactions/dinImprisonedEvent.s:@subid3,@setCounter2Between1To8", subids=(3,), states=(1,)),
    rule("angle speed", "object_code/seasons/interactions/dinImprisonedEvent.s:@@substate2,@@substate3,@@substate5,@@substate6,@@substate7; code/bank0.s:objectApplySpeed", subids=(2,), states=(1,), substates=(3, 7)),
    rule("angle", "object_code/seasons/interactions/dinImprisonedEvent.s:@@substate5; code/bank0.s:objectSetPositionInCircleArc",
         subids=(2,), states=(1,), substates=(5,)),
    rule("angle speed", "object_code/seasons/interactions/dinImprisonedEvent.s:@subid3,@subid4; code/bank0.s:objectApplySpeed", subids=(3, 4), states=(1,), substates=(1,)),
)
RULES[("ages", "interaction", 0x22)] = (
    rule("subid state x_fixed y_fixed", "object_code/ages/interactions/floorColorChanger.s:interactionCode22,@subid0,@subid1", subids=(0, 1)),
    rule("var03", "object_code/ages/interactions/floorColorChanger.s:@subid0", subids=(0,), states=(1,)),
    rule("var03", "object_code/ages/interactions/floorColorChanger.s:@subid0,@subid1,@convertNextTile", subids=(1,)),
    rule("var30 counter1", "object_code/ages/interactions/floorColorChanger.s:@subid1,@@initialized,@convertNextTile", subids=(1,), states=(1,)),
)
RULES[("ages", "interaction", 0x15)] = (
    rule("subid state", "object_code/ages/interactions/toggleFloor.s:interactionCode15", subids=(0, 1)),
    rule("var30", "object_code/ages/interactions/toggleFloor.s:@subid00,@updateTilePos,@initialized", subids=(0,), states=(1,)),
    rule("var03 var30", "object_code/ages/interactions/toggleFloor.s:@initialized,@subid01", subids=(1,), states=(0,)),
)
RULES[("ages", "part", 0x36)] = (
    rule("state subid", "object_code/ages/parts/candleFlame.s:partCode36,@state0,@state1,@state2; object_code/ages/enemies/candle.s:candle_stateA", subids=(0,)),
    rule("x_fixed y_fixed z_fixed visible visible_flags anim_counter anim_parameter",
         "object_code/ages/parts/candleFlame.s:@state0,@state1,@state2; code/bank0.s:objectTakePosition,partAnimate",
         subids=(0,), states=(1, 2)),
)
RULES[("seasons", "interaction", 0x4e)] = (
    rule("subid state", "object_code/seasons/interactions/dinDancingEvent.s:interactionCode4e,@state0,@state1", subids=tuple(range(8))),
    rule("visible visible_flags x_fixed y_fixed anim_counter anim_parameter animation_pointer",
         "object_code/seasons/interactions/dinDancingEvent.s:@func_754f,@state1,@@subid5,@@subid6,@@subid7; code/bank0.s:interactionAnimate,interactionPushLinkAwayAndUpdateDrawPriority,drawAllSprites",
         subids=tuple(range(8)), states=(1,)),
    rule("substate counter1", "object_code/seasons/interactions/dinDancingEvent.s:@@subid0,@@subid6,@@subid7; code/bank0.s:interactionRunScript",
         subids=(0, 1, 2, 3, 4, 6, 7), states=(1,)),
    rule("collision_radius_y collision_radius_x", "object_code/seasons/interactions/dinDancingEvent.s:@func_754f,@@subid5,@@@runScriptPushLinkAway; code/bank0.s:interactionPushLinkAwayAndUpdateDrawPriority,objectPreventLinkFromPassing",
         subids=tuple(range(7)), states=(1,)),
    rule("angle speed", "object_code/seasons/interactions/dinDancingEvent.s:@@@substate2,@@@substate3; code/bank0.s:objectApplySpeed",
         subids=(0, 1, 2, 3, 4), states=(1,), substates=(3,)),
    rule("angle speed", "object_code/seasons/interactions/dinDancingEvent.s:@@subid6@substate5,@@subid6@substate6; code/bank0.s:objectApplySpeed",
         subids=(6,), states=(1,), substates=(6,)),
)
RULES[("seasons", "interaction", 0xa5)] = (
    rule("state subid", "object_code/seasons/interactions/din.s:dinState0,dinState1", subids=(6, 9)),
    rule("x_fixed y_fixed z_fixed visible visible_flags anim_counter anim_parameter animation_pointer",
         "object_code/seasons/interactions/din.s:dinState1_subid6,dinState1_subid9; scripts/seasons/scripts2.s:dinScript_discoverLinkCollapsed_body",
         subids=(6, 9), states=(1,)),
    rule("counter1 var38", "object_code/seasons/interactions/din.s:dinState1_subid9; scripts/seasons/scripts2.s:dinScript_discoverLinkCollapsed_body; code/bank0.s:interactionRunScript",
         subids=(9,), states=(1,)),
    rule("counter1 counter2 angle speed speed_z var38", "object_code/seasons/interactions/din.s:dinState1_subid6 (oscillation and animation only)",
         applicable=False, subids=(6,), states=(1,)),
)
RULES[("seasons", "interaction", 0x88)] = (
    rule("state subid", "object_code/seasons/interactions/88.s:interactionCode88"),
    rule("substate counter1 visible visible_flags", "object_code/seasons/interactions/88.s:@nonZeroState,seasonsFunc_09_7ee2", states=(1,)),
    rule("counter2 var30 related_obj2", "object_code/seasons/interactions/88.s:seasonsFunc_09_7f01,seasonsFunc_09_7ee2", states=(1,), substates=(1,)),
    rule("direction angle speed speed_z health hit_pending invincibility_counter knockback_angle knockback_counter stun_counter collision_type collision_mode collision_radius_y collision_radius_x damage related_obj1",
         "object_code/seasons/interactions/88.s:interactionCode88,@nonZeroState,seasonsFunc_09_7ee2; code/bank0.s:updateInteraction", applicable=False, states=(1,)),
)
RULES[("seasons", "interaction", 0x77)] = (
    rule("state subid", "object_code/seasons/interactions/77.s:interactionCode77"),
    rule("visible visible_flags oam_flags oam_tile_base",
         "object_code/seasons/interactions/77.s:@state0,@state1; code/bank0.s:objectSetVisible82,objectSetVisible83", states=(1,)),
    # Uses a fixed graphic and camera-relative world coordinates. It does
    # not advance the animation cursor or use combat/movement registers.
    rule("substate counter1 counter2 direction angle speed speed_z anim_counter animation_pointer anim_parameter health hit_pending invincibility_counter knockback_angle knockback_counter stun_counter collision_type collision_mode collision_radius_y collision_radius_x damage related_obj1 related_obj2",
         "object_code/seasons/interactions/77.s:@state0,@state1; code/bank0.s:updateInteraction", applicable=False, states=(1,)),
)
RULES[("seasons", "interaction", 0x86)] = (
    rule("state subid", "object_code/seasons/interactions/templeSinkingExplosion.s:interactionCode86"),
    rule("var03 x_fixed y_fixed visible visible_flags anim_counter anim_parameter animation_pointer oam_flags oam_tile_base",
         "object_code/seasons/interactions/templeSinkingExplosion.s:@state1,func_7cb3; code/bank0.s:interactionAnimate", states=(1,)),
    # The scene-driven explosion does not execute velocity, collision or
    # combat behavior. Its only motion is the random coordinate copy.
    rule("substate counter1 counter2 direction angle speed speed_z health hit_pending invincibility_counter knockback_angle knockback_counter stun_counter collision_type collision_mode collision_radius_y collision_radius_x damage related_obj1 related_obj2",
         "object_code/seasons/interactions/templeSinkingExplosion.s:interactionCode86,@state1,func_7cb3; code/bank0.s:updateInteraction", applicable=False),
)
RULES[("seasons", "interaction", 0x85)] = (
    rule("state", "object_code/seasons/interactions/introSceneMusic.s:interactionCode85"),
    rule("var37", "object_code/seasons/interactions/introSceneMusic.s:@state1; code/bank0.s:setMusicVolume", states=(1,)),
    # This controller does not initialize graphics, move, animate or
    # consume collision, damage or relationship bytes.
    rule("subid var03 substate counter1 counter2 direction angle speed speed_z x_fixed y_fixed z_fixed anim_counter anim_parameter animation_pointer oam_flags oam_flags_backup oam_tile_base health hit_pending invincibility_counter knockback_angle knockback_counter stun_counter collision_type collision_mode collision_radius_y collision_radius_x damage related_obj1 related_obj2",
         "object_code/seasons/interactions/introSceneMusic.s:interactionCode85,@state0,@state1; code/bank0.s:updateInteraction", applicable=False),
)
RULES[("seasons", "interaction", 0x84)] = (
    rule("subid state", "object_code/seasons/interactions/sparkle.s:interactionCode84"),
    rule("x_fixed y_fixed speed speed_tmp var12 var13 anim_counter anim_parameter animation_pointer visible visible_flags",
         "object_code/seasons/interactions/sparkle.s:@initSubid02,@runSubid02; code/bank0.s:objectApplyComponentSpeed",
         subids=(2, 3), states=(1,)),
    rule("z_fixed oam_flags sprite_tile_offset", "object_code/seasons/interactions/sparkle.s:@state1; code/bank0.s:interactionAnimate,drawAllSprites@drawObject,_getObjectPositionOnScreen; code/loadGraphics.s:updateTileIndexBaseForAllObjects", subids=(1, 2, 3), states=(1,)),
        rule("oam_tile_base", "data/seasons/interactionData.s:interaction84SubidData; code/loadGraphics.s:updateTileIndexBaseForAllObjects (relocatable residency, not a second rendering selection)", applicable=False, subids=(1, 2, 3), states=(1,)),
    rule("substate counter1 counter2 direction angle speed_z health hit_pending invincibility_counter knockback_angle knockback_counter stun_counter collision_type collision_mode collision_radius_y collision_radius_x damage related_obj1 related_obj2",
         "object_code/seasons/interactions/sparkle.s:@runSubid01,@runSubid02,@runSubid03; code/bank0.s:objectApplyComponentSpeed,interactionAnimate,updateInteraction", applicable=False, subids=(1, 2, 3), states=(1,)),
    rule("speed speed_tmp var12 var13", "object_code/seasons/interactions/sparkle.s:@runSubid01 (no component motion)", applicable=False, subids=(1,), states=(1,)),
)
ADMISSION_SOURCE = (
    "code/specialObjects.s:updateSpecialObjects; code/updateItems.s:updateItems; "
    "code/updateParts.s:updateParts; code/bank0.s:updateEnemies,updateInteractions"
)


def identity_blocked_fields(left, right):
    """Match strict comparison admission without treating equal payload as proof."""
    if right is None or right["occupied"] is not True:
        return FIELD_NAMES
    native, clone = left["fields"], right["fields"]
    rid, rsub = clone.get("id"), clone.get("subid")
    conflict = ((rid is not None and not equal(native["id"], rid)) or
                (rsub is not None and not equal(native["subid"], rsub)))
    seed_origin = SEED_ORIGIN_FIELD in clone and semantic_seed_origin_admitted(left, right)
    if seed_origin:
        conflict |= not equal(native[SEED_ORIGIN_FIELD], clone[SEED_ORIGIN_FIELD])
    known = left["address"] == 0xD000 or (rid is not None and rsub is not None) or seed_origin
    if conflict or not known:
        return BLOCKED_PAYLOAD - {SEED_ORIGIN_FIELD} if seed_origin else BLOCKED_PAYLOAD
    return frozenset()


HELD_ITEM_RELATION_SOURCE = (
    "object_code/common/itemParents/bombsBraceletParent.s:makeLinkPickupObjectH,"
    "parentItemCode_bracelet@beginPickup,@state3; code/bank0.s:checkGrabbableObjects,dropLinkHeldItem; "
    "object_code/ages/enemies/smasher.s:smasher_state_grabbed; "
    "object_code/common/specialObjects/dimitri.s:dimitriState2Substate0,dimitriState2Substate1; object_code/ages/interactions/tokayMeat.s:interactionCode8c; "
    "object_code/seasons/interactions/flyingRooster.s"
)


def held_item_relation_applicable(native_slots, motion, game=None):
    """Use only the original grab gate and live physical parent/child relation."""
    if not motion or type(motion.get("grab")) is not int or motion["grab"] & 7 not in (2, 3):
        return False
    link, parent = native_slots["special"][0], native_slots["special"][2]
    if not link["occupied"] or link["fields"]["id"] != 0 or not parent["occupied"]:
        return False
    fields = parent["fields"]
    if fields["id"] not in (3, 0x16) or fields["state"] not in (2, 3):
        return False
    target = link["fields"]["related_obj2"]
    if any(slot["address"] == target and slot["occupied"] and
           slot["fields"]["id"] == fields["id"] and slot["fields"]["state"] == 2
           for slot in native_slots["item"]):
        return True
    if fields["id"] != 0x16:
        return False
    # Dimitri and INTERAC $8c also go through the shared lift parent.
    # Their native state2 substates identify an actual carried actor.
    companion = native_slots["special"][1]
    if (target == 0xd100 and companion["occupied"] and
            companion["fields"]["id"] == 0x0c and companion["fields"]["state"] == 2 and
            companion["fields"]["substate"] in (0, 1)):
        return True
    if game == "ages" and any(slot["address"] == target and slot["occupied"] and
                              slot["fields"]["id"] == 0x74 and slot["fields"]["subid"] == 0 and
                              slot["fields"]["state"] == 2 and slot["fields"]["substate"] in (0, 1) and
                              slot["fields"]["enabled"] & 2 != 0 for slot in native_slots["enemy"]):
        return True
    return any(slot["address"] == target and slot["occupied"] and
               slot["fields"]["id"] == 0x8c and slot["fields"]["state"] == 2 and
               slot["fields"]["substate"] in ((0, 1, 2) if game == "seasons" else (0, 1)) and
               (game != "seasons" or slot["fields"]["enabled"] & 2 != 0)
               for slot in native_slots["interaction"])


FLIPPER_SOURCE = (
    "object_code/common/specialObjects/commonCode.s:@swimming,@tileType_lava; "
    "object_code/common/specialObjects/link.s:linkSetSwimmingSpeed,linkUpdateFlippersSpeed,"
    "linkUpdateSwimming,linkUpdateSwimming_sidescroll,initLinkState"
)


def flipper_applicability(game, link, motion):
    """The native water-entry routine resets $35 before its next use."""
    if not motion or type(motion.get("swimming")) is not int or not link["occupied"]:
        return None
    fields = link["fields"]
    if fields["id"] != 0 or fields["state"] not in (1, 8):
        return None
    swimming = motion["swimming"]
    # Dry normal/retained visits cannot consume the old stroke register.
    # Reentry writes zero before every Flippers dispatch, including lava.
    if swimming == 0:
        return False
    if swimming & 0x40 or fields["var30"] == 0x0a:  # lava/drowning
        return None
    if game == "ages":
        raw = link.get("raw")
        if not isinstance(raw, str) or len(raw) != 128:
            return None
        if int(raw[0x2f * 2:0x30 * 2], 16) & 0x40:  # Mermaid movement
            return False
    return True if swimming & 0x0f in (2, 3) else None


WALK_VARIANT_SOURCE = (
    "code/specialObjectAnimationsAndDamage.s:loadLinkAndCompanionAnimationFrame_body,func_4553,@getLinkWalkingAnimation,@animationFound "
    "(hidden Link, parent priority and grab early return leave the old variant unused)"
)


def walk_variant_applicability(game, native_slots, motion):
    """The WALK variant is only selected if the original Link wins priority."""
    if game not in GAMES:
        return None
    link = native_slots["special"][0]
    if not link["occupied"] or link["fields"]["id"] != 0 or link["fields"]["var30"] != 0x10:
        return None
    if (link["fields"]["visible_flags"] & 0x80) == 0:
        return False
    # func_4553 reads all four physical parents' var3f, including empty
    # pages. Compact native slots preserve the original bytes of empty pages.
    priorities = []
    for parent in native_slots["special"][2:6]:
        raw = parent.get("raw")
        if not isinstance(raw, str) or len(raw) != 128:
            return None
        priorities.append(int(raw[0x3f * 2:0x40 * 2], 16))
    if len(priorities) != 4:
        return None
    if max(priorities) > link["fields"]["var3f"]:
        return False
    if not motion or type(motion.get("grab")) is not int:
        return None
    if motion["grab"] & 0x40:
        # Ages has an earlier underwater branch; the diagnostic has no
        # native tileset flags, so a grab alone cannot classify it.
        return False if game == "seasons" else None
    return True


def field_applicability(game, pool, left, *, held_relation=False, flipper=None, walk_variant=None):
    values = left["fields"]
    # Every pool dispatches an occupied slot by its enabled and ID bytes.
    applicable = dict.fromkeys(("enabled", "id"), True) if game in GAMES else {}
    if pool == "special" and left["address"] != 0xD000:
        # func_4553 reads priority and graphic only from the four physical
        # parent pages, never the companion page sharing the SPECIAL pool.
        if game in GAMES and left["address"] in range(0xD200, 0xD600, 0x100):
            applicable["var3f"] = True
            if values["id"] == 0x16 and values["state"] in (1, 5):
                # Wall and lever handlers reset or advance the cursor;
                # the wall checks the terminal marker, while the lever
                # interaction reads the actual parent parameter.
                applicable.update(dict.fromkeys(("animation_pointer", "anim_counter", "anim_parameter", "var31"), True))
            if values["id"] in (3, 0x16) and values["state"] in (2, 4):
                # Pickup advances then consumes the parameter; throw checks
                # the terminal marker before advancing. func_4553 consumes
                # the base graphic in both active states.
                applicable.update(dict.fromkeys(("anim_parameter", "var31"), True))
                applicable.update(dict.fromkeys(("animation_pointer", "anim_counter"),
                    values["state"] == 2 or values["anim_parameter"] & 0x80 == 0))
            if values["id"] == 5 and values["state"] != 0:
                applicable.update(dict.fromkeys(("animation_pointer", "anim_counter", "anim_parameter", "var30", "var31"), True))
                if left["address"] == 0xD200:
                    applicable["var3a"] = True  # swordParent itemCalculateSwordDamage modifier
        return applicable  # parent-item pages can have the same numeric IDs
    for entry in RULES.get((game, pool, values["id"]), ()):
        if not entry.matches(values):
            continue
        for field in entry.fields:
            if field in applicable and applicable[field] != entry.applicable:
                raise ValueError(f"conflicting applicability rule: {game} {pool} {values['id']:02x} {field}")
            applicable[field] = entry.applicable
    # queueDrawEverything visits every ordinary occupied physical page.
    # For an actually visible page, objectQueueDraw reads priority and
    # visibility, and drawObject consumes the palette. Leave hidden
    # controllers and raw VRAM residency/fractional XY unclassified here.
    # Specific positive/inapplicable source rules above take precedence.
    if (game in GAMES and pool in ("item", "enemy", "interaction", "part")
            and values["visible_flags"] & 0x80):
        for field in ("visible", "visible_flags", "oam_flags"):
            applicable.setdefault(field, True)
    if game == "ages" and pool == "enemy" and values["id"] == 0x39 and values["subid"] == 0:
        if values["var33"] == 2 and values["state"] in (11, 12, 13):
            applicable["var34"] = True
    if game == "ages" and pool == "enemy" and values["id"] == 0x7f and 8 <= values["state"] <= 0x15:
        # The original clears the boss's admission bit on death. It can
        # later return to state0b without re-enabling collisions, so the
        # observed bit, rather than the current state, owns this geometry.
        if values["collision_type"] & 0x80:
            applicable.update(dict.fromkeys(("collision_mode", "collision_radius_x", "collision_radius_y"), True))
        # enemyCode7f's lethal bomb hit reads @speeds[255] outside the
        # six-entry table. Invincibility suppresses that visit's dispatch;
        # the later dead handler waits or replaces speed before movement.
        if values["health"] == 0:
            applicable["speed"] = False
    if game == "seasons" and pool == "interaction" and values["id"] == 0xa5 and values["subid"] == 9 and values["state"] == 1:
        applicable.update(dict.fromkeys(("counter2", "angle", "speed"), values["counter2"] != 0))
        applicable["speed_z"] = values["z_fixed"] != 0
    if game == "seasons" and pool == "interaction" and values["id"] == 0x88 and values["state"] == 1:
        applicable.update(dict.fromkeys(("x_fixed", "y_fixed"), bool(values["visible_flags"] & 0x80)))
        applicable.update(dict.fromkeys(("anim_counter", "anim_parameter", "animation_pointer"),
            values["substate"] == 1 and values["counter2"] == 2 and values["var30"] != 0))
    if game == "seasons" and pool == "interaction" and values["id"] == 0x77 and values["state"] == 1:
        # Hidden temple layers return before reading the scroll/window
        # registers; the old coordinates do not affect rendering.
        applicable.update(dict.fromkeys(("x_fixed", "y_fixed"), bool(values["visible_flags"] & 0x80)))
    if game in GAMES and pool == "interaction" and values["id"] == 8 and values["subid"] == 0 and values["state"] == 1:
        # breakTileDebris.s:@state1 checks the terminal parameter before
        # interactionAnimate; only ordinary frames consume the countdown.
        applicable["anim_counter"] = not (values["anim_parameter"] & 0x80)
    if game in GAMES and pool == "item" and values["id"] == 0x1a and values["substate"] == 2:
        # In a free cloud, initialization replaces the frame and both
        # coordinates before they can be used. The enable/countdown byte
        # remains applicable even when free. If no cloud is drawn, the
        # old OAM coordinates/parameter are overwritten before next use.
        applicable.update(dict.fromkeys(("var31", "var32", "var33"), bool(values["var30"] & 0x80)))
        applicable.update(dict.fromkeys(("var35", "var36", "var37"), bool(values["var34"] & 0x80)))
        applicable.update(dict.fromkeys(("x_fixed", "y_fixed", "anim_parameter"), bool(values["visible_flags"] & 0x80)))
    if game in GAMES and pool == "interaction" and values["id"] == 0x1e and values["subid"] in (0, 0x0c, 0x0d, 0x0e, 0x0f) and values["state"] in (2, 3):
        # The one-shot opener and the minecart door scripts have no
        # counter-consuming script commands. In a ready animation
        # substate, the following native visit either sets counter1 to
        # six or returns to the script without reading the old byte.
        # Only the interleaved substate reads it. Diagnostic only.
        applicable["counter1"] = values["substate"] == 1
    if game in GAMES and pool == "interaction" and values["id"] == 0x1e and values["subid"] in range(0x0c, 0x10) and values["state"] == 1:
        # Pinned both-ROM minecartDoor_* starts contain $8d y x (radii)
        # then $89 angle. At either unentered opcode the old angle has
        # not been consumed; the script writes it before any door action.
        entry = (0x4742 if game == "ages" else 0x472b) + 7 * (values["subid"] - 0x0c)
        if values["related_obj2"] in (entry, entry + 3):
            applicable["angle"] = False
    if game in GAMES and pool == "interaction" and values["id"] == 0x1e and values["subid"] in range(4, 12) and values["state"] == 1:
        # Pinned source cursors from each ROM's compiled commonScripts
        # doorController_updateRespawnWhenLinkNotTouching:
        # checknotcollidedwithlink_ignorez, asm15, retscript. Only this
        # active call can read the stored scriptRet word.
        helper = {"ages": (0x46b1, 0x46b2, 0x46b5),
                  "seasons": (0x469a, 0x469b, 0x469e)}[game]
        if values["related_obj2"] in helper:
            applicable.update(dict.fromkeys(("var35", "var36"), True))
    if game in GAMES and pool == "part" and values["id"] in (0x18, 0x1a, 0x1d, 0x1f, 0x21) and values["state"] != 0:
        # partCommon_standardUpdate initializes $08; enemySword.s:@func_5261
        # overrides $04. applyDamageToLink consumes the reaction bits only
        # while the physical collision gate is enabled.
        applicable["var3e"] = bool(values["collision_type"] & 0x80)
    if game in GAMES:
        # This source-specific semantic field describes only Ages seed
        # launch identity, not a byte read by any other object handler.
        applicable[SEED_ORIGIN_FIELD] = game == "ages" and pool == "item" and 0x20 <= values["id"] <= 0x24
    if applicable.get(SEED_ORIGIN_FIELD):
        applicable.update(dict.fromkeys(("state", "subid"), True))
        if values["state"] in (1, 2, 3):
            applicable.update(dict.fromkeys(("x_fixed", "y_fixed", "z_fixed", "anim_counter",
                "anim_parameter", "visible", "visible_flags"), True))
            if values["state"] == 1:
                applicable.update(dict.fromkeys(("angle", "var34"), True))
                if values["angle"] != 0xff:
                    applicable["speed"] = True
                if values["subid"] == 0:
                    applicable["speed_z"] = True
            elif values["id"] in (0x20, 0x23) or values["id"] == 0x21 and values["state"] == 2:
                # emberSeedBurn, galeSeedUpdateAnimation/Counter and scentSeedSmell
                # consume the timer; the generic dissipating effect does not.
                applicable["counter1"] = True
                if values["id"] == 0x20 or values["id"] == 0x21:
                    applicable["speed_z"] = True
            if values["id"] == 0x24 and values["state"] == 1:
                applicable["var03"] = True
            if values["id"] == 0x23 and values["state"] == 2:
                applicable.update(dict.fromkeys(("substate", "counter2"), True))
        if values["subid"] != 0:
            # Firing calls itemCreateChildWithID with unrelated CPU C;
            # seedItemState1 reads only whether the subtype is zero.
            applicable["subid"] = False
    if game in GAMES and pool == "item" and values["id"] == 5:
        applicable["knockback_angle"] = values["knockback_counter"] != 0
    if game in GAMES and pool == "special" and left["address"] == 0xD000:
        # applyDamageToLink ORs the source's var3e. The real nonzero
        # mask is also copied to/from the mounted companion and raft.
        # The existing hit_pending field already checks the empty gate.
        if values["id"] == 0 and values["var2a"] != 0:
            applicable["var2a"] = True
        if held_relation:
            applicable["related_obj2"] = True
        # The $98 movement parameter selects the original Mermaid impulse
        # handler on normal Ages Link, which reads and updates $3e.
        # Other retained or mixed-mode values stay unclassified.
        if game == "ages" and values["id"] == 0 and values["state"] == 1 and values["var36"] == 0x98:
            applicable["var3e"] = True
        if flipper is not None:
            applicable["var35"] = flipper
        if walk_variant is not None:
            applicable["var34"] = walk_variant
    return applicable


def classify(game, pool, left, right, missing, differences, *, held_relation=False, flipper=None, walk_variant=None):
    if not left["occupied"]:
        return None
    known = field_applicability(game, pool, left, held_relation=held_relation, flipper=flipper, walk_variant=walk_variant)
    blocked = identity_blocked_fields(left, right)
    missing = frozenset(missing)
    differences = frozenset(differences)
    counts = Counter(unclassified=len(FIELDS) - len(blocked),
                     identity_blocked_unclassified=len(blocked))
    missing_fields = Counter()
    # Nearly all identities are still unclassified. Only inspect the
    # source-evidenced subset; do not loop over the entire schema per slot.
    for field, evidence in known.items():
        counts["identity_blocked_unclassified" if field in blocked else "unclassified"] -= 1
        if evidence is False:
            category = "proven_inapplicable"
        elif field in blocked:
            category = "applicable_identity_blocked" if evidence is True else "identity_blocked_unclassified"
        elif evidence is True:
            category = "applicable_missing" if field in missing or field in differences else "verified_applicable"
        else:
            raise ValueError("applicability rule must be true or false")
        counts[category] += 1
        if category in ("applicable_missing", "applicable_identity_blocked"):
            missing_fields[field] += 1
    return counts, missing_fields, len(blocked)


def summarize(counts):
    result = {key: counts.get(key, 0) for key in CATEGORIES}
    verified = result["verified_applicable"]
    applicable = verified + result["applicable_missing"] + result["applicable_identity_blocked"]
    return {**result, "classified_applicable": applicable,
            "percent_among_classified_applicable": 100 * verified / applicable if applicable else None,
            "native_occupied_field_observations": sum(result.values())}


class ApplicabilityAudit:
    def __init__(self, game):
        self.game = game
        self.counts = Counter()
        self.blocked = 0
        self.groups = {}

    def add(self, group, result):
        if result is None:
            return
        counts, missing, blocked = result
        self.counts.update(counts)
        self.blocked += blocked
        entry = self.groups.get(group)
        if entry is None:
            entry = (Counter(), Counter())
            self.groups[group] = entry
        entry[0].update(counts)
        entry[1].update(missing)

    def report(self):
        groups = [dict(zip(("phase", "pool", "id", "subid"), key), **summarize(counts),
                       applicable_unverified_fields=dict(missing))
                  for key, (counts, missing) in self.groups.items()]
        groups.sort(key=lambda row: (-sum(row["applicable_unverified_fields"].values()),
                                     -row["native_occupied_field_observations"]))
        sources = [{"pool": pool, "id": ident, "fields": sorted(entry.fields), "applicable": entry.applicable,
                    "native_source": entry.source, "subids": sorted(entry.subids) if entry.subids else None,
                    "states": sorted(entry.states) if entry.states else None,
                    "substates": sorted(entry.substates) if entry.substates else None, "mode": entry.mode,
                    "initialized": entry.initialized, **({"visible": entry.visible} if entry.visible is not None else {}),
                    **({"spawn_modes": sorted(entry.spawn_modes)} if entry.spawn_modes is not None else {})}
                   for (game, pool, ident), rules in RULES.items() if game == self.game for entry in rules]
        return {"game": self.game, "scope": "occupied native payload only; classified applicable observations, not the whole game",
                **summarize(self.counts), "identity_blocked_total": self.blocked,
                "shared_admission_source": ADMISSION_SOURCE,
                "shared_render_admission_source": "code/bank0.s:queueDrawEverything,objectQueueDraw,_getObjectPositionOnScreen,drawAllSprites@drawObject",
                "held_item_relation_source": HELD_ITEM_RELATION_SOURCE,
                "sword_damage_modifier_source": "object_code/common/itemParents/swordParent.s:@state0,@state6,@enemyContact; object_code/common/items/commonCode2.s:itemCalculateSwordDamage",
                "parent_animation_source": "code/specialObjectAnimationsAndDamage.s:func_4553,specialObjectNextAnimationFrame; object_code/common/itemParents/swordParent.s:parentItemCode_sword; object_code/common/itemParents/bombsBraceletParent.s:parentItemCode_bracelet@state1,@state2,@state4,@state5; object_code/ages/interactions/lever.s:@substate1",
                "flipper_source": FLIPPER_SOURCE, "walk_variant_source": WALK_VARIANT_SOURCE, "rules": sources, "groups": groups}
