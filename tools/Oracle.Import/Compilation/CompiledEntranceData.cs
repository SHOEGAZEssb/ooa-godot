using Oracle.Core;
using System.Buffers.Binary;

namespace Oracle.Import;

internal static class CompiledEntranceData
{
    internal static RoomEntryCatalog Import(byte[] rom, Game game)
    {
        var (tilesetData, assignmentTable) = game switch
        {
            Game.Ages => (0x10f9c, 0x112d4),
            Game.Seasons => (0x10c84, 0x1133c),
            _ => throw new ArgumentOutOfRangeException(nameof(game)),
        };

        if (game == Game.Ages)
        {
            // Both vertical screen halves use the same leave-screen warp.
            // Pinned symbols: group0WarpSources ($04:75ae), group0WarpDestTable ($04:6f6b).
            if (!rom.AsSpan(0x135ae, 16).SequenceEqual(
                new byte[] { 4, 0x38, 6, 3, 8, 0x38, 6, 3, 1, 0x48, 7, 3, 2, 0x48, 7, 3 }) ||
                !rom.AsSpan(0x12f6b + 6 * 3, 6).SequenceEqual(new byte[] { 0x48, 0xff, 0xf3, 0x38, 0xff, 0x93 }))
                throw new InvalidDataException("Ages: unexpected Maku passage edge-warp records.");

            // Lynna City's left door reaches large room $4:04, entering from the bottom.
            // warpSource7706 ($04:7706) and group4WarpDestTable ($04:72dd).
            if (!rom.AsSpan(0x13706, 4).SequenceEqual(new byte[] { 0, 0x21, 0, 0x44 }) ||
                !rom.AsSpan(0x132dd, 3).SequenceEqual(new byte[] { 4, 0xff, 0x93 }) ||
                !rom.AsSpan(0x13ace + 6 * 4, 4).SequenceEqual(new byte[] { 4, 4, 0, 3 }) ||
                !rom.AsSpan(0x12f6b, 3).SequenceEqual(new byte[] { 0x48, 0x21, 1 }))
                throw new InvalidDataException("Ages: unexpected Maku Path doorway records.");

            // The upper Maku Road doorway returns to the present tree;
            // standing on the tree's floor doorway leads back to $0401.
            var presentStair = rom.AsSpan(0x13af6, 4);
            var presentTree = rom.AsSpan(0x12fdd, 3);
            var presentReturn = rom.AsSpan(0x136ee, 4);
            var presentDungeon = rom.AsSpan(0x132fb, 3);
            if (!presentStair.SequenceEqual(new byte[] { 0, 1, 0x26, 4 }) ||
                !presentTree.SequenceEqual(new byte[] { 0x38, 0x52, 1 }) ||
                !presentReturn.SequenceEqual(new byte[] { 0, 0x52, 0x0a, 0x44 }) ||
                !presentDungeon.SequenceEqual(new byte[] { 1, 7, 1 }))
                throw new InvalidDataException("Ages: unexpected north Maku Road doorway records.");

            // Past-tree stairs use the standard room warp records in both directions.
            var pastStair = rom.AsSpan(0x13af2, 4);
            var pastTree = rom.AsSpan(0x130a9, 3);
            var treeStair = rom.AsSpan(0x13732, 4);
            var dungeonStair = rom.AsSpan(0x132f8, 3);
            var facingOnStair = rom.AsSpan(0x14a96, 2);
            if (!pastStair.SequenceEqual(new byte[] { 0, 7, 0x1d, 0x14 }) ||
                !pastTree.SequenceEqual(new byte[] { 0x38, 0x52, 1 }) ||
                !treeStair.SequenceEqual(new byte[] { 0, 0x38, 9, 0x42 }) ||
                !dungeonStair.SequenceEqual(new byte[] { 7, 0x17, 1 }) ||
                !facingOnStair.SequenceEqual(new byte[] { 0x44, 3 }))
                throw new InvalidDataException("Ages: unexpected past Tree position warps.");
            var positionWarps = new TileWarpPlacement[]
            {
                new(4, presentStair[1], presentDungeon[1], 0, presentTree[0], presentTree[1], 2),
                new(0, presentTree[0], presentReturn[1], 4, presentDungeon[0], presentDungeon[1], 2),
                new(4, pastStair[1], dungeonStair[1], 1, pastTree[0], pastTree[1], 2),
                new(1, treeStair[1], pastTree[1], 4, dungeonStair[0], dungeonStair[1], facingOnStair[1]),
            };

            // The present Tree's state $04 selects mode 0, text $0503.
            // That mode checks A, updates the map hint and opens text on the same update.
            var presentTreeObjects = rom.AsSpan(0x49af8, 5);
            var adviceState = rom.AsSpan(0x2a7a2, 5);
            var adviceMode = rom.AsSpan(0x57149, 15);
            var adviceCall = rom.AsSpan(0x57082, 5);
            var advicePublish = rom.AsSpan(0x570a2, 16);
            if (!presentTreeObjects.SequenceEqual(Convert.FromHexString("f287004050")) ||
                !adviceState.SequenceEqual(Convert.FromHexString("0103001850")) ||
                !adviceMode.SequenceEqual(Convert.FromHexString("e17c70008d08089b9ee18270007151")) ||
                !adviceCall.SequenceEqual(Convert.FromHexString("cda2701810")) ||
                !advicePublish.SequenceEqual(Convert.FromHexString("622e7f86cdb2701e7d1a21e6c6d771c9")))
                throw new InvalidDataException("Ages: unexpected present Maku advice event.");
            var adviceText = (ushort)(0x0500 | adviceState[1]);
            var presentAdvice = new NpcTalkPlacement(0, presentTree[0], presentTreeObjects[3], presentTreeObjects[4],
                adviceMode[5], adviceMode[6], adviceText, Script: new SceneProgram(
                    new(SceneOp.ApplyEffect, Value: adviceState[1], Effect: SceneEffect.SetPresentMapAdvice), new(SceneOp.ShowText, Value: adviceText), new(SceneOp.End)));

            // The saved Sprout enters the ordinary animation/radii/dialogue script
            // after the rescue predicate has already been satisfied.
            var pastTreeObjects = rom.AsSpan(0x49f89, 10);
            var savedSproutScript = rom.AsSpan(0x337d1, 11);
            var savedSproutFlag = rom.AsSpan(0x337aa, 2);
            if (!pastTreeObjects.SequenceEqual(new byte[] { 0xf2, 0x88, 0, 0x28, 0x50, 0x6b, 0x15, 0x40, 0x84, 0xff }) ||
                !savedSproutFlag.SequenceEqual(new byte[] { 0xb5, 0x12 }) ||
                !savedSproutScript.SequenceEqual(new byte[] { 0x8f, 0, 0x8d, 8, 8, 0x9b, 0x9e, 0x98, 0xd5, 0x77, 0xd7 }))
                throw new InvalidDataException("Ages: unexpected saved Sprout NPC placement or script.");
            var savedSprout = new NpcTalkPlacement(1, pastTree[0], pastTreeObjects[3], pastTreeObjects[4],
                savedSproutScript[3], savedSproutScript[4], (ushort)(0x0500 | savedSproutScript[8]),
                RequiredStoryFlag: savedSproutFlag[1]);

            // The shared gate routine's two interleave stages use variant-specific
            // subtile data; straight publication reuses the same replacement rows.
            var gateSequence = ReadAgesGateSequence(rom, 1, 0x38, past: true);

            var southEdge = rom.AsSpan(0x13736, 8);
            var southDest = rom.AsSpan(0x1305b, 3);
            // Both native bottom halves use the same enter-from-top warp.
            if (!southEdge.SequenceEqual(new byte[] { 4, 0x38, 3, 0x13, 8, 0x38, 3, 0x13 }) ||
                !southDest.SequenceEqual(new byte[] { 0x48, 0xff, 0xf3 }))
                throw new InvalidDataException("Ages: unexpected southern past edge warp.");
            var southExit = new VerticalEdgeWarpPlacement(1, southEdge[1], ScreenEdge.Down, 1, southDest[0],
                0x50, 0xf0, gateSequence.CompletionFlag);
            var northEdge = rom.AsSpan(0x1373e, 8);
            var northDest = rom.AsSpan(0x1305e, 3);
            if (!northEdge.SequenceEqual(new byte[] { 1, 0x48, 4, 0x13, 2, 0x48, 4, 0x13 }) ||
                !northDest.SequenceEqual(new byte[] { 0x38, 0xff, 0x93 }))
                throw new InvalidDataException("Ages: unexpected northern past edge warp.");
            var northReturn = new VerticalEdgeWarpPlacement(1, northEdge[1], ScreenEdge.Up, 1, northDest[0],
                0x50, 0x80, 0);

            // The rescue scene replaces both placed actors with an ordinary enemy
            // of the type copied by the native object conversion helper.
            var rescueCast = rom.AsSpan(0x4b8a9, 10);
            var spawnEnemy = rom.AsSpan(0x57592, 9);
            if (!rescueCast.SequenceEqual(new byte[] { 0xf2, 0x96, 0, 0x30, 0x68, 0x96, 1, 0x30, 0x38, 0xff }) ||
                spawnEnemy[4] != 0x36 || spawnEnemy[5] != 0x20)
                throw new InvalidDataException("Ages: unexpected rescue actor conversion.");
            var rescueActors = new PositionedEnemyPlacement[2];
            for (var index = 0; index < rescueActors.Length; index++)
                rescueActors[index] = new(0x38, 0, spawnEnemy[5], 0, rescueCast[3 + index * 4], rescueCast[4 + index * 4]);
            var rescueBattle = rom.AsSpan(0x56c3c, 19);
            // Verify the wNumEnemies jump table, compact wait-20, showtext,
            // checknoenemies, and the second wait-20 before the clear line.
            if (!rescueBattle[..12].SequenceEqual(new byte[] { 0x87, 0xd1, 0xcd, 0x4b, 0x6c, 0x45, 0x6c, 0x3c, 0x6c, 0xf5, 0x98, 0x05 }) ||
                !rescueBattle[13..17].SequenceEqual(new byte[] { 0xd2, 0xf5, 0x98, 0x05 }))
                throw new InvalidDataException("Ages: unexpected rescue battle script.");
            var warning = (ushort)(rescueBattle[11] << 8 | rescueBattle[12]);
            var cleared = (ushort)(rescueBattle[16] << 8 | rescueBattle[17]);
            var rescueDialogue = new EncounterDialogueRecipe(warning, cleared, new SceneProgram(
                new(SceneOp.BranchOnEnemyCount, Value: 0, Target: 7),
                new(SceneOp.BranchOnEnemyCount, Value: 1, Target: 3),
                new(SceneOp.Jump, Target: 0),
                new(SceneOp.WaitFrames, Value: 20),
                new(SceneOp.ShowText, Value: warning),
                new(SceneOp.AwaitEnemyCount, Value: 0),
                new(SceneOp.WaitFrames, Value: 20),
                new(SceneOp.ShowText, Value: cleared),
                new(SceneOp.End)));
            var rescueEnd = rom.AsSpan(0x56c4e, 62);
            var rescuePath = rom.AsSpan(0x1b775, 7);
            if (!rescueEnd.SequenceEqual(Convert.FromHexString(
                    "f6bde0b20cf5e3c8f5e3c8f5e3c8f6e1b16b00f0d501d000f69805d3f68476010000b080776cf06c70f7b63f9805d691e7c6d6b612e0533ee08a6be4ffbe")) ||
                !rescuePath.SequenceEqual(new byte[] { 0, 0x38, 1, 0x50, 0, 0x38, 0xff }))
                throw new InvalidDataException("Ages: unexpected post-battle rescue script or walking preset.");
            var waypoints = new AxisWaypoint[3];
            for (var index = 0; index < waypoints.Length; index++)
                waypoints[index] = new(rescuePath[index * 2] == 1, rescuePath[index * 2 + 1]);
            // Compact waits and dispatch yields still elapse when sound is absent.
            var rescueAftermath = new EncounterAftermathRecipe(waypoints, new SceneProgram(
                new(SceneOp.AwaitSignal, Signal: SceneSignal.EncounterFinished),
                new(SceneOp.WaitFrames, Value: 29),
                new(SceneOp.ApplyEffect, Value: 1, Effect: SceneEffect.SetControlLock),
                new(SceneOp.Yield),
                new(SceneOp.WaitFrames, Value: 3 * (20 + 1) + 30),
                new(SceneOp.WalkAxisPath),
                new(SceneOp.ApplyEffect, Effect: SceneEffect.RestoreActorMovement),
                new(SceneOp.Yield),
                new(SceneOp.WaitFrames, Value: 30),
                new(SceneOp.ShowText, Value: (ushort)(rescueEnd[26] << 8 | rescueEnd[27])),
                new(SceneOp.WaitFrames, Value: 30),
                new(SceneOp.ApplyEffect, Effect: SceneEffect.StartRoomTileSequence),
                new(SceneOp.Yield),
                new(SceneOp.AwaitRoomFlags, Value: rescueEnd[35]),
                new(SceneOp.WaitFrames, Value: 39),
                new(SceneOp.ApplyEffect, Value: rescueEnd[43], Effect: SceneEffect.SetStoryFlag),
                new(SceneOp.ShowText, Value: (ushort)(rescueEnd[45] << 8 | rescueEnd[46])),
                new(SceneOp.ApplyEffect, Value: rescueEnd[46], Effect: SceneEffect.SetPastMapAdvice),
                new(SceneOp.ApplyEffect, Value: rescueEnd[52], Effect: SceneEffect.SetStoryFlag),
                new(SceneOp.ApplyEffect, Effect: SceneEffect.AdvancePastStoryStage),
                new(SceneOp.Yield),
                new(SceneOp.ApplyEffect, Effect: SceneEffect.SetControlLock),
                new(SceneOp.End)), rescueEnd[52]);
            var departureScript = rom.AsSpan(0x56c8c, 18);
            var departureProbe = rom.AsSpan(0x56ba4, 13);
            if (!departureScript.SequenceEqual(Convert.FromHexString("f0e0956bc7dbcd808c6c9805d49191cc0000")) ||
                !departureProbe.SequenceEqual(Convert.FromHexString("2ad622fe54d02c7ed614fe84c9")))
                throw new InvalidDataException("Ages: unexpected rescue departure script or bounds check.");
            // The final script loop waits for Link to leave the approach rectangle,
            // shows the farewell, then releases the host's transition interlock.
            var departure = new SceneProgram(
                new(SceneOp.AwaitSignal, Signal: SceneSignal.EncounterFinished),
                new(SceneOp.AwaitOutside, Bounds: new(departureProbe[9], departureProbe[2], departureProbe[11], departureProbe[4])),
                new(SceneOp.ShowText, Value: (ushort)(departureScript[11] << 8 | departureScript[12])),
                new(SceneOp.End));
            var openingCode = rom.AsSpan(0x56be7, 46);
            var sproutProducer = rom.AsSpan(0x337aa, 15);
            var jumpCode = rom.AsSpan(0x55191, 15);
            if (!openingCode.SequenceEqual(Convert.FromHexString("bde0b20c9191cc01e0846bf88405005828f1e752f991c0cf01d5c0cf02f6981202f691c0cf03d5c0cf04f69805d0")) ||
                !sproutProducer.SequenceEqual(Convert.FromHexString("b512d177846b0440508f028d0808d5")) ||
                !jumpCode.SequenceEqual(Convert.FromHexString("622e5436002336fe3e53c3980c0e30")))
                throw new InvalidDataException("Ages: unexpected rescue opening or jump script.");
            var challengeCode = rom.AsSpan(0x56c15, 39);
            if (!challengeCode.SequenceEqual(Convert.FromHexString(
                    "f6e42191c0cf05be8d0450dbbde176510091c0cf06d5c0cf08f6981203e3c8f791c0cf09d702be")))
                throw new InvalidDataException("Ages: unexpected rescue challenge or conversion script.");
            const byte puffDelay = 60;
            static SceneInstruction Cue(byte stage) => new(SceneOp.ApplyEffect, Value: stage, Effect: SceneEffect.PublishCue);
            var opening = new EncounterOpeningRecipe(new(0x5000, 0x2800), new((ushort)(openingCode[16] << 8), (ushort)(openingCode[15] << 8)),
                puffDelay, openingCode[19], openingCode[20], 0, unchecked((short)(jumpCode[7] << 8 | jumpCode[4])),
                jumpCode[14], new((ushort)(sproutProducer[8] << 8), (ushort)(sproutProducer[7] << 8)),
                challengeCode[9], challengeCode[10], 30, new SceneProgram(
                    new(SceneOp.WaitFrames, Value: puffDelay + 5),
                    Cue(1),
                    new(SceneOp.AwaitSignal, Signal: SceneSignal.FirstActorLanded),
                    Cue(2),
                    new(SceneOp.WaitFrames, Value: 31),
                    new(SceneOp.ShowText, Value: (ushort)(openingCode[31] << 8 | openingCode[32])),
                    new(SceneOp.WaitFrames, Value: 30),
                    Cue(3),
                    new(SceneOp.AwaitSignal, Signal: SceneSignal.SecondActorLanded),
                    Cue(4),
                    new(SceneOp.WaitFrames, Value: 32),
                    new(SceneOp.ShowText, Value: (ushort)(openingCode[44] << 8 | openingCode[45])),
                    new(SceneOp.WaitFrames, Value: 31),
                    Cue(5),
                    new(SceneOp.RequireSignal, Signal: SceneSignal.PlayerApproached),
                    Cue(6),
                    new(SceneOp.RequireSignal, Signal: SceneSignal.BothActorsReady),
                    Cue(7),
                    new(SceneOp.Yield),
                    Cue(8),
                    new(SceneOp.WaitFrames, Value: 31),
                    new(SceneOp.ShowText, Value: (ushort)(challengeCode[27] << 8 | challengeCode[28])),
                    new(SceneOp.WaitFrames, Value: 41),
                    Cue(9),
                    new(SceneOp.WaitFrames, Value: 2),
                    new(SceneOp.End)));
            var observerCode = rom.AsSpan(0x337b5, 33);
            if (!observerCode.SequenceEqual(Convert.FromHexString(
                    "8d0808d5c0cf09d70287d1cdce77c777be778f01f98f00f8d28f01f98f008d0808")))
                throw new InvalidDataException("Ages: unexpected post-handoff Sprout reaction script.");
            var observer = new EncounterObserverRecipe(observerCode[1], observerCode[2], 90, 60);
            var rescueEncounter = new ScriptedEncounter(1, 0x38, rescueActors, rescueDialogue, rescueAftermath, departure, opening, observer);

            // The dungeon00Layout column (pinned $01:4fce) admits the
            // four rooms of the rescued route, sharing one tileset.
            var roadAssignment = Assigned(4, MakuWalk.PathRoom);
            for (var room = MakuWalk.PathTopRoom; room <= MakuWalk.PathRoom; room++)
                if (rom[0x4fce + 0x0b + (room - 1) * 8] != room || Assigned(4, room) != roadAssignment)
                    throw new InvalidDataException("Ages: unexpected Maku Road dungeon column.");

            // The past room's producer is an actual $20:$02 slot, and its
            // script stops after creating the $0c rupee treasure variant.
            if (!rom.AsSpan(0x4a538, 6).SequenceEqual(new byte[] { 0xf2, 0x20, 2, 0x48, 0x88, 0xff }) ||
                !rom.AsSpan(0x30b84, 5).SequenceEqual(new byte[] { 0xcd, 0xdd, 0x28, 0x0c, 0 }) ||
                Assigned(4, 5) != 0x4b)
                throw new InvalidDataException("Ages: unexpected Maku Road Rupee producer or room tileset.");

            // Past Maku Road room $0409 owns both the block gate and stair
            // script, using the original past dungeon tileset.
            if (!rom.AsSpan(0x4a561 + 13, 8).SequenceEqual(new byte[] { 0x13, 1, 0x28, 0xa8, 0x20, 1, 0x18, 0xa8 }) ||
                !rom.AsSpan(0x30b78, 12).SequenceEqual(new byte[] { 0xcf, 0xf6, 0xd2, 0xe3, 0x4d, 0xb1, 0x80, 0xe2, 0xf4, 0xe8, 0x45, 0 }) ||
                Assigned(4, 9) != 0x35)
                throw new InvalidDataException("Ages: unexpected Maku Road pushblock stair producer.");

            // The side-view room's north edge leaves for group 4 selector 8.
            // Verify source, destination, and the $0605 stair landing record.
            if (!rom.AsSpan(0x13e0e, 4).SequenceEqual(new byte[] { 1, 5, 8, 0x43 }) ||
                !rom.AsSpan(0x132dd + 8 * 3, 3).SequenceEqual(new byte[] { 9, 0x1a, 4 }) ||
                !rom.AsSpan(0x1350e, 3).SequenceEqual(new byte[] { 5, 2, 0xf3 }))
                throw new InvalidDataException("Ages: unexpected Maku Road reward chamber warp records.");

            // Past Lynna Village uses the same native door and walk-in modes
            // as its present counterpart, but the original tables select $040d.
            if (!rom.AsSpan(0x13726, 4).SequenceEqual(new byte[] { 0, 0x48, 1, 0x44 }) ||
                !rom.AsSpan(0x132e0, 3).SequenceEqual(new byte[] { 0x0d, 0xff, 0x93 }) ||
                !rom.AsSpan(0x13aea, 4).SequenceEqual(new byte[] { 4, 0x0d, 0, 0x13 }) ||
                !rom.AsSpan(0x13052, 3).SequenceEqual(new byte[] { 0x48, 0x21, 1 }) ||
                rom[0x5031] != MakuWalk.PastPathRoom ||
                rom[0x5029] != 0x0c || rom[0x5021] != 0x0a || rom[0x5022] != 0x0b || rom[0x501a] != 0x08 ||
                Assigned(4, 0x0c) != Assigned(4, MakuWalk.PastPathRoom) ||
                Assigned(4, 0x0a) != Assigned(4, MakuWalk.PastPathRoom) ||
                Assigned(4, 0x0b) != Assigned(4, MakuWalk.PastPathRoom) ||
                Assigned(4, 0x08) != Assigned(4, MakuWalk.PastPathRoom))
                throw new InvalidDataException("Ages: unexpected past Maku Road doorway records.");

            // getAdjustedRoomGroup sets bit 1 for the layout-swap room flag.
            // checkMakuTreeSaved adds two to the selected tileset byte.
            var normal = Assigned(0, 0x38);
            var swapped = Assigned(2, 0x38);
            var floors = new byte[2 * DungeonFloor.CellCount];
            rom.AsSpan(0x4fce, DungeonFloor.CellCount).CopyTo(floors);
            rom.AsSpan(0x500e, DungeonFloor.CellCount).CopyTo(floors.AsSpan(DungeonFloor.CellCount));
            // The original room's trigger supplies the block coordinate;
            // its shutter interaction supplies the door tile. Read the
            // block's direction and replacements from the original tables.
            var roomObjects = rom.AsSpan(0x4a58f, 10);
            var doorTiles = rom.AsSpan(0x20828, 2);
            if (!roomObjects.SequenceEqual(new byte[] { 0xf2, 0x13, 1, 0x48, 0x78, 0x1e, 8, 7, 0, 0xff }) ||
                !doorTiles.SequenceEqual(new byte[] { 0xa0, 0x78 }))
                throw new InvalidDataException("Ages: unexpected block/shutter producer records.");

            // Five ordinary floor blocks share one movement interaction. The tile
            // parameter is directional unless bit 7 allows all four directions.
            var floorBlocks = new FloorBlockTile[5];
            for (var index = 0; index < floorBlocks.Length; index++)
            {
                var replacement = rom.AsSpan(0x20544 + index * 4, 4);
                var interaction = rom.AsSpan(0x183cf + index * 2, 2);
                var expected = (byte)(0x18 + index);
                if (replacement[0] != expected || replacement[3] != 1 || interaction[0] != expected ||
                    interaction[1] != (index == 4 ? 0x80 : index << 4))
                    throw new InvalidDataException("Ages: unexpected ordinary floor-block tile records.");
                var allowed = (interaction[1] & 0x80) != 0
                    ? DPad.Up | DPad.Right | DPad.Down | DPad.Left : BlockPushRule.Button((ScreenEdge)(interaction[1] >> 4));
                floorBlocks[index] = new FloorBlockTile(expected, allowed, replacement[1], replacement[2]);
            }
            var tile = floorBlocks[0];
            var push = new BlockPushRule((roomObjects[3] & 0xf0) | (roomObjects[4] >> 4), tile.Allowed, tile.Floor, tile.Settled);
            var shutter = new BlockShutterRule(0x0c, push, tile.Metatile, 0xa0, roomObjects[7], doorTiles[1], doorTiles[0]);
            // The object-pointer target supplies flags, enemy ID, then subtype.
            // $64 is the flags byte (three actors, solidity ignored), not the ID.
            var enemy = rom.AsSpan(0x48766, 5);
            if (!enemy.SequenceEqual(new byte[] { 0xf6, 0x64, 0x32, 0, 0xfe }))
                throw new InvalidDataException("Ages: unexpected Keese placement record.");
            var randomEnemy = new RandomEnemyRule(0x0a, enemy[1], enemy[2], enemy[3]);
            var gelEnemy = rom.AsSpan(0x4876b, 5);
            if (!gelEnemy.SequenceEqual(new byte[] { 0xf6, 0x60, 0x43, 0, 0xfe }))
                throw new InvalidDataException("Ages: unexpected Gel placement record.");
            var gels = new RandomEnemyRule(0x0b, gelEnemy[1], gelEnemy[2], gelEnemy[3]);
            // Dungeon non-solid exceptions: original kind pointer and key/value table.
            if (BinaryPrimitives.ReadUInt16LittleEndian(rom.AsSpan(0xb923, 2)) != 0x7932 || rom[0xb958] != 0)
                throw new InvalidDataException("Ages: unexpected enemy spawn filter table.");
            var blocked = new byte[19];
            for (var index = 0; index < blocked.Length; index++)
            {
                var entry = rom.AsSpan(0xb932 + index * 2, 2);
                if (entry[0] == 0 || entry[1] != 1)
                    throw new InvalidDataException("Ages: invalid enemy spawn filter entry.");
                blocked[index] = entry[0];
            }
            // Room objects reference the common enemy gate by direction; read both original controllers.
            var gelObjects = rom.AsSpan(0x4a582, 13);
            if (!gelObjects.SequenceEqual(new byte[] { 0xf2, 0x1e, 8, 7, 0, 0x1e, 0x0b, 0x50, 0, 0xf3, 0x6b, 0x47, 0xff }))
                throw new InvalidDataException("Ages: unexpected enemy-gated door objects.");
            var boneRoomObjects = rom.AsSpan(0x4a53e, 21);
            if (!boneRoomObjects.SequenceEqual(new byte[] { 0xf2, 0x1e, 0x0a, 0xa7, 0, 0x1e, 9, 0x8e, 0, 0x13, 1, 0x78, 0xa8,
                    0xdc, 7, 0x38, 0x48, 0xf3, 0x4c, 0x47, 0xff }))
                throw new InvalidDataException("Ages: unexpected Stalfos chamber object list.");
            // The common floor-heart spawner passes its treasure ID/subtype directly to createTreasure.
            var heartSpawner = rom.AsSpan(0x434b5, 20);
            if (!heartSpawner.SequenceEqual(new byte[] { 0xcd, 0x7d, 0x19, 0xe6, 0x20, 0xc2, 0x05, 0x3b, 1, 0, 0x2b,
                    0xcd, 0xd4, 0x27, 0xcd, 0x42, 0x22, 0xc3, 0x05, 0x3b }) ||
                !AgesTreasureData(rom, heartSpawner[10], heartSpawner[9]).SequenceEqual(new byte[] { 0x0a, 1, 0x17, 0x3a }))
                throw new InvalidDataException("Ages: unexpected floor heart treasure producer.");
            var groundHeart = new GroundTreasurePlacement(4, 6, boneRoomObjects[15], boneRoomObjects[16],
                heartSpawner[10], heartSpawner[9]);
            var boneGate = new BlockGatePlacement(6, (byte)((boneRoomObjects[11] & 0xf0) | (boneRoomObjects[12] >> 4)), boneRoomObjects[10]);
            var enemyShutters = new ShutterPlacement[4];
            for (var index = 0; index < enemyShutters.Length; index++)
            {
                var room = index < 2 ? (byte)0x0b : (byte)6;
                var objects = index < 2 ? gelObjects : boneRoomObjects;
                var at = (index & 1) * 4;
                var subtype = objects[2 + at];
                var edge = (ScreenEdge)(subtype - 8);
                var doorTile = objects[3 + at];
                var palette = rom.AsSpan(0x20828 + (subtype - 8) * 2, 2);
                var script = rom.AsSpan(0x306fe + (subtype - 8) * 10, 5);
                if (palette[0] != 0xa0 || palette[1] != 0x78 + (int)edge ||
                    script[0] != 0x8d || script[3] != 0x89 || script[4] != 0x10 + (int)edge * 2)
                    throw new InvalidDataException("Ages: unexpected directional shutter tile replacements.");
                enemyShutters[index] = new(room, doorTile, edge, palette[1], palette[0], script[1], script[2]);
            }
            var positions = rom.AsSpan(0x4874c, 11);
            if (positions[0] != 0xf7 || positions[^1] != 0xfe)
                throw new InvalidDataException("Ages: unexpected positioned enemy object.");
            var positioned = new PositionedEnemyPlacement[2];
            for (var index = 0; index < positioned.Length; index++)
            {
                var spawnRow = positions[(2 + index * 4)..];
                positioned[index] = new(6, positions[1], spawnRow[0], spawnRow[1], spawnRow[2], spawnRow[3]);
            }
            // The death part rolls 0..63 against this ROM bitfield, then rolls a set entry on success.
            const int dropBank = 0x3e * 0x4000;
            var probabilities = new Dictionary<byte, ulong>();
            foreach (var kind in positioned.Select(actor => actor.Enemy).Append(randomEnemy.Enemy).Append(gels.Enemy).Append(spawnEnemy[5]).Distinct())
            {
                var descriptor = rom[dropBank + 0x4a46 + kind];
                if (descriptor == 0xff)
                    continue;
                var entryOffset = dropBank + 0x47fe + 2 * (descriptor >> 5);
                var pointer = BinaryPrimitives.ReadUInt16LittleEndian(rom.AsSpan(entryOffset, 2));
                probabilities.Add(kind, BinaryPrimitives.ReadUInt64LittleEndian(rom.AsSpan(dropBank + pointer, 8)));
            }
            // The two native producers live in the room's object list; the
            // common dungeon script determines the reveal tile and wait.
            var revealObjects = rom.AsSpan(0x4a557, 10);
            var revealScript = rom.AsSpan(0x30b6c, 13);
            if (!revealObjects.SequenceEqual(new byte[] { 0xf2, 0x20, 0, 0x58, 0x78, 0xf8, 9, 0, 0x17, 0xff }) ||
                !revealScript.SequenceEqual(new byte[] { 0xcd, 0xd5, 0xa0, 0xcc, 1, 0xe3, 0x4d, 0xe2, 0xf4, 0xe8, 0xf1, 0, 0xcf }))
                throw new InvalidDataException("Ages: unexpected pressure-reveal producers.");
            var chestCoordinate = (byte)((revealObjects[3] & 0xf0) | (revealObjects[4] >> 4));
            const byte NativeButtonRadius = 2;
            var button = new PressureSwitchPlacement(revealObjects[8], (byte)(revealObjects[7] & 7), 0x0d,
                NativeButtonRadius, NativeButtonRadius);
            var chest = new TriggeredTilePlacement(chestCoordinate, revealScript[4], revealScript[10], 15, 15);
            var chests = ReadAgesChests(rom);
            var keyDoorTiles = ReadAgesDoorTiles(rom);
            var westObjects = rom.AsSpan(0x4a561, 29);
            var stairScript = rom.AsSpan(0x30b78, 12);
            if (!westObjects.SequenceEqual(new byte[] { 0xf2, 0x1e, 4, 7, 0, 0x1e, 5, 0x5e, 0, 0x20, 3, 0x18, 0xa8,
                    0x13, 1, 0x28, 0xa8, 0x20, 1, 0x18, 0xa8, 0xf8, 9, 0, 0x14, 0xf3, 0x68, 0x40, 0xff }))
                throw new InvalidDataException("Ages: unexpected stair puzzle records.");
            var stairShutters = new TriggerShutterPlacement[2];
            for (var index = 0; index < stairShutters.Length; index++)
            {
                var angle = (ScreenEdge)(westObjects[2 + 4 * index] - 4);
                var shutterTiles = rom.AsSpan(0x20828 + (int)angle * 2, 2);
                var script = rom.AsSpan(0x306b9 + index * 7, 5);
                if (script[0] != 0x8d || script[3] != 0x89)
                    throw new InvalidDataException("Ages: unexpected trigger shutter script.");
                stairShutters[index] = new(new(9, westObjects[3 + 4 * index], angle, shutterTiles[1], shutterTiles[0], script[1], script[2]),
                    westObjects[4 + 4 * index]);
            }
            var westStairs = new StairPuzzleSetup(
                new(9, (byte)((westObjects[15] & 0xf0) | (westObjects[16] >> 4)),
                    (byte)((westObjects[19] & 0xf0) | (westObjects[20] >> 4)), stairScript[10], 15),
                new(westObjects[24], (byte)(westObjects[23] & 7), 0x0d, NativeButtonRadius, NativeButtonRadius), stairShutters);
            return new RoomEntryCatalog(game, [],
                [AgesTileset(normal), AgesTileset(unchecked((byte)(normal + 2))),
                 AgesTileset(swapped), AgesTileset(unchecked((byte)(swapped + 2))), AgesTileset(Assigned(0, 0x48)),
                 AgesTileset(roadAssignment), AgesTileset(Assigned(4, 5)), AgesTileset(Assigned(4, 9)),
                 AgesTileset(Assigned(3, 0x48)), AgesTileset(Assigned(4, MakuWalk.PastPathRoom)), AgesTileset(Assigned(1, MakuWalk.TreeRoom))], floors, [shutter], [randomEnemy, gels], floorBlocks, blocked, enemyShutters, probabilities, [new PressureRevealRule(8, button, chest)], chests, keyDoorTiles, [westStairs], positioned, [boneGate], [groundHeart], positionWarps, [savedSprout, presentAdvice], [gateSequence], [southExit, northReturn], [rescueEncounter]);
        }

        // Seasons resolves the $ff seasonal pointer, except for the Temple lava override.
        var normalTemple = Assigned(0, 0x14);
        if (Assigned(0, 0x15) != normalTemple)
            throw new InvalidDataException("Temple Remains and the east room no longer share the pinned seasonal tileset.");
        var record = tilesetData + (normalTemple & 0x7f) * 8;
        if (rom[record] != 0xff)
            throw new InvalidDataException("Seasons $0014 does not point to a seasonal tileset.");

        var seasonal = Bank4Pointer(record + 1);
        // Pinned symbols: templeRemainsSeasons (04:52fc), loadTilesetAndRoomLayout@seasonOffsets (00:3890).
        var choices = Enumerable.Range(0, 4).Select(s => Fields(seasonal + s * 8, normalTemple))
            .Concat(Enumerable.Range(0, 4).Select(s => Fields(0x112fc + s * 8, 0)));
        var swordChamberAssignment = Assigned(4, 6);
        var swordChamber = Fields(tilesetData + (swordChamberAssignment & 0x7f) * 8, swordChamberAssignment);
        if (swordChamber is not { LayoutGroup: 5, Mapping: 0x21, Graphics: 0x60, Palette: 0x40 })
            throw new InvalidDataException("Seasons: unexpected original first-sword chamber tileset.");
        // $11:70ef places the native chest actor. Its $0a:7b68/$7b86 code
        // defines the visibility/lock, timer, first treasure and textbox.
        var swordActor = rom.AsSpan(0x470ef, 6);
        var swordRise = rom.AsSpan(0x2bb68, 30);
        var swordGrant = rom.AsSpan(0x2bb86, 27);
        if (!swordActor.SequenceEqual(Convert.FromHexString("f2c6002078ff")) ||
            !swordRise.SequenceEqual(Convert.FromHexString("fabcccb7c83e81eacacbeaa4cccd9b23cdac262e50360a2e463620c3151e")) ||
            !swordGrant.SequenceEqual(Convert.FromHexString("cd8723c2db1fcd9b233e050e01cdeb163e4ccd740c011c00c34b18")))
            throw new InvalidDataException("Seasons: unexpected first-sword chest actor or award.");
        var swordReturn = rom.AsSpan(0x2bba1, 0x48);
        if (!swordReturn.SequenceEqual(Convert.FromHexString(
                "faa0cbb7c0cd9b23cd391e1e463e5a12cdc63ac036602c36052c3603fa0bd02e4b222cfa0dd0773efbc3740ccd8723c0cd5619cbee21e47bcd70193eb4cd740cc3d93a80d4005483")))
            throw new InvalidDataException("Seasons: unexpected native sword return timing or destination.");
        var returnAssignment = Assigned(0, swordReturn[^4]);
        var returnRecord = tilesetData + (returnAssignment & 0x7f) * 8;
        var returnTiles = Fields(rom[returnRecord] == 0xff ? Bank4Pointer(returnRecord + 1) + 3 * 8 : returnRecord, returnAssignment);
        if (returnTiles is not { LayoutGroup: 3, Mapping: 0x13, Graphics: 0x43, Palette: 0x13 })
            throw new InvalidDataException("Seasons: unexpected first-sword arrival room.");
        var swordEvent = new ScriptedChestRecipe((byte)((swordActor[3] & 0xf0) | (swordActor[4] >> 4)),
            swordActor[4], swordActor[3], (byte)(swordRise[26] - 1), 0x40, swordGrant[12], new SceneProgram(
                new(SceneOp.RequireSignal, Signal: SceneSignal.ChestOpened),
                new(SceneOp.ApplyEffect, Value: 1, Effect: SceneEffect.SetControlLock),
                new(SceneOp.ApplyEffect, Value: 1, Effect: SceneEffect.SetTreasureVisible),
                new(SceneOp.Yield),
                new(SceneOp.AdvanceTreasureMotion),
                new(SceneOp.ApplyEffect, Value: swordGrant[10], Effect: SceneEffect.GrantTreasure),
                new(SceneOp.ShowText, Value: BinaryPrimitives.ReadUInt16LittleEndian(swordGrant[22..])),
                new(SceneOp.ApplyEffect, Effect: SceneEffect.SetTreasureVisible),
                new(SceneOp.ApplyEffect, Effect: SceneEffect.StartTreasurePresentation),
                new(SceneOp.Yield),
                new(SceneOp.WaitFrames, Value: 89),
                new(SceneOp.ApplyEffect, Value: 0x20, Effect: SceneEffect.SetRoomFlag),
                new(SceneOp.ApplyEffect, Effect: SceneEffect.RequestRoomWarp),
                new(SceneOp.End)), new(swordReturn[^2], Facing: 2));
        // $04:764b contains two doors; $54 is the ordinary unlinked cave entrance.
        var caveDoor = rom.AsSpan(0x1364b, 8);
        var caveArrival = rom.AsSpan(0x130df, 3);
        if (!caveDoor.SequenceEqual(Convert.FromHexString("0057014980540044")) ||
            !caveArrival.SequenceEqual(Convert.FromHexString("04ff93")))
            throw new InvalidDataException("Seasons: unexpected Hero's Cave position warp.");
        var entranceAssignment = Assigned(4, caveArrival[0]);
        var entranceTiles = Fields(tilesetData + (entranceAssignment & 0x7f) * 8, entranceAssignment);
        return new RoomEntryCatalog(game, rom.AsSpan(0x3890, 4), choices.Concat([swordChamber, returnTiles, entranceTiles]),
            scriptedChest: swordEvent, firstSwordEntrance: new(caveDoor[5], 0x78, 0xb0, 0));

        byte Assigned(int group, int room) => rom[Bank4Pointer(assignmentTable + group * 2) + room];

        int Bank4Pointer(int offset)
        {
            var word = BinaryPrimitives.ReadUInt16LittleEndian(rom.AsSpan(offset, 2));
            if (word is < 0x4000 or >= 0x8000)
                throw new InvalidDataException($"{game}: expected a bank 4 pointer at ${offset:x}.");

            return 0x10000 + (word & 0x3fff);
        }

        TilesetFields AgesTileset(byte assignment) => Fields(tilesetData + (assignment & 0x7f) * 8, assignment);

        TilesetFields Fields(int offset, byte assignment)
        {
            var fields = TilesetFields.Decode(rom.AsSpan(offset, 8));
            return fields with { UniqueGraphics = (byte)(fields.UniqueGraphics | (assignment & 0x80)) };
        }
    }
    private static TimedTileRecipe ReadAgesGateSequence(byte[] rom, byte group, byte room, bool past)
    {
        const int routineBase = 0x0a * 0x4000;
        const int first = routineBase + 0x1f90, firstPast = routineBase + 0x1f99, outer = routineBase + 0x1fa2;
        const int firstPuff = routineBase + 0x1fab;
        var wait = rom[routineBase + 0x1f1d];
        var solved = rom.AsSpan(0x12665, 14);
        if (wait != 30 || solved[9] != 0x3e || solved[10] != 0xf9)
            throw new InvalidDataException("Ages: unexpected staged gate timer or saved tile replacement.");

        var stages = new TimedTileStage[4];
        for (var stage = 0; stage < stages.Length; stage++)
        {
            var table = stage < 2 ? (stage == 0 && past ? firstPast : first) : outer;
            var count = rom[table];
            var puffAt = firstPuff + stage * 9;
            if (count != 2 || rom[puffAt] != 4)
                throw new InvalidDataException("Ages: unexpected staged gate counts.");
            var tiles = new TimedTileChange[count];
            var puffs = new WalkingPosition[4];
            for (var index = 0; index < tiles.Length; index++)
            {
                var row = table + 1 + index * 4;
                if (rom[row+1] != solved[10] || rom[row+3] != (index == 0 ? 3 : 1))
                    throw new InvalidDataException("Ages: unexpected staged gate metatile or orientation.");
                tiles[index] = new(rom[row], rom[row+1], 0, (stage & 1) == 0 ? rom[row+2] : null, rom[row+3]);
            }
            for (var index = 0; index < puffs.Length; index++)
                puffs[index] = new((ushort)(rom[puffAt + 2 + index * 2] << 8), (ushort)(rom[puffAt + 1 + index * 2] << 8));
            stages[stage] = new(stage == stages.Length - 1 ? (byte)0 : wait, tiles, puffs);
        }
        var shake = rom.AsSpan(routineBase + 0x1f33, 2);
        if (!shake.SequenceEqual(new byte[] { 0x3e, 6 }))
            throw new InvalidDataException("Ages: unexpected staged gate camera shake.");
        return new(group, room, 0x80, stages, shake[1]);
    }

