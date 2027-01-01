# Seasons interaction, event and cutscene coverage

## Status definitions

| Status | Meaning |
| --- | --- |
| R | Production route for the listed family or placement; exhaustive fidelity unverified. |
| P | Partial route; coverage is limited to the specified variants, placements or producers. |
| M | No production route for this entry or placement. |
| D | The clean US handler deletes this object. |

## Coverage totals

| Inventory | R | P | M | D | Total |
| --- | ---: | ---: | ---: | ---: | ---: |
| Interaction IDs `$00-$e7` | 93 | 75 | 57 | 7 | 232 |
| Expanded placed interaction contexts | 636 | 4 | 395 | 0 | 1035 |

| Source placement inventory | Count |
| --- | ---: |
| Rooms with placed interactions (canonical groups `$00/$01/$04/$05`) | 532 |
| Distinct placed interaction ID/subid pairs | 578 |
| Literal interaction rows across all Seasons object-data files | 1114 |
| Distinct literal object-data ID/subid pairs | 681 |
| Distinct literal rows reached by canonical room roots | 985 |
| Additional literal rows outside the [room roots](../../external/oracles-disasm/objects/seasons/pointers.s) | 129 |
| Conditional Bipin/Blossom family variants | 72 |
| Literal `spawninteraction` commands ([Seasons scripts](../../external/oracles-disasm/scripts/seasons/)) | 36 |

## Interaction dispatch inventory

