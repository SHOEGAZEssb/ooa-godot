
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateRoom39eInteractions()
    {
        const int group = 3;
        const int roomId = 0x9e;
        static Vector2 PackedCenter(int packed) => new(
            (packed & 0x0f) * OracleRoomData.MetatileSize + 8,
            (packed >> 4) * OracleRoomData.MetatileSize + 8);

        var npcDatabase = new NpcDatabase(AgesGameContent.AssetRoot);
        IReadOnlyList<NpcRecord> records =
            npcDatabase.GetRoomNpcs(group, roomId);
        int[] impaVariants =
            [0x00, 0x01, 0x02, 0x03, 0x04, 0x05, 0x09, 0x0a, 0x0b, 0x0d, 0x0e];
        FailIf(
            records.Count != 13 ||
            !records.Where(record => record.Id == AgesInteractionId.ImpaNpc).Select(record => record.Var03).Order().SequenceEqual(impaVariants) ||
            records.Count(record =>
                record.Implementation ==
                    NpcImplementationClassification.SpecializedNative) != 13 ||
            records.Where(record =>
                    record is { Id: AgesInteractionId.ImpaNpc, Var03: 0x01 or 0x0a })
                .Any(record => record.DefaultAnimation != 0x00) ||
            records.Where(record =>
                    record.Id == 0x4f &&
                    record.Var03 is not (0x01 or 0x0a))
                .Any(record => record.DefaultAnimation != 0x02) ||
            !records.Any(record => record is
                {
                    Id: AgesInteractionId.Nayru,
                    SubId: 0x0b,
                    Y: 0x28,
                    X: 0x58,
                    TextId: 0x1d14,
                    CanFace: true
                }) ||
            !records.Any(record => record is
                {
                    Id: AgesInteractionId.Zelda,
                    SubId: 0x07,
                    Y: 0x38,
                    X: 0x78,
                    TextId: 0x0605,
                    CanFace: true
                }),
            "Room 3:9e did not import all eleven Impa variants plus " +
            "talkable Nayru and Zelda as specialized native actors.");

        var nativeData = new NayruHouseDatabase();
        FailIf(
            nativeData.Record is not
            {
                Group: group,
                Room: roomId,
                InteractionId: AgesInteractionId.ImpaNpc,
                SubId: 0x00,
                StairPosition: 0x22,
                StairTile: 0x45,
                PreserveRendered: true
            },
            "The imported room 3:9e hidden-stair contract changed.");

        var save = OracleSaveData.CreateStandardGame(OracleGame.Ages);
        save.SetLinkedGame(false);
        save.SetGlobalFlag(
            AgesGlobalFlag.FinishedGame, value: false);
        save.SetGlobalFlag(
            AgesGlobalFlag.SavedNayru, value: false);
        save.SetGlobalFlag(
            AgesGlobalFlag.GotRingFromZelda, value: false);
        save.SetGlobalFlag(
            AgesGlobalFlag.PreBlackTowerCutsceneDone, value: false);
        save.SetGlobalFlag(
            AgesGlobalFlag.FlameOfDespairLit, value: false);
        save.SetRoomFlag(
            0, 0x83, OracleSaveData.RoomFlag80, value: false);
        save.SetRoomFlag(
            group, roomId, OracleSaveData.RoomFlag80, value: false);
        SetTreasure(save, TreasureId.Harp, value: false);
        SetTreasure(save, TreasureId.MakuSeed, value: false);
        if (save.WriteWramByte(AgesWramAddress.wEssencesObtained, 0))
            save.CommitInventoryChange();

        var root = new Node { Name = "Room39eInteractionValidation" };
        AddChild(root);
        using var fixture = RoomEntityValidationFixture.ForRoot(
            root, new() { Npcs = npcDatabase, SaveData = save });
        RoomEntityManager manager = fixture.Manager;
        OracleRoomData room = _world.LoadRoom(group, roomId);
        Vector2 stair = PackedCenter(0x22);
        FailIf(
            room.GetMetatile(stair) != 0xe5,
            "Room 3:9e did not begin with concealed metatile $e5 at $22.");

        byte[] renderedBefore = BackgroundMetatile(room, 0x22);
        byte[] attributesBefore = BackgroundAttributes(room, 0x22);
        manager.LoadRoom(group, room);
        List<NpcCharacter> actors = manager.Entities<NpcCharacter>();
        IRoomEntity[] placementOrder = manager.EntityAdapters<IRoomEntity>().ToArray();
        FailIf(actors.Count != 3 ||
            actors[0].Record is not { Id: AgesInteractionId.ImpaNpc, Var03: 0 } ||
            actors[1].Record is not { Id: AgesInteractionId.Nayru, SubId: 0x0b } ||
            actors[2].Record is not { Id: AgesInteractionId.Zelda, SubId: 0x07 } ||
            placementOrder.Length != 4 ||
            placementOrder[^1] is not RoomTileChangeWatcherRoomEntity { Record.Order: 3 } ||
            placementOrder.Where((entity, index) => manager.InteractionSlots.RequireIndex(entity) != index + 2).Any(),
            "Room 3:9e must allocate one Impa slot, Nayru, Zelda, then $dc:$08 in source order.");

        List<NpcCharacter> ActiveActors() => manager.Entities<NpcCharacter>().Where(npc => npc.Active).ToList();
        var initialImpa = actors[0];
        byte originalCollision = room.GetTerrainInfo(stair).Collision;
        var native = InitializeNativeActors();
        FailIf(
            ActiveActors() is not [var initial] ||
            !ReferenceEquals(initial, initialImpa) ||
            initialImpa.Position != new Vector2(0x38, 0x38) ||
            initialImpa.TextId != 0x0120 ||
            !CanTalkTo(initialImpa),
            "Room 3:9e did not begin with only talkable Impa state $00.");

        manager.AdvanceEntityFrames(1.0 / 60.0, _player);
        AssertNativeActors(native);
        byte logicalStair = room.GetMetatile(stair);
        byte[] renderedAfter = BackgroundMetatile(room, 0x22);
        byte[] attributesAfter = BackgroundAttributes(room, 0x22);
        bool hasBasementWarp = TryGetResolvedTileWarp(new WarpDatabase(AgesGameContent.AssetRoot),
            group, room, 0x22, 0x45, out Warp basementWarp);
        FailIf(
            logicalStair != 0x45 || native[0xcf22] != logicalStair ||
            native[0xce22] != originalCollision || room.GetTerrainInfo(stair).Collision != originalCollision ||
            native[0xd240] == 0 || native[0xd340] != 0 || native[0xd440] != 0 ||
            manager.InteractionSlots.At(2) is not NayruHouseNpcRoomEntity ||
            manager.InteractionSlots.At(3) is not null || manager.InteractionSlots.At(4) is not null ||
            !renderedAfter.SequenceEqual(renderedBefore) ||
            !attributesAfter.SequenceEqual(attributesBefore) ||
            !hasBasementWarp ||
            basementWarp is not
                {
                    DestinationGroup: 3,
                    DestinationRoom: 0x9f,
                    DestinationPosition: 0x22,
                    DestinationTransition: WarpDestinationTransition.DontSetRespawn
                },
            "Impa state 0 did not make concealed tile $22 behave as " +
            "the $45 staircase to room 3:9f without redrawing $e5 " +
            $"(logical=${logicalStair:x2}; " +
            $"tiles={Convert.ToHexString(renderedBefore)}->" +
            $"{Convert.ToHexString(renderedAfter)}; " +
            $"attrs={Convert.ToHexString(attributesBefore)}->" +
            $"{Convert.ToHexString(attributesAfter)}; " +
            $"warp={hasBasementWarp}:{basementWarp}).");

        // The original concealed tile is partially collidable. Its warp
        // center test uses yh+2, not the replacement tile's yh+4.
        FailIf(!RoomTransitionController.LinkWithinTileWarpBounds(room, 0x22, new Vector2(45, 43)),
            "The layout-only staircase write changed its native warp admission boundary.");

        _player.WarpTo(
            initialImpa.Position + Vector2.Right * 20.0f,
            recordSafe: false);
        manager.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(
            initialImpa.FacingVector != Vector2I.Right,
            "Room 3:9e Impa did not immediately face nearby Link.");
        _player.WarpTo(
            initialImpa.Position + Vector2.Left * 20.0f,
            recordSafe: false);
        manager.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(
            initialImpa.FacingVector != Vector2I.Left,
            "Room 3:9e Impa incorrectly applied the generic 30-update " +
            "facing cooldown.");

        save.SetRoomFlag(0, 0x83, OracleSaveData.RoomFlag80);
        FailIf(!initialImpa.Active || initialImpa.Record.Var03 != 0,
            "Impa's initialized actor must not reselect its native state before room re-entry.");
        ReloadActors();
        NpcCharacter passageImpa = actors.Single(npc => npc.Record.Var03 == 0x01);
        FailIf(
            ActiveActors() is not [var passage] ||
            !ReferenceEquals(passage, passageImpa) ||
            passageImpa.Position != new Vector2(0x28, 0x48) ||
            passageImpa.TextId != 0x0121 ||
            passageImpa.FacingVector != Vector2I.Up,
            "The opened D2 passage did not live-select Impa state $01.");
        _player.WarpTo(
            passageImpa.Position + Vector2.Right * 20.0f,
            recordSafe: false);
        manager.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(
            passageImpa.FacingVector != Vector2I.Up,
            "Passage-state Impa did not retain her initial up-facing " +
            "animation outside conversation.");
        passageImpa.FaceToward(_player.Position);
        NpcInteractionTarget passageTalk =
            manager.ResolveNpcInteractionTarget(passageImpa);
        passageTalk.Begin();
        FailIf(
            passageImpa.FacingVector != Vector2I.Right,
            "Passage-state Impa did not enter her native talk lifecycle.");
        passageTalk.End();
        FailIf(
            passageImpa.FacingVector != Vector2I.Up,
            "Passage-state Impa did not restore animation $00 after talk.");

        SetTreasure(save, TreasureId.Harp);
        ReloadActors();
        NpcCharacter harpImpa = actors.Single(
            npc => npc.Record.Var03 == 0x02);
        FailIf(
            ActiveActors() is not [var harp] ||
            !ReferenceEquals(harp, harpImpa) ||
            harpImpa.Position != new Vector2(0x68, 0x28) ||
            harpImpa.TextId != 0x0122,
            "Obtaining the harp did not select Impa state $02.");

        // The native progress helper checks the obtained treasure flag before
        // returning the essence mask. Stage a real inventory grant's two bytes.
        SetTreasure(save, TreasureId.Essence);
        if (save.WriteWramByte(AgesWramAddress.wEssencesObtained, 0x04))
            save.CommitInventoryChange();
        ReloadActors();
        FailIf(ActiveActors() is not [var essenceImpa] ||
            essenceImpa.Record is not { Id: AgesInteractionId.ImpaNpc, Var03: 0x03 } ||
            essenceImpa.TextId != 0x0122,
            "Unlinked D3 essence state $03 still selects Impa in the source jump table.");

        SetTreasure(save, TreasureId.Essence, value: false);
        if (save.WriteWramByte(AgesWramAddress.wEssencesObtained, 0))
            save.CommitInventoryChange();
        save.SetGlobalFlag(AgesGlobalFlag.GotRingFromZelda);
        ReloadActors();
        NpcCharacter zelda = actors.Single(
            npc => npc.Record is { Id: AgesInteractionId.Zelda, SubId: 0x07 });
        FailIf(
            ActiveActors().Count != 2 ||
            !ActiveActors().Any(npc => npc.Record is { Id: AgesInteractionId.ImpaNpc, Var03: 0x04 }) ||
            !zelda.Active || zelda.TextId != 0x0605 ||
            !CanTalkTo(zelda),
            "Unlinked state $04 must retain Impa while Zelda offers TX_0605.");

        save.SetLinkedGame(true);
        ReloadActors();
        zelda = actors.Single(npc => npc.Record.Id == AgesInteractionId.Zelda);
        NpcCharacter linkedImpa = actors.Single(
            npc => npc.Record.Var03 == 0x0d);
        FailIf(
            !linkedImpa.Active || !zelda.Active ||
            ActiveActors().Count != 2,
            "Linked state $0d did not retain both Impa and Zelda.");

        save.SetLinkedGame(false);
        save.SetGlobalFlag(AgesGlobalFlag.SavedNayru);
        ReloadActors();
        zelda = actors.Single(npc => npc.Record.Id == AgesInteractionId.Zelda);
        NpcCharacter savedImpa = actors.Single(
            npc => npc.Record.Var03 == 0x05);
        NpcCharacter nayru = actors.Single(
            npc => npc.Record is { Id: AgesInteractionId.Nayru, SubId: 0x0b });
        FailIf(
            !savedImpa.Active || !nayru.Active || !zelda.Active ||
            ActiveActors().Count != 3 ||
            nayru.TextId != 0x1d14 ||
            zelda.TextId != 0x0606 ||
            !CanTalkTo(savedImpa) ||
            !CanTalkTo(nayru) ||
            !CanTalkTo(zelda),
            "SAVED_NAYRU did not select talkable Impa $05, Nayru " +
            "TX_1d14, and Zelda TX_0606.");
        nayru.ResetNativeNpcFacingState();
        _player.WarpTo(
            nayru.Position + Vector2.Right * 20.0f,
            recordSafe: false);
        manager.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(nayru.FacingVector != Vector2I.Right, "Nayru did not run npcFaceLinkAndAnimate.");

        SetTreasure(save, TreasureId.MakuSeed);
        ReloadActors();
        FailIf(ActiveActors().Count != 0, "The Maku Seed did not retire all room 3:9e story NPCs.");

        Vector2 watchedTile = PackedCenter(0x32);
        FailIf(
            room.GetMetatile(watchedTile) != 0x1c,
            "Room 3:9e watcher did not snapshot source tile $1c at $32.");
        room.SetPositionTileAndCollision(
            watchedTile, 0xa0, null, manager.FrameCounter);
        manager.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(
            !save.HasRoomFlag(group, roomId, OracleSaveData.RoomFlag80) ||
            root.GetChildren().Cast<Node>().Any(
                node => node.Name == "TileChangeWatcher_3"),
            "Room 3:9e $dc:$08 did not set flag $80 and delete itself " +
            "after tile $32 changed.");

        var reentry = AgesRoomContent.CreateSession(
            group, roomId, () => 0, () => { }, save);
        OracleRoomData persisted = reentry.CurrentRoom;
        FailIf(
            persisted.GetMetatile(PackedCenter(0x31)) != 0x1c ||
            persisted.GetMetatile(PackedCenter(0x32)) != 0xa0,
            "Room 3:9e flag $80 did not reapply its $31/$32 tile pair.");

        manager.Clear();
        RemoveChild(root);
        root.Free();
        GD.Print(
            "Validated room 3:9e: ordered Impa/Nayru/Zelda native actors, " +
            "all story predicates and dialogue, immediate/passage facing, " +
            "concealed $45 basement stairs, and the final persistent " +
            "$dc:$08 tile watcher.");

        void ReloadActors()
        {
            manager.Clear();
            room = _world.LoadRoom(group, roomId);
            manager.LoadRoom(group, room);
            var reference = InitializeNativeActors();
            manager.AdvanceEntityFrames(1.0 / 60.0, _player);
            AssertNativeActors(reference);
            actors = manager.Entities<NpcCharacter>();
        }

        DialogueRom InitializeNativeActors()
        {
            var reference = new DialogueRom(save);
            reference.InitializeGameplay(room, _random.CaptureState(), 0x30, 0x30);
            reference[manager.RuntimeState.FieldAddress("wIsLinkedGame")] = save.IsLinkedGame ? (byte)1 : (byte)0;
            reference.AddNpc(2, AgesInteractionId.ImpaNpc, 0, 0, 0);
            reference.AddNpc(3, AgesInteractionId.Nayru, 0x0b, 0x58, 0x28);
            reference.AddNpc(4, AgesInteractionId.Zelda, 7, 0x78, 0x38);
            reference.InitializeNpcInteractions();
            return reference;
        }

        void AssertNativeActors(DialogueRom reference)
        {
            for (int slot = 2; slot <= 4; slot++)
            {
                int address = 0xd040 + slot * 0x100;
                var actor = manager.InteractionSlots.At(slot) as NayruHouseNpcRoomEntity;
                bool expected = reference[address] != 0;
                FailIf((actor is not null) != expected,
                    $"Room 3:9e state-zero occupancy differs at slot D{slot:x}40.");
                if (actor is null) continue;
                FailIf(reference[address] != (manager.IsOutgoingEntity(actor) ? 2 : 1) ||
                    actor.Npc.Record.Id != reference[address+1] ||
                    actor.Npc.Record.SubId != reference[address+2] ||
                    actor.NativeGenericHandlerState != reference[address+4],
                    $"Room 3:9e D{slot:x}40: placed actor native admission and state differ.");
                FailIf(actor.Npc.Record.Var03 != reference[address + 3] ||
                    actor.Npc.Position != new Vector2(reference[address + 0x0d], reference[address + 0x0b]) ||
                    actor.Npc.TextId != reference.Word(address + 0x32),
                    $"Room 3:9e D{slot:x}40: var03 {actor.Npc.Record.Var03:x2}/{reference[address + 3]:x2}, " +
                    $"XY {actor.Npc.Position}/{new Vector2(reference[address + 0x0d], reference[address + 0x0b])}, " +
                    $"text {actor.Npc.TextId:x4}/{reference.Word(address + 0x32):x4}.");
            }
        }

        bool CanTalkTo(NpcCharacter npc)
        {
            _player.WarpTo(
                npc.Position + Vector2.Down * 12.0f,
                recordSafe: false);
            _player.Face(Vector2I.Up);
            return npc.CanTalkTo(_player);
        }
    }

    private static void SetTreasure(
        OracleSaveData save,
        int treasure,
        bool value = true)
    {
        int address = 0xc69a + treasure / 8;
        byte mask = (byte)(1 << (treasure & 7));
        byte current = save.ReadWramByte(address);
        byte next = value
            ? (byte)(current | mask)
            : (byte)(current & ~mask);
        if (save.WriteWramByte(address, next))
            save.CommitInventoryChange();
    }

    private static byte[] BackgroundMetatile(
        OracleRoomData room,
        int packed) =>
        BackgroundValues(room, packed, attributes: false);

    private static byte[] BackgroundAttributes(
        OracleRoomData room,
        int packed) =>
        BackgroundValues(room, packed, attributes: true);

    private static byte[] BackgroundValues(
        OracleRoomData room,
        int packed,
        bool attributes)
    {
        int left = (packed & 0x0f) * 2;
        int top = (packed >> 4) * 2;
        var values = new byte[4];
        int index = 0;
        for (int y = top; y < top + 2; y++)
        for (int x = left; x < left + 2; x++)
        {
            values[index++] = attributes
                ? room.GetBackgroundAttributeForValidation(x, y)
                : room.GetBackgroundSubtileForValidation(x, y);
        }
        return values;
    }
}
