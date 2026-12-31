namespace Oracles;

public sealed partial class ValidationRoot
{
    // Primitive fixture owns the same scripted NPC post-movement collision
    // operation as the source npcFaceLinkAndAnimate tail, without unrelated text.
    private sealed class NpcCollisionProbe(NpcCharacter npc) : NpcRoomEntity(npc)
    {
        protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) => true;
        protected override void AdvanceNpc(RoomEntityFrame frame) => Entity.PreventPlayerPassing(frame.Player);
    }

    [Godot.IgnoreMember]
    private void ValidateAgesConditionalNpcGraphicsRom()
    {
        foreach (bool finishedGame in new[] { false, true })
        {
            ReinitializeGameplayForValidation();
            _saveData.SetGlobalFlag(AgesGlobalFlag.FinishedGame, finishedGame);
            LoadValidationRoom(0, 0x48);
            _player.WarpTo(new(120,96));
            var villager = _entities.EntityAdapters<NpcRoomEntity>().Single(actor =>
                actor.Npc.Record is { Id: AgesInteractionId.MaleVillager, SubId: 3 });
            int index = _entities.InteractionSlots.RequireIndex(villager), address = 0xd040+index*256;
            var native = new SomariaRom(_saveData,_random.CaptureState(),_currentRoom,0,120,96);
            native[0xcc05] = 1; native.InitializeRoomInteractions(); native[0xff70] = 0;
            void Compare()
            {
                var physical = TasObjectSlots.Capture(_gameplaySession!,_player,true).Slots["interaction"][index];
                foreach (var (field,offset) in new (string,int)[] { ("enabled",0), ("id",1), ("subid",2), ("state",4) })
                    FailIf(!physical.fields.TryGetValue(field,out var value) || Convert.ToInt32(value) != native[address+offset],
                        $"Progress-dependent villager $3a:03 actual slot {field} differs.");
            }
            Compare();
            _runtimeState.SetField("wScrollMode",1); native[0xcd00] = 1;
            _entities.UpdateNativeInteractionPass(_player,_entities.FrameCounter,lcdDisabled:true);
            native.AdvanceInteractions(); Compare();
            FailIf(native[address+4] != 1,"Progress-dependent villager must initialize its actual script in state1.");
        }

        foreach (bool hasSatchel in new[] { false, true })
        {
            ReinitializeGameplayForValidation();
            if (hasSatchel) _inventory.GiveTreasure(TreasureId.SeedSatchel, 0);
            LoadValidationRoom(0, 0x68);
            var child = _entities.EntityAdapters<NpcRoomEntity>().Single(actor =>
                actor.Npc.Record is { Id: AgesInteractionId.Boy, SubId: 2 });
            int index = _entities.InteractionSlots.RequireIndex(child), address = 0xd040 + index*256;
            var native = new SomariaRom(_saveData, _random.CaptureState(), _currentRoom,
                0, (int)_player.PrecisePosition.X, (int)_player.PrecisePosition.Y);
            native[0xcc05] = 1; native.InitializeRoomInteractions(); native[0xff70] = 0;
            void Compare()
            {
                FailIf((native[address] != 0) != (_entities.InteractionSlots.Resolve(index) == child),
                    "Boy native physical admission differs from source.");
                if (native[address] == 0) return;
                var slot = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["interaction"][index];
                foreach (var (field, offset) in new (string, int)[] { ("enabled",0), ("id",1), ("subid",2), ("state",4) })
                    FailIf(!slot.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != native[address+offset],
                        $"Boy source {field} differs (seed satchel={hasSatchel}).");
            }
            Compare();
            _runtimeState.SetField("wScrollMode", 8); native[0xcd00] = 8;
            _entities.UpdateNativeInteractionPass(_player, _entities.FrameCounter, lcdDisabled: true);
            native.AdvanceInteractions(); Compare();
            FailIf((native[address] != 0) != hasSatchel, "Boy source early-game seed satchel predicate differs.");
            _runtimeState.SetField("wScrollMode", 1); native[0xcd00] = 1;
            _entities.UpdateNativeInteractionPass(_player, _entities.FrameCounter+1, lcdDisabled: true);
            native.AdvanceInteractions(); Compare();
        }

        foreach (bool finished in new[] { false, true })
        foreach (var (room, id, header) in new[] { (0x83,0x41,0x42), (0x74,0x45,0x49) })
        {
            ReinitializeGameplayForValidation();
            _saveData.SetGlobalFlag(AgesGlobalFlag.FinishedGame, finished);
            _saveData.SetGlobalFlag(0x0b, false);
            LoadValidationRoom(1, room);
            var actor = _entities.EntityAdapters<NpcRoomEntity>().Single(n => n.Npc.Record.Id == id && n.Npc.Record.SubId == 0);
            int slot = _entities.InteractionSlot(actor.Npc), address = 0xd040 + slot * 256;
            var native = new SomariaRom(_saveData, _random.CaptureState(), _currentRoom,
                0, (int)_player.PrecisePosition.X, (int)_player.PrecisePosition.Y);
            native[0xcc05] = 1; native.InitializeRoomInteractions();
            _entities.ObjectGraphics.ClearResidentHeaders();
            const int headers = 0xcc08;
            for (int i = 0; i < 16; i++) native[headers+i] = 0;
            native[0xcc06] = 0;
            byte? pending = ((INativeObjectGraphicsInitialization)actor).PendingGraphicsHeader;
            FailIf(slot < 0 || native[address] != 1 || native[address+1] != id || native[address+4] != 0 ||
                !actor.ReservesInitializationSlot || pending != (finished ? null : (byte?)header),
                $"NPC ${id:x2}: story predicate must select native graphics before its first physical visit.");
            // With LCD off, neither side yields a VBlank for the graphics transfer.
            _entities.UpdateNativeInteractionPass(_player, _entities.FrameCounter, lcdDisabled: true);
            native[0xcd00] = 1; native.AdvanceInteractions();
            bool nativeResident = Enumerable.Range(0, 8).Any(i=>native[headers + i*2] == header);
            bool cloneResident = Enumerable.Range(0, 8).Any(i=>_runtimeState.ReadWramByte(headers + i*2) == header);
            FailIf(nativeResident != !finished || cloneResident != nativeResident ||
                (native[address] != 0) != !finished || (_entities.InteractionSlots.Resolve(slot) is not null) != !finished,
                $"NPC ${id:x2}: original state-zero retention and header ${header:x2} residency must agree; native={nativeResident}, clone={cloneResident}.");
        }
        // Original past Lynna conditional NPC placement list: both scripts
        // claim their physical slots before state zero runs. Impa checks the
        // story before graphics; Zelda loads her header even if rejected.
        foreach (bool linked in new[] { false, true })
        foreach (bool preTower in new[] { false, true })
        foreach (bool flame in new[] { false, true })
        {
            ReinitializeGameplayForValidation();
            _saveData.SetLinkedGame(linked);
            _saveData.SetGlobalFlag(AgesGlobalFlag.SavedNayru);
            _saveData.SetRoomFlag(0, 0x83, 0x80);
            _inventory.GiveTreasure(TreasureId.Harp, 1);
            _inventory.GiveTreasure(TreasureId.MakuSeed, 0);
            _saveData.SetGlobalFlag(AgesGlobalFlag.PreBlackTowerCutsceneDone, preTower);
            _saveData.SetGlobalFlag(AgesGlobalFlag.FlameOfDespairLit, flame);
            LoadValidationRoom(1, 0x47);
            var actors = _entities.EntityAdapters<NpcRoomEntity>().Where(n=>n.Npc.Record is
                { Id: AgesInteractionId.ImpaNpc, SubId: 1 } or { Id: AgesInteractionId.Zelda, SubId: 8 }).ToArray();
            FailIf(actors.Length != 2, "Room $1:47 must reserve both conditional NPCs before the source state-zero visit.");
            var native = new SomariaRom(_saveData,_random.CaptureState(),_currentRoom,
                0,(int)_player.PrecisePosition.X,(int)_player.PrecisePosition.Y);
            native[0xcc01] = (byte)(linked?1:0);
            native[0xcc05] = 1; native.InitializeRoomInteractions();
            _entities.ObjectGraphics.ClearResidentHeaders();
            const int headers=0xcc08;
            for(int i=0;i<16;i++) native[headers+i]=0;
            native[0xcc06]=0;
            var visits=actors.Select(actor=>
            {
                int slot=_entities.InteractionSlot(actor.Npc);
                int address=0xd040+slot*256;
                var record=actor.Npc.Record;
                int header=InteractionGraphicsHeaders.For(AgesGameContent.AssetRoot).Get(record.Id,record.SubId);
                bool impa=record.Id==AgesInteractionId.ImpaNpc;
                bool expected=preTower&&!flame&&(impa||linked);
                FailIf(slot<2||native[address]!=1||native[address+1]!=record.Id||native[address+2]!=record.SubId||native[address+4]!=0||
                    !actor.ReservesInitializationSlot||actor.Npc.Active!=expected||
                    ((INativeObjectGraphicsInitialization)actor).PendingGraphicsHeader!=(impa&&!expected?null:(byte?)header),
                    $"Room $1:47 NPC ${record.Id:x2}:${record.SubId:x2}: source conditional reservation/header differs (linked={linked}, preTower={preTower}, flame={flame}).");
                return (actor,slot,address,header,expected,impa);
            }).ToArray();
            _entities.UpdateNativeInteractionPass(_player,_entities.FrameCounter,lcdDisabled:true);
            native[0xcd00]=1; native.AdvanceInteractions();
            foreach(var (actor,slot,address,header,expected,impa) in visits)
            {
                bool originalResident=Enumerable.Range(0,8).Any(i=>native[headers+i*2]==header);
                bool cloneResident=Enumerable.Range(0,8).Any(i=>_runtimeState.ReadWramByte(headers+i*2)==header);
                FailIf(originalResident!=(!impa||expected)||cloneResident!=originalResident||
                    (native[address]!=0)!=expected||(_entities.InteractionSlots.Resolve(slot) is not null)!=expected,
                    $"Room $1:47 ${actor.Npc.Record.Id:x2}: source state-zero retirement or graphics residency differs.");
            }
        }
        ReinitializeGameplayForValidation();
    }

    [Godot.IgnoreMember]
    private void ValidateAgesSoldierStateZeroAdmissionRom()
    {
        foreach (bool storyFlag in new[] { false, true })
        foreach (bool finished in new[] { false, true })
        foreach (int room in new[] { 0x72, 0x73, 0x84, 0x93 })
        {
            ReinitializeGameplayForValidation();
            _saveData.SetGlobalFlag(0x0b, storyFlag);
            _saveData.SetGlobalFlag(AgesGlobalFlag.FinishedGame, finished);
            LoadValidationRoom(1, room);
            var actor = _entities.EntityAdapters<NpcRoomEntity>().Single(n =>
                n.Npc.Record is { Id: AgesInteractionId.Soldier, SubId: 0 or 1 });
            int slot = _entities.InteractionSlot(actor.Npc), address = 0xd040 + slot * 256;
            var native = new SomariaRom(_saveData, _random.CaptureState(), _currentRoom,
                0, (int)_player.PrecisePosition.X, (int)_player.PrecisePosition.Y);
            native[0xcc05] = 1;
            native.InitializeRoomInteractions();
            bool var03 = actor.Npc.Record.Var03 != 0;
            bool expected = !finished && var03 == storyFlag;
            FailIf(slot < 0 || native[address] != 1 || native[address+1] != 0x40 ||
                native[address+2] != actor.Npc.Record.SubId || native[address+3] != actor.Npc.Record.Var03 ||
                native[address+4] != 0 || !actor.ReservesInitializationSlot || actor.Npc.Active != expected,
                $"Soldier room $1:{room:x2}: native placement must reserve its state-zero slot before the story predicate; active={expected}.");
            var provider = (INativeObjectGraphicsInitialization)actor;
            FailIf(provider.PendingGraphicsHeader.HasValue != expected,
                $"Soldier room $1:{room:x2}: graphics are requested only after the native story predicate accepts.");
            StepGameplayUpdates(1, Vector2.Zero);
            native[0xcd00] = 1; native.AdvanceInteractions();
            FailIf((native[address] != 0) != expected || (_entities.InteractionSlots.Resolve(slot) is not null) != expected,
                $"Soldier room $1:{room:x2}: first state-zero visit differs from the native retain/delete decision.");
            _saveData.SetGlobalFlag(AgesGlobalFlag.FinishedGame, expected);
            _saveData.SetGlobalFlag(AgesGlobalFlag.Flag0b, var03);
            int flags = _runtimeState.FieldAddress("wGlobalFlags");
            native[flags + AgesGlobalFlag.FinishedGame / 8] = _saveData.ReadWramByte(flags + AgesGlobalFlag.FinishedGame / 8);
            native[flags + AgesGlobalFlag.Flag0b / 8] = _saveData.ReadWramByte(flags + AgesGlobalFlag.Flag0b / 8);
            FailIf((_entities.InteractionSlots.Resolve(slot) is not null) != expected,
                "Story refresh changed the soldier's slot before the native dispatch.");
            _entities.UpdateNativeInteractionPass(_player, _entities.FrameCounter, lcdDisabled: true);
            native.AdvanceInteractions();
            FailIf(native[address] != 0 || _entities.InteractionSlots.Resolve(slot) is not null,
                "A later native soldier visit must delete itself, while a previously deleted soldier stays absent.");
            _saveData.SetGlobalFlag(AgesGlobalFlag.FinishedGame, false);
            FailIf(_entities.InteractionSlots.Resolve(slot) is not null,
                "A retired soldier must not be recreated by changing its save predicate.");
        }
        ReinitializeGameplayForValidation();
    }

    [Godot.IgnoreMember]
    private void ValidateAgesOrdinaryNpcPostMovementCollisionRom()
    {
        LoadValidationRoom(1, 0x48);
        StepGameplayUpdates(8, Vector2.Zero);
        var placements = _entities.EntityAdapters<NpcRoomEntity>().Where(actor =>
            actor.Npc.Record is { Id: AgesInteractionId.MaleVillager, SubId: 6 } or
                { Id: AgesInteractionId.PastGirl, SubId: 0 }).ToArray();
        FailIf(placements.Length != 2 || placements.Any(actor => !actor.Npc.Active),
            "Room $1:48 must admit the original script-bound villager and girl.");
        foreach (var actor in placements)
        {
            var center = actor.Npc.Position;
            // Actual Ages TAS start relative to $3a:$06. A 1.5px downward
            // movement crosses the integer collision radius; the object visit
            // writes back only the high Y byte, keeping the half-pixel carry.
            var start = center + new Vector2(-9.765625f, -11.796875f);
            _player.WarpTo(start);
            const int speed=0x3c, angle=16, slot=0xd240, radius=6;
            var native = new LinkCollisionRom(bankedStack: true, game: OracleGame.Ages);
            native[0xd000] = 3; native[slot] = 1;
            native.Word(0xd00c, (int)(start.X*256)); native.Word(0xd00a, (int)(start.Y*256));
            native[0xd026] = native[0xd027] = radius;
            native[slot+0x26] = native[slot+0x27] = radius;
            native[slot+0x0b] = (byte)center.Y; native[slot+0x0d] = (byte)center.X;
            native.Call(0x5d9f, speed: speed, angle: angle);
            Vector2 moved = new Vector2(native.Word(0xd00c),native.Word(0xd00a))/256;
            Vector2 resolved = _player.World.ResolveNativeMovement(start, speed, angle, allowWallSlide: true, adjacentWalls: 0);
            FailIf(start+resolved != moved || !_entities.BlocksLink(moved) || _entities.BlocksLink(moved, beforeInteractions: true),
                $"Ordinary NPC ${actor.Npc.Record.Id:x2}:${actor.Npc.Record.SubId:x2} vetoed the native Link movement.");
            _player.SetScriptedPosition(start + resolved);
            native[0xffae] = 0x40; native[0xffaf] = 0xd2;
            native.Call(0x2680, bank: 0, objectPage: 0xd2, objectOffset: 0x40);
            actor.UpdateFrame(new(_player, 0, false, null), []);
            Vector2 expected = new Vector2(native.Word(0xd00c), native.Word(0xd00a))/256;
            FailIf(expected != start + new Vector2(0, .5f) || _player.PrecisePosition != expected,
                $"Ordinary NPC ${actor.Npc.Record.Id:x2}:${actor.Npc.Record.SubId:x2}: ROM post-movement clamp {expected}, clone {_player.PrecisePosition}.");
        }
        // The Tokay item-holder source branches to the same shared tail
        // in both borrowed and retrieved-item states. Use a fractional
        // diagonal approach grazing the actual $1:bb NPC.
        foreach (bool returned in new[] { false, true })
        {
            _saveData.SetRoomFlag(1, 0xbb, OracleSaveData.RoomFlag40, returned);
            LoadValidationRoom(1, 0xbb);
            StepGameplayUpdates(8, Vector2.Zero);
            var actor = _entities.EntityAdapters<TokayNpcRoomEntity>().Single(n => n.Npc.Record.SubId == 0x0a);
            var center = actor.Npc.Position;
            var start = center + new Vector2(6.4453125f, 12.515625f);
            _player.WarpTo(start);
            const int speed = 0x28, angle = 28, slot = 0xd240, radius = 6;
            var native = new LinkCollisionRom(bankedStack: true, game: OracleGame.Ages);
            native[0xd000] = 3; native[slot] = 1;
            native.Word(0xd00c, (int)(start.X * 256)); native.Word(0xd00a, (int)(start.Y * 256));
            native[0xd026] = native[0xd027] = radius;
            native[slot + 0x26] = native[slot + 0x27] = radius;
            native[slot + 0x0b] = (byte)center.Y; native[slot + 0x0d] = (byte)center.X;
            native.Call(0x5d9f, speed: speed, angle: angle);
            Vector2 moved = new Vector2(native.Word(0xd00c), native.Word(0xd00a)) / 256;
            Vector2 resolved = _player.World.ResolveNativeMovement(start, speed, angle, allowWallSlide: true, adjacentWalls: 0);
            FailIf(start + resolved != moved || !_entities.BlocksLink(moved) || _entities.BlocksLink(moved, beforeInteractions: true),
                $"Tokay holder, returned={returned}: Link movement must precede NPC separation, {start + resolved}/{moved}.");
            _player.SetScriptedPosition(start + resolved);
            native[0xffae] = 0x40; native[0xffaf] = 0xd2;
            native.Call(0x2680, bank: 0, objectPage: 0xd2, objectOffset: 0x40);
            actor.UpdateFrame(new(_player, 0, false, null), []);
            Vector2 expected = new Vector2(native.Word(0xd00c), native.Word(0xd00a)) / 256;
            FailIf(_player.PrecisePosition != expected,
                $"Tokay holder, returned={returned}: original post-movement clamp {expected}, clone {_player.PrecisePosition}.");
        }
        ReinitializeGameplayForValidation();
    }

    [Godot.IgnoreMember]
    private void ValidateSharedNpcPostMovementCollisionRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, _) =>
            {
                var session = root._gameplaySession!;
                var world = session.Entities;
                var rooms = session.Rooms;
                var room = rooms.CurrentRoom;
                var player = root._scene.Player;
                world.Clear();
                byte floor = (byte)Enumerable.Range(0, 256).First(tile => room.GetCollision((byte)tile) == 0 &&
                    TilePropertyDatabase.For(rooms.AssetRoot).Type(room.ActiveCollisions, (byte)tile) == TerrainType.Normal &&
                    TilePropertyDatabase.For(rooms.AssetRoot).Hazard(room.ActiveCollisions, (byte)tile) == HazardType.None);
                for (int y = 2; y <= 6; y++)
                for (int x = 3; x <= 8; x++)
                    room.SetPositionTileAndCollision(new(x * 16 + 8, y * 16 + 8), floor, 0, 0);

                var center = new Vector2(104, 88);
                var npc = new NpcCharacter { Position = center, Visible = false };
                npc.SetCollisionRadii(6, 6);
                var actor = new NpcCollisionProbe(npc);
                world.AddEntity(actor);
                var frame = new RoomEntityFrame(player, 0, false);
                const int speed = 0x3c, npcPage = 0xd240, radius = 6;
                var start = center + new Vector2(-8.4921875f, -12.0078125f);
                const int angle = 20; // southwest, as the native fast diagonal approach
                player.WarpTo(start);
                var native = new LinkCollisionRom(bankedStack: true, game: game);
                native[0xd000] = 3; native[npcPage] = 1;
                native.Word(0xd00c, (int)(start.X * 256));
                native.Word(0xd00a, (int)(start.Y * 256));
                native[0xd026] = native[0xd027] = radius;
                native[npcPage + 0x26] = native[npcPage + 0x27] = radius;
                native[npcPage + 0x0b] = (byte)center.Y;
                native[npcPage + 0x0d] = (byte)center.X;
                native.Call(game == OracleGame.Ages ? 0x5d9f : 0x5c90, speed: speed, angle: angle);
                Vector2 nativeMoved = new Vector2(native.Word(0xd00c), native.Word(0xd00a)) / 256;
                var displacement = player.World.ResolveNativeMovement(start, speed, angle, allowWallSlide: true);
                FailIf(start + displacement != nativeMoved || !world.BlocksLink(nativeMoved) ||
                    world.BlocksLink(nativeMoved, beforeInteractions: true),
                    $"{game}: a scripted NPC must not veto the native fixed-point Link move before interactions.");
                player.SetScriptedPosition(start + displacement);
                int activeType = game == OracleGame.Ages ? 0xffae : 0xffac;
                native[activeType] = 0x40;
                native[activeType + 1] = 0xd2;
                native.Call(game == OracleGame.Ages ? 0x2680 : 0x261d, bank: 0, objectPage: 0xd2, objectOffset: 0x40);
                actor.UpdateFrame(frame, []);
                var expected = new Vector2(native.Word(0xd00c), native.Word(0xd00a)) / 256;
                FailIf(expected.X == start.X || expected.Y == nativeMoved.Y || player.PrecisePosition != expected,
                    $"{game}: original post-object NPC clamp {expected} differs from {player.PrecisePosition} or lost the fractional movement.");

                // During scroll the displayed sprite can overlap an incoming
                // NPC even when the native logical coordinates do not.
                var scrollLink = new Vector2(62941 / 256f, 24931 / 256f);
                npc.Position = new Vector2(120, 104);
                player.SetScrollingTransitionPosition(scrollLink, new Vector2(124, 0));
                native.Word(0xd00c, (int)(scrollLink.X * 256));
                native.Word(0xd00a, (int)(scrollLink.Y * 256));
                native[npcPage + 0x0b] = 104; native[npcPage + 0x0d] = 120;
                native.Call(game == OracleGame.Ages ? 0x2680 : 0x261d, bank: 0, objectPage: 0xd2, objectOffset: 0x40);
                actor.UpdateFrame(frame, []);
                var scrollExpected = new Vector2(native.Word(0xd00c), native.Word(0xd00a)) / 256;
                FailIf(scrollExpected != scrollLink || player.PrecisePosition != scrollExpected,
                    $"{game}: native collision must ignore screen-projected overlap during a scroll.");

                // The native priority helper reads Link's logical high Y,
                // not the screen-offset position during an active scroll.
                player.SetScrollingTransitionPosition(new(96, 24), new(0, -32));
                npc.Position = new(104, 40);
                native[0xd00b] = 24; native[npcPage + 0x0b] = 40;
                native[game == OracleGame.Ages ? 0xcc2c : 0xcc48] = 0xd0;
                native.Call(game == OracleGame.Ages ? 0x22e0 : 0x229b, bank: 0, objectPage: 0xd2, objectOffset: 0x40);
                npc.UpdateDrawPriority(player, withTerrainEffects: true);
                FailIf(npc.NativeDrawFlags != native[npcPage + 0x1a],
                    $"{game}: draw priority must use logical Y during screen scrolling, not presentation Y.");
            });

        // Exercise the real Vasu adapter in both room packs, rather than only
        // the general scripted NPC fixture. The native handler executes the
        // common collision clamp after state dispatch.
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, _) =>
            {
                if (game == OracleGame.Ages) root.LoadDebugRoom(2, 0xee);
                else root._seasonsGameplay!.DebugTravel(3, 0x91);
                var session = root._gameplaySession!;
                var world = session.Entities;
                var player = root._scene.Player;
                var vasu = world.EntityAdapters<VasuShopNpcRoomEntity>()
                    .Single(actor => actor.Npc.Record is { Id: InteractionId.Vasu, SubId: 0 });
                var center = vasu.Npc.Position;
                var radii = vasu.Npc.ObjectCollisionBounds.Size / 2;
                var point = center + new Vector2(0.375f, radii.Y + NpcCharacter.LinkCollisionRadius - 0.25f);
                player.WarpTo(point);
                var native = new LinkCollisionRom(bankedStack: true, game: game);
                const int page = 0xd240;
                native[0xd000] = 3;
                native[page] = 1;
                native.Word(0xd00c, (int)(point.X * 256));
                native.Word(0xd00a, (int)(point.Y * 256));
                native[0xd026] = native[0xd027] = (byte)NpcCharacter.LinkCollisionRadius;
                native[page + 0x26] = (byte)radii.Y;
                native[page + 0x27] = (byte)radii.X;
                native[page + 0x0b] = (byte)center.Y;
                native[page + 0x0d] = (byte)center.X;
                int activeType = game == OracleGame.Ages ? 0xffae : 0xffac;
                native[activeType] = 0x40;
                native[activeType + 1] = 0xd2;
                native.Call(game == OracleGame.Ages ? 0x2680 : 0x261d, bank: 0, objectPage: 0xd2, objectOffset: 0x40);
                FailIf(vasu.BlocksBeforeInteractions || !vasu.BlocksLink(point),
                    $"{game}: Vasu must participate only in the post-interaction clamp, never veto the fractional approach.");
                vasu.UpdateFrame(new RoomEntityFrame(player, 0, false), []);
                var expected = new Vector2(native.Word(0xd00c), native.Word(0xd00a)) / 256;
                FailIf(expected == point || player.PrecisePosition != expected,
                    $"{game}: Vasu's physical visit must apply native fractional clamp {expected}, got {player.PrecisePosition}.");
            });
    }
}