| [ID](../../external/oracles-disasm/data/interactionCodeTable.s) | Source handler | [Placed subids](../../external/oracles-disasm/objects/seasons/pointers.s) | Other object-list subids | Literal script-created subids | Symbol references | Status | Scope |
| --- | --- | --- | --- | --- | --- | --- | --- |
| `$00` | [breakTileDebris](../../external/oracles-disasm/object_code/common/interactions/breakTileDebris.s) | — | — | — | 3 | P | Grass debris; additional break sources missing |
| `$01` | [breakTileDebris](../../external/oracles-disasm/object_code/common/interactions/breakTileDebris.s) | — | — | — | 0 | P | Red-grass debris; additional break sources missing |
| `$02` | [breakTileDebris](../../external/oracles-disasm/object_code/common/interactions/breakTileDebris.s) | — | — | — | 2 | M | — |
| `$03` | [breakTileDebris](../../external/oracles-disasm/object_code/common/interactions/breakTileDebris.s) | — | — | — | 13 | P | Player and dropped-item water splashes |
| `$04` | [breakTileDebris](../../external/oracles-disasm/object_code/common/interactions/breakTileDebris.s) | — | — | — | 6 | P | Player and dropped-item lava splashes |
| `$05` | [breakTileDebris](../../external/oracles-disasm/object_code/common/interactions/breakTileDebris.s) | — | — | `$00` | 31 | P | Opening puff and Bracelet tile `$d7` puff `$00` |
| `$06` | [breakTileDebris](../../external/oracles-disasm/object_code/common/interactions/breakTileDebris.s) | — | — | — | 3 | P | Rock debris; additional break sources missing |
| `$07` | [breakTileDebris](../../external/oracles-disasm/object_code/common/interactions/breakTileDebris.s) | — | — | — | 5 | P | Projectile, sword and enemy clinks |
| `$08` | [breakTileDebris](../../external/oracles-disasm/object_code/common/interactions/breakTileDebris.s) | — | — | — | 2 | P | Opening destruction puff `$00` |
| `$09` | [breakTileDebris](../../external/oracles-disasm/object_code/common/interactions/breakTileDebris.s) | — | — | — | 2 | P | Shovel snow-pile debris `$01` |
| `$0a` | [breakTileDebris](../../external/oracles-disasm/object_code/common/interactions/breakTileDebris.s) | — | — | — | 2 | P | Directional Shovel debris `$00` |
| `$0b` | [breakTileDebris](../../external/oracles-disasm/object_code/common/interactions/breakTileDebris.s) | — | — | — | 1 | M | — |
| `$0c` | [breakTileDebris](../../external/oracles-disasm/object_code/common/interactions/breakTileDebris.s) | — | — | — | 0 | P | Second rock-debris variant |
| `$0d` | `interactionDelete` | — | — | — | 0 | D | — |
| `$0e` | `interactionDelete` | — | — | — | 0 | D | — |
| `$0f` | [fallDownHole](../../external/oracles-disasm/object_code/common/interactions/fallDownHole.s) | — | — | — | 6 | P | Falling-hole effect `$00`; dust missing |
| `$10` | [farore](../../external/oracles-disasm/object_code/common/interactions/farore.s) | `$00` | — | — | 0 | M | — |
| `$11` | [farore](../../external/oracles-disasm/object_code/common/interactions/farore.s) | — | `$01, $11, $21, $31, $41, $51, $61, $71` | — | 1 | M | — |
| `$12` | [dungeonStuff](../../external/oracles-disasm/object_code/common/interactions/dungeonStuff.s) | `$00-$02, $04` | — | — | 0 | P | Dungeon entrances `$00`–`$05`, enemy-clear chests in Dungeons 1–5, key drops in Dungeons 1, 2 and 4, Hero’s Cave stairs and static magnet balls |
| `$13` | [pushblockTrigger](../../external/oracles-disasm/object_code/common/interactions/pushblockTrigger.s) | `$01` | — | — | 0 | P | Push-block triggers in Hero's Cave, Gnarled Root, Snake's Remains and Unicorn’s Cave |
| `$14` | [pushblock](../../external/oracles-disasm/object_code/common/interactions/pushblock.s) | — | — | — | 2 | P | Normal and sliding block tile contacts; scripted sources incomplete |
| `$15` | [usedRodOfSeasons](../../external/oracles-disasm/object_code/seasons/interactions/usedRodOfSeasons.s) | — | — | — | 1 | R | Rod on stump, season selection and reload |
| `$16` | [minecart](../../external/oracles-disasm/object_code/common/interactions/minecart.s) | — | — | — | 1 | P | Gnarled Root minecart `$4:15` ↔ `$4:0f` |
| `$17` | [dungeonKeySprite](../../external/oracles-disasm/object_code/common/interactions/dungeonKeySprite.s) | — | — | — | 1 | P | Dungeon-key and Subrosia door contacts; placed variants missing |
| `$18` | [overworldKeySprite](../../external/oracles-disasm/object_code/common/interactions/overworldKeySprite.s) | — | — | — | 0 | P | Gnarled Key contact |
| `$19` | `interactionDelete` | — | — | — | 0 | D | — |
| `$1a` | `interactionDelete` | — | — | — | 0 | D | — |
| `$1b` | `interactionDelete` | — | — | — | 0 | D | — |
| `$1c` | [faroresMemory](../../external/oracles-disasm/object_code/common/interactions/faroresMemory.s) | `$00` | — | — | 0 | M | — |
| `$1d` | [rupeeRoomRupees](../../external/oracles-disasm/object_code/seasons/interactions/rupeeRoomRupees.s) | `$00-$01` | — | — | 0 | P | Snake's Remains rupee grid `$00` |
| `$1e` | [doorController](../../external/oracles-disasm/object_code/common/interactions/doorController.s) | `$04-$0b, $10, $12, $14-$15` | `$14` | `$13` | 5 | P | Dungeon-key doors, shutters in Hero’s Cave and Dungeons 1–5, and Gnarled Root minecart doors |
| `$1f` | [specialWarp](../../external/oracles-disasm/object_code/seasons/interactions/specialWarp.s) | `$00, $02-$0d` | — | — | 0 | R | Holly’s chimney `$00`, mounted waterfall entrances and returns `$02–$07`, and dive warps `$08–$0d`. |
| `$20` | [dungeonScript](../../external/oracles-disasm/object_code/seasons/interactions/dungeonScript.s) | `$00-$0e` | — | — | 0 | P | Hero’s Cave and Gnarled Root key chests, Snake’s Remains timed key chest, boss and miniboss rewards in Dungeons 1–5, Poison Moth’s Lair scripts `$00–$04`, Dancing Dragon Dungeon scripts `$00–$07` and Unicorn’s Cave scripts `$00–$03` |
| `$21` | [gnarledKeyhole](../../external/oracles-disasm/object_code/seasons/interactions/gnarledKeyhole.s) | `$00` | — | — | 0 | R | Gnarled Root entrance and rising stones |
| `$22` | [makuCutscenes](../../external/oracles-disasm/object_code/seasons/interactions/makuCutscenes.s) | `$00-$08, $0a` | — | — | 1 | P | Sword gate `$0a` and remote Maku outside dungeons 1–5, including both dungeon orders at `$03` |
| `$23` | [seasonSpiritsScripts](../../external/oracles-disasm/object_code/seasons/interactions/seasonSpiritsScripts.s) | `$01, $11, $21, $30-$31, $40` | — | — | 0 | R | Temple entry, winter orb bridge, four seasonal rewards and repeat dialogue |
| `$24` | [miscNpcs](../../external/oracles-disasm/object_code/seasons/interactions/miscNpcs.s) | `$00, $03` | — | — | 1 | R | Mayor’s Gasha Seed and Ruul secret Ring Box upgrade |
| `$25` | [mittensAndOwner](../../external/oracles-disasm/object_code/seasons/interactions/mittensAndOwner.s) | `$00-$01` | — | — | 0 | R | Dialogue and jump response |
| `$26` | [mittensAndOwner](../../external/oracles-disasm/object_code/seasons/interactions/mittensAndOwner.s) | `$00-$01` | — | — | 1 | R | Fish trade and post-trade dialogue |
| `$27` | [sokra](../../external/oracles-disasm/object_code/seasons/interactions/sokra.s) | `$00-$02` | — | — | 0 | R | Village, autumn portal, summer hint and departure |
| `$28` | [bipin](../../external/oracles-disasm/object_code/common/interactions/bipin.s) | — | — | — | 23 | R | Family spawner `$ac` |
| `$29` | [miscNpcs](../../external/oracles-disasm/object_code/seasons/interactions/miscNpcs.s) | `$00` | — | — | 0 | R | Mrs. Ruul’s doll for Iron Pot trade |
| `$2a` | [bird](../../external/oracles-disasm/object_code/seasons/interactions/bird.s) | `$00-$09, $0b` | — | — | 1 | P | Know-It-All `$00–$09` and panic `$0b`; Impa event `$0a` missing |
| `$2b` | [blossom](../../external/oracles-disasm/object_code/common/interactions/blossom.s) | — | — | — | 25 | R | Family spawner `$ac` |
| `$2c` | [miscNpcs](../../external/oracles-disasm/object_code/seasons/interactions/miscNpcs.s) | `$00` | — | — | 1 | R | Torch, Cuccodex and hints |
| `$2d` | [miscNpcs](../../external/oracles-disasm/object_code/seasons/interactions/miscNpcs.s) | `$80-$86` | — | — | 1 | R | Horon-stage dialogue and visibility |
| `$2e` | [fickleGirl](../../external/oracles-disasm/object_code/seasons/interactions/fickleGirl.s) | `$00-$04` | — | — | 0 | R | Sunken-stage dialogue, wand `$8e` and bubbles (PART `$32`) |
| `$2f` | [miscNpcs](../../external/oracles-disasm/object_code/seasons/interactions/miscNpcs.s) | `$80` | — | — | 0 | M | — |
| `$30` | [subrosian](../../external/oracles-disasm/object_code/seasons/interactions/subrosian.s) | `$00, $02-$0f, $12-$13, $15-$26` | — | — | 1 | R | Temple assistant `$00`, talk `$02–$0f/$14–$24`, Strange Brothers `$10–$13`, linked Plen secret `$25` and Sign Ring `$26`. |
| `$31` | [datingRosaEvent](../../external/oracles-disasm/object_code/seasons/interactions/datingRosaEvent.s) | `$00, $02` | — | — | 2 | R | Star Ore search, Ribbon trade, following and date endings |
| `$32` | [subrosianWithBuckets](../../external/oracles-disasm/object_code/seasons/interactions/subrosianWithBuckets.s) | `$00-$05` | — | — | 0 | R | Bucket Subrosian dialogue and room-layout changes |
| `$33` | [miscNpcs](../../external/oracles-disasm/object_code/seasons/interactions/miscNpcs.s) | `$80-$85` | — | — | 1 | P | Speaking bathers `$80/$83`; silent variants missing |
| `$34` | [subrosianSmiths](../../external/oracles-disasm/object_code/seasons/interactions/subrosianSmiths.s) | `$00-$01` | — | — | 0 | M | — |
| `$35` | [child](../../external/oracles-disasm/object_code/common/interactions/child.s) | — | — | — | 23 | P | Household var03 `$00–$15` |
| `$36` | [miscNpcs](../../external/oracles-disasm/object_code/seasons/interactions/miscNpcs.s) | `$80-$84` | — | — | 2 | R | Sunken-stage dialogue, positions and visibility |
| `$37` | [miscNpcs](../../external/oracles-disasm/object_code/seasons/interactions/miscNpcs.s) | `$80-$86` | — | — | 1 | R | Horon-stage dialogue and shop `$86` exception |
| `$38` | [miscNpcs](../../external/oracles-disasm/object_code/seasons/interactions/miscNpcs.s) | `$00` | — | — | 1 | R | Dungeon advice by dungeon index |
| `$39` | [miscNpcs](../../external/oracles-disasm/object_code/seasons/interactions/miscNpcs.s) | `$00-$04` | — | — | 1 | R | Sunken-stage treasure-hunter dialogue |
| `$3a` | [miscNpcs](../../external/oracles-disasm/object_code/seasons/interactions/miscNpcs.s) | — | — | — | 0 | M | — |
| `$3b` | [goron](../../external/oracles-disasm/object_code/seasons/interactions/goron.s) | `$02, $07, $11, $13-$16, $20` | — | — | 0 | R | Ordinary, popping and pacing Gorons, cold/healed dialogue, the Ring Box upgrade and the linked Elder secret (`$07`). |
| `$3c` | [miscNpcs](../../external/oracles-disasm/object_code/seasons/interactions/miscNpcs.s) | `$80` | — | — | 0 | R | Horon-stage farmer dialogue |
| `$3d` | [miscNpcs](../../external/oracles-disasm/object_code/seasons/interactions/miscNpcs.s) | `$80` | — | — | 0 | R | Horon-stage fountain dialogue, including linked text |
| `$3e` | [miscBoyNpcs](../../external/oracles-disasm/object_code/seasons/interactions/miscBoyNpcs.s) | `$00-$04, $10-$13, $20, $30-$34` | — | — | 0 | R | Horon/Sunken dialogue, ball/dog and flower signal |
| `$3f` | [miscNpcs](../../external/oracles-disasm/object_code/seasons/interactions/miscNpcs.s) | `$80` | — | — | 0 | R | Tick Tock’s Wooden Bird for Engine Grease trade |
| `$40` | [piratian](../../external/oracles-disasm/object_code/seasons/interactions/piratian.s) | `$01-$0a, $0d-$0e` | — | — | 1 | P | Sailor `$07` bomb-upgrade secret and roof pirate `$09` departure |
| `$41` | [piratian](../../external/oracles-disasm/object_code/seasons/interactions/piratian.s) | `$00, $0b` | — | — | 0 | M | — |
| `$42` | [pirateHouseSubrosian](../../external/oracles-disasm/object_code/seasons/interactions/pirateHouseSubrosian.s) | `$00-$01` | — | — | 0 | R | Pirate-house dialogue before/after departure |
| `$43` | [syrup](../../external/oracles-disasm/object_code/common/interactions/syrup.s) | `$80` | `$80` | — | 0 | M | — |
| `$44` | [zelda](../../external/oracles-disasm/object_code/seasons/interactions/zelda.s) | `$00, $08-$09` | `$00-$01, $05` | — | 6 | P | Rescue `$06`, Horon square `$07`, Maku canopy blessing `$08` and post-rescue healing `$09` |
| `$45` | [talon](../../external/oracles-disasm/object_code/seasons/interactions/talon.s) | `$00` | — | `$01` | 1 | P | Cave trade `$00` in `$5:$b6`. Returned Talon `$01` remains unsupported. |
| `$46` | [shopkeeper](../../external/oracles-disasm/object_code/common/interactions/shopkeeper.s) | `$00-$02` | — | — | 0 | P | Horon Shop `$00` |
| `$47` | [shopItem](../../external/oracles-disasm/object_code/common/interactions/shopItem.s) | `$00-$05, $0e-$10` | — | `$07-$08, $0b` | 4 | P | Horon Shop `$01, $03-$04` and replacements |
| `$48` | [makuLeaf](../../external/oracles-disasm/object_code/seasons/interactions/makuLeaf.s) | — | — | `$00` | 3 | P | Remote Maku leaves and sparkles outside dungeons 1–4, var03 `$00` |
| `$49` | [syrupCucco](../../external/oracles-disasm/object_code/common/interactions/syrupCucco.s) | `$80` | — | — | 0 | M | — |
| `$4a` | [introSprites1](../../external/oracles-disasm/object_code/common/interactions/introSprites1.s) | — | — | — | 5 | P | Attract temple Triforce, glow and tree branches |
| `$4b` | [d1RisingStones](../../external/oracles-disasm/object_code/seasons/interactions/d1RisingStones.s) | — | — | — | 2 | P | Gnarled entrance dust and stones `$00/$01`; `$02` producer missing |
| `$4c` | [miscStatusObjects](../../external/oracles-disasm/object_code/seasons/interactions/miscStatusObjects.s) | `$00-$03, $07-$0d` | `$07-$08` | `$09` | 2 | P | Windmill `$00`, family house `$01`, thrown ores `$04–$05`, fountain layers `$07–$08`, Ingo’s vase `$09` and Rod room statues `$0a–$0d` |
| `$4d` | [pirateSkull](../../external/oracles-disasm/object_code/seasons/interactions/pirateSkull.s) | `$00-$01` | — | — | 2 | M | — |
| `$4e` | [dinDancingEvent](../../external/oracles-disasm/object_code/seasons/interactions/dinDancingEvent.s) | `$0a-$0b` | `$00-$06, $08-$09` | — | 1 | P | Standard opening `$00–$07/$0b` and finished-game dialogue `$0a` |
| `$4f` | [dinImprisonedEvent](../../external/oracles-disasm/object_code/seasons/interactions/dinImprisonedEvent.s) | — | — | — | 6 | R | Imprisonment `$00–$04` and post-Maku Seed taunt `$05` |
| `$50` | [seasonsFairy](../../external/oracles-disasm/object_code/common/interactions/seasonsFairy.s) | — | — | — | 1 | R | Four spirit rewards and repeat dialogue |
| `$51` | [smallVolcano](../../external/oracles-disasm/object_code/seasons/interactions/smallVolcano.s) | `$00-$01` | — | — | 0 | R | Both finite eruption sequences, rumble, screen shake and PART `$11:$00-$01`. |
| `$52` | [biggoron](../../external/oracles-disasm/object_code/seasons/interactions/biggoron.s) | `$00` | — | — | 0 | R | Lava Soup trade and postgame sword secret |
| `$53` | [headSmelter](../../external/oracles-disasm/object_code/seasons/interactions/headSmelter.s) | `$00-$01` | — | — | 0 | R | Temple entrance `$00` hint, Bomb Flower and rocks, furnace `$01` smelting and Hard Ore |
| `$54` | [subrosianAtD8Items](../../external/oracles-disasm/object_code/seasons/interactions/subrosianAtD8Items.s) | — | — | — | 1 | M | — |
| `$55` | [subrosianAtD8](../../external/oracles-disasm/object_code/seasons/interactions/subrosianAtD8.s) | `$00-$01` | — | — | 0 | M | — |
| `$56` | [explosion](../../external/oracles-disasm/object_code/common/interactions/explosion.s) | — | — | — | 4 | M | — |
| `$57` | [ingo](../../external/oracles-disasm/object_code/seasons/interactions/ingo.s) | `$00` | — | — | 0 | R | Vase for Fish trade and both routes for guarding the collection |
| `$58` | [guruguru](../../external/oracles-disasm/object_code/seasons/interactions/guruguru.s) | `$00` | — | — | 0 | R | Engine Grease trade |
| `$59` | [lostWoodsSword](../../external/oracles-disasm/object_code/seasons/interactions/lostWoodsSword.s) | `$00` | — | — | 0 | M | — |
| `$5a` | [blainoScript](../../external/oracles-disasm/object_code/seasons/interactions/blainoScript.s) | `$00` | — | — | 0 | R | Boxing admission, rematch, gloves and repeat purse |
| `$5b` | [lostWoodsDekuScrub](../../external/oracles-disasm/object_code/seasons/interactions/lostWoodsDekuScrub.s) | `$80` | — | — | 0 | M | — |
| `$5c` | [lavaSoupSubrosian](../../external/oracles-disasm/object_code/seasons/interactions/lavaSoupSubrosian.s) | `$00` | — | — | 0 | M | — |
| `$5d` | [tradeItem](../../external/oracles-disasm/object_code/seasons/interactions/tradeItem.s) | — | — | `$06-$08` | 3 | R | Fish `$06`, Megaphone `$07` and Mushroom `$08` displays |
| `$5e` | [quicksand](../../external/oracles-disasm/object_code/seasons/interactions/quicksand.s) | `$00-$05` | — | — | 1 | M | — |
| `$5f` | [companionSpawner](../../external/oracles-disasm/object_code/common/interactions/companionSpawner.s) | `$01-$06` | — | — | 1 | P | North Horon Ricky preset `$01`, Sunken City Dimitri preset `$04`, Mt. Cucco Moosh preset `$05`, departure flag `$06`, and flute caller `$80` for all three companions |
| `$60` | [treasure](../../external/oracles-disasm/object_code/common/interactions/treasure.s) | — | — | — | 17 | P | Dynamically created treasure; placed and other native sources incomplete |
| `$61` | `interactionDelete` | — | — | — | 0 | D | — |
| `$62` | [unicornsCave4ChestPuzzle](../../external/oracles-disasm/object_code/seasons/interactions/unicornsCave4ChestPuzzle.s) | `$00` | — | — | 1 | R | Armos defeat order, four chest rewards and wrong-order Wisp spawns |
| `$63` | [unicornsCaveReverseMovingArmos](../../external/oracles-disasm/object_code/seasons/interactions/unicornsCaveReverseMovingArmos.s) | `$00` | — | — | 0 | R | Reverse statue movement in `$4:93` |
| `$64` | [unicornsCaveFallingMagnetBall](../../external/oracles-disasm/object_code/seasons/interactions/unicornsCaveFallingMagnetBall.s) | — | — | — | 0 | R | Falling magnet ball from the static object list in `$4:9a` |
| `$65` | [65](../../external/oracles-disasm/object_code/seasons/interactions/65.s) | — | — | `$00` | 3 | M | — |
| `$66` | [explorersCrypt4ArmosButtonPuzzle](../../external/oracles-disasm/object_code/seasons/interactions/explorersCrypt4ArmosButtonPuzzle.s) | `$00` | — | — | 1 | M | — |
| `$67` | [swordShieldMazeArmosPatternPuzzle](../../external/oracles-disasm/object_code/seasons/interactions/swordShieldMazeArmosPatternPuzzle.s) | `$00` | — | — | 0 | M | — |
| `$68` | [swordShieldMazeGrabbableIce](../../external/oracles-disasm/object_code/seasons/interactions/swordShieldMazeGrabbableIce.s) | `$00` | — | — | 0 | M | — |
| `$69` | [swordShieldMazeFreezingLavaEvent](../../external/oracles-disasm/object_code/seasons/interactions/swordShieldMazeFreezingLavaEvent.s) | `$00` | — | — | 4 | M | — |
| `$6a` | [danceHallMinigame](../../external/oracles-disasm/object_code/seasons/interactions/danceHallMinigame.s) | `$00` | `$01-$02` | `$03` | 1 | R | Dance spawner, leader, dancers, tutorial and prizes |
| `$6b` | [miscellaneous1](../../external/oracles-disasm/object_code/seasons/interactions/miscellaneous1.s) | `$00-$13, $15, $17-$24, $26` | — | `$14, $16` | 3 | P | Floodgate keeper, drain, keyhole, key and dam `$00/$01/$02/$04/$14`, Dragon Key and waterfall keyhole `$05/$03`, buried ore `$09`, stolen Feather dig lock `$16`, static Piece of Heart `$0a`, permanently removable objects `$0b`, Green Joy Ring `$0d`, Master Diver statue puzzle `$0e`, Natzu bridge switch `$11`, Horon portal bridge `$17`, Tick Tock secret entrance `$1b`, static Gasha Seeds `$19/$1f`, Satchel `$20`, Mt. Cucco Spring Banana tree `$21`, uncollected Hard Ore `$22`, script owner `$26`, and dungeon torch gate `$1d` |
| `$6c` | [subrosiansHiding](../../external/oracles-disasm/object_code/seasons/interactions/subrosiansHiding.s) | `$00` | — | — | 1 | R | Overworld chase, both patrol patterns, detection and portal |
| `$6d` | [subrosiansHiding](../../external/oracles-disasm/object_code/seasons/interactions/subrosiansHiding.s) | `$00` | — | — | 2 | R | Six patrol screens, detection, retry, burial and repeat prizes |
| `$6e` | [stealingFeather](../../external/oracles-disasm/object_code/seasons/interactions/stealingFeather.s) | `$01-$02` | — | — | 1 | R | Strange Brothers flag reset, encounter trigger and spawned feather `$00` through the Fool’s Ore exchange |
| `$6f` | [bombFlower](../../external/oracles-disasm/object_code/common/interactions/bombFlower.s) | `$00` | — | `$01` | 1 | R | Bomb Flower pickup `$00` and temple delivery `$01` |
| `$70` | [holly](../../external/oracles-disasm/object_code/seasons/interactions/holly.s) | `$00-$01` | — | — | 0 | R | Shovel gift, return dialogue, walkway snow |
| `$71` | [companionScripts](../../external/oracles-disasm/object_code/seasons/interactions/companionScripts.s) | `$00-$09` | — | — | 0 | P | Ricky’s farewell `$00`, glove conversation and mount `$03`, Sunken City departures `$02`, Dimitri rescue `$05`, Mt. Cucco banana exchange and mount `$06`, Moblin rest house `$07` and temporary Dimitri boundary `$08` |
| `$72` | [blaino](../../external/oracles-disasm/object_code/seasons/interactions/blaino.s) | — | `$01` | — | 1 | P | Boxing stand-in `$00`; cutscene `$01` missing |
| `$73` | [animalMoblinBullies](../../external/oracles-disasm/object_code/seasons/interactions/animalMoblinBullies.s) | `$00-$02` | — | `$03-$05` | 3 | M | — |
| `$74` | [74](../../external/oracles-disasm/object_code/seasons/interactions/74.s) | `$02, $04, $07, $0c` | `$00-$01, $03, $05-$06, $08-$09` | — | 1 | P | Moblin’s Keep flag `$0c` implemented. Pirate ship variants `$00-$0b` missing. |
| `$75` | [75](../../external/oracles-disasm/object_code/seasons/interactions/75.s) | — | — | — | 2 | R | Approaching rider and two castle actors |
| `$76` | [sunkenCityBullies](../../external/oracles-disasm/object_code/seasons/interactions/sunkenCityBullies.s) | `$00-$02` | — | — | 0 | R | Bomb request, patrol and dialogue after Dimitri leaves |
| `$77` | [77](../../external/oracles-disasm/object_code/seasons/interactions/77.s) | — | — | — | 1 | R | Opening temple-sinking scenery `$00–$01` |
| `$78` | [switchTileToggler](../../external/oracles-disasm/object_code/common/interactions/switchTileToggler.s) | `$01-$02, $04, $08, $10` | — | — | 0 | P | Gnarled Root `$4:0f` rail switch, replacement row `$13`, and switch tiles in Dancing Dragon Dungeon and Unicorn’s Cave |
| `$79` | [movingPlatform](../../external/oracles-disasm/object_code/common/interactions/movingPlatform.s) | `$00-$01, $05, $08-$09, $10-$11, $13, $15, $18, $1b, $1d, $20, $24-$25, $28, $2b-$2c, $30, $34, $38, $40, $48` | — | — | 0 | P | Non-dungeon cave platforms, Snake’s Remains, Poison Moth’s Lair and Dancing Dragon Dungeon platform scripts |
| `$7a` | [roller](../../external/oracles-disasm/object_code/common/interactions/roller.s) | `$00-$02` | — | — | 0 | P | Snake’s Remains and Poison Moth’s Lair rollers |
| `$7b` | [magnetSpinner](../../external/oracles-disasm/object_code/seasons/interactions/magnetSpinner.s) | `$00, $84` | — | — | 0 | P | Rotating pole `$00` in `$4:9f` |
| `$7c` | [trampoline](../../external/oracles-disasm/object_code/seasons/interactions/trampoline.s) | `$00-$01` | — | — | 1 | P | Poison Moth’s Lair `$00` push, ceiling masks, floor travel and rebound |
| `$7d` | [spinner](../../external/oracles-disasm/object_code/common/interactions/spinner.s) | `$00` | — | — | 1 | R | Dungeon spinners at `$4:26`, `$4:b1` and `$5:6f` |
| `$7e` | [minibossPortal](../../external/oracles-disasm/object_code/common/interactions/minibossPortal.s) | `$00-$02` | — | `$00` | 3 | P | Miniboss portal pairs in Dungeons 1–5 |
| `$7f` | [essence](../../external/oracles-disasm/object_code/common/interactions/essence.s) | `$00` | — | — | 2 | P | Fertile Soil, Gift of Time, Bright Sun, Soothing Rain and Nurturing Warmth acquisition and exit warps |
| `$80` | [fickleOldMan](../../external/oracles-disasm/object_code/seasons/interactions/fickleOldMan.s) | `$00-$03` | — | — | 0 | R | Horon-stage old-man dialogue and visibility |
| `$81` | [subrosianShop](../../external/oracles-disasm/object_code/seasons/interactions/subrosianShop.s) | `$00, $04, $0a, $0c-$0d` | — | — | 0 | R | Market stock, trades and purchase scripts |
| `$82` | [horonDog](../../external/oracles-disasm/object_code/seasons/interactions/horonDog.s) | — | — | — | 1 | R | Ball-spawned dog |
| `$83` | [ballThrownToDog](../../external/oracles-disasm/object_code/seasons/interactions/ballThrownToDog.s) | — | — | — | 1 | R | Boy-spawned ball and dog, bounce and return |
| `$84` | [sparkle](../../external/oracles-disasm/object_code/seasons/interactions/sparkle.s) | — | — | — | 19 | P | Temple and first-Essence sparkles, falling seed sparkles `$03` and glow `$08` |
| `$85` | [introSceneMusic](../../external/oracles-disasm/object_code/seasons/interactions/introSceneMusic.s) | `$00` | — | — | 0 | R | Opening carnival music `$00` |
| `$86` | [templeSinkingExplosion](../../external/oracles-disasm/object_code/seasons/interactions/templeSinkingExplosion.s) | — | — | — | 1 | R | Opening temple explosions `$00–$04` |
| `$87` | [makuTree](../../external/oracles-disasm/object_code/seasons/interactions/makuTree.s) | `$00` | `$01-$02` | — | 0 | P | Canopy story `$00`; endgame `$01/$02` missing |
| `$88` | [88](../../external/oracles-disasm/object_code/seasons/interactions/88.s) | `$01` | — | — | 1 | P | Opening castle lightning `$00–$01`; later story branches missing |
| `$89` | [vasu](../../external/oracles-disasm/object_code/common/interactions/vasu.s) | `$00-$01, $06` | — | — | 0 | P | Tutorial, appraisal, ring list/box, rewards, Red Snake secrets and Blue Snake timeout; cable transfer and fortune missing |
| `$8a` | [sunkenCityNpcs](../../external/oracles-disasm/object_code/seasons/interactions/sunkenCityNpcs.s) | `$00-$04` | — | — | 1 | R | Sunken-stage flooded-house dialogue |
| `$8b` | [sunkenCityNpcs](../../external/oracles-disasm/object_code/seasons/interactions/sunkenCityNpcs.s) | `$00-$04` | — | — | 2 | R | Sunken-stage wife dialogue and Moblin Keep relocation |
| `$8c` | [flyingRooster](../../external/oracles-disasm/object_code/seasons/interactions/flyingRooster.s) | `$00-$01` | — | — | 1 | R | Bracelet pickup, flight, landing, return and the `$80` fall helper. |
| `$8d` | [sunkenCityNpcs](../../external/oracles-disasm/object_code/seasons/interactions/sunkenCityNpcs.s) | `$00-$03` | — | — | 1 | R | Master Diver plaque exchange and Flippers reward |
| `$8e` | [8e](../../external/oracles-disasm/object_code/seasons/interactions/8e.s) | — | — | — | 1 | R | Fickle-girl wand |
| `$8f` | [oldManWithJewel](../../external/oracles-disasm/object_code/seasons/interactions/oldManWithJewel.s) | `$00` | — | — | 0 | R | Five-Essence threshold, Round Jewel grant and persistent dialogue |
| `$90` | [jewelHelper](../../external/oracles-disasm/object_code/seasons/interactions/jewelHelper.s) | `$00-$07` | — | — | 1 | P | Four-jewel Tarm gate `$00`, underwater Pyramid Jewel or linked rupees `$01`, X-shaped Jewel torch bridge `$02` and buried Moldorm `$03`, Gasha Seed chest or linked Vire encounter `$06` and Pyramid Jewel pickup `$07` |
| `$91` | [bubble](../../external/oracles-disasm/object_code/common/interactions/bubble.s) | — | — | — | 2 | M | — |
| `$92` | [jewel](../../external/oracles-disasm/object_code/seasons/interactions/jewel.s) | — | — | — | 1 | R | Four inserted gate graphics `$00-$03` |
| `$93` | [makuSeed](../../external/oracles-disasm/object_code/seasons/interactions/makuSeed.s) | `$00` | — | — | 1 | P | Falling seed `$01`; placed `$00` missing |
| `$94` | [ghastlyDoll](../../external/oracles-disasm/object_code/seasons/interactions/ghastlyDoll.s) | — | — | — | 1 | R | Lon Lon Egg to Ghastly Doll trade |
| `$95` | [kingMoblin](../../external/oracles-disasm/object_code/seasons/interactions/kingMoblin.s) | `$00` | — | — | 4 | R | House `$00-$02`, Keep toll and escape `$03-$04`, rescue `$05` |
| `$96` | [moblin](../../external/oracles-disasm/object_code/seasons/interactions/moblin.s) | — | `$00` | — | 10 | R | House `$00-$03`, Keep escape `$04`, rescue `$05-$06` and masked Moblin handoff |
| `$97` | [97](../../external/oracles-disasm/object_code/seasons/interactions/97.s) | — | — | — | 1 | R | Great Moblin’s bomb and worker handoff |
| `$98` | [woodenTunnel](../../external/oracles-disasm/object_code/common/interactions/woodenTunnel.s) | `$00-$03` | — | — | 0 | R | Four orientations and conditional tunnel collision |
| `$99` | [oldManWithRupees](../../external/oracles-disasm/object_code/seasons/interactions/oldManWithRupees.s) | `$00-$07` | — | — | 0 | R | Rupee gifts at `$1:9a` and `$5:01-$5:05`, door repair payments at `$5:06-$5:08` |
| `$9a` | [9a](../../external/oracles-disasm/object_code/seasons/interactions/9a.s) | `$02` | — | — | 2 | R | House explosions, debris, escape and trap |
| `$9b` | [9b](../../external/oracles-disasm/object_code/seasons/interactions/9b.s) | — | `$00` | — | 0 | R | Interior explosion and trap warp |
| `$9c` | [springBloomFlower](../../external/oracles-disasm/object_code/seasons/interactions/springBloomFlower.s) | `$00` | `$00` | — | 0 | R | Spring-only boy and Link launch sequences |
| `$9d` | [impa](../../external/oracles-disasm/object_code/seasons/interactions/impa.s) | `$00-$01, $03-$05` | — | — | 1 | P | Opening `$00`, advice `$01`, Horon square `$02`, Maku visitor `$03`, deletion gates `$04` and panic `$05`; linked intro missing |
| `$9e` | [samasaDesertGate](../../external/oracles-disasm/object_code/seasons/interactions/samasaDesertGate.s) | `$00` | — | — | 0 | M | — |
| `$9f` | [exclamationMark](../../external/oracles-disasm/object_code/common/interactions/exclamationMark.s) | — | — | — | 2 | R | Opening, helper and companion-hover exclamation `$00` |
| `$a0` | [floatingImage](../../external/oracles-disasm/object_code/common/interactions/floatingImage.s) | — | — | — | 1 | P | Music note `$01` and snore `$00` for Sokra and Talon |
| `$a1` | [movingSidescrollPlatform](../../external/oracles-disasm/object_code/common/interactions/movingSidescrollPlatform.s) | `$00-$09, $0b-$0f, $13-$14` | — | — | 0 | R | All 17 placed side-view platforms |
| `$a2` | [movingSidescrollConveyor](../../external/oracles-disasm/object_code/common/interactions/movingSidescrollConveyor.s) | `$00-$04` | — | — | 0 | P | Conveyors `$00–$02` in Unicorn’s Cave |
| `$a3` | [disappearingSidescrollPlatform](../../external/oracles-disasm/object_code/seasons/interactions/disappearingSidescrollPlatform.s) | `$00-$02` | — | — | 0 | R | Shared actor with three starting phases in `$6:5d` |
| `$a4` | [subrosianSmithy](../../external/oracles-disasm/object_code/seasons/interactions/subrosianSmithy.s) | `$00` | — | — | 0 | M | — |
| `$a5` | [din](../../external/oracles-disasm/object_code/seasons/interactions/din.s) | `$08-$09` | `$02-$05, $07` | — | 3 | P | Camp discovery `$09`, finished-game talk `$08` and imprisoned Din `$06` |
| `$a6` | [dinsCrystalFading](../../external/oracles-disasm/object_code/seasons/interactions/dinsCrystalFading.s) | — | — | — | 1 | M | — |
| `$a7` | [endgameCutsceneBipsomFamily](../../external/oracles-disasm/object_code/common/interactions/endgameCutsceneBipsomFamily.s) | — | `$00-$03` | — | 0 | M | — |
| `$a8` | [a8](../../external/oracles-disasm/object_code/seasons/interactions/a8.s) | — | `$00, $02-$04, $13-$14, $24, $34, $44, $54` | — | 0 | M | — |
| `$a9` | [a9](../../external/oracles-disasm/object_code/seasons/interactions/a9.s) | — | `$00-$05` | — | 0 | M | — |
| `$aa` | [aa](../../external/oracles-disasm/object_code/seasons/interactions/aa.s) | — | `$00, $02-$03` | — | 0 | M | — |
| `$ab` | [moblinKeepScenes](../../external/oracles-disasm/object_code/seasons/interactions/moblinKeepScenes.s) | `$00-$02` | — | — | 0 | R | Toll, boss room, collapse, warp and escape |
| `$ac` | [bipinBlossomFamilySpawner](../../external/oracles-disasm/object_code/common/interactions/bipinBlossomFamilySpawner.s) | `$00-$01` | — | — | 0 | R | Both halves of the Horon Village house |
| `$ad` | [ad](../../external/oracles-disasm/object_code/seasons/interactions/ad.s) | — | `$00-$04` | — | 0 | M | — |
| `$ae` | [creditsTextHorizontal](../../external/oracles-disasm/object_code/common/interactions/creditsTextHorizontal.s) | — | — | — | 2 | M | — |
| `$af` | [creditsTextVertical](../../external/oracles-disasm/object_code/common/interactions/creditsTextVertical.s) | — | — | — | 2 | M | — |
| `$b0` | [twinrovaFlame](../../external/oracles-disasm/object_code/common/interactions/twinrovaFlame.s) | `$08-$0a` | `$08-$0d` | — | 9 | P | Linked cutscene `$10` spawns `$03/$04` in the Room of Rites |
| `$b1` | [shipPiratian](../../external/oracles-disasm/object_code/seasons/interactions/shipPiratian.s) | `$10-$16, $18-$1a` | `$01, $03, $07-$09, $0d-$0e` | `$02, $0a-$0c` | 4 | P | Docked-ship talk `$10–$16`; boarding, departure and ghost events missing |
| `$b2` | [shipPiratian](../../external/oracles-disasm/object_code/seasons/interactions/shipPiratian.s) | `$02` | `$00` | `$01, $03` | 2 | M | — |
| `$b3` | [linkedCutscene](../../external/oracles-disasm/object_code/seasons/interactions/linkedCutscene.s) | `$00, $02` | `$01, $03` | — | 1 | P | Remote Maku spawns `$04` for the linked Flames of Destruction scene |
| `$b4` | [b4](../../external/oracles-disasm/object_code/seasons/interactions/b4.s) | — | — | — | 3 | P | Linked cutscene `$10` spawns the witches `$06/$07` |
| `$b5` | [finalDungeonEnergy](../../external/oracles-disasm/object_code/common/interactions/finalDungeonEnergy.s) | `$00` | — | — | 0 | M | — |
| `$b6` | [gashaSpot](../../external/oracles-disasm/object_code/common/interactions/gashaSpot.s) | `$00-$0f` | — | — | 0 | R | Sixteen soft-soil placements, planting, growth and nut rewards |
| `$b7` | [kissHeart](../../external/oracles-disasm/object_code/common/interactions/kissHeart.s) | — | — | — | 1 | M | — |
| `$b8` | [ambi](../../external/oracles-disasm/object_code/seasons/interactions/ambi.s) | `$00-$02, $04` | — | — | 1 | P | Linked dialogue `$00–$02/$04`; house entry `$03` missing |
| `$b9` | [horonDogCredits](../../external/oracles-disasm/object_code/common/interactions/horonDogCredits.s) | — | `$00-$07` | — | 0 | M | — |
| `$ba` | [ba](../../external/oracles-disasm/object_code/seasons/interactions/ba.s) | — | — | `$01` | 4 | P | Impa `$03` in the rescue |
| `$bb` | [bb](../../external/oracles-disasm/object_code/seasons/interactions/bb.s) | — | `$01-$02` | — | 2 | M | — |
| `$bc` | [bc_bd_be](../../external/oracles-disasm/object_code/seasons/interactions/bc_bd_be.s) | `$04` | `$03` | — | 4 | P | Horon square `$01-$02`, linked secret `$04` |
| `$bd` | [bc_bd_be](../../external/oracles-disasm/object_code/seasons/interactions/bc_bd_be.s) | — | — | — | 4 | P | Horon square `$01-$02` |
| `$be` | [bc_bd_be](../../external/oracles-disasm/object_code/seasons/interactions/bc_bd_be.s) | — | — | — | 4 | P | Horon square `$01-$02` |
| `$bf` | [bf](../../external/oracles-disasm/object_code/seasons/interactions/bf.s) | — | — | — | 1 | M | — |
| `$c0` | [banana](../../external/oracles-disasm/object_code/common/interactions/banana.s) | — | — | — | 1 | M | — |
| `$c1` | [c1](../../external/oracles-disasm/object_code/common/interactions/c1.s) | — | `$00` | — | 0 | M | — |
| `$c2` | [mayorsHouseUnlinkedGirl](../../external/oracles-disasm/object_code/seasons/interactions/mayorsHouseUnlinkedGirl.s) | `$00` | — | — | 0 | R | Mayor-house dialogue, including finished-game text |
| `$c3` | [zeldaKidnappedRoom](../../external/oracles-disasm/object_code/seasons/interactions/zeldaKidnappedRoom.s) | `$00` | — | — | 0 | R | Room `$0:$77` from Impa’s request through the Blue Joy Ring reward |
| `$c4` | [zeldaVillagersRoom](../../external/oracles-disasm/object_code/seasons/interactions/zeldaVillagersRoom.s) | `$00` | — | — | 0 | R | Linked Horon square groups |
| `$c5` | [d4HolesFloortrapRoom](../../external/oracles-disasm/object_code/seasons/interactions/d4HolesFloortrapRoom.s) | `$00` | — | — | 0 | R | Button, Slingshot chest and collapsing floor in `$4:73` |
| `$c6` | [herosCaveSwordChest](../../external/oracles-disasm/object_code/seasons/interactions/herosCaveSwordChest.s) | `$00` | — | — | 0 | R | Unlinked Hero's Cave sword chest and return warp |
| `$c7` | [createObjectAtEachTileindex](../../external/oracles-disasm/object_code/common/interactions/createObjectAtEachTileindex.s) | `$04, $08, $bc` | `$a0` | — | 0 | P | Permanent torch scanner `$08` and replenishing bomb bushes `$04` |
| `$c8` | [boomerangSubrosian](../../external/oracles-disasm/object_code/seasons/interactions/boomerangSubrosian.s) | `$00` | — | — | 0 | R | Boomerang Subrosian dialogue and returning child `$c9` |
| `$c9` | [boomerang](../../external/oracles-disasm/object_code/seasons/interactions/boomerang.s) | — | — | — | 1 | R | Thrown boomerang and return to parent |
| `$ca` | [troy](../../external/oracles-disasm/object_code/seasons/interactions/troy.s) | `$00` | — | — | 0 | R | Clock Shop secret, timed enemy challenge and sword upgrade |
| `$cb` | [linkedGameGhini](../../external/oracles-disasm/object_code/seasons/interactions/linkedGameGhini.s) | `$00, $03` | — | — | 1 | M | — |
| `$cc` | [goldenCaveSubrosian](../../external/oracles-disasm/object_code/seasons/interactions/goldenCaveSubrosian.s) | `$00` | — | — | 0 | M | — |
| `$cd` | [linkedMasterDiver](../../external/oracles-disasm/object_code/seasons/interactions/linkedMasterDiver.s) | `$00-$02` | — | — | 0 | P | House `$00` handles the secret, stairs and reward. Cave timer `$01` and fake Star Ore `$02` remain unsupported. |
| `$ce` | [businessScrub](../../external/oracles-disasm/object_code/common/interactions/businessScrub.s) | `$00, $03, $06, $09-$0a` | — | — | 1 | P | Mt. Cucco shield merchant `$06`, dungeon bomb merchant `$09` and Ember Seed merchant `$0a` |
| `$cf` | [cf](../../external/oracles-disasm/object_code/common/interactions/cf.s) | — | — | — | 1 | M | — |
| `$d0` | [companionTutorial](../../external/oracles-disasm/object_code/common/interactions/companionTutorial.s) | `$00-$06` | — | — | 0 | P | Ricky’s hole and cliff tutorials `$00-$01`, Dimitri’s waterfall tutorial `$03` and Moosh’s stomp and floating tutorials `$05-$06`. Missing `$02` and `$04`. |
| `$d1` | [gameCompleteDialog](../../external/oracles-disasm/object_code/common/interactions/gameCompleteDialog.s) | — | — | — | 1 | M | — |
| `$d2` | [titlescreenClouds](../../external/oracles-disasm/object_code/common/interactions/titlescreenClouds.s) | — | — | — | 1 | R | Pre-title tree clouds |
| `$d3` | [introBird](../../external/oracles-disasm/object_code/common/interactions/introBird.s) | — | — | — | 1 | R | Pre-title birds |
| `$d4` | [linkShip](../../external/oracles-disasm/object_code/common/interactions/linkShip.s) | — | `$00, $02, $11, $21, $31, $41, $51, $61, $71` | — | 0 | M | — |
| `$d5` | [greatFairy](../../external/oracles-disasm/object_code/seasons/interactions/greatFairy.s) | `$00-$01` | — | — | 0 | M | — |
| `$d6` | [dekuScrub](../../external/oracles-disasm/object_code/seasons/interactions/dekuScrub.s) | `$00-$02` | — | — | 0 | R | Three companion-cave Scrubs, password and satchel upgrade |
| `$d7` | [d7](../../external/oracles-disasm/object_code/seasons/interactions/d7.s) | — | — | — | 0 | D | — |
| `$d8` | [linkedFountainLady](../../external/oracles-disasm/object_code/seasons/interactions/linkedFountainLady.s) | `$00` | — | — | 0 | R | Linked game after Gnarled Key, Fairy secret |
| `$d9` | [faroreGiveItem](../../external/oracles-disasm/object_code/common/interactions/faroreGiveItem.s) | — | — | — | 1 | M | — |
| `$da` | [zeldaApproachTrigger](../../external/oracles-disasm/object_code/common/interactions/zeldaApproachTrigger.s) | `$00` | — | — | 0 | M | — |
| `$db` | [linkedSecredGivers](../../external/oracles-disasm/object_code/seasons/interactions/linkedSecredGivers.s) | `$00-$02` | — | — | 0 | R | Linked Tokay, Mamamu and Symmetry secrets |
| `$dc` | [miscPuzzles](../../external/oracles-disasm/object_code/seasons/interactions/miscPuzzles.s) | `$00-$0f` | — | — | 1 | P | Timed bridge `$00`, unlinked `$0:d4` deletion paths `$01/$02`, toggle block reset `$0b`, Snake’s Remains warp title `$0c` |
| `$dd` | [goldenBeastOldMan](../../external/oracles-disasm/object_code/seasons/interactions/goldenBeastOldMan.s) | `$00` | — | — | 0 | M | — |
| `$de` | [makuSeedAndEssences](../../external/oracles-disasm/object_code/seasons/interactions/makuSeedAndEssences.s) | — | — | — | 2 | M | — |
| `$df` | [nayruRalphCredits](../../external/oracles-disasm/object_code/common/interactions/nayruRalphCredits.s) | — | `$00-$01` | — | 0 | M | — |
| `$e0` | [eraOrSeasonInfo](../../external/oracles-disasm/object_code/common/interactions/eraOrSeasonInfo.s) | — | — | — | 1 | P | Ordinary room-load banner; placed and other event sources incomplete |
| `$e1` | [portalSpawner](../../external/oracles-disasm/object_code/seasons/interactions/portalSpawner.s) | `$00-$01` | — | — | 1 | P | Overworld, Subrosia and indoor portals `$00` |
| `$e2` | [statueEyeball](../../external/oracles-disasm/object_code/common/interactions/statueEyeball.s) | `$00-$01, $03` | — | — | 1 | P | Gnarled Root, Poison Moth’s Lair, Dancing Dragon Dungeon and Unicorn’s Cave entrance scanner `$01` and children `$02` |
| `$e3` | [vire](../../external/oracles-disasm/object_code/seasons/interactions/vire.s) | — | — | — | 0 | R | Linked Pyramid Jewel chest encounter, dialogue and pickup handoff |
| `$e4` | [linkedHerosCaveOldMan](../../external/oracles-disasm/object_code/seasons/interactions/linkedHerosCaveOldMan.s) | `$00` | — | — | 0 | M | — |
| `$e5` | [ringHelpBook](../../external/oracles-disasm/object_code/common/interactions/ringHelpBook.s) | `$00-$01` | — | — | 0 | R | Ring help books, choices and repeat dialogue |
| `$e6` | [getRodOfSeasons](../../external/oracles-disasm/object_code/seasons/interactions/getRodOfSeasons.s) | `$00` | — | `$02` | 3 | R | Rod pedestal, orbiters, reward and linked aura |
| `$e7` | [loneZora](../../external/oracles-disasm/object_code/seasons/interactions/loneZora.s) | `$00` | — | — | 0 | M | — |

