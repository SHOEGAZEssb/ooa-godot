namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateMasterDiverPuzzleRom()
    {
        WithGameplayCheckpoint(OracleGame.Ages, (root, batched) => CompareStatueSpin(root, batched, OracleGame.Ages, false));
        foreach (var (solve, full) in new[] { (false, false), (true, false), (true, true) })
            WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
                CompareStatueSpin(root, batched, OracleGame.Seasons, solve, full));
        WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
            CompareStatueSpin(root, batched, OracleGame.Seasons, solve: true, fullQueue: true));
    }

    private static void CompareStatueSpin(FrontendValidationRoot root, bool batched, OracleGame game, bool solve,
        bool full = false, bool fullQueue = false)
    {
        bool seasons = game == OracleGame.Seasons;
        var app = new ApplicationValidationFixture(root);
        var link = root._scene.Player;
        var session = root._gameplaySession!;
        var rooms = session.Rooms;
        var memory = rooms.RuntimeState;
        link.Inventory.GiveTreasure(TreasureId.Sword, 1);
        link.Inventory.EquipA(TreasureId.Sword);
        link.Inventory.EquipB(0);
        if (seasons) root._seasonsGameplay!.LoadRoom(0xbc, 0, group: 5);
        else root.LoadDebugRoom(4, 0xbc);
        var room = rooms.CurrentRoom;
        Vector2 start = seasons ? new(104, 40) : new(104, 88);
        var rom = new BraceletRom(room, start, 2, 0xff, game: game);
        rom.LoadSave(rooms.SaveData);
        rom[0xcd00] = 1;
        rom.InitializeWalkingAnimation();
        if (seasons)
        {
            rom.SetNativeByte(0xcc49, 5);
            rom.ParseObjectAddress(NativeObjectStreamDatabase.For(rooms.AssetRoot).Root(5, 0xbc));
        }
        if (solve)
        {
            // stage floor approaches for two movable statues. The ROM starts with their final
            // positions staged independently, before the shared sword input sequence.
            void Push(int from, int to, Vector2 direction)
            {
                var approach = new Vector2((from & 15) * 16 + 8, (from >> 4) * 16 + 8) - direction * 16;
                FailIf(room.IsSolid(approach) || room.Layout[from] != 0x2a, $"$5:bc invalid approach to ${from:x2}.");
                link.WarpTo(approach);
                app.Step(2, Vector2.Zero);
                for (int i = 0; i < 100 && room.Layout[to] != 0x2a; i++) app.Step(1, direction);
                FailIf(room.Layout[to] != 0x2a, $"$5:bc push ${from:x2}->${to:x2} failed at {link.Position}, tile ${room.Layout[to]:x2}.");
            }
            Push(0x43, 0x33, Vector2.Up);
            Push(0x33, 0x34, Vector2.Right);
            Push(0x34, 0x35, Vector2.Right);
            Push(0x24, 0x25, Vector2.Right);
            foreach (int pos in new[] { 0x43, 0x24 })
            {
                rom[0xcf00 + pos] = 0xa0;
                rom[0xce00 + pos] = 0;
            }
            foreach (int pos in new[] { 0x35, 0x25 })
            {
                rom[0xcf00 + pos] = 0x2a;
                rom[0xce00 + pos] = 15;
            }
        }
        link.WarpTo(start);
        link.Face(Vector2I.Down);
        var audit = root._sound.AttachPlayRequestAudit();
        root._sound.ClearPlayRequestAudit();
        rom.ClearSounds();
        int tick = 0, hits = 0;
        var refreshes = new List<byte>();
        void Refresh() => refreshes.Add(room.Layout[0x2a]);
        bool spun = false, puffSeen = false;
        void Step(int count, bool attack = false, bool press = false) => app.Step(count, Vector2.Zero,
            held: attack ? ["attack"] : [], pressed: press ? ["attack"] : [], batched: batched, afterUpdate: () =>
        {
            rom.UpdateLinkItems(++tick, attack ? 1 : 0, interactions: seasons);
            string context = $"{game} statue spin solve={solve} full={full} fullQueue={fullQueue} update {tick} {link.SwordState}";
            spun |= rom[0xcc63] == 2;
            foreach (string field in new[] { "wcc63", "wccaf", "wccb0", "wDisabledObjects", "wMenuDisabled" })
            {
                int expected = rom.ReadNativeByte(memory.FieldAddress(field));
                FailIf(memory.ReadField(field) != expected, $"{context} {field} ${memory.ReadField(field):x2}/${expected:x2}.");
            }
            if (!seasons) return;
            foreach (int address in new[] { 0xd341, 0xd342, 0xd344, 0xd370, 0xd371, 0xd372, 0xd373, 0xd374, 0xd375 })
                FailIf(memory.ReadWramByte(address) != rom[address],
                    $"{context} ${address:x4} ${memory.ReadWramByte(address):x2}/${rom[address]:x2}.");
            bool fourthHit = hits < 4 && rom[0xd373] != 0;
            hits = Math.Max(hits, Enumerable.Range(0, 4).Count(i => rom[0xd370 + i] != 0));
            rom.AdvanceChangedTiles();
            int queued = (rom[0xccf6] - rom[0xccf5]) & 31;
            FailIf(rooms.PendingTileGraphics != queued || refreshes.Count != (rom[0xcf2a] == 0x53 ? 1 : 0) ||
                refreshes.Count == 1 && refreshes[0] != 0x53,
                $"{context} pending tiles {rooms.PendingTileGraphics}/{queued}, stair notifications {refreshes.Count}.");
            // playsound yields on the fourth hit. Fill the queue before settilehere runs next update.
            if (fullQueue && fourthHit)
                for (int i = queued; i < 31; i++)
                {
                    FailIf(!rooms.TrySetTile(0x43, 0xa0), $"{context} could not stage tile queue entry {i}.");
                    rom.SetTile(0x43, 0xa0);
                }
            FailIf(room.Layout[0x2a] != rom[0xcf2a] || rooms.SaveData.GetRoomFlags(5, 0xbc) != rom[0xcabc] ||
                room.GetTerrainInfo(new(168, 40)).Collision != rom[0xce2a],
                $"{context} stairs ${room.Layout[0x2a]:x2}/${rom[0xcf2a]:x2}, flags ${rooms.SaveData.GetRoomFlags(5, 0xbc):x2}/${rom[0xcabc]:x2}.");
            for (int slot = 4; slot < ObjectSlotPool.Capacity; slot++)
            {
                int page = 0xd000 + slot * 256;
                var effect = session.Entities.InteractionSlots.Resolve(slot);
                int id = effect switch { StationaryDebrisRoomEntity => 5, SwordBeamClinkRoomEntity => 7, _ => 0 };
                int expected = rom[page + 0x41] is 5 or 7 ? rom[page + 0x41] : 0;
                FailIf(id != expected || id != 0 && (effect!.Node.Visible != (rom[page + 0x44] != 0) ||
                    effect.Node.Position != new Vector2(rom[page + 0x4d], rom[page + 0x4b])),
                    $"{context} slot ${slot:x2} effect ${id:x2}/${expected:x2}, visible={effect?.Node.Visible}, " +
                    $"ROM state {rom[page + 0x44]} at {rom[page + 0x4d]},{rom[page + 0x4b]}.");
                puffSeen |= id == 5;
            }
            foreach (int cue in new[] { 0x4d, 0x50, 0x98 })
                FailIf(audit.Requests.Count(c => c == cue) != rom.Sounds.Count(c => c == cue), $"{context} cue ${cue:x2}.");
        });
        Step(3);
        if (full)
        {
            // hold every free slot with inert initialized display actors across the puff attempt.
            while (session.Entities.InteractionSlotAvailable)
            {
                int page = 0xd000 + session.Entities.InteractionSlots.FindFree() * 256;
                var effect = new StationaryDebrisEffect();
                effect.Initialize(room.AssetRoot, new(24, 24), 0);
                session.Entities.AddEntity(new InteractionSlotValidationEntity(effect, static _ => { }));
                rom[page + 0x40] = 1;
                rom[page + 0x41] = 0x5d;
                rom[page + 0x42] = rom[page + 0x44] = 1;
            }
        }
        session.Entities.RoomTileChanged += Refresh;
        try
        {
            Step(1, true, true);
            Step(65, true);
            Step(50);
        }
        finally { session.Entities.RoomTileChanged -= Refresh; }
        FailIf(!spun, $"{game} sword never entered the spin state.");
        if (!seasons) return;
        FailIf(hits != (solve ? 4 : 2) || room.Layout[0x2a] != (solve && !fullQueue ? 0x53 : 0xb1) ||
            puffSeen != (solve && !full) || rom[0xd344] != (solve ? 0 : 1) || rom[0xd370] != 0 ||
            (rom[0xcabc] & 0x60) != (solve ? 0x40 : 0) || rom[0xcc8a] != 0,
            $"$5:bc solve={solve} full={full} fullQueue={fullQueue}, {hits} hits, stairs ${room.Layout[0x2a]:x2}, puff={puffSeen}, " +
            $"state {rom[0xd344]}, first hit ${rom[0xd370]:x2}, flags ${rom[0xcabc]:x2}, mask ${rom[0xcc8a]:x2}.");
        CheckStairPixels(room, rom[0xcf2a]);
        if (!solve || full || fullQueue) return;

        // Re-enter before and after collection. Only the item flag installs permanent stairs.
        foreach (bool collected in new[] { false, true })
        {
            var s = root._seasonsGameplay!;
            if (collected) s.Save.SetRoomFlag(5, 0xbc, 0x20);
            s.LoadRoom(0xbc, 0, group: 5);
            link.WarpTo(start);
            if (collected) rom[0xcabc] |= 0x20;
            rom[0xcf2a] = 0xb1;
            rom.ApplySeasonsSingleTileChanges();
            for (int i = 0; i < 0x40; i++) rom[0xd240 + i] = rom[0xd340 + i] = 0;
            rom.ParseObjectAddress(NativeObjectStreamDatabase.For(rooms.AssetRoot).Root(5, 0xbc));
            for (int i = 0; i < 2; i++)
            {
                app.Step(1, Vector2.Zero);
                rom.AdvanceInteractions(++tick);
                FailIf(memory.ReadWramByte(0xd344) != rom[0xd344] || rom[0xd344] != (collected ? 0 : 1) ||
                    s.Room.Layout[0x2a] != rom[0xcf2a] || rom[0xcf2a] != (collected ? 0x53 : 0xb1),
                    $"$5:bc collected={collected} re-entry {i}, state ${rom[0xd344]:x2}, stairs ${rom[0xcf2a]:x2}.");
            }
            CheckStairPixels(s.Room, rom[0xcf2a]);
        }

        static void CheckStairPixels(OracleRoomData current, byte tile)
        {
            using var actual = current.BuildMimickedMetatileTexture(new Vector2(168, 40)).GetImage();
            using var expected = current.BuildMimickedMetatileTexture(tile).GetImage();
            FailIf(OracleGraphicsCache.PixelHash(actual) != OracleGraphicsCache.PixelHash(expected),
                $"$5:bc tile $2a did not render metatile ${tile:x2}.");
        }
    }
}