    private static DungeonDoorTile[] ReadAgesDoorTiles(ReadOnlySpan<byte> rom)
    {
        // Read ordinary key-door dispatch rows and their shared controller replacements.
        var bank = rom.Slice(6 * 0x4000, 0x4000);
        const int roomKindTable = 0x43b2 - 0x4000;
        var dungeon = BinaryPrimitives.ReadUInt16LittleEndian(bank[(roomKindTable + 4)..]) - 0x4000;
        var doors = new List<DungeonDoorTile>(8);
        for (var at = dungeon; bank[at] != 0; at += 2)
        {
            var (tile, action) = (bank[at], bank[at + 1]);
            if ((action & 15) != 2 || action >= 0x40)
                continue;
            var edge = (ScreenEdge)(action >> 4);
            var controller = rom.Slice(0x20818 + (int)edge * 2, 2);
            if (controller[1] != tile)
                throw new InvalidDataException("Ages: key door table disagrees with its controller.");
            doors.Add(new DungeonDoorTile(tile, edge, controller[0]));
        }
        if (doors.Count != 4)
            throw new InvalidDataException("Ages: incomplete ordinary key door table.");
        // The native entry substitution for ordinary shutters uses the same open tile.
        for (var edge = 0; edge < 4; edge++)
        {
            var controller = rom.Slice(0x20818 + (8 + edge) * 2, 2);
            if (controller[1] != 0x78 + edge)
                throw new InvalidDataException("Ages: incomplete standard shutter table.");
            doors.Add(new DungeonDoorTile(controller[1], (ScreenEdge)edge, controller[0], OpensOnEntry: true));
        }
        return doors.ToArray();
    }