## Room interaction inventory

| Room | Placed records in source order (`$id:$subid/v$var03`) |
| --- | --- |
| `0:00` | [M] `$b3:$00/v$00` linkedCutscene<br>[M] `$22:$05/v$00` makuCutscenes |
| `0:01` | [M] `$6b:$10/v$00` miscellaneous1 |
| `0:03` | [M] `$88:$01/v$00` 88 |
| `0:08` | [R] `$52:$00/v$00` biggoron |
| `0:0c` | [R] `$8c:$00/v$00` flyingRooster |
| `0:0d` | [R] `$6b:$03/v$00` miscellaneous1 |
| `0:0f` | [R] `$6b:$21/v$00` miscellaneous1 |
| `0:11` | [R] `$9c:$00/v$00` springBloomFlower |
| `0:14` | [M] `$dc:$0e/v$00` miscPuzzles |
| `0:15` | [M] `$dc:$0e/v$00` miscPuzzles |
| `0:17` | [M] `$dc:$0e/v$00` miscPuzzles |
| `0:1a` | [R] `$6b:$05/v$00` miscellaneous1<br>[R] `$d0:$06/v$00` companionTutorial |
| `0:1d` | [R] `$22:$03/v$00` makuCutscenes<br>[R] `$1f:$0a/v$00` specialWarp |
| `0:1e` | [R] `$e1:$00/v$00` portalSpawner |
| `0:1f` | [R] `$b6:$00/v$00` gashaSpot<br>[R] `$8c:$01/v$00` flyingRooster |
| `0:22` | [R] `$b6:$01/v$00` gashaSpot |
| `0:23` | [M] `$6b:$12/v$00` miscellaneous1 |
| `0:24` | [M] `$dc:$0e/v$00` miscPuzzles |
| `0:25` | [R] `$e1:$00/v$00` portalSpawner |
| `0:26` | [M] `$dc:$0e/v$00` miscPuzzles |
| `0:27` | [M] `$dc:$0e/v$00` miscPuzzles |
| `0:2a` | [R] `$d0:$05/v$00` companionTutorial |
| `0:2b` | [R] `$9c:$00/v$00` springBloomFlower |
| `0:2d` | [R] `$6b:$0a/v$00` miscellaneous1 |
| `0:2e` | [R] `$1f:$02/v$00` specialWarp<br>[R] `$1f:$03/v$00` specialWarp |
| `0:2f` | [R] `$ce:$06/v$00` businessScrub<br>[R] `$5f:$05/v$00` companionSpawner<br>[R] `$71:$06/v$00` companionScripts |
| `0:30` | [M] `$6b:$08/v$00` miscellaneous1 |
| `0:33` | [M] `$6b:$1e/v$00` miscellaneous1 |
| `0:38` | [R] `$b6:$02/v$00` gashaSpot |
| `0:3b` | [R] `$b6:$03/v$00` gashaSpot |
| `0:3d` | [R] `$1f:$08/v$00` specialWarp |
| `0:3f` | [R] `$b6:$05/v$00` gashaSpot |
| `0:42` | [M] `$6b:$07/v$00` miscellaneous1<br>[M] `$6b:$07/v$00` miscellaneous1 |
| `0:44` | [R] `$98:$03/v$00` woodenTunnel<br>[R] `$b6:$04/v$00` gashaSpot |
| `0:45` | [R] `$98:$02/v$00` woodenTunnel |
| `0:4b` | [R] `$74:$0c/v$00` Moblin’s Keep flag |
| `0:4d` | [R] `$36:$81/v$00` miscNpcs<br>[R] `$36:$82/v$00` miscNpcs<br>[R] `$36:$84/v$00` miscNpcs<br>[R] `$1f:$09/v$00` specialWarp |
| `0:4e` | [R] `$d0:$03/v$00` companionTutorial |
| `0:4f` | [R] `$d0:$03/v$00` companionTutorial |
| `0:52` | [M] `$6b:$06/v$00` miscellaneous1 |
| `0:53` | [R] `$9c:$00/v$00` springBloomFlower |
| `0:54` | [R] `$5f:$01/v$00` companionSpawner<br>[R] `$71:$03/v$00` companionScripts |
| `0:56` | [R] `$6b:$11/v$00` miscellaneous1<br>[R] `$98:$00/v$00` woodenTunnel |
| `0:5a` | [R] `$1f:$04/v$00` specialWarp (season mask `$04`) |
| `0:5b` | [R] `$ab:$02/v$00` moblinKeepScenes<br>[R] `$db:$00/v$00` linkedSecredGivers |
| `0:5c` | [R] `$ab:$00/v$00` moblinKeepScenes |
| `0:5d` | [R] `$71:$02/v$00` companionScripts<br>[R] `$71:$08/v$00` companionScripts<br>[R] `$36:$80/v$00` miscNpcs<br>[R] `$36:$83/v$00` miscNpcs<br>[R] `$8b:$01/v$00` sunkenCityNpcs<br>[R] `$8b:$02/v$00` sunkenCityNpcs<br>[R] `$8b:$03/v$00` sunkenCityNpcs<br>[R] `$8b:$04/v$00` sunkenCityNpcs<br>[R] `$2e:$00/v$00` fickleGirl<br>[R] `$2e:$01/v$00` fickleGirl<br>[R] `$2e:$04/v$00` fickleGirl |
| `0:5e` | [R] `$3e:$30/v$00` miscBoyNpcs<br>[R] `$3e:$31/v$00` miscBoyNpcs<br>[R] `$3e:$32/v$00` miscBoyNpcs<br>[R] `$3e:$33/v$00` miscBoyNpcs<br>[R] `$3e:$34/v$00` miscBoyNpcs<br>[R] `$8a:$01/v$00` sunkenCityNpcs<br>[R] `$b8:$01/v$00` ambi |
| `0:60` | [R] `$22:$02/v$00` makuCutscenes |
| `0:63` | [R] `$98:$00/v$00` woodenTunnel<br>[R] `$90:$00/v$00` jewelHelper |
| `0:64` | [R] `$5f:$06/v$00` companionSpawner |
| `0:66` | [R] `$98:$01/v$00` woodenTunnel<br>[M] `$6b:$1a/v$00` miscellaneous1 |
| `0:6d` | [R] `$2e:$02/v$00` fickleGirl<br>[R] `$2e:$03/v$00` fickleGirl<br>[R] `$5f:$04/v$00` companionSpawner<br>[R] `$71:$05/v$00` companionScripts<br>[R] `$76:$00/v$00` sunkenCityBullies<br>[R] `$76:$01/v$00` sunkenCityBullies<br>[R] `$76:$02/v$00` sunkenCityBullies |
| `0:6e` | [R] `$1f:$0d/v$00` specialWarp<br>[R] `$3e:$31/v$00` miscBoyNpcs |
| `0:6f` | [R] `$9a:$02/v$00` 9a<br>[R] `$71:$07/v$00` companionScripts |
| `0:71` | [R] `$27:$02/v$00` sokra |
| `0:73` | [R] `$98:$01/v$00` woodenTunnel |
| `0:74` | [R] `$d0:$00/v$00` companionTutorial |
| `0:75` | [R] `$b6:$06/v$00` gashaSpot |
| `0:77` | [R] `$c3:$00/v$00` zeldaKidnappedRoom |
| `0:7c` | [R] `$9c:$00/v$00` springBloomFlower |
| `0:7f` | [R] `$1f:$00/v$00` specialWarp<br>[R] `$70:$01/v$00` holly |
| `0:80` | [R] `$b6:$07/v$00` gashaSpot<br>[M] `$ce:$00/v$00` businessScrub |
| `0:81` | [R] `$6b:$02/v$00` miscellaneous1 |
| `0:82` | [M] `$6b:$18/v$00` miscellaneous1 |
| `0:83` | [R] `$71:$00/v$00` companionScripts |
| `0:87` | [M] `$71:$09/v$00` companionScripts<br>[M] `$6b:$13/v$00` miscellaneous1 |
| `0:89` | [R] `$b6:$08/v$00` gashaSpot |
| `0:8a` | [R] `$22:$04/v$00` makuCutscenes |
| `0:8d` | [R] `$22:$01/v$00` makuCutscenes |
| `0:90` | [M] `$5f:$03/v$00` companionSpawner<br>[M] `$71:$01/v$00` companionScripts<br>[M] `$73:$00/v$00` animalMoblinBullies<br>[M] `$73:$01/v$00` animalMoblinBullies<br>[M] `$73:$02/v$00` animalMoblinBullies |
| `0:92` | [M] `$5f:$02/v$00` companionSpawner<br>[M] `$71:$04/v$00` companionScripts<br>[M] `$73:$00/v$00` animalMoblinBullies<br>[M] `$73:$01/v$00` animalMoblinBullies<br>[M] `$73:$02/v$00` animalMoblinBullies |
| `0:93` | [R] `$d0:$01/v$00` companionTutorial |
| `0:95` | [R] `$b6:$09/v$00` gashaSpot |
| `0:96` | [R] `$22:$00/v$00` makuCutscenes<br>[R] `$21:$00/v$00` gnarledKeyhole |
| `0:97` | [R] `$85:$00/v$00` introSceneMusic |
| `0:98` | [R] `$4e:$0b/v$00` dinDancingEvent |
| `0:9a` | [R] `$e1:$00/v$00` portalSpawner |
| `0:9b` | [R] `$27:$01/v$00` sokra |
| `0:a1` | [M] `$d0:$04/v$00` companionTutorial |
| `0:a6` | [R] `$b6:$0a/v$00` gashaSpot |
| `0:a7` | [R] `$a5:$09/v$00` din |
| `0:ac` | [R] `$b6:$0b/v$00` gashaSpot |
| `0:af` | [R] `$6b:$0a/v$00` miscellaneous1 |
| `0:b0` | [R] `$e1:$00/v$00` portalSpawner |
| `0:b1` | [R] `$6b:$0a/v$00` miscellaneous1 |
| `0:b6` | [R] `$9d:$00/v$00` impa<br>[P] `$9d:$04/v$00` impa |
| `0:b7` | [R] `$26:$00/v$00` mittensAndOwner<br>[R] `$26:$01/v$00` mittensAndOwner<br>[R] `$25:$00/v$00` mittensAndOwner<br>[R] `$25:$01/v$00` mittensAndOwner |
| `0:b9` | [R] `$e1:$00/v$00` portalSpawner |
| `0:bd` | [M] `$5e:$00/v$00` quicksand<br>[M] `$5e:$01/v$00` quicksand<br>[M] `$c7:$bc/v$00` createObjectAtEachTileindex |
| `0:be` | [M] `$5e:$00/v$00` quicksand<br>[M] `$c7:$bc/v$00` createObjectAtEachTileindex |
| `0:bf` | [M] `$4d:$00/v$00` pirateSkull |
| `0:c0` | [R] `$b6:$0c/v$00` gashaSpot |
| `0:c2` | [M] `$d0:$02/v$00` companionTutorial<br>[R] `$d0:$05/v$00` companionTutorial |
| `0:c5` | [R] `$3c:$80/v$00` miscNpcs<br>[R] `$3e:$10/v$00` miscBoyNpcs |
| `0:c6` | [R] `$9c:$00/v$00` springBloomFlower<br>[R] `$3e:$20/v$00` miscBoyNpcs<br>[R] `$2d:$80/v$00` miscNpcs<br>[R] `$2d:$86/v$00` miscNpcs<br>[R] `$37:$81/v$00` miscNpcs<br>[R] `$80:$02/v$00` fickleOldMan<br>[R] `$9d:$05/v$00` impa<br>[R] `$2a:$0b/v$00` bird |
| `0:c8` | [R] `$b6:$0f/v$00` gashaSpot |
| `0:c9` | [M] `$59:$00/v$00` lostWoodsSword |
| `0:cb` | [R] `$6c:$00/v$00` subrosiansHiding |
| `0:cc` | [R] `$9c:$00/v$00` springBloomFlower |
| `0:cd` | [M] `$5e:$00/v$00` quicksand<br>[M] `$5e:$00/v$00` quicksand<br>[M] `$5e:$00/v$00` quicksand<br>[M] `$c7:$bc/v$00` createObjectAtEachTileindex |
| `0:ce` | [M] `$5e:$00/v$00` quicksand<br>[M] `$5e:$00/v$00` quicksand<br>[M] `$5e:$00/v$00` quicksand |
| `0:cf` | [M] `$5e:$00/v$00` quicksand<br>[M] `$5e:$00/v$00` quicksand |
| `0:d0` | [M] `$22:$06/v$00` makuCutscenes |
| `0:d1` | [R] `$6b:$0a/v$00` miscellaneous1 |
| `0:d4` | [P] `$dc:$01/v$00` miscPuzzles<br>[P] `$dc:$02/v$00` miscPuzzles |
| `0:d6` | [R] `$37:$80/v$00` miscNpcs<br>[R] `$2d:$81/v$00` miscNpcs<br>[R] `$2d:$83/v$00` miscNpcs<br>[R] `$2d:$85/v$00` miscNpcs<br>[R] `$3e:$04/v$00` miscBoyNpcs<br>[R] `$3e:$11/v$00` miscBoyNpcs<br>[R] `$a5:$08/v$00` din<br>[R] `$4e:$0a/v$00` dinDancingEvent |
| `0:d7` | [R] `$6b:$1b/v$00` miscellaneous1 |
| `0:d8` | [R] `$6b:$0a/v$00` miscellaneous1<br>[R] `$8a:$04/v$00` sunkenCityNpcs |
| `0:d9` | [R] `$22:$0a/v$00` makuCutscenes<br>[R] `$2d:$84/v$00` miscNpcs<br>[R] `$37:$84/v$00` miscNpcs |
| `0:da` | [R] `$4c:$00/v$00` miscStatusObjects<br>[R] `$58:$00/v$00` guruguru<br>[R] `$bc:$04/v$00` bc_bd_be |
| `0:dc` | [M] `$5e:$02/v$00` quicksand<br>[M] `$c7:$bc/v$00` createObjectAtEachTileindex |
| `0:dd` | [M] `$5e:$00/v$00` quicksand<br>[M] `$5e:$03/v$00` quicksand<br>[M] `$c7:$bc/v$00` createObjectAtEachTileindex |
| `0:de` | [M] `$5e:$00/v$00` quicksand<br>[M] `$5e:$00/v$00` quicksand<br>[M] `$c7:$bc/v$00` createObjectAtEachTileindex |
| `0:df` | [M] `$5e:$00/v$00` quicksand<br>[M] `$5e:$04/v$00` quicksand<br>[M] `$c7:$bc/v$00` createObjectAtEachTileindex |
| `0:e0` | [M] `$6b:$1c/v$00` miscellaneous1 |
| `0:e2` | [M] `$74:$04/v$00` 74<br>[M] `$b2:$02/v$00` shipPiratian<br>[R] `$b1:$10/v$00` shipPiratian |
| `0:e4` | [R] `$90:$02/v$00` jewelHelper |
| `0:e6` | [R] `$2d:$82/v$00` miscNpcs |
| `0:e7` | [R] `$3d:$80/v$00` miscNpcs<br>[R] `$d8:$00/v$00` linkedFountainLady<br>[R] `$4c:$07/v$00` miscStatusObjects<br>[R] `$4c:$08/v$00` miscStatusObjects |
| `0:e9` | [R] `$27:$00/v$00` sokra<br>[R] `$37:$83/v$00` miscNpcs<br>[R] `$80:$01/v$00` fickleOldMan<br>[R] `$6b:$0b/v$00` miscellaneous1<br>[R] `$6b:$0b/v$00` miscellaneous1<br>[R] `$3e:$00/v$00` miscBoyNpcs<br>[R] `$3e:$01/v$00` miscBoyNpcs<br>[R] `$3e:$03/v$00` miscBoyNpcs<br>[R] `$3e:$12/v$00` miscBoyNpcs<br>[R] `$3e:$13/v$00` miscBoyNpcs<br>[R] `$c4:$00/v$00` zeldaVillagersRoom |
| `0:ea` | [R] `$98:$00/v$00` woodenTunnel |
| `0:ec` | [M] `$c7:$bc/v$00` createObjectAtEachTileindex |
| `0:ed` | [M] `$c7:$bc/v$00` createObjectAtEachTileindex |
| `0:ee` | [M] `$74:$02/v$00` 74<br>[M] `$6b:$15/v$00` miscellaneous1 |
| `0:ef` | [R] `$b6:$0d/v$00` gashaSpot<br>[M] `$c7:$bc/v$00` createObjectAtEachTileindex |
| `0:f0` | [R] `$b6:$0e/v$00` gashaSpot |
| `0:f2` | [M] `$74:$07/v$00` 74<br>[R] `$b1:$11/v$00` shipPiratian |
| `0:f4` | [R] `$90:$03/v$00` jewelHelper |
| `0:f6` | [R] `$3e:$02/v$00` miscBoyNpcs |
| `0:f7` | [R] `$80:$00/v$00` fickleOldMan<br>[R] `$80:$03/v$00` fickleOldMan<br>[R] `$37:$85/v$00` miscNpcs<br>[R] `$dc:$0b/v$00` miscPuzzles |
| `0:f8` | [R] `$37:$82/v$00` miscNpcs |
| `0:fa` | [R] `$98:$01/v$00` woodenTunnel |
| `0:fb` | [R] `$b8:$02/v$00` ambi |
| `0:fc` | [M] `$9e:$00/v$00` samasaDesertGate<br>[M] `$40:$0a/v$00` piratian |
| `0:fd` | [M] `$5e:$05/v$00` quicksand<br>[M] `$c7:$bc/v$00` createObjectAtEachTileindex |
| `1:00` | [M] `$b3:$02/v$00` linkedCutscene<br>[M] `$22:$07/v$00` makuCutscenes<br>[M] `$e2:$00/v$00` statueEyeball<br>[M] `$e2:$00/v$00` statueEyeball |
| `1:03` | [R] `$30:$15/v$00` subrosian<br>[R] `$30:$16/v$00` subrosian |
| `1:05` | [R] `$e1:$00/v$00` portalSpawner<br>[R] `$30:$17/v$00` subrosian<br>[R] `$30:$18/v$00` subrosian<br>[R] `$6b:$26/v$00` miscellaneous1 |
| `1:06` | [R] `$6b:$09/v$00` miscellaneous1<br>[R] `$33:$80/v$00` miscNpcs<br>[M] `$33:$81/v$00` miscNpcs<br>[M] `$33:$82/v$00` miscNpcs |
| `1:07` | [R] `$6b:$09/v$00` miscellaneous1<br>[R] `$51:$00/v$00` smallVolcano |
| `1:0a` | [R] `$53:$00/v$00` headSmelter<br>[R] `$30:$00/v$00` subrosian |
| `1:0b` | [R] `$87:$00/v$00` makuTree<br>[R] `$9d:$03/v$00` impa<br>[R] `$44:$08/v$00` zelda |
| `1:0c` | [R] `$87:$00/v$00` makuTree<br>[R] `$9d:$03/v$00` impa<br>[R] `$44:$08/v$00` zelda |
| `1:10` | [R] `$51:$00/v$00` smallVolcano |
| `1:11` | [R] `$32:$01/v$00` subrosianWithBuckets |
| `1:13` | [R] `$e1:$00/v$00` portalSpawner<br>[R] `$6b:$0b/v$00` miscellaneous1 |
| `1:14` | [R] `$33:$83/v$00` miscNpcs<br>[M] `$33:$84/v$00` miscNpcs<br>[M] `$33:$85/v$00` miscNpcs |
| `1:15` | [R] `$30:$19/v$00` subrosian |
| `1:17` | [R] `$32:$02/v$00` subrosianWithBuckets |
| `1:1a` | [R] `$32:$00/v$00` subrosianWithBuckets |
| `1:1b` | [R] `$6b:$19/v$00` miscellaneous1<br>[M] `$4c:$02/v$00` miscStatusObjects |
| `1:1c` | [M] `$4c:$02/v$00` miscStatusObjects<br>[M] `$4c:$03/v$00` miscStatusObjects |
| `1:1d` | [R] `$6b:$19/v$00` miscellaneous1<br>[M] `$4c:$02/v$00` miscStatusObjects<br>[M] `$4c:$03/v$00` miscStatusObjects |
| `1:20` | [R] `$6b:$09/v$00` miscellaneous1<br>[R] `$e1:$00/v$00` portalSpawner<br>[R] `$30:$1a/v$00` subrosian |
| `1:22` | [R] `$30:$1b/v$00` subrosian |
| `1:25` | [R] `$30:$1c/v$00` subrosian<br>[R] `$c8:$00/v$00` boomerangSubrosian<br>[R] `$32:$03/v$00` subrosianWithBuckets |
| `1:26` | [R] `$30:$1d/v$00` subrosian |
| `1:29` | [R] `$23:$40/v$00` seasonSpiritsScripts |
| `1:2a` | [M] `$22:$08/v$00` makuCutscenes |
| `1:2b` | [R] `$87:$00/v$00` makuTree<br>[R] `$9d:$03/v$00` impa<br>[R] `$44:$08/v$00` zelda |
| `1:2c` | [R] `$87:$00/v$00` makuTree<br>[R] `$9d:$03/v$00` impa<br>[R] `$44:$08/v$00` zelda |
| `1:2d` | [R] `$87:$00/v$00` makuTree<br>[R] `$9d:$03/v$00` impa<br>[R] `$44:$08/v$00` zelda |
| `1:30` | [R] `$51:$00/v$00` smallVolcano |
| `1:31` | [R] `$30:$1e/v$00` subrosian<br>[R] `$51:$00/v$00` smallVolcano |
| `1:34` | [R] `$51:$01/v$00` smallVolcano |
| `1:37` | [R] `$32:$04/v$00` subrosianWithBuckets |
| `1:3a` | [R] `$6b:$09/v$00` miscellaneous1 |
| `1:3b` | [M] `$93:$00/v$00` makuSeed<br>[M] `$4c:$02/v$00` miscStatusObjects |
| `1:3c` | [M] `$93:$00/v$00` makuSeed<br>[R] `$6b:$19/v$00` miscellaneous1<br>[M] `$4c:$02/v$00` miscStatusObjects |
| `1:3d` | [M] `$4c:$02/v$00` miscStatusObjects<br>[M] `$4c:$03/v$00` miscStatusObjects<br>[M] `$4c:$03/v$00` miscStatusObjects |
| `1:3e` | [M] `$4c:$02/v$00` miscStatusObjects<br>[M] `$4c:$03/v$00` miscStatusObjects<br>[M] `$4c:$03/v$00` miscStatusObjects |
| `1:40` | [M] `$6b:$18/v$00` miscellaneous1 |
| `1:41` | [R] `$30:$1f/v$00` subrosian |
| `1:42` | [R] `$6b:$09/v$00` miscellaneous1<br>[R] `$30:$20/v$00` subrosian<br>[R] `$6b:$0b/v$00` miscellaneous1<br>[R] `$51:$00/v$00` smallVolcano |
| `1:43` | [R] `$30:$0e/v$00` subrosian |
| `1:44` | [R] `$6b:$0b/v$00` miscellaneous1 |
| `1:47` | [R] `$6b:$09/v$00` miscellaneous1<br>[R] `$32:$05/v$00` subrosianWithBuckets |
| `1:48` | [R] `$6b:$0b/v$00` miscellaneous1 |
| `1:4a` | [R] `$e1:$00/v$00` portalSpawner |
| `1:4b` | [M] `$4c:$02/v$00` miscStatusObjects<br>[M] `$4c:$03/v$00` miscStatusObjects |
| `1:4c` | [M] `$4c:$02/v$00` miscStatusObjects<br>[M] `$4c:$03/v$00` miscStatusObjects |
| `1:4d` | [M] `$4c:$02/v$00` miscStatusObjects |
| `1:4e` | [M] `$4c:$02/v$00` miscStatusObjects |
| `1:51` | [R] `$6d:$00/v$00` subrosiansHiding |
| `1:52` | [R] `$6e:$02/v$00` stealingFeather<br>[R] `$30:$21/v$00` subrosian |
| `1:53` | [R] `$e1:$00/v$00` portalSpawner<br>[R] `$6e:$01/v$00` stealingFeather |
| `1:54` | [R] `$30:$0f/v$00` subrosian |
| `1:55` | [R] `$30:$22/v$00` subrosian<br>[R] `$6b:$0b/v$00` miscellaneous1<br>[R] `$6b:$0b/v$00` miscellaneous1 |
| `1:56` | [R] `$30:$0a/v$00` subrosian<br>[R] `$30:$0b/v$00` subrosian |
| `1:57` | [R] `$6b:$09/v$00` miscellaneous1<br>[R] `$e1:$00/v$00` portalSpawner<br>[R] `$51:$01/v$00` smallVolcano |
| `1:5b` | [R] `$87:$00/v$00` makuTree<br>[R] `$9d:$03/v$00` impa<br>[R] `$44:$08/v$00` zelda |
| `1:5c` | [R] `$87:$00/v$00` makuTree<br>[R] `$9d:$03/v$00` impa<br>[R] `$44:$08/v$00` zelda |
| `1:5d` | [R] `$87:$00/v$00` makuTree<br>[R] `$9d:$03/v$00` impa<br>[R] `$44:$08/v$00` zelda |
| `1:5e` | [R] `$87:$00/v$00` makuTree<br>[M] `$e1:$01/v$00` portalSpawner |
| `1:65` | [R] `$30:$07/v$00` subrosian |
| `1:66` | [R] `$30:$08/v$00` subrosian<br>[R] `$31:$02/v$00` datingRosaEvent |
| `1:67` | [R] `$30:$24/v$00` subrosian |
| `1:69` | [R] `$6f:$00/v$00` bombFlower<br>[R] `$30:$25/v$00` subrosian |
| `1:6a` | [R] `$51:$01/v$00` smallVolcano |
| `1:72` | [R] `$e1:$00/v$00` portalSpawner<br>[R] `$40:$09/v$00` piratian<br>[R] `$dc:$0b/v$00` miscPuzzles |
| `1:74` | [M] `$41:$0b/v$00` piratian<br>[M] `$40:$0d/v$00` piratian<br>[M] `$40:$0e/v$00` piratian |
| `1:75` | [R] `$30:$09/v$00` subrosian |
| `1:76` | [R] `$30:$06/v$00` subrosian |
| `1:77` | [R] `$31:$00/v$00` datingRosaEvent |
| `1:7b` | [R] `$87:$00/v$00` makuTree<br>[R] `$9d:$03/v$00` impa<br>[R] `$44:$08/v$00` zelda |
| `1:80` | [M] `$2f:$80/v$00` miscNpcs |
| `1:82` | [R] `$9d:$01/v$00` impa<br>[R] `$44:$09/v$00` zelda |
| `1:83` | [R] `$3f:$80/v$00` miscNpcs |
| `1:84` | [R] `$2a:$08/v$00` bird<br>[R] `$2a:$09/v$00` bird<br>[R] `$2a:$06/v$00` bird<br>[R] `$2a:$07/v$00` bird<br>[R] `$2a:$04/v$00` bird<br>[R] `$2a:$05/v$00` bird<br>[R] `$2a:$02/v$00` bird<br>[R] `$2a:$03/v$00` bird<br>[R] `$2a:$00/v$00` bird<br>[R] `$2a:$01/v$00` bird |
| `1:85` | [R] `$c2:$00/v$00` mayorsHouseUnlinkedGirl<br>[R] `$24:$03/v$00` miscNpcs |
| `1:86` | [R] `$24:$00/v$00` miscNpcs |
| `1:87` | [R] `$6b:$19/v$00` miscellaneous1 |
| `1:88` | [M] `$cb:$03/v$00` linkedGameGhini |
| `1:8a` | [M] `$41:$00/v$00` piratian<br>[M] `$40:$01/v$00` piratian<br>[M] `$40:$02/v$00` piratian<br>[M] `$40:$03/v$00` piratian<br>[M] `$40:$04/v$00` piratian<br>[M] `$40:$05/v$00` piratian<br>[M] `$40:$06/v$00` piratian<br>[R] `$42:$01/v$00` pirateHouseSubrosian<br>[R] `$b8:$04/v$00` ambi |
| `1:8b` | [R] `$40:$07/v$00` piratian<br>[M] `$40:$08/v$00` piratian<br>[R] `$42:$00/v$00` pirateHouseSubrosian |
| `1:8e` | [R] `$53:$01/v$00` headSmelter<br>[R] `$30:$04/v$00` subrosian<br>[R] `$30:$05/v$00` subrosian<br>[R] `$6b:$22/v$00` miscellaneous1 |
| `1:8f` | [M] `$5c:$00/v$00` lavaSoupSubrosian |
| `1:91` | [R] `$89:$00/v$00` vasu<br>[P] `$89:$01/v$00` vasu (no-cable timeout)<br>[R] `$89:$06/v$00` vasu<br>[R] `$e5:$00/v$00` ringHelpBook<br>[R] `$e5:$01/v$00` ringHelpBook |
| `1:92` | [R] `$ac:$00/v$00` bipinBlossomFamilySpawner |
| `1:93` | [R] `$4c:$01/v$00` miscStatusObjects<br>[R] `$4c:$01/v$00` miscStatusObjects<br>[R] `$ac:$01/v$00` bipinBlossomFamilySpawner |
| `1:94` | [R] `$8f:$00/v$00` oldManWithJewel |
| `1:95` | [R] `$6a:$00/v$00` danceHallMinigame |
| `1:96` | [R] `$30:$23/v$00` subrosian |
| `1:97` | [M] `$34:$00/v$00` subrosianSmiths<br>[M] `$34:$01/v$00` subrosianSmiths<br>[M] `$a4:$00/v$00` subrosianSmithy |
| `1:98` | [M] `$7f:$00/v$00` essence |
| `1:99` | [R] `$57:$00/v$00` ingo<br>[R] `$4c:$09/v$00` miscStatusObjects |
| `1:9a` | [R] `$99:$00/v$00` oldManWithRupees |
| `1:9c` | [M] `$43:$80/v$00` syrup<br>[M] `$49:$80/v$00` syrupCucco |
| `1:9d` | [R] `$8a:$00/v$00` sunkenCityNpcs<br>[R] `$8a:$02/v$00` sunkenCityNpcs<br>[R] `$8a:$03/v$00` sunkenCityNpcs |
| `1:9e` | [R] `$30:$02/v$00` subrosian<br>[R] `$30:$03/v$00` subrosian |
| `1:9f` | [R] `$39:$00/v$00` miscNpcs<br>[R] `$39:$01/v$00` miscNpcs<br>[R] `$39:$02/v$00` miscNpcs<br>[R] `$39:$03/v$00` miscNpcs<br>[R] `$39:$04/v$00` miscNpcs |
| `1:a0` | [R] `$30:$0c/v$00` subrosian<br>[R] `$81:$00/v$00` subrosianShop<br>[R] `$81:$04/v$00` subrosianShop<br>[R] `$81:$0a/v$00` subrosianShop<br>[R] `$81:$0c/v$00` subrosianShop<br>[R] `$81:$0d/v$00` subrosianShop |
| `1:a1` | [R] `$30:$0d/v$00` subrosian<br>[R] `$6b:$19/v$00` miscellaneous1 |
| `1:a3` | [R] `$70:$00/v$00` holly<br>[R] `$db:$02/v$00` linkedSecredGivers |
| `1:a4` | [R] `$2c:$00/v$00` miscNpcs |
| `1:a6` | [R] `$47:$01/v$00` shopItem<br>[R] `$47:$03/v$00` shopItem<br>[R] `$47:$04/v$00` shopItem<br>[R] `$46:$00/v$00` shopkeeper |
| `1:a8` | [R] `$e1:$00/v$00` portalSpawner |
| `1:a9` | [R] `$30:$26/v$00` subrosian |
| `1:aa` | [R] `$95:$00/v$00` kingMoblin |
| `1:ab` | [R] `$e1:$00/v$00` portalSpawner<br>[R] `$6b:$17/v$00` miscellaneous1 |
| `1:ac` | [R] `$4c:$0a/v$00` miscStatusObjects<br>[R] `$4c:$0b/v$00` miscStatusObjects<br>[R] `$4c:$0d/v$00` miscStatusObjects<br>[R] `$4c:$0c/v$00` miscStatusObjects<br>[R] `$e6:$00/v$00` getRodOfSeasons |
| `1:ad` | [M] `$d5:$00/v$00` greatFairy |
| `1:af` | [M] `$47:$0e/v$00` shopItem<br>[M] `$47:$0f/v$00` shopItem<br>[M] `$47:$10/v$00` shopItem<br>[M] `$46:$02/v$00` shopkeeper<br>[R] `$37:$86/v$00` miscNpcs |
| `1:b0` | [M] `$47:$00/v$00` shopItem<br>[M] `$47:$02/v$00` shopItem<br>[M] `$47:$05/v$00` shopItem<br>[M] `$46:$01/v$00` shopkeeper |
| `1:b2` | [R] `$30:$12/v$00` subrosian<br>[R] `$30:$13/v$00` subrosian |
| `1:b3` | [R] `$29:$00/v$00` Mrs. Ruul<br>[R] `$b8:$00/v$00` ambi |
| `1:b4` | [R] `$5a:$00/v$00` blainoScript |
| `1:b5` | [R] `$6b:$00/v$00` miscellaneous1<br>[R] `$6b:$01/v$00` miscellaneous1<br>[R] `$6b:$04/v$00` miscellaneous1<br>[R] `$db:$01/v$00` linkedSecredGivers |
| `1:b6` | [R] `$8b:$00/v$00` sunkenCityNpcs<br>[R] `$8b:$01/v$00` sunkenCityNpcs<br>[R] `$cd:$00/v$00` linkedMasterDiver |
| `1:b9` | [R] `$ab:$01/v$00` moblinKeepScenes |
| `1:ba` | [M] `$cb:$00/v$00` linkedGameGhini |
| `4:01` | [R] `$6b:$1f/v$00` miscellaneous1 (side-view group `$6:01`) |
| `4:03` | [R] `$20:$01/v$00` dungeonScript |
| `4:04` | [R] `$12:$00/v$00` dungeonStuff |
| `4:05` | [R] `$13:$01/v$00` pushblockTrigger<br>[R] `$1e:$08/v$00` doorController<br>[R] `$1e:$0a/v$00` doorController<br>[R] `$1e:$0b/v$00` doorController |
| `4:06` | [R] `$c6:$00/v$00` herosCaveSwordChest |
| `4:07` | [R] `$13:$01/v$00` pushblockTrigger<br>[R] `$12:$04/v$00` dungeonStuff |
| `4:08` | [R] `$1e:$04/v$00` doorController |
| `4:09` | [R] `$6b:$20/v$00` miscellaneous1 |
| `4:0b` | [R] `$20:$00/v$00` dungeonScript<br>[R] `$7e:$00/v$00` minibossPortal<br>[R] `$1e:$0b/v$00` doorController<br>[R] `$1e:$0a/v$00` doorController |
| `4:0e` | [R] `$13:$01/v$00` pushblockTrigger<br>[R] `$1e:$0b/v$00` doorController |
| `4:0f` | [R] `$78:$01/v$00` switchTileToggler |
| `4:11` | [R] `$20:$02/v$00` dungeonScript |
| `4:12` | [R] `$20:$03/v$00` dungeonScript<br>[R] `$1e:$09/v$00` doorController<br>[R] `$1e:$0a/v$00` doorController |
| `4:13` | [R] `$7f:$00/v$00` essence |
| `4:14` | [R] `$12:$02/v$00` dungeonStuff |
| `4:15` | [R] `$1e:$0a/v$00` doorController<br>[R] `$1e:$15/v$00` doorController<br>[R] `$7e:$00/v$00` minibossPortal<br>[R] `$c7:$08/v$00` createObjectAtEachTileindex |
| `4:16` | [R] `$38:$00/v$00` miscNpcs |
| `4:19` | [R] `$1e:$08/v$00` doorController<br>[R] `$1e:$09/v$00` doorController<br>[R] `$12:$02/v$00` dungeonStuff |
| `4:1a` | [R] `$13:$01/v$00` pushblockTrigger<br>[R] `$1e:$08/v$00` doorController<br>[R] `$1e:$09/v$00` doorController<br>[R] `$1e:$0a/v$00` doorController |
| `4:1b` | [R] `$1e:$14/v$00` doorController<br>[R] `$12:$01/v$00` dungeonStuff<br>[R] `$1e:$0b/v$00` doorController<br>[R] `$c7:$08/v$00` createObjectAtEachTileindex |
| `4:1c` | [R] `$12:$00/v$00` dungeonStuff<br>[R] `$e2:$01/v$00` statueEyeball |
| `4:1f` | [R] `$7a:$00/v$00` roller<br>[R] `$7a:$00/v$00` roller |
| `4:20` | [R] `$7a:$02/v$00` roller<br>[R] `$7a:$01/v$00` roller |
| `4:21` | [R] `$7e:$00/v$00` minibossPortal<br>[R] `$20:$01/v$00` dungeonScript<br>[R] `$1e:$08/v$00` doorController<br>[R] `$1e:$09/v$00` doorController |
| `4:25` | [R] `$1e:$09/v$00` doorController<br>[R] `$c7:$04/v$00` createObjectAtEachTileindex |
| `4:26` | [R] `$7d:$00/v$00` spinner |
| `4:27` | [R] `$79:$05/v$00` movingPlatform<br>[R] `$79:$09/v$00` movingPlatform<br>[R] `$79:$15/v$00` movingPlatform<br>[R] `$79:$1b/v$00` movingPlatform |
| `4:28` | [R] `$79:$24/v$00` movingPlatform<br>[R] `$79:$2c/v$00` movingPlatform<br>[R] `$79:$34/v$00` movingPlatform |
| `4:29` | [R] `$20:$02/v$00` dungeonScript<br>[R] `$1e:$0b/v$00` doorController<br>[R] `$1e:$0a/v$00` doorController<br>[R] `$c7:$04/v$00` createObjectAtEachTileindex |
| `4:2a` | [R] `$12:$02/v$00` dungeonStuff<br>[R] `$c7:$04/v$00` createObjectAtEachTileindex |
| `4:2b` | [R] `$1e:$0b/v$00` doorController |
| `4:2c` | [R] `$7f:$00/v$00` essence |
| `4:2d` | [R] `$20:$00/v$00` dungeonScript |
| `4:2e` | [R] `$1d:$00/v$00` rupeeRoomRupees |
| `4:2f` | [R] `$1e:$09/v$00` doorController<br>[R] `$1e:$0a/v$00` doorController |
| `4:30` | [R] `$13:$01/v$00` pushblockTrigger<br>[R] `$1e:$09/v$00` doorController |
| `4:33` | [R] `$ce:$09/v$00` businessScrub<br>[R] `$dc:$0c/v$00` miscPuzzles |
| `4:34` | [R] `$12:$01/v$00` dungeonStuff<br>[R] `$1e:$0a/v$00` doorController |
| `4:36` | [R] `$13:$01/v$00` pushblockTrigger<br>[R] `$12:$02/v$00` dungeonStuff |
| `4:37` | [R] `$7a:$02/v$00` roller<br>[R] `$7a:$02/v$00` roller<br>[R] `$dc:$0c/v$00` miscPuzzles |
| `4:39` | [R] `$12:$00/v$00` dungeonStuff<br>[R] `$7e:$00/v$00` minibossPortal<br>[R] `$6b:$1d/v$00` miscellaneous1 |
| `4:3a` | [R] `$a1:$03/v$00` movingSidescrollPlatform |
| `4:3b` | [R] `$a1:$04/v$00` movingSidescrollPlatform<br>[R] `$a1:$05/v$00` movingSidescrollPlatform<br>[R] `$a1:$06/v$00` movingSidescrollPlatform |
| `4:3c` | [R] `$a1:$07/v$00` movingSidescrollPlatform |
| `4:3d` | [R] `$a1:$13/v$00` movingSidescrollPlatform<br>[R] `$a1:$14/v$00` movingSidescrollPlatform |
| `4:3e` | [R] `$7c:$00/v$00` trampoline |
| `4:3f` | [R] `$7c:$00/v$00` trampoline |
| `4:40` | [R] `$7f:$00/v$00` essence |
| `4:42` | [R] `$79:$09/v$00` movingPlatform |
| `4:43` | [R] `$7c:$00/v$00` trampoline<br>[R] `$20:$04/v$00` dungeonScript |
| `4:44` | [R] `$79:$01/v$00` movingPlatform |
| `4:45` | [R] `$1e:$06/v$00` doorController |
| `4:47` | [R] `$1e:$08/v$00` doorController |
| `4:48` | [R] `$1e:$09/v$00` doorController<br>[R] `$20:$02/v$00` dungeonScript<br>[R] `$7e:$00/v$00` minibossPortal |
| `4:49` | [R] `$20:$00/v$00` dungeonScript |
| `4:4b` | [R] `$12:$00/v$00` dungeonStuff<br>[R] `$e2:$01/v$00` statueEyeball<br>[R] `$7e:$00/v$00` minibossPortal |
| `4:4c` | [R] `$7a:$01/v$00` roller<br>[R] `$7a:$01/v$00` roller<br>[R] `$7a:$00/v$00` roller |
| `4:4e` | [R] `$7a:$00/v$00` roller<br>[R] `$7a:$01/v$00` roller<br>[R] `$7a:$01/v$00` roller<br>[R] `$7a:$00/v$00` roller |
| `4:50` | [R] `$12:$02/v$00` dungeonStuff |
| `4:52` | [R] `$79:$11/v$00` movingPlatform |
| `4:53` | [R] `$1e:$0a/v$00` doorController<br>[R] `$20:$03/v$00` dungeonScript |
| `4:54` | [R] `$12:$02/v$00` dungeonStuff |
| `4:58` | [R] `$1e:$07/v$00` doorController<br>[R] `$20:$01/v$00` dungeonScript |
| `4:5c` | [R] `$a1:$08/v$00` movingSidescrollPlatform<br>[R] `$a1:$09/v$00` movingSidescrollPlatform |
| `4:5d` | [R] `$a3:$00/v$00` disappearingSidescrollPlatform<br>[R] `$a3:$00/v$00` disappearingSidescrollPlatform<br>[R] `$a3:$00/v$00` disappearingSidescrollPlatform<br>[R] `$a3:$00/v$00` disappearingSidescrollPlatform<br>[R] `$a3:$01/v$00` disappearingSidescrollPlatform<br>[R] `$a3:$01/v$00` disappearingSidescrollPlatform<br>[R] `$a3:$01/v$00` disappearingSidescrollPlatform<br>[R] `$a3:$01/v$00` disappearingSidescrollPlatform<br>[R] `$a3:$02/v$00` disappearingSidescrollPlatform<br>[R] `$a3:$02/v$00` disappearingSidescrollPlatform<br>[R] `$a3:$02/v$00` disappearingSidescrollPlatform<br>[R] `$a3:$02/v$00` disappearingSidescrollPlatform |
| `4:5e` | [R] `$79:$05/v$00` movingPlatform |
| `4:5f` | [R] `$20:$04/v$00` dungeonScript<br>[R] `$1e:$0b/v$00` doorController<br>[R] `$1e:$09/v$00` doorController |
| `4:60` | [R] `$7f:$00/v$00` essence |
| `4:61` | [R] `$20:$07/v$00` dungeonScript |
| `4:63` | [R] `$ce:$0a/v$00` businessScrub |
| `4:64` | [R] `$20:$02/v$00` dungeonScript<br>[R] `$c7:$08/v$00` createObjectAtEachTileindex |
| `4:6a` | [R] `$1e:$08/v$00` doorController<br>[R] `$1e:$09/v$00` doorController<br>[R] `$1e:$0a/v$00` doorController<br>[R] `$20:$05/v$00` dungeonScript<br>[R] `$7e:$00/v$00` minibossPortal<br>[R] `$c7:$04/v$00` createObjectAtEachTileindex |
| `4:6b` | [R] `$38:$00/v$00` miscNpcs |
| `4:6c` | [R] `$20:$03/v$00` dungeonScript |
| `4:6e` | [R] `$1e:$08/v$00` doorController |
| `4:6f` | [R] `$78:$01/v$00` switchTileToggler |
| `4:70` | [R] `$78:$02/v$00` switchTileToggler<br>[R] `$78:$04/v$00` switchTileToggler |
| `4:73` | [R] `$c5:$00/v$00` d4HolesFloortrapRoom |
| `4:75` | [R] `$12:$01/v$00` dungeonStuff |
| `4:76` | [R] `$78:$08/v$00` switchTileToggler |
| `4:78` | [R] `$20:$00/v$00` dungeonScript |
| `4:79` | [R] `$1e:$0a/v$00` doorController |
| `4:7b` | [R] `$20:$06/v$00` dungeonScript |
| `4:7d` | [R] `$1e:$04/v$00` doorController |
| `4:7e` | [R] `$78:$10/v$00` switchTileToggler |
| `4:81` | [R] `$12:$00/v$00` dungeonStuff<br>[R] `$e2:$01/v$00` statueEyeball<br>[R] `$7e:$00/v$00` minibossPortal |
| `4:83` | [R] `$13:$01/v$00` pushblockTrigger<br>[R] `$12:$02/v$00` dungeonStuff |
| `4:84` | [R] `$a1:$0b/v$00` movingSidescrollPlatform<br>[R] `$a1:$0c/v$00` movingSidescrollPlatform |
| `4:87` | [R] `$a2:$00/v$00` movingSidescrollConveyor |
| `4:88` | [R] `$7f:$00/v$00` essence |
| `4:89` | [R] `$1e:$05/v$00` doorController |
| `4:8b` | [R] `$20:$00/v$00` dungeonScript<br>[R] `$a2:$01/v$00` movingSidescrollConveyor<br>[R] `$a2:$02/v$00` movingSidescrollConveyor |
| `4:8c` | [R] `$1e:$08/v$00` doorController<br>[R] `$1e:$0a/v$00` doorController<br>[R] `$20:$03/v$00` dungeonScript |
| `4:8f` | [R] `$12:$02/v$00` dungeonStuff |
| `4:91` | [R] `$62:$00/v$00` unicornsCave4ChestPuzzle |
| `4:92` | [R] `$1e:$0b/v$00` doorController |
| `4:93` | [R] `$1e:$06/v$00` doorController<br>[R] `$63:$00/v$00` unicornsCaveReverseMovingArmos |
| `4:95` | [R] `$1e:$0b/v$00` doorController<br>[R] `$1e:$09/v$00` doorController |
| `4:9a` | [R] `$1e:$04/v$00` doorController<br>[R] `$13:$01/v$00` pushblockTrigger<br>[R] `$20:$01/v$00` dungeonScript |
| `4:9c` | [R] `$1e:$04/v$00` doorController |
| `4:9e` | [R] `$1e:$0b/v$00` doorController |
| `4:9f` | [R] `$7b:$00/v$00` magnetSpinner |
| `4:a0` | [R] `$78:$01/v$00` switchTileToggler<br>[R] `$78:$02/v$00` switchTileToggler |
| `4:a2` | [R] `$1e:$08/v$00` doorController<br>[R] `$1e:$0b/v$00` doorController<br>[R] `$20:$02/v$00` dungeonScript<br>[R] `$7e:$00/v$00` minibossPortal |
| `4:a7` | [R] `$12:$00/v$00` dungeonStuff<br>[R] `$e2:$01/v$00` statueEyeball<br>[R] `$7e:$00/v$00` minibossPortal |
| `4:a9` | [R] `$a1:$0d/v$00` movingSidescrollPlatform<br>[R] `$a1:$0e/v$00` movingSidescrollPlatform |
| `4:aa` | [M] `$20:$01/v$00` dungeonScript |
| `4:ab` | [M] `$20:$00/v$00` dungeonScript |
| `4:ac` | [M] `$20:$02/v$00` dungeonScript |
| `4:ad` | [M] `$79:$00/v$00` movingPlatform<br>[M] `$79:$08/v$00` movingPlatform<br>[M] `$79:$18/v$00` movingPlatform<br>[M] `$79:$20/v$00` movingPlatform<br>[M] `$79:$28/v$00` movingPlatform<br>[M] `$79:$30/v$00` movingPlatform<br>[M] `$79:$38/v$00` movingPlatform |
| `4:ae` | [M] `$20:$0c/v$00` dungeonScript |
| `4:af` | [M] `$1e:$04/v$00` doorController |
| `4:b1` | [R] `$7d:$00/v$00` spinner |
| `4:b4` | [M] `$79:$40/v$00` movingPlatform<br>[M] `$79:$48/v$00` movingPlatform<br>[M] `$20:$04/v$00` dungeonScript<br>[M] `$7c:$00/v$00` trampoline<br>[M] `$c7:$08/v$00` createObjectAtEachTileindex |
| `4:b5` | [M] `$13:$01/v$00` pushblockTrigger<br>[M] `$1e:$09/v$00` doorController |
| `4:b6` | [M] `$1e:$07/v$00` doorController |
| `4:b7` | [M] `$1e:$10/v$00` doorController |
| `4:b8` | [M] `$1e:$10/v$00` doorController |
| `4:ba` | [M] `$12:$00/v$00` dungeonStuff<br>[M] `$e2:$01/v$00` statueEyeball<br>[M] `$7e:$00/v$00` minibossPortal |
| `4:bb` | [M] `$1d:$01/v$00` rupeeRoomRupees |
| `4:bd` | [M] `$1e:$07/v$00` doorController<br>[M] `$1e:$06/v$00` doorController<br>[M] `$20:$05/v$00` dungeonScript |
| `4:c0` | [M] `$20:$06/v$00` dungeonScript<br>[M] `$1e:$06/v$00` doorController |
| `4:c1` | [M] `$7c:$00/v$00` trampoline |
| `4:c2` | [M] `$7c:$00/v$00` trampoline |
| `4:c4` | [M] `$20:$0e/v$00` dungeonScript |
| `4:c5` | [M] `$20:$0d/v$00` dungeonScript |
| `4:c7` | [M] `$1e:$08/v$00` doorController |
| `4:c8` | [M] `$20:$07/v$00` dungeonScript<br>[M] `$7e:$00/v$00` minibossPortal<br>[M] `$1e:$09/v$00` doorController<br>[M] `$1e:$0a/v$00` doorController |
| `4:ca` | [M] `$1e:$06/v$00` doorController |
| `4:cd` | [M] `$20:$08/v$00` dungeonScript |
| `4:ce` | [M] `$13:$01/v$00` pushblockTrigger<br>[M] `$1e:$08/v$00` doorController |
| `4:cf` | [M] `$1e:$10/v$00` doorController |
| `4:d0` | [M] `$1e:$0b/v$00` doorController |
| `4:d1` | [M] `$20:$09/v$00` dungeonScript<br>[M] `$1e:$06/v$00` doorController |
| `4:d2` | [M] `$1e:$0b/v$00` doorController |
| `4:d3` | [M] `$7c:$00/v$00` trampoline |
| `4:d5` | [M] `$1e:$0a/v$00` doorController<br>[M] `$20:$0b/v$00` dungeonScript |
| `4:d6` | [M] `$20:$0a/v$00` dungeonScript |
| `4:e7` | [R] `$dc:$00/v$00` miscPuzzles |
| `4:e8` | [M] `$10:$00/v$00` farore<br>[M] `$1c:$00/v$00` faroresMemory |
| `4:ef` | [M] `$55:$00/v$00` subrosianAtD8<br>[M] `$55:$01/v$00` subrosianAtD8 |
| `4:f0` | [M] `$cc:$00/v$00` goldenCaveSubrosian |
| `4:f4` | [R] `$1f:$0b/v$00` specialWarp |
| `4:f5` | [R] `$1f:$0c/v$00` specialWarp |
| `4:f8` | [M] `$5b:$80/v$00` lostWoodsDekuScrub |
| `4:fa` | [M] `$90:$04/v$00` jewelHelper |
| `4:fb` | [M] `$90:$05/v$00` jewelHelper |
| `5:01` | [R] `$99:$00/v$00` oldManWithRupees |
| `5:02` | [R] `$99:$01/v$00` oldManWithRupees |
| `5:03` | [R] `$99:$02/v$00` oldManWithRupees |
| `5:04` | [R] `$99:$03/v$00` oldManWithRupees |
| `5:05` | [R] `$99:$04/v$00` oldManWithRupees |
| `5:06` | [R] `$99:$05/v$00` oldManWithRupees |
| `5:07` | [R] `$99:$06/v$00` oldManWithRupees |
| `5:08` | [R] `$99:$07/v$00` oldManWithRupees |
| `5:0b` | [R] `$d6:$00/v$00` dekuScrub |
| `5:0c` | [R] `$d6:$02/v$00` dekuScrub |
| `5:0d` | [R] `$1f:$07/v$00` specialWarp<br>[R] `$d6:$01/v$00` dekuScrub |
| `5:0e` | [R] `$79:$08/v$00` movingPlatform<br>[R] `$79:$10/v$00` movingPlatform<br>[R] `$79:$08/v$00` movingPlatform |
| `5:0f` | [R] `$ca:$00/v$00` troy |
| `5:11` | [M] `$dd:$00/v$00` goldenBeastOldMan |
| `5:12` | [R] `$90:$06/v$00` jewelHelper<br>[R] `$90:$07/v$00` jewelHelper |
| `5:20` | [M] `$e1:$01/v$00` portalSpawner<br>[M] `$7b:$00/v$00` magnetSpinner<br>[M] `$7b:$00/v$00` magnetSpinner<br>[M] `$7b:$00/v$00` magnetSpinner<br>[M] `$7b:$00/v$00` magnetSpinner<br>[M] `$7b:$00/v$00` magnetSpinner<br>[M] `$7b:$00/v$00` magnetSpinner |
| `5:21` | [M] `$7b:$00/v$00` magnetSpinner<br>[M] `$7b:$00/v$00` magnetSpinner<br>[M] `$7b:$00/v$00` magnetSpinner<br>[M] `$7b:$00/v$00` magnetSpinner |
| `5:22` | [M] `$20:$05/v$00` dungeonScript<br>[M] `$dc:$07/v$00` miscPuzzles |
| `5:23` | [M] `$dc:$06/v$00` miscPuzzles |
| `5:24` | [M] `$dc:$0f/v$00` miscPuzzles<br>[M] `$dc:$04/v$00` miscPuzzles<br>[M] `$7e:$02/v$00` minibossPortal<br>[M] `$e1:$01/v$00` portalSpawner |
| `5:25` | [M] `$20:$04/v$00` dungeonScript<br>[M] `$1e:$07/v$00` doorController |
| `5:26` | [M] `$dc:$03/v$00` miscPuzzles<br>[M] `$1e:$04/v$00` doorController<br>[M] `$e1:$01/v$00` portalSpawner |
| `5:27` | [M] `$dc:$09/v$00` miscPuzzles<br>[M] `$dc:$08/v$00` miscPuzzles<br>[M] `$e4:$00/v$00` linkedHerosCaveOldMan |
| `5:28` | [M] `$20:$06/v$00` dungeonScript<br>[M] `$dc:$04/v$00` miscPuzzles<br>[M] `$7e:$02/v$00` minibossPortal<br>[M] `$e1:$01/v$00` portalSpawner<br>[M] `$c7:$08/v$00` createObjectAtEachTileindex |
| `5:29` | [M] `$e1:$01/v$00` portalSpawner<br>[M] `$20:$02/v$00` dungeonScript<br>[M] `$c7:$08/v$00` createObjectAtEachTileindex |
| `5:2a` | [M] `$12:$01/v$00` dungeonStuff |
| `5:2b` | [M] `$1e:$15/v$00` doorController<br>[M] `$c7:$08/v$00` createObjectAtEachTileindex |
| `5:2c` | [M] `$dc:$0d/v$00` miscPuzzles<br>[M] `$dc:$03/v$00` miscPuzzles<br>[M] `$1e:$05/v$00` doorController |
| `5:2d` | [M] `$dc:$03/v$00` miscPuzzles<br>[M] `$1e:$06/v$00` doorController<br>[M] `$7a:$01/v$00` roller<br>[M] `$7a:$01/v$00` roller |
| `5:2e` | [M] `$dc:$03/v$00` miscPuzzles<br>[M] `$1e:$05/v$00` doorController |
| `5:2f` | [M] `$20:$01/v$00` dungeonScript<br>[M] `$dc:$04/v$00` miscPuzzles<br>[M] `$7e:$02/v$00` minibossPortal<br>[M] `$e1:$01/v$00` portalSpawner<br>[M] `$7a:$01/v$00` roller |
| `5:30` | [M] `$12:$00/v$00` dungeonStuff<br>[M] `$7e:$01/v$00` minibossPortal<br>[R] `$38:$00/v$00` miscNpcs<br>[M] `$e2:$01/v$00` statueEyeball<br>[M] `$dc:$0a/v$00` miscPuzzles |
| `5:31` | [M] `$dc:$04/v$00` miscPuzzles<br>[M] `$7e:$02/v$00` minibossPortal<br>[M] `$e1:$01/v$00` portalSpawner<br>[M] `$dc:$05/v$00` miscPuzzles |
| `5:32` | [M] `$20:$00/v$00` dungeonScript |
| `5:33` | [M] `$e1:$01/v$00` portalSpawner<br>[M] `$e7:$00/v$00` loneZora |
| `5:34` | [M] `$dc:$04/v$00` miscPuzzles<br>[M] `$7e:$02/v$00` minibossPortal<br>[M] `$e1:$01/v$00` portalSpawner |
| `5:35` | [M] `$66:$00/v$00` explorersCrypt4ArmosButtonPuzzle |
| `5:37` | [M] `$20:$01/v$00` dungeonScript |
| `5:38` | [M] `$7c:$01/v$00` trampoline<br>[M] `$7c:$00/v$00` trampoline<br>[M] `$7b:$84/v$00` magnetSpinner<br>[M] `$7b:$84/v$00` magnetSpinner<br>[M] `$7b:$84/v$00` magnetSpinner<br>[M] `$7b:$84/v$00` magnetSpinner |
| `5:39` | [M] `$79:$05/v$00` movingPlatform |
| `5:3a` | [M] `$20:$00/v$00` dungeonScript |
| `5:3b` | [M] `$20:$0b/v$00` dungeonScript |
| `5:3c` | [M] `$79:$2b/v$00` movingPlatform |
| `5:3d` | [M] `$12:$01/v$00` dungeonStuff |
| `5:3e` | [M] `$6b:$23/v$00` miscellaneous1 |
| `5:3f` | [M] `$1e:$0a/v$00` doorController |
| `5:40` | [M] `$7b:$00/v$00` magnetSpinner<br>[M] `$7b:$00/v$00` magnetSpinner<br>[M] `$7b:$00/v$00` magnetSpinner<br>[M] `$79:$09/v$00` movingPlatform |
| `5:41` | [M] `$1e:$05/v$00` doorController |
| `5:42` | [M] `$20:$02/v$00` dungeonScript<br>[M] `$7e:$00/v$00` minibossPortal<br>[M] `$1e:$0b/v$00` doorController<br>[M] `$1e:$09/v$00` doorController<br>[M] `$c7:$04/v$00` createObjectAtEachTileindex |
| `5:44` | [M] `$79:$13/v$00` movingPlatform |
| `5:45` | [M] `$20:$0c/v$00` dungeonScript<br>[M] `$20:$0e/v$00` dungeonScript |
| `5:46` | [M] `$1e:$06/v$00` doorController<br>[M] `$20:$05/v$00` dungeonScript |
| `5:47` | [M] `$20:$06/v$00` dungeonScript<br>[M] `$79:$1b/v$00` movingPlatform |
| `5:48` | [M] `$12:$02/v$00` dungeonStuff |
| `5:49` | [M] `$1e:$08/v$00` doorController<br>[M] `$7c:$00/v$00` trampoline |
| `5:4b` | [M] `$1e:$04/v$00` doorController<br>[M] `$6b:$24/v$00` miscellaneous1 |
| `5:4c` | [M] `$20:$0a/v$00` dungeonScript |
| `5:4d` | [M] `$7c:$00/v$00` trampoline |
| `5:4e` | [M] `$20:$08/v$00` dungeonScript<br>[M] `$c7:$04/v$00` createObjectAtEachTileindex |
| `5:4f` | [M] `$7f:$00/v$00` essence |
| `5:50` | [M] `$20:$03/v$00` dungeonScript<br>[M] `$1e:$09/v$00` doorController<br>[M] `$1e:$0b/v$00` doorController |
| `5:52` | [M] `$20:$0d/v$00` dungeonScript |
| `5:53` | [M] `$20:$09/v$00` dungeonScript<br>[M] `$7a:$01/v$00` roller<br>[M] `$7a:$00/v$00` roller<br>[M] `$7a:$00/v$00` roller<br>[M] `$7a:$00/v$00` roller |
| `5:54` | [M] `$12:$02/v$00` dungeonStuff |
| `5:56` | [M] `$20:$07/v$00` dungeonScript<br>[M] `$c7:$04/v$00` createObjectAtEachTileindex |
| `5:57` | [M] `$79:$25/v$00` movingPlatform |
| `5:5a` | [M] `$12:$02/v$00` dungeonStuff |
| `5:5b` | [M] `$12:$00/v$00` dungeonStuff<br>[M] `$e2:$01/v$00` statueEyeball<br>[M] `$7e:$00/v$00` minibossPortal |
| `5:5c` | [R] `$a1:$0f/v$00` movingSidescrollPlatform |
| `5:5f` | [M] `$7f:$00/v$00` essence |
| `5:61` | [M] `$a2:$03/v$00` movingSidescrollConveyor<br>[M] `$a2:$04/v$00` movingSidescrollConveyor |
| `5:64` | [M] `$1e:$0a/v$00` doorController<br>[M] `$1e:$08/v$00` doorController<br>[M] `$20:$08/v$00` dungeonScript |
| `5:65` | [M] `$69:$00/v$00` swordShieldMazeFreezingLavaEvent |
| `5:66` | [M] `$69:$00/v$00` swordShieldMazeFreezingLavaEvent |
| `5:6a` | [M] `$69:$00/v$00` swordShieldMazeFreezingLavaEvent |
| `5:6b` | [M] `$69:$00/v$00` swordShieldMazeFreezingLavaEvent |
| `5:6c` | [M] `$20:$04/v$00` dungeonScript |
| `5:6d` | [M] `$1e:$05/v$00` doorController |
| `5:6f` | [R] `$7d:$00/v$00` spinner |
| `5:71` | [M] `$20:$0a/v$00` dungeonScript |
| `5:72` | [M] `$1e:$0b/v$00` doorController<br>[M] `$1e:$08/v$00` doorController<br>[M] `$7e:$00/v$00` minibossPortal<br>[M] `$20:$07/v$00` dungeonScript<br>[M] `$c7:$04/v$00` createObjectAtEachTileindex |
| `5:73` | [M] `$20:$02/v$00` dungeonScript |
| `5:75` | [M] `$12:$01/v$00` dungeonStuff |
| `5:78` | [M] `$20:$09/v$00` dungeonScript |
| `5:7a` | [M] `$20:$00/v$00` dungeonScript |
| `5:7b` | [M] `$1e:$08/v$00` doorController |
| `5:7c` | [M] `$79:$15/v$00` movingPlatform<br>[M] `$79:$1d/v$00` movingPlatform<br>[M] `$1e:$0a/v$00` doorController<br>[M] `$1e:$06/v$00` doorController |
| `5:7d` | [M] `$20:$0b/v$00` dungeonScript |
| `5:7e` | [M] `$78:$01/v$00` switchTileToggler<br>[M] `$20:$05/v$00` dungeonScript |
| `5:7f` | [M] `$67:$00/v$00` swordShieldMazeArmosPatternPuzzle<br>[M] `$20:$05/v$00` dungeonScript |
| `5:80` | [M] `$1e:$08/v$00` doorController<br>[M] `$1e:$08/v$00` doorController |
| `5:82` | [M] `$20:$03/v$00` dungeonScript |
| `5:84` | [M] `$68:$00/v$00` swordShieldMazeGrabbableIce<br>[M] `$68:$00/v$00` swordShieldMazeGrabbableIce<br>[M] `$68:$00/v$00` swordShieldMazeGrabbableIce |
| `5:86` | [M] `$20:$06/v$00` dungeonScript |
| `5:87` | [M] `$12:$00/v$00` dungeonStuff<br>[M] `$e2:$01/v$00` statueEyeball<br>[M] `$7e:$00/v$00` minibossPortal |
| `5:88` | [M] `$20:$05/v$00` dungeonScript |
| `5:89` | [M] `$20:$05/v$00` dungeonScript |
| `5:8e` | [M] `$20:$01/v$00` dungeonScript |
| `5:91` | [M] `$1e:$12/v$00` doorController (room flag `$80` clear) |
| `5:93` | [M] `$20:$00/v$00` dungeonScript |
| `5:94` | [M] `$20:$00/v$00` dungeonScript |
| `5:95` | [M] `$20:$00/v$00` dungeonScript |
| `5:96` | [M] `$1e:$09/v$00` doorController |
| `5:97` | [M] `$12:$00/v$00` dungeonStuff<br>[M] `$20:$01/v$00` dungeonScript |
| `5:98` | [M] `$1e:$0b/v$00` doorController |
| `5:9a` | [M] `$44:$00/v$00` zelda<br>[M] `$da:$00/v$00` zeldaApproachTrigger<br>[M] `$b0:$08/v$00` twinrovaFlame<br>[M] `$b0:$09/v$00` twinrovaFlame<br>[M] `$b0:$0a/v$00` twinrovaFlame |
| `5:9b` | [M] `$e2:$01/v$00` statueEyeball<br>[M] `$6b:$08/v$00` miscellaneous1 |
| `5:9c` | [M] `$e2:$03/v$00` statueEyeball |
| `5:9d` | [M] `$b5:$00/v$00` finalDungeonEnergy<br>[M] `$e1:$01/v$00` portalSpawner |
| `5:b2` | [R] `$6b:$0a/v$00` miscellaneous1 |
| `5:b3` | [M] `$d5:$01/v$00` greatFairy |
| `5:b6` | [R] `$45:$00/v$00` talon |
| `5:bb` | [R] `$79:$05/v$00` movingPlatform<br>[R] `$6b:$0d/v$00` miscellaneous1 |
| `5:bc` | [R] `$1f:$05/v$00` specialWarp<br>[R] `$6b:$0e/v$00` miscellaneous1 |
| `5:bd` | [R] `$1f:$06/v$00` specialWarp<br>[R] `$8d:$00/v$00` sunkenCityNpcs<br>[R] `$8d:$01/v$00` sunkenCityNpcs<br>[R] `$8d:$02/v$00` sunkenCityNpcs<br>[R] `$8d:$03/v$00` sunkenCityNpcs |
| `5:c5` | [R] `$3b:$16/v$00` goron |
| `5:c7` | [R] `$6b:$0a/v$00` miscellaneous1 |
| `5:c8` | [R] `$3b:$14/v$00` goron<br>[R] `$3b:$15/v$00` goron<br>[R] `$3b:$07/v$00` goron |
| `5:c9` | [R] `$3b:$20/v$00` goron<br>[R] `$3b:$11/v$00` goron<br>[R] `$3b:$02/v$00` goron<br>[R] `$3b:$13/v$00` goron |
| `5:cf` | [M] `$b1:$18/v$00` shipPiratian<br>[M] `$b1:$19/v$00` shipPiratian<br>[M] `$b1:$1a/v$00` shipPiratian |
| `5:d1` | [M] `$ce:$03/v$00` businessScrub |
| `5:d2` | [M] `$6b:$0c/v$00` miscellaneous1<br>[M] `$6b:$0f/v$00` miscellaneous1<br>[M] `$4d:$01/v$00` pirateSkull |
| `5:d4` | [R] `$b1:$12/v$00` shipPiratian<br>[R] `$b1:$13/v$00` shipPiratian<br>[R] `$b1:$14/v$00` shipPiratian<br>[R] `$b1:$15/v$00` shipPiratian<br>[R] `$b1:$16/v$00` shipPiratian |
| `5:e2` | [R] `$a1:$00/v$00` movingSidescrollPlatform<br>[R] `$a1:$01/v$00` movingSidescrollPlatform |
| `5:e3` | [R] `$6b:$19/v$00` miscellaneous1<br>[R] `$a1:$02/v$00` movingSidescrollPlatform |
| `5:e5` | [R] `$90:$01/v$00` jewelHelper |
| `5:e8` | [M] `$cd:$01/v$00` linkedMasterDiver |
| `5:ea` | [M] `$cd:$02/v$00` linkedMasterDiver |
| `5:f0` | [R] `$23:$30/v$00` seasonSpiritsScripts |
| `5:f2` | [R] `$23:$31/v$00` seasonSpiritsScripts |
| `5:f5` | [R] `$23:$01/v$00` seasonSpiritsScripts |
| `5:f8` | [R] `$23:$11/v$00` seasonSpiritsScripts |
| `5:fb` | [R] `$23:$21/v$00` seasonSpiritsScripts |

