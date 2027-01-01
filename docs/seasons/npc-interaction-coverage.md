# Seasons NPC and character interaction coverage

## Positioned and state-derived records

| Status | Records | Meaning |
| --- | --- | --- |
| **I** | 261 | Implemented for this record with a traced production path and named regression. |
| **P** | 2 | Partial; a native branch, dependency or verification is missing. |
| **D** | 0 | Deliberately suppressed in production. |
| **M** | 51 | No production route for this placement. |
| **Total** | **314** | 150 rooms and 273 unique ID/subid keys |

## Implementation classifications

| Classification | Positioned/state-derived rows | Family variants | Total |
| --- | ---: | ---: | ---: |
| Ordinary NPC adapter | 36 | 0 | 36 |
| Specialized native interaction | 216 | 72 | 288 |
| Event-owned actor | 11 | 0 | 11 |
| Deliberately unsupported | 0 | 0 | 0 |
| No production owner | 51 | 0 | 51 |
| **Total** | **314** | **72** | **386** |

## Bipin and Blossom family variants

| Room | Conditional variants | Actors | Status |
| --- | --- | --- | --- |
| `1:92` | 38 | Bipin `$28`, Blossom `$2b`, child `$35` | I |
| `1:93` | 34 | Bipin `$28`, Blossom `$2b`, child `$35` | I |

## Room inventory