    private static Dictionary<ushort, ChestPlacement> ReadAgesChests(ReadOnlySpan<byte> rom)
    {
        var bank = rom.Slice(0x16 * 0x4000, 0x4000);
        const int groupTable = 0x5108 - 0x4000;
        const int treasureTable = 0x5332 - 0x4000;
        var chests = new Dictionary<ushort, ChestPlacement>();
        for (var group = 0; group < 8; group++)
        {
            var at = BinaryPrimitives.ReadUInt16LittleEndian(bank[(groupTable + group * 2)..]) - 0x4000;
            while (at < treasureTable && bank[at] != 0xff)
            {
                var row = bank.Slice(at, 4);
                var descriptor = AgesTreasureData(rom, row[2], row[3]);
                var address = (ushort)((group << 8) | row[1]);
                // getChestData uses the first row for a room, even where layouts differ.
                chests.TryAdd(address, new ChestPlacement(row[0], row[2], row[3], descriptor[0], descriptor[2], descriptor[3]));
                at += 4;
            }
            if (at >= treasureTable)
                throw new InvalidDataException("Ages: missing chest table terminator.");
        }
        return chests;
    }

    private static ReadOnlySpan<byte> AgesTreasureData(ReadOnlySpan<byte> rom, byte kind, byte subtype)
    {
        var bank = rom.Slice(0x16 * 0x4000, 0x4000);
        const int treasureTable = 0x5332 - 0x4000;
        var descriptor = bank.Slice(treasureTable + kind * 4, 4);
        if ((descriptor[0] & 0x80) == 0)
            return descriptor;
        var variants = BinaryPrimitives.ReadUInt16LittleEndian(descriptor[1..]) - 0x4000;
        return bank.Slice(variants + subtype * 4, 4);
    }
}