## Opening, frontend and special-object routes

| Source entry | Scope | Status |
| --- | --- | --- |
| `intro_titlescreen` | Title idle counter, prompt, shared RNG, Start fade, file-select handoff and attract restart | R |
| `fileSelectMode0-$05` | Standard name entry, message speed, file creation, copy and erase | R |
| Cutscene `$0d` | Standard pregame summons | R |
| Cutscene `$06` | Din dancing and capture | R |
| Cutscene `$07` | Din imprisoned by Onox | R |
| Cutscene `$0e` | Din and Onox after the Maku Seed, followed by the canopy return | R |
| Cutscene `$08` | Temple sinking and season changes | R |
| Cutscene `$15`, Link `$0a` source `$08` | Subrosia portal round trips `$0:9a ↔ $1:05` and `$0:b0 ↔ $1:57` | R |
| Link `$08:$01` | Dance and tornado | R |
| Link `$01` | Subrosian dance input, movement, spin and collapse | R |
| Link `$08:$02` | Collapsed wake-up | R |
| Link `$08:$08` | Walk to Zelda after the Moblin battle | R |
| Link `$08:$0a` | Pregame summons | R |
| Interaction `$a5:$09` | Din discovers Link | R |
| Interaction `$4e:$00-$07,$0b` | Standard troupe, dance and tornado | R |
| Interaction `$4f:$00-$04` | Standard imprisonment actors and effects | R |
| Interaction `$9d:$00-$01` | Standard Impa introduction and immediate repeat conversation | R |
| Interaction `$85:$00` | Nearby carnival music | R |
| Interaction `$88:$00-$01` | Castle lightning | R |
| Interaction `$77:$00-$01` | Temple scenery | R |
| Interaction `$86:$00-$04` | Temple explosions | R |
| Interaction `$9f:$00` | Opening, helper and companion-hover exclamation | R |
| Interaction `$05:$00` | Puff effect | R |
| Interaction `$08:$00` | Destruction debris | R |
| Special object `$0b` | North Horon glove handoff, mounting, punch, tornado, flute arrival and departures in Spool Swamp and Sunken City. Partial riding and hazards. | P |
| Special object `$0c` | Dimitri’s waiting, mounting, mouth, flute arrival, Sunken City rescue and west boundary. Gaps in carrying, hazards and transient states. | P |
| Special object `$0d` | Moosh’s waiting, mounting, stomp, flute arrival and Sunken City departure. Gaps in other scripted movement and transient states. | P |
| Special object `$0e` | Maple encounters and Lon Lon Egg trade; retained-state reconstruction unavailable. | R |