| Room | Source records in placement order (`$id:$subid/v$var03`) |
| --- | --- |
| `0:08` | [I] `$52:$00/v$00` biggoron |
| `0:0c` | [I] `$8c:$00/v$00` flyingRooster (`ValidateSeasonsFlyingRoosterRom`) |
| `0:1f` | [I] `$8c:$01/v$00` flyingRooster (`ValidateSeasonsFlyingRoosterRom`) |
| `0:2f` | [I] `$ce:$06/v$00` businessScrub |
| `0:4d` | [I] `$36:$81/v$00` miscNpcs (ordinary)<br>[I] `$36:$82/v$00` miscNpcs (ordinary)<br>[I] `$36:$84/v$00` miscNpcs (ordinary) |
| `0:5b` | [I] `$db:$00/v$00` linkedSecredGivers (`ValidateSeasonsKeepRom`) |
| `0:5d` | [I] `$36:$80/v$00` miscNpcs (ordinary)<br>[I] `$36:$83/v$00` miscNpcs (ordinary)<br>[I] `$8b:$01/v$00` sunkenCityNpcs<br>[I] `$8b:$02/v$00` sunkenCityNpcs<br>[I] `$8b:$03/v$00` sunkenCityNpcs<br>[I] `$8b:$04/v$00` sunkenCityNpcs<br>[I] `$2e:$00/v$00` fickleGirl<br>[I] `$2e:$01/v$00` fickleGirl<br>[I] `$2e:$04/v$00` fickleGirl |
| `0:5e` | [I] `$3e:$30/v$00` miscBoyNpcs<br>[I] `$3e:$31/v$00` miscBoyNpcs<br>[I] `$3e:$32/v$00` miscBoyNpcs<br>[I] `$3e:$33/v$00` miscBoyNpcs<br>[I] `$3e:$34/v$00` miscBoyNpcs<br>[I] `$8a:$01/v$00` sunkenCityNpcs<br>[I] `$b8:$01/v$00` ambi |
| `0:6d` | [I] `$2e:$02/v$00` fickleGirl<br>[I] `$2e:$03/v$00` fickleGirl<br>[I] `$76:$00/v$00` sunkenCityBullies<br>[I] `$76:$01/v$00` sunkenCityBullies<br>[I] `$76:$02/v$00` sunkenCityBullies |
| `0:6e` | [I] `$3e:$31/v$00` miscBoyNpcs |
| `0:71` | [I] `$27:$02/v$00` sokra |
| `0:80` | [M] `$ce:$00/v$00` businessScrub |
| `0:90` | [M] `$73:$00/v$00` animalMoblinBullies<br>[M] `$73:$01/v$00` animalMoblinBullies<br>[M] `$73:$02/v$00` animalMoblinBullies |
| `0:92` | [M] `$73:$00/v$00` animalMoblinBullies<br>[M] `$73:$01/v$00` animalMoblinBullies<br>[M] `$73:$02/v$00` animalMoblinBullies |
| `0:98` | [I] `$4e:$00/v$00` dinDancingEvent (room flag $40 clear)<br>[I] `$4e:$01/v$00` dinDancingEvent (room flag $40 clear)<br>[I] `$4e:$02/v$00` dinDancingEvent (room flag $40 clear)<br>[I] `$4e:$03/v$00` dinDancingEvent (room flag $40 clear)<br>[I] `$4e:$04/v$00` dinDancingEvent (room flag $40 clear)<br>[I] `$4e:$05/v$00` dinDancingEvent (room flag $40 clear)<br>[I] `$4e:$06/v$00` dinDancingEvent (room flag $40 clear) |
| `0:9b` | [I] `$27:$01/v$00` sokra |
| `0:a7` | [I] `$a5:$09/v$00` din |
| `0:b6` | [I] `$9d:$00/v$00` impa<br>[P] `$9d:$04/v$00` impa (linked activation incomplete) |
| `0:b7` | [I] `$26:$00/v$00` mittensAndOwner<br>[I] `$26:$01/v$00` mittensAndOwner<br>[I] `$25:$00/v$00` mittensAndOwner<br>[I] `$25:$01/v$00` mittensAndOwner |
| `0:bf` | [M] `$4d:$00/v$00` pirateSkull |
| `0:c5` | [I] `$3c:$80/v$00` miscNpcs (ordinary)<br>[I] `$3e:$10/v$00` miscBoyNpcs |
| `0:c6` | [I] `$3e:$20/v$00` miscBoyNpcs<br>[I] `$2d:$80/v$00` miscNpcs (ordinary)<br>[I] `$2d:$86/v$00` miscNpcs (ordinary)<br>[I] `$37:$81/v$00` miscNpcs (ordinary)<br>[I] `$80:$02/v$00` fickleOldMan<br>[I] `$9d:$05/v$00` impa<br>[I] `$2a:$0b/v$00` bird |
| `0:d6` | [I] `$37:$80/v$00` miscNpcs (ordinary)<br>[I] `$2d:$81/v$00` miscNpcs (ordinary)<br>[I] `$2d:$83/v$00` miscNpcs (ordinary)<br>[I] `$2d:$85/v$00` miscNpcs (ordinary)<br>[I] `$3e:$04/v$00` miscBoyNpcs<br>[I] `$3e:$11/v$00` miscBoyNpcs<br>[I] `$a5:$08/v$00` din<br>[I] `$4e:$0a/v$00` dinDancingEvent |
| `0:d8` | [I] `$8a:$04/v$00` sunkenCityNpcs |
| `0:d9` | [I] `$2d:$84/v$00` miscNpcs (ordinary)<br>[I] `$37:$84/v$00` miscNpcs (ordinary) |
| `0:da` | [I] `$58:$00/v$00` guruguru<br>[I] `$bc:$04/v$00` bc_bd_be |
| `0:e2` | [I] `$b1:$10/v$00` shipPiratian |
| `0:e6` | [I] `$2d:$82/v$00` miscNpcs (ordinary) |
| `0:e7` | [I] `$3d:$80/v$00` miscNpcs (ordinary)<br>[I] `$d8:$00/v$00` linkedFountainLady |
| `0:e9` | [I] `$27:$00/v$00` sokra<br>[I] `$37:$83/v$00` miscNpcs (ordinary)<br>[I] `$80:$01/v$00` fickleOldMan<br>[I] `$3e:$00/v$00` miscBoyNpcs<br>[I] `$3e:$01/v$00` miscBoyNpcs<br>[I] `$3e:$03/v$00` miscBoyNpcs<br>[I] `$3e:$12/v$00` miscBoyNpcs<br>[I] `$3e:$13/v$00` miscBoyNpcs<br>[I] `$44:$07/v$00` zelda<br>[I] `$9d:$02/v$00` impa<br>[I] `$bc:$01/v$00` bc_bd_be<br>[I] `$be:$01/v$00` bc_bd_be<br>[I] `$bd:$01/v$00` bc_bd_be<br>[I] `$bc:$02/v$00` bc_bd_be<br>[I] `$be:$02/v$00` bc_bd_be<br>[I] `$bd:$02/v$00` bc_bd_be |
| `0:f2` | [I] `$b1:$11/v$00` shipPiratian |
| `0:f6` | [I] `$3e:$02/v$00` miscBoyNpcs |
| `0:f7` | [I] `$80:$00/v$00` fickleOldMan<br>[I] `$80:$03/v$00` fickleOldMan<br>[I] `$37:$85/v$00` miscNpcs (ordinary) |
| `0:f8` | [I] `$37:$82/v$00` miscNpcs (ordinary) |
| `0:fb` | [I] `$b8:$02/v$00` ambi |
| `0:fc` | [M] `$40:$0a/v$00` piratian |
| `1:03` | [I] `$30:$15/v$00` subrosian<br>[I] `$30:$16/v$00` subrosian |
| `1:05` | [I] `$30:$17/v$00` subrosian<br>[I] `$30:$18/v$00` subrosian |
| `1:06` | [I] `$33:$80/v$00` miscNpcs (ordinary)<br>[M] `$33:$81/v$00` miscNpcs<br>[M] `$33:$82/v$00` miscNpcs |
| `1:0a` | [I] `$53:$00/v$00` headSmelter<br>[I] `$30:$00/v$00` subrosian |
| `1:0b` | [I] `$87:$00/v$00` makuTree<br>[I] `$9d:$03/v$00` impa<br>[I] `$44:$08/v$00` zelda |
| `1:0c` | [I] `$87:$00/v$00` makuTree<br>[I] `$9d:$03/v$00` impa<br>[I] `$44:$08/v$00` zelda |
| `1:11` | [I] `$32:$01/v$00` subrosianWithBuckets |
| `1:14` | [I] `$33:$83/v$00` miscNpcs (ordinary)<br>[M] `$33:$84/v$00` miscNpcs<br>[M] `$33:$85/v$00` miscNpcs |
| `1:15` | [I] `$30:$19/v$00` subrosian |
| `1:17` | [I] `$32:$02/v$00` subrosianWithBuckets |
| `1:1a` | [I] `$32:$00/v$00` subrosianWithBuckets |
| `1:20` | [I] `$30:$1a/v$00` subrosian |
| `1:22` | [I] `$30:$1b/v$00` subrosian |
| `1:25` | [I] `$30:$1c/v$00` subrosian<br>[I] `$c8:$00/v$00` boomerangSubrosian<br>[I] `$32:$03/v$00` subrosianWithBuckets |
| `1:26` | [I] `$30:$1d/v$00` subrosian |
| `1:2b` | [I] `$87:$00/v$00` makuTree<br>[I] `$9d:$03/v$00` impa<br>[I] `$44:$08/v$00` zelda |
| `1:2c` | [I] `$87:$00/v$00` makuTree<br>[I] `$9d:$03/v$00` impa<br>[I] `$44:$08/v$00` zelda |
| `1:2d` | [I] `$87:$00/v$00` makuTree<br>[I] `$9d:$03/v$00` impa<br>[I] `$44:$08/v$00` zelda |
| `1:31` | [I] `$30:$1e/v$00` subrosian |
| `1:37` | [I] `$32:$04/v$00` subrosianWithBuckets |
| `1:41` | [I] `$30:$1f/v$00` subrosian |
| `1:42` | [I] `$30:$20/v$00` subrosian |
| `1:43` | [I] `$30:$0e/v$00` subrosian |
| `1:47` | [I] `$32:$05/v$00` subrosianWithBuckets |
| `1:52` | [I] `$30:$21/v$00` subrosian |
| `1:54` | [I] `$30:$0f/v$00` subrosian |
| `1:55` | [I] `$30:$22/v$00` subrosian |
| `1:56` | [I] `$30:$0a/v$00` subrosian<br>[I] `$30:$0b/v$00` subrosian |
| `1:5b` | [I] `$87:$00/v$00` makuTree<br>[I] `$9d:$03/v$00` impa<br>[I] `$44:$08/v$00` zelda |
| `1:5c` | [I] `$87:$00/v$00` makuTree<br>[I] `$9d:$03/v$00` impa<br>[I] `$44:$08/v$00` zelda |
| `1:5d` | [I] `$87:$00/v$00` makuTree<br>[I] `$9d:$03/v$00` impa<br>[I] `$44:$08/v$00` zelda |
| `1:5e` | [I] `$87:$00/v$00` makuTree |
| `1:65` | [I] `$30:$07/v$00` subrosian |
| `1:66` | [I] `$30:$08/v$00` subrosian |
| `1:67` | [I] `$30:$24/v$00` subrosian |
| `1:69` | [I] `$30:$25/v$00` subrosian (`ValidateSeasonsGoldenSubrosianRom`) |
| `1:72` | [I] `$40:$09/v$00` piratian |
| `1:74` | [M] `$41:$0b/v$00` piratian<br>[M] `$40:$0d/v$00` piratian<br>[M] `$40:$0e/v$00` piratian |
| `1:75` | [I] `$30:$09/v$00` subrosian |
| `1:76` | [I] `$30:$06/v$00` subrosian |
| `1:77` | [I] `$31:$00/v$00` datingRosaEvent |
| `1:7b` | [I] `$87:$00/v$00` makuTree<br>[I] `$9d:$03/v$00` impa<br>[I] `$44:$08/v$00` zelda |
| `1:80` | [M] `$2f:$80/v$00` miscNpcs |
| `1:82` | [I] `$9d:$01/v$00` impa<br>[I] `$44:$09/v$00` zelda |
| `1:83` | [I] `$3f:$80/v$00` miscNpcs |
| `1:84` | [I] `$2a:$08/v$00` bird<br>[I] `$2a:$09/v$00` bird<br>[I] `$2a:$06/v$00` bird<br>[I] `$2a:$07/v$00` bird<br>[I] `$2a:$04/v$00` bird<br>[I] `$2a:$05/v$00` bird<br>[I] `$2a:$02/v$00` bird<br>[I] `$2a:$03/v$00` bird<br>[I] `$2a:$00/v$00` bird<br>[I] `$2a:$01/v$00` bird |
| `1:85` | [I] `$c2:$00/v$00` mayorsHouseUnlinkedGirl<br>[I] `$24:$03/v$00` miscNpcs |
| `1:86` | [I] `$24:$00/v$00` miscNpcs |
| `1:88` | [M] `$cb:$03/v$00` linkedGameGhini |
| `1:8a` | [M] `$41:$00/v$00` piratian<br>[M] `$40:$01/v$00` piratian<br>[M] `$40:$02/v$00` piratian<br>[M] `$40:$03/v$00` piratian<br>[M] `$40:$04/v$00` piratian<br>[M] `$40:$05/v$00` piratian<br>[M] `$40:$06/v$00` piratian<br>[I] `$42:$01/v$00` pirateHouseSubrosian<br>[I] `$b8:$04/v$00` ambi |
| `1:8b` | [I] `$40:$07/v$00` piratian<br>[M] `$40:$08/v$00` piratian<br>[I] `$42:$00/v$00` pirateHouseSubrosian |
| `1:8e` | [I] `$53:$01/v$00` headSmelter (`ValidateSeasonsFurnaceRom`)<br>[I] `$30:$04/v$00` subrosian<br>[I] `$30:$05/v$00` subrosian |
| `1:8f` | [M] `$5c:$00/v$00` lavaSoupSubrosian |
| `1:91` | [I] `$89:$00/v$00` vasu<br>[P] `$89:$01/v$00` vasu (no-cable timeout)<br>[I] `$89:$06/v$00` vasu<br>[I] `$e5:$00/v$00` ringHelpBook<br>[I] `$e5:$01/v$00` ringHelpBook |
| `1:94` | [M] `$8f:$00/v$00` oldManWithJewel |
| `1:95` | [I] `$6a:$01/v$00` danceHallMinigame<br>[I] `$6a:$02/v$00` danceHallMinigame<br>[I] `$6a:$02/v$00` danceHallMinigame<br>[I] `$6a:$02/v$00` danceHallMinigame<br>[I] `$6a:$02/v$00` danceHallMinigame<br>[I] `$6a:$02/v$00` danceHallMinigame<br>[I] `$6a:$02/v$00` danceHallMinigame<br>[I] `$6a:$02/v$00` danceHallMinigame<br>[I] `$6a:$02/v$00` danceHallMinigame<br>[I] `$6a:$02/v$00` danceHallMinigame |
| `1:96` | [I] `$30:$23/v$00` subrosian |
| `1:97` | [M] `$34:$00/v$00` subrosianSmiths<br>[M] `$34:$01/v$00` subrosianSmiths<br>[M] `$a4:$00/v$00` subrosianSmithy |
| `1:99` | [M] `$57:$00/v$00` ingo |
| `1:9a` | [I] `$99:$00/v$00` oldManWithRupees |
| `1:9c` | [M] `$43:$80/v$00` syrup<br>[M] `$49:$80/v$00` syrupCucco |
| `1:9d` | [I] `$8a:$00/v$00` sunkenCityNpcs<br>[I] `$8a:$02/v$00` sunkenCityNpcs<br>[I] `$8a:$03/v$00` sunkenCityNpcs |
| `1:9e` | [I] `$30:$02/v$00` subrosian<br>[I] `$30:$03/v$00` subrosian |
| `1:9f` | [I] `$39:$00/v$00` miscNpcs (ordinary)<br>[I] `$39:$01/v$00` miscNpcs (ordinary)<br>[I] `$39:$02/v$00` miscNpcs (ordinary)<br>[I] `$39:$03/v$00` miscNpcs (ordinary)<br>[I] `$39:$04/v$00` miscNpcs (ordinary) |
| `1:a0` | [I] `$30:$0c/v$00` subrosian |
| `1:a1` | [I] `$30:$0d/v$00` subrosian |
| `1:a3` | [I] `$70:$00/v$00` holly<br>[I] `$db:$02/v$00` linkedSecredGivers (`ValidateSeasonsKeepRom`) |
| `1:a4` | [I] `$2c:$00/v$00` miscNpcs (ordinary) |
| `1:a6` | [I] `$46:$00/v$00` shopkeeper |
| `1:a9` | [I] `$30:$26/v$00` subrosian (`ValidateSeasonsSignsRom`) |
| `1:aa` | [I] `$95:$00/v$00` kingMoblin (`ValidateSeasonsMoblinHouseRom`) |
| `1:ad` | [M] `$d5:$00/v$00` greatFairy |
| `1:af` | [M] `$46:$02/v$00` shopkeeper<br>[I] `$37:$86/v$00` miscNpcs (ordinary) |
| `1:b0` | [M] `$46:$01/v$00` shopkeeper |
| `1:b2` | [I] `$30:$12/v$00` subrosian<br>[I] `$30:$13/v$00` subrosian (`ValidateSeasonsStrangeBrothersHouseRom`) |
| `1:b3` | [I] `$29:$00/v$00` Mrs. Ruul (ordinary)<br>[I] `$b8:$00/v$00` ambi |
| `1:b5` | [I] `$6b:$00/v$00` miscellaneous1<br>[I] `$db:$01/v$00` linkedSecredGivers (`ValidateSeasonsKeepRom`) |
| `1:b6` | [I] `$8b:$00/v$00` sunkenCityNpcs<br>[I] `$8b:$01/v$00` sunkenCityNpcs<br>[I] `$cd:$00/v$00` linkedMasterDiver |
| `1:ba` | [M] `$cb:$00/v$00` linkedGameGhini |
| `4:16` | [I] `$38:$00/v$00` miscNpcs (ordinary) |
| `4:33` | [I] `$ce:$09/v$00` businessScrub |
| `4:63` | [I] `$ce:$0a/v$00` businessScrub |
| `4:6b` | [I] `$38:$00/v$00` miscNpcs (ordinary) |
| `4:e8` | [M] `$10:$00/v$00` farore |
| `4:ef` | [M] `$55:$00/v$00` subrosianAtD8<br>[M] `$55:$01/v$00` subrosianAtD8 |
| `4:f0` | [M] `$cc:$00/v$00` goldenCaveSubrosian |
| `4:f8` | [M] `$5b:$80/v$00` lostWoodsDekuScrub |
| `5:01` | [I] `$99:$00/v$00` oldManWithRupees |
| `5:02` | [I] `$99:$01/v$00` oldManWithRupees |
| `5:03` | [I] `$99:$02/v$00` oldManWithRupees |
| `5:04` | [I] `$99:$03/v$00` oldManWithRupees |
| `5:05` | [I] `$99:$04/v$00` oldManWithRupees |
| `5:06` | [I] `$99:$05/v$00` oldManWithRupees |
| `5:07` | [I] `$99:$06/v$00` oldManWithRupees |
| `5:08` | [I] `$99:$07/v$00` oldManWithRupees |
| `5:0b` | [I] `$d6:$00/v$00` dekuScrub |
| `5:0c` | [I] `$d6:$02/v$00` dekuScrub |
| `5:0d` | [I] `$d6:$01/v$00` dekuScrub |
| `5:0f` | [I] `$ca:$00/v$00` troy |
| `5:11` | [M] `$dd:$00/v$00` goldenBeastOldMan |
| `5:27` | [M] `$e4:$00/v$00` linkedHerosCaveOldMan |
| `5:30` | [I] `$38:$00/v$00` miscNpcs (ordinary) |
| `5:33` | [M] `$e7:$00/v$00` loneZora |
| `5:9a` | [M] `$44:$00/v$00` zelda |
| `5:b3` | [M] `$d5:$01/v$00` greatFairy |
| `5:b6` | [I] `$45:$00/v$00` talon |
| `5:bd` | [I] `$8d:$00/v$00` sunkenCityNpcs<br>[I] `$8d:$01/v$00` sunkenCityNpcs<br>[I] `$8d:$02/v$00` sunkenCityNpcs<br>[I] `$8d:$03/v$00` sunkenCityNpcs |
| `5:c5` | [I] `$3b:$16/v$00` goron |
| `5:c8` | [I] `$3b:$14/v$00` goron<br>[I] `$3b:$15/v$00` goron<br>[I] `$3b:$07/v$00` goron |
| `5:c9` | [I] `$3b:$20/v$00` goron<br>[I] `$3b:$11/v$00` goron<br>[I] `$3b:$02/v$00` goron<br>[I] `$3b:$13/v$00` goron |
| `5:cf` | [M] `$b1:$18/v$00` shipPiratian |
| `5:d1` | [M] `$ce:$03/v$00` businessScrub |
| `5:d2` | [M] `$4d:$01/v$00` pirateSkull |
| `5:d4` | [I] `$b1:$12/v$00` shipPiratian<br>[I] `$b1:$13/v$00` shipPiratian<br>[I] `$b1:$14/v$00` shipPiratian<br>[I] `$b1:$15/v$00` shipPiratian<br>[I] `$b1:$16/v$00` shipPiratian |