## Fidelity verification

| Scope | Verification status |
| --- | --- |
| Golden Subrosian `$30:$25` in `$1:$69` | `ValidateSeasonsGoldenSubrosianRom` stages room entry, linked status, Autumn Temple and Bomb Flower flags, game ID, choices and textbox closure. Both update schedules compare slot deletion, approach, sprite pixels, refusal, repeat prompts, all five Plen secret symbols, flag `$67`, control release and re-entry against Seasons. |
| Sign Ring `$30:$26` in `$3:$a9` | `ValidateSeasonsSignsRom` stages sign totals, room entry, textbox dismissal and slot pressure. It compares approach, first and repeat text, the fake reset, reward timing, control and re-entry against Seasons. `ValidateFakeResetMenuRom` checks menu pixels and sound requests against both ROMs with a direct menu fixture for Ages. |
| Furnace `$53:$01` and `$6b:$22` in `$3:$8e` | `ValidateSeasonsFurnaceRom` stages the temple flag, inventory, starting positions, text choices and dismissal, and full interaction and part pools. Both update schedules compare the approach, refusal, dance, sprite pixels, thrown ores, furnace tiles, explosion, RNG, sound requests, control release and Hard Ore pickup against Seasons. Re-entry includes the northward scroll from `$3:$9e` with both outgoing workers present. |
| Tarm gate `$90:$00`, jewels `$92:$00-$03` in `$0:63` | `ValidateSeasonsTarmJewelGateRom` compares all four consumed jewels, physical slots, coordinates, control, dialogue, counters, layout and solved re-entry with the native room. |
| Round Jewel `$8f:$00` in `$1:94` | `ValidateSeasonsRoundJewelRom` checks four and five Essences, state-zero latching, original dialogue and actor pixels, one reward, flags and re-entry. |
| Underwater `$90:$01` in `$7:e5` (canonical `$5:e5`) | The Seasons TAS covers the unlinked Pyramid Jewel spawn and pickup. The linked 100-rupee reward remains unverified. |
| Western Coast `$90:$03` and [buried Moldorm](../../external/oracles-disasm/object_code/seasons/parts/buriedMoldorm.s) `$2b:$00` in `$0:$f4` | `ValidateSeasonsJewelMoldormRom` stages spring, Slingshot shots from `$36` and lethal damage after the head emerges. It compares Ember and Mystery Seed hits, full pools, puff timing, tile pixels, sound requests, music, chest pickup and re-entry against Seasons. `ValidateSharedMoldormRom` checks that dungeon deaths leave `$cfc0` unchanged in both games. |
| Western Coast `$90:$02` in `$0:$e4` | `ValidateSeasonsJewelBridgeRom` stages spring, a Slingshot and Link at `$57` with enemies held. It compares a full part pool, Ember Seed contact, flag `$40`, flame and bridge pixels, tile timing, sound requests and solved re-entry against Seasons. `ValidateAgesOverworldTorchRom` stages a permanent torch in Ages group zero. `ValidateSharedSandCrabRom` compares the `$1a:$00` pairs in `$0:$e4/$e5` and Ages `$0:$b9`, including RNG, movement, sprite pixels and scroll initialization. |
| Rupee old man `$99` | `ValidateSeasonsOldManPlacementRom` stages entry to `$5:01` and `$1:9a`, an empty wallet and textbox closure. It compares both object streams, the position override, sprite pixels, the 300-rupee gift, HUD, sound requests, flag `$40` and control release against Seasons. `ValidateSeasonsOldManPaymentRom` stages exterior approaches, inventory, winter at `$0:28` and uncovered fee entrances. It burns the gift trees, enters `$5:01`, `$5:02` and `$5:04-$5:08`, compares dialogue and payments across wallet balances, and checks return visits. `ValidateSeasonsOldManCave` covers cancellation and re-entry at `$5:03`. |
| Biggoron `$52:$00` in `$0:$08` | `ValidateSeasonsBiggoronRom` walks north from `$0:$18` and compares scroll initialization and the first normal update. Both update schedules compare sprite and mouth pixels, missing soup, refusal, the Goron Vase, full interaction slots, postgame secret cancellation and acceptance, reward effects, sound requests, flags, control release and re-entry. Room fixtures stage inventory, flags, starting positions, text choices and dismissal, and the ROM secret menu result. |
| Ring Box Goron `$3b:$16` in `$5:$c5` | `ValidateSeasonsGoronRingBoxRom` stages room entry, inventory, choices and textbox closure. It walks Link to the Goron and compares both Biggoron states, refusal, missing and level 1–3 boxes, repeat dialogue and re-entry against Seasons. Both update schedules check sprite pixels, reward timing, item sound, flag `$40` and control release. With all interaction slots occupied, the flag is set without granting the upgrade. |
| Elder secret Goron `$3b:$07` in `$5:$c8` | `ValidateSeasonsGoronSecretRom` stages room entry, linked status, trade progress, game ID, choices and textbox closure. Both update schedules compare slot deletion, Link’s approach, sprite pixels, refusal, acceptance, repeat dialogue and re-entry against Seasons. The checks include flag `$6c`, secret index `$08`, all five displayed symbols, waits and control release. |
| Dragon Key keyhole `$6b:$03` in `$0:$0d` | `ValidateSeasonsDragonKeyholeRom` stages Link’s approach in all four seasons, plus wrong-key and full-slot cases in summer. It compares key motion, both waterfall scripts, flags, scroll timing, RNG, sound requests, the return warp and control release against Seasons. Pixel checks cover the doorway and the tile below it at `$0:$1d/$23` during the reveal and on re-entry. The US script shows `$cc` (yellow bricks in summer) before the summer layout restores the vine `$dd`. The return isolates Link from the season banner. `ValidateSharedBackgroundScrollLinkRom` stages Link state `$0e` and camera positions in both games. `ValidateSharedDarkRoomScrollRom` checks the shake reset against both ROMs. |
| Cave Talon `$45:$00` in `$5:$b6` | `ValidateSeasonsTalonRom` stages cave entry, inventory, textbox dismissal, choices and a full interaction pool. It walks Link to Talon and presses A. Both host schedules compare the missing-item hint, refusal, retry, trade, display removal, snore movement, sprite pixels, wake sound request, room flags, departure, control release and re-entry against Seasons. |
| Remote Maku `$22:$03` in `$0:$1d` | `ValidateSeasonsDancingDragonMakuRom` stages spring floor, Essence masks, linked status, audio channel state and textbox closure. It compares growth, room bit `$40`, map text, leaves, sparkles, sound requests, HUD fade, dialogue timing, control release and re-entry against Seasons. Mask `$17` updates growth without advice. Masks `$0f/$1f` select `TX_170b/1710` or linked `TX_1726/172b`. `ValidateSharedWarpData` checks destination resolution against both ROMs, including Seasons group `$2` growth offsets. The fourth Essence pickup and exit are outside this comparison. |
| Green Joy Ring cave `$5:$bb` and moving platforms in `$5:$0e` | `ValidateSeasonsGreenJoyRingRom` stages Link at the entrance and removes the Keese after allocation. It compares both rides, the one-shot button, ring drop, pickup, sprite pixels, sound requests, control release and re-entry with the Seasons ROM. A full interaction pool tests the producer’s retry. The three platforms in `$5:$0e` exercise the other two non-dungeon scripts. |
| Mature Gasha spots `$b6:$03` in Ages `$0:$7b` and `$b6:$0f` in Seasons `$0:$c8` | `ValidateSharedGashaNutRom` stages 40 kills and a full part pool, then frees slot 7. Both ROMs check `$17:$01` allocation and retry timing, nut pixels, a staged punch, invulnerable and vulnerable sword swings, and the spot’s movement and control locks through `TX_3501`. |
| Spring Banana `$6b:$21` in `$0:$0f` | `ValidateSeasonsBananaTreeRom` stages seasons, approaches, sword equipment, full pools and textbox closure. It compares northward entry from `$0:$1f`, fruit pixels, sword contact, pickup, sound requests, release and re-entry. `ValidateSharedGashaTreePartRom` uses a staged `$17:$00` part and Gasha Seed in both ROMs to compare rejected hits and the uncaught bounce. |
| `$0:$0c` and `$0:$1f` | `ValidateSeasonsFlyingRoosterRom` stages the Bracelet and approach positions. It compares pickup, A/B flaps, sprite pixels, sound requests, success, failure, return and full interaction slots against Seasons. Repeated A/B presses keep the lift active. Staged grab loss retains both locks. Native item cancellation unlocks the menu on the next interaction update and a successful retry unlocks transitions at takeoff. The port scrolls into `$0:$1c` while the ROM stages the destination and scroll phases for the fall helper. `ValidateScriptedFallRom` compares the fall and landing on staged floors in both games. |
| `$0:$1d`, `$0:$3d`, `$0:$4d`, `$4:$f4` and `$4:$f5` | `ValidateSeasonsUnderwaterPassagesRom` stages Flippers and water positions, then compares dive input, slot deletion, all five warp bytes, the fade and swimming in group `$7`. In `$1d`, Maku retires without an Essence and the dive warp stays at `$d340`. At `$7:$e1` it compares the upward exit timing and checks that the port reloads `$0:$4d` with the entrance armed. Destination enemies `$2c` remain unbound. |
| `$0:$1a` | `ValidateSeasonsDragonKeyRom` stages Link north of the pits, full slots, collection flags and textbox closure. It compares key allocation, pixels, pickup, both sound requests and control release against Seasons. `ValidateSeasonsMooshFloatTutorialRom` stages mounted Ricky and Moosh and compares `TX_2218` glyphs and voice, completion at Y `$49` and repeat entry. `ValidateSharedMooshShadowRom` compares Moosh’s alternating shadow, ground position, pixels and landing in both ROMs. Seasons uses a northward flight over the pits onto the uncollected key and checks that the key stays behind both sprites. Ages uses a cleared floor. |
| `$0:$2a` and `$0:$c2` | `ValidateSeasonsMooshStompTutorialRom` stages mounted Moosh and compares marker deletion, `TX_2217` glyphs and voice, charged stomp completion and repeat entry against the ROM. It checks refusal on foot and with mounted Ricky in `$2a`. The unbound `$d0:$02` shifts the port’s marker slot in `$c2`. |
| `$0:$2e` and `$0:$5a` | `ValidateWaterfallWarpsRom` stages mounted Dimitri and compares all three entrances, fades, cave exits and the forced scroll to `$0:$3e`. It checks on-foot refusal against both ROMs and stages a waterfall tile in Ages for the forced scroll. |
| `$0:$2f` | `ValidateSeasonsMtCuccoRom` stages story flags, inventory, Link’s approach and textbox closure. It compares the first scroll and normal updates from `$2e`, repeat dialogue, banana pixels and flight, both mounts, mounted re-entry, the merchant’s bush and shield prices against Seasons. `ValidateBusinessScrubSalesRom` checks the 50-rupee shield purchase and compares shared sales against both ROMs. |
| `$ce:$80` in `$0:$2f` | `ValidateBusinessScrubBushAllocationRom` compares a full interaction pool and one free slot against both ROMs. Staged `$9f` fillers expire after initialization. The full pool leaves the merchant available without a bush and writes six bytes to sound RAM. |
| `$5:$bc` | `ValidateMasterDiverPuzzleRom` stages floor approaches for statue pushes and compares sword probes against both ROMs. Seasons covers incomplete spins, four distinct hits, clinks, puff allocation and refusal, control release and re-entry with the reward flag clear or staged. The stair write notifies the room once on acceptance and never when the tile queue is full. |
| `$0:$4b` | `ValidateSharedMoblinFlagRom` compares flag pixels, timing, priority and the destruction check against both ROMs. Seasons also covers palette header `$57` and scrolling between `$4b` and `$4c`. |
| `$0:$4e` and `$0:$4f` | `ValidateSeasonsWaterfallTutorialRom` stages mounted Dimitri below each waterfall and compares `TX_2122`, the voice cue, upward movement, completion and repeat entry against the ROM. It stages companion slot values in `$4f` for the water and identity checks. |
| Natzu bridge `$6b:$11` in `$0:$56` | `ValidateSeasonsNatzuBridgeRom` stages the prairie layout, sword, starting position and RNG. It compares switch allocation, a full part pool, sword contact, flag `$40`, bridge timing, pixels, sounds, control release and companion layouts on re-entry. `ValidateSharedSwitchBridgeScrollRom` checks initialization with outgoing actors through the first normal updates in Seasons and Ages. |
| `$0:$5b`, `$3:$b8` and `$3:$b9` | `ValidateSeasonsKeepRom` checks the doorway and stairs from staged positions. After positioning Link near the first bomb, it compares bracelet pickup, movement and the return throw against the ROM at full health and with one HP staged before or after the next pickup delay is set. It checks the king’s `var2a` at bomb contact and the next enemy update. `ValidateKingMoblinBodyPublicationRom` checks the same handoff in Ages with a shortened fuse and an optional two-update freeze. With an extra bomb staged, Link picks it up and holds it through the final hit. The ROM and port both let it explode without damage or recoil during the collapse. The test also checks damage, recovery, wall explosions, warp bytes, escape actors, control release, six outdoor layouts before and after destruction, all three `$db` unlocks, sprites and the Tokay offer. |
| `$0:$5c` | `ValidateSeasonsMoblinKeepEntranceRom` checks entry conditions, the Great Moblin’s sprite, a full interaction pool and linked and unlinked toll dialogue on first and repeat visits. `ValidateSeasonsRickyNorthRom` checks riding south from `$4c` and `$5c` and returning north after the toll. |
| `$0:$5d` | `ValidateSeasonsSunkenCityCompanionsRom` compares staged riders, departure timing, farewell sprite silhouettes and Dimitri’s west exit warning. `ValidateSharedMountedPackArrivalRom` checks mounted coordinates after a room pack change against both ROMs. |
| `$0:$6d` and `$0:$6f` | `ValidateSeasonsSunkenCityRescueRom` compares the rest-house flag, temporary Dimitri preset, child sprites, bomb exchange, patrol, tutorial, mounted re-entry and the first dismount through the house warp request. It stages story flags, approaches and ROM textbox responses, then checks arrival on foot in `$3:$9f` in the port. |
| `$0:$6e` | `ValidateSeasonsDiveWarpRom` stages Flippers and two water positions. It compares the dive trigger, slot deletion, all five warp bytes, fade, fall into water in `$5:$12`, splash, swimming and the Gasha Seed chest override on repeat entry. |
| `$5:$12` | `ValidateSeasonsPyramidJewelRom` stages linked status, room flags and approach positions. It checks the Gasha Seed reward, Vire’s dialogue, animation pixels, sound and control timing, Pyramid Jewel collection and return with the chest opened or the jewel collected. A full pool blocks the first puff and both interaction handoffs. The replay checks counter wrap, same-update Vire initialization and the first available slot going to the jewel helper before the optional puff. The helper initializes on the next update. |
| `$0:$6f` and `$3:$aa` | `ValidateSeasonsMoblinHouseRom` stages the Keep flag, previous damage and exterior ignition. It compares the king’s dialogue, animated sprite pixels, Ember Seed fuse, explosions, debris, guard departures, all five trap warp bytes and repaired tiles. It checks the six background metatiles on entry and their removal for the trap. The doorway round trip uses staged Link positions. A graphical run also checks the combined sprite and background. `ValidateSharedForcedDeathRom` stages Link in state `$08` in both games. |
| `$0:$77` | `ValidateSeasonsZeldaRescueRom` stages the request and both enemy defeat orders. It compares enemy counts through a final sword hit, dialogue, Link’s walk animation, the Blue Joy Ring and return of control. |
| `$1:$0a` | `ValidateSeasonsBombFlowerDelivery` follows the Head Smelter’s delivery and stages the ROM Bomb Flower after the fade. It compares all three rock writes, collisions, refresh counts and the next script update with empty, nearly full and full tile queues. |
| `$6d` pursuit and `$6b:$09/$16` burial | `ValidateSeasonsStealingFeatherRom` continues the same save through the house, all six patrols and Feather recovery with live detectors, doorways, scrolls and shovel input. It stages cover, exit approaches, shovel equipment and textbox closure. `ValidateSeasonsBrothersChaseRom` stages each room’s incoming controller and compares both patterns, sprite pixels, timing, detection, restart, sounds, RNG, counters, digging and first and repeat rewards against Seasons. The alternate patrol runs with all part slots occupied. `ValidateSeasonsBrothersBranchesRom` checks duplicate refusal, zero or one free interaction slot, a wrong turn, flute input and placed ore. `ValidateBuriedTreasureRom` checks a staged buried Gasha Seed in both games. `ValidateNativeScriptCountersRom` checks `$d3` blocking and same-update continuation for bits 0 and 15 against both ROMs. It also checks that invalid operands fail at load time with the script source. |
| `$1:$52` and `$1:$53` | `ValidateSeasonsStealingFeatherRom` stages flags, Feather equipment, starting positions and textbox closure. It compares the flag reset, walking and jumping approaches, child slots, sprite pixels, Link’s toss, sound requests, inventory, checkpoints, control release and repeat entry. With zero to two free slots the script waits for a missing child. `ValidateNativeScriptCountersRom` checks both ROMs with staged counters and a grounded collision at the height boundary. |
| `$1:$b2` stream in `$3:$b2` | `ValidateSeasonsStrangeBrothersHouseRom` stages the doorway position and textbox closures. It compares the brothers’ slots, palettes, sprite pixels, jumps, dialogue, exit timing, control release and flagged re-entry against the ROM. A separate walk through the `$1:$52` door checks that the exterior reset permits a fresh scene. |
| `$1:$99` | `ValidateSeasonsIngoRom` stages inventory, starting positions, text choices, RNG seeds and a full interaction pool. It compares refusal, the trade, jump sound, sprite pixels, vase visibility on re-entry, airborne contact and both guard routes through control release. |
| `$3:$b6` | `ValidateSeasonsLinkedMasterDiverRom` compares the finished-game gate, sprite, secret dialogue, staircase and Swimmer’s Ring. It stages the cave return flag and outcome. |
| Dimitri mount interruption | `ValidateSharedGameplaySession` walks Link back to Dimitri, stages a grab during the jump and compares warp and screen-transition locks through landing against both ROMs. |
| Moving side-view platforms `$a1` | `ValidateSeasonsSidePlatformsRom` stages room entry and Link’s starting position. It compares both platforms in `$7:$e2` against the ROM through turns and re-entry, including rider movement and sprite pixels. It checks movement, waits and pixels in the full `$7:$e3` object stream and isolates platform rows in `$6:$5c/$84/$a9` and `$7:$5c`. `ValidateSeasonsPoisonMothRooms` checks placement counts in `$6:$3a-$3d`. |
| Static Gasha Seed `$6b:$19` | `ValidateSeasonsStaticGashaRom` stages entry to `$7:$e3`, walks left from the lower ladder area and stages textbox closure. It compares slot order, seed pixels, collection, the item flag, TX_004b, sound and control release against Seasons. It checks full slots, collected flags, re-entry and placement at the five other room roots. |
| Small volcano `$51` | `ValidateSeasonsSmallVolcanoRom` stages entry at all eight placements and checks the first launch with the full `$1:$42` room active. It isolates the volcano on re-entry and in `$1:$34` to compare shake timing, rumble, RNG, rock slots, launch pixels, movement, collision sizes, damage and deletion against Seasons. `$1:$30` covers a full part pool. `ValidateVolcanoTokayInteractionAdmissionRom` compares the Ages `$b2` child through falling rock targeting. |
| Dancing Dragon Dungeon rooms and puzzles | `ValidateSeasonsDancingDragonRooms` stages all 40 rooms and checks four updates. The entrance, keys, pots, hallway and Slingshot scenarios stage prerequisites and Link positions. `ValidateSeasonsDancingDragonStairsRom` compares the hidden stair script after staged enemy clearance. `ValidateSeasonsDancingDragonSlingshotRom` compares the first six updates of an Ember Seed shot. `ValidateSeasonsDancingDragonSlingshotPixelsRom` fires both Slingshot levels in all four directions in `$0:1d` and compares visibility, offsets, transparency and weapon colors against Seasons through removal. `ValidateBusinessScrubSalesRom` checks the 20-rupee Ember Seed sale at `$4:63` and compares shared sales against both ROMs. |
| Unicorn’s Cave rooms and puzzles | `ValidateSeasonsUnicornsCaveRooms` starts at `$4:a7` and stages four updates in each of 38 rooms. The `Keys`, `Chests` and `Puzzles` scenarios stage the entrance scroll mode, room entries, Link positions and the Darknut clear condition. They check the first scroll, key pickups, chest order, six reverse Armos pushes and magnet ball switch pressure. `GlovesRom` and `MagnetCrossingRom` compare item state, glove animation, Feather input during glove use and release, magnet ball motion and top-down and side-view crossings against Seasons. `MagnetHazardRom` stages a hole or water on either side of a tile boundary in `$4:89`, then compares glove release, coasting, deletion, the hazard effect and the saved position against Seasons. Re-entry checks the resulting position in the port. `IronMaskRom` isolates the first Iron Mask in `$4:9f` and compares glove pulls, early release, contact during flicker, mask pixels and deletion, and damage from the exposed enemy against Seasons. `MagunesuScrollRom` walks from `$4:94` to `$4:95` with four outgoing flame shooters. Two RNG seeds exercise both dodge outcomes. It compares all four Magunesu against Seasons through the scroll and two normal updates, including sprite pixels on the first scroll update. `DragonScrollRom` walks left from `$6:85` into `$6:84` with the outgoing Thwomps present. It compares all four emitters during the scroll and stages RNG for firing and refusal on return to normal updates. The rotating pole check runs in the port. |
| Unicorn’s Cave battles and return | `ValidateSeasonsUnicornsCaveSyger` and `ValidateSeasonsUnicornsCaveBoss` stage equipment, health and attack positions. The Syger check compares the drop and bounces against Seasons, including rendered pixels and draw callbacks during held poses. It checks the fixed jump target against the ROM operands. `ValidateSeasonsUnicornsCaveBossScrollRom` stages the boss key and walks north from `$4:90` into `$4:8c`. It compares the entrance sprites and slot handoff against Seasons, then stages a fixed target, shutter release and RNG seed for six hops, a dive and recovery. It checks sprite pixels, timing, priority, position and Godot draw callbacks. The glove fight checks spike ball and mini redraws. `ValidateSeasonsUnicornsCaveRewardsRom` compares both reward scripts against Seasons after staged enemy clearance. `ValidateSeasonsUnicornsCaveReturn` starts with four Essences, collects Nurturing Warmth and checks the linked and unlinked exits to `$0:8a`. The linked fixture dismisses dialogue on both sides and compares cutscene `$10` against Seasons through the `$03` return warp, including the room reload update, object clearing, actor positions and animation counters, palette timing, sampled background pixels and actor colors. The port check also walks Link away after the HUD returns. The [Seasons TAS](../../tools/tas_replay/README.md#github-actions-regression-gate) compares the unlinked route from `$4:a7` through Digdogger, the fifth Essence and the Maku Tree message outside. It checks animation counters and parameters for the eye, spike ball and minis plus priority while visible. Unreported object fields and natural dialogue duration remain unverified. |
| Side-view scroll between `$6:5c` and `$6:5d` | `ValidateSeasonsDancingDragonScrollRom` stages two camera heights and walks across both ways. It compares each update with Seasons, checks the ledge pixels at mid-scroll, verifies platform offsets for both rooms and checks Link on the first normal update. `ValidateScrollTimingRom` covers the shared camera reset in all four directions against Ages. |
| Miniboss room lighting in `$4:6a` | `ValidateSharedDarkRoomScrollRom` stages Agunima’s defeat to open the east shutter and walks in from `$4:6b` and back, including a return with one torch lit by an Ember Seed. It compares scroll phases, palette timing and floor pixels on both sides of the doorway with the Seasons fade sequence. Ages `$5:aa` to `$5:a8` and back covers the same checks and Ghini initialization. |
| Rolling spikes in `$4:80` | `ValidateSeasonsDancingDragonRollingSpikesRom` stages Link near the exits of `$4:82` and `$4:7c` and walks into `$4:80` with outgoing actors present. It compares all five segments’ visibility, animation IDs and positions against Seasons through the scroll and four normal updates. It also checks the hidden controllers, sprite pixels and incoming draw offsets. `ValidateSharedEnemyScrollOrderRom` covers enemy initialization in both games. |
| Dancing Dragon Dungeon encounters and return | `ValidateSeasonsDancingDragonBossSlotsRom` compares slot allocation for five updates. `ValidateSeasonsDancingDragonRewardsRom` stages enemy clearance and compares portal and heart scripts with Seasons. The miniboss and boss scenarios enter through adjacent rooms, stage inventory and attack positions, and use gameplay input for the fights. The boss route continues through Soothing Rain and the exit to Maku. `ValidateSeasonsDancingDragonReturn` covers both linked states. Continuous traversal and exact combat timing remain unverified. |
| Disappearing platforms in `$6:5d` | `ValidateSharedDisappearingPlatformsRom` compares all 12 placements and a three-platform Ages fixture. It checks a full cycle, sprite pixels, appearance sounds and Link's position through release on update 92. |
| Gohma's first phase in `$4:5f` | `ValidateSeasonsGohmaSwordRom` holds an open-eye frame and stages one HP on the eye. A level 1 sword swing crosses the eye and claw. The Seasons ROM comparison covers body deflection, weapon contact, sound requests, damage and invincibility with a fresh claw and a full interaction pool or a weakened claw and room for the spark. Resuming enemy updates checks the claw's final frame, the reset to 10 HP and the next update. |
| Gohma's second phase in `$4:5f` | `ValidateSeasonsGohmaGelsRom` stages claw loss before attack selection. The Seasons ROM first spawns a gel on update 44 during the 45-update `$01` hold. The comparison covers animation and spawn counters, launch movement, RNG draws, the five-gel cap, sound requests and a full enemy pool. It checks shadow timing and ground position for all four variants and follows one hopping gel through landing, rest and takeoff. Separate fixtures stage a wall to the right and a hole below the hopping gel. Both compare its position with the ROM on the single-axis bounce and subsequent updates. `ValidateSharedMooshShadowRom` compares the shared shadow pixels against both ROMs. |
| Exhaustive clean US ROM comparison | Unverified |
