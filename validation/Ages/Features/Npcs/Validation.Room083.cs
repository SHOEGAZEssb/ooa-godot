
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateRoom083Interactions()
    {
        var npcs = new NpcDatabase(AgesGameContent.AssetRoot);
        NpcRecord fairyRecord = npcs.GetRoomNpcs(0, 0x83).Single(npc =>
            npc.Id == 0xd5 && npc.SubId == 0x00);
        var visibility = new NpcVisibilityRuleDatabase(AgesGameContent.AssetRoot);
        var runtime = OracleRuntimeState.CreateInitialized(OracleGame.Ages);
        var predicateSave = OracleSaveData.CreateStandardGame(OracleGame.Ages);
        FailIf(
            fairyRecord is not
            {
                Y: 0x28,
                X: 0x58,
                TextId: 0x4d1e,
                Palette: 3,
                Implementation:
                    NpcImplementationClassification.SpecializedNative
            } ||
            visibility.ShouldShow(fairyRecord, predicateSave, runtime),
            "Room 0:83 lost the imported Temple Secret Great Fairy " +
            "placement or unlinked-file predicate.");
        predicateSave.SetLinkedGame(true);
        FailIf(
            visibility.ShouldShow(fairyRecord, predicateSave, runtime),
            "The room 0:83 Great Fairy appeared before D2 was obtained.");
        predicateSave.WriteWramByte(AgesWramAddress.wEssencesObtained, 0x02);
        FailIf(
            !visibility.ShouldShow(fairyRecord, predicateSave, runtime),
            "The room 0:83 Great Fairy did not appear for linked + D2.");

        var linkedNpcs = new LinkedGameNpcDatabase(AgesGameContent.AssetRoot);
        LinkedGameNpcDatabaseRecord fairyData =
            linkedNpcs.Get(0, 0x83, AgesInteractionId.GreatFairy, 0x00);
        var secretSave = OracleSaveData.CreateStandardGame(OracleGame.Ages);
        secretSave.WriteWramByte(AgesWramAddress.wUnappraisedRingsEnd, 0x34);
        secretSave.WriteWramByte(0xc601, 0x12);
        byte[] secret =
            linkedNpcs.GenerateSecretValues(fairyData, secretSave);
        FailIf(
            !secret.SequenceEqual(
                new byte[] { 0x03, 0x35, 0x27, 0x02, 0x16 }) ||
            secretSave.ReadWramByte(AgesWramAddress.wShortSecretIndex) != 0x26,
            "The Temple secret lost its source bit packing, checksum, " +
            "or XOR cipher.");

        ValidateRoom083GreatFairyAppearance(npcs);
        ValidateRoom083DialogueAndSign(fairyData);
        ValidateRoom083WingDungeonCollapse();

        GD.Print(
            "Validated room 0:83: linked+D2 Great Fairy visibility, " +
            "scroll-frozen $73/$98 spawn, 32-update reveal, Z bob, " +
            "Ancient Cave sign, Temple Secret dialogue/encoding, and the " +
            "$dc:$02 Bracelet-rock Wing Dungeon collapse with its " +
            "$8a:$00/v$01 TX_05b1 remote-Maku continuation.");
    }

    [Godot.IgnoreMember]
    private void ValidateRoom083PlacementLifetimeRom()
    {
        var root = new Node { Name = "Room083PlacementLifetimeRom" };
        AddChild(root);
        var save = OracleSaveData.CreateStandardGame(OracleGame.Ages);
        using var fixture = RoomEntityValidationFixture.ForRoot(root, new() { SaveData = save });
        var manager = fixture.Manager;
        var memory = manager.RuntimeState;
        manager.LoadRoom(0, _world.LoadRoom(0, 0x82));
        manager.BeginScreenTransition(0, _world.LoadRoom(0, 0x83), new Vector2(160, 0));
        var fairy = manager.EntityAdapters<GreatFairyRoomEntity>().Single();
        var trigger = manager.EntityAdapters<WingDungeonCollapseRoomEntity>().Single();
        int fairySlot = manager.InteractionSlots.IndexOf(fairy), triggerSlot = manager.InteractionSlots.IndexOf(trigger);
        FailIf(fairySlot < 0 || triggerSlot < 0 || fairySlot >= triggerSlot,
            "The original placed order must allocate the rejected fairy before the collapse trigger.");

        var native = new DialogueRom(save);
        native[memory.FieldAddress("wActiveGroup")] = 0;
        native[memory.FieldAddress("wActiveRoom")] = 0x83;
        native[0xcf43] = 0xc3;
        native.AddNpc(fairySlot, 0xd5, 0, 0x58, 0x28);
        native.AddNpc(triggerSlot, 0xdc, 2, 0x38, 0x48);
        int fairyAddress = 0xd040 + fairySlot * 0x100, triggerAddress = 0xd040 + triggerSlot * 0x100;
        int scrollAddress = memory.FieldAddress("wScrollMode"), graphics = memory.FieldAddress("wLoadedObjectGfx");
        manager.ObjectGraphics.ClearResidentHeaders();
        memory.SetWramByte(graphics - 2, 0);

        void Visit(int scrollMode)
        {
            native[scrollAddress] = (byte)scrollMode;
            memory.SetField("wScrollMode", (byte)scrollMode);
            native.InitializeNpcInteractions();
            manager.AdvanceEntityFrames(1.0 / 60.0, _player);
            FailIf((manager.InteractionSlots.IndexOf(fairy) >= 0) != (native[fairyAddress] != 0) ||
                (manager.InteractionSlots.IndexOf(trigger) >= 0) != (native[triggerAddress] != 0),
                $"Room 0:83 scroll mode {scrollMode}: interaction retirement differs from ROM.");
            FailIf(memory.ReadField("wDiggingUpEnemiesForbidden") != native[0xccde],
                "The pending collapse trigger must publish its real interaction page.");
        }

        Visit(8);
        FailIf(native[fairyAddress] != 0x81 || fairy.Finished || fairy.Npc.Visible ||
            native[triggerAddress + 4] != 0 ||
            memory.ReadWramByte(graphics) != native[graphics] || native[graphics] == 0,
            "The inactive fairy must still initialize graphics during the scroll; the rock keeps the trigger in state zero.");
        Visit(8);
        manager.FinishScreenTransition();
        Visit(1);
        FailIf(!fairy.Finished || trigger.Finished,
            "Only the rejected fairy retires on the first normal interaction visit.");

        manager.BeginScreenTransition(0, _world.LoadRoom(0, 0x93), new Vector2(0, 128));
        native[triggerAddress] = 2;
        native[0xccde] = 0; // the new room's initialization clears the old gate.
        Visit(8);
        FailIf(!trigger.Finished, "The state-zero trigger must retire on its outgoing visit.");
        manager.FinishScreenTransition();
        root.QueueFree();
    }

    private void ValidateRoom083GreatFairyAppearance(NpcDatabase npcs)
    {
        var root = new Node { Name = "Room083GreatFairyValidation" };
        AddChild(root);
        var save = OracleSaveData.CreateStandardGame(OracleGame.Ages);
        save.SetLinkedGame(true);
        save.WriteWramByte(AgesWramAddress.wEssencesObtained, 0x02);
        var sounds = new List<int>();
        using var fixture = RoomEntityValidationFixture.ForRoot(
            root, new() { Npcs = npcs, SaveData = save });
        RoomEntityManager manager = fixture.Manager;
        manager.SoundRequested += sounds.Add;
        manager.LoadRoom(0, _world.LoadRoom(0, 0x82));
        manager.BeginScreenTransition(
            0, _world.LoadRoom(0, 0x83), new Vector2(160, 0));

        NpcCharacter fairy = manager.Entities<NpcCharacter>().Single(npc =>
            npc.Record.Id == 0xd5 && npc.Record.SubId == 0x00);
        _player.WarpTo(
            fairy.Position + Vector2.Down * 12.0f, recordSafe: false);
        _player.Face(Vector2I.Up);
        FailIf(
            fairy.Visible || fairy.ScriptVisible ||
            !fairy.BlocksLinkCenter(fairy.Position),
            "The room 0:83 Great Fairy was not hidden but solid during " +
            "its source spawn wait.");

        // Preserve the actual fairy slot during the scroll; once outgoing
        // slots retire, its first puff can allocate an earlier page.
        DialogueRom? native = _skipRomValidation ? null : new DialogueRom(save);
        int fairySlot = manager.InteractionSlot(fairy);
        if (native is not null)
        {
            native.InitializeGameplay(_world.LoadRoom(0,0x83), manager.Random.CaptureState(),
                (int)_player.Position.X,(int)_player.Position.Y);
            native[0xcc01] = 1; // wIsLinkedGame
            native[0xcd00] = 8;
            native[0xcc2c] = 0xd0; // wLinkObjectIndex
            var trigger = manager.EntityAdapters<WingDungeonCollapseRoomEntity>().Single();
            int triggerSlot = manager.InteractionSlots.IndexOf(trigger);
            native.AddNpc(fairySlot,0xd5,0,0x58,0x28);
            native.AddNpc(triggerSlot,0xdc,2,0x38,0x48);
            native[0xcf43] = 0xc3;
        }
        for (int update = 0; update < 40; update++)
        {
            manager.AdvanceEntityFrames(1.0 / 60.0, _player);
            if (native is not null) { native[0xcc00]=(byte)manager.FrameCounter; native.InitializeNpcInteractions(); }
        }
        FailIf(
            sounds.Count != 0 || native is not null && native.Sounds.Count != 0 ||
            manager.Entities<StationaryDebrisEffect>().Count != 0 ||
            fairy.Visible,
            "The Great Fairy advanced its always-update script while " +
            "the destination room was scrolling.");

        manager.FinishScreenTransition();
        if (native is not null) native[0xcd00] = 1;
        int fairyAddress = 0xd040 + fairySlot * 256;
        void Visit()
        {
            manager.AdvanceEntityFrames(1.0 / 60.0, _player);
            if (native is null) return;
            native[0xcc00] = (byte)manager.FrameCounter;
            native.InitializeNpcInteractions();
            FailIf(!sounds.SequenceEqual(native.Sounds) ||
                fairy.ScriptVisible != ((native[fairyAddress + 0x1a] & 0x80) != 0) ||
                fairy.ScriptDrawOffset.Y != (sbyte)native[fairyAddress + 0x0f],
                $"Great Fairy source script visit {manager.FrameCounter}: visibility, Z or sounds differ from ROM ({string.Join(',',sounds)}/{string.Join(',',native.Sounds)}).");
        }
        Visit();
        FailIf(sounds.Count != 0 || fairy.Visible || manager.Entities<StationaryDebrisEffect>().Count != 0,
            "The first normal visit consumes the original pending script jump; no puff yet.");
        Visit();
        FailIf(!sounds.SequenceEqual(new[]{SoundId.SndKillEnemy}) || fairy.Visible ||
            manager.Entities<StationaryDebrisEffect>().Count != 0,
            "The source playsound yields before creating the puff.");
        Visit();
        StationaryDebrisEffect puff = manager.Entities<StationaryDebrisEffect>().Single();
        int puffSlot = manager.InteractionSlots.IndexOf(manager.EntityAdapters<StationaryDebrisRoomEntity>().Single());
        int nativePuffSlot = native is null ? puffSlot : Enumerable.Range(2,14).Single(slot => native[0xd040+slot*256]!=0 && native[0xd041+slot*256]==5);
        int puffAddress = 0xd040 + nativePuffSlot * 256;
        FailIf(puffSlot != nativePuffSlot || puffSlot >= fairySlot || native is not null && native[puffAddress+4]!=0 ||
            puff.ElapsedUpdates!=0 || puff.ZHigh != -16 || native is not null && puff.ZHigh!=(sbyte)native[puffAddress+0x0f] || fairy.Visible ||
            manager.FindTalkTarget(_player)!=null,
            "The source puff reserves the earlier physical slot without advancing it.");
        Visit();
        FailIf(puff.ElapsedUpdates != 1 || native is not null && native[puffAddress+4] == 0 ||
            !sounds.SequenceEqual(new[]{SoundId.SndKillEnemy,SoundId.SndPoof}) ||
            fairy.Visible || manager.FindTalkTarget(_player)!=null,
            "The earlier-slot puff initializes on the next visit, and the fairy starts wait 32.");
        for (int update = 0; update < 31; update++) Visit();
        FailIf(fairy.Visible || sounds.Contains(SoundId.MusFairyFountain),
            "The Great Fairy appeared before its 32-update source wait.");
        Visit();
        FailIf(fairy.Visible || sounds.Count(sound => sound == SoundId.MusFairyFountain) != 1,
            "The source setmusic yields before publishing fairy visibility.");
        Visit();
        FailIf(!fairy.Visible || !fairy.ScriptVisible || !ReferenceEquals(manager.FindTalkTarget(_player), fairy),
            "The Great Fairy did not reveal and become talkable after the source music command.");
        while (manager.FrameCounter < 80) Visit();
        FailIf(manager.FrameCounter != 80 || fairy.ScriptDrawOffset != new Vector2(0,-17),
            "The Great Fairy lost the source frame-$50 -1 Z-height step after scrolling.");

        manager.TextActiveSource = static () => true;
        if (native is not null) native[0xcba0] = 1;
        for (int update = 0; update < 8; update++) Visit();
        FailIf(manager.FrameCounter != 88 || fairy.ScriptDrawOffset != new Vector2(0,-17),
            "INTERAC_GREAT_FAIRY's enabled bit 7 did not preserve its animation/Z update while wTextIsActive was set.");

        manager.Clear();
        RemoveChild(root);
        root.Free();
    }

    private void ValidateRoom083DialogueAndSign(
        LinkedGameNpcDatabaseRecord fairyData)
    {
        bool linkedBefore = _saveData.IsLinkedGame;
        byte essencesBefore = _saveData.ReadWramByte(AgesWramAddress.wEssencesObtained);
        byte gameIdLowBefore = _saveData.ReadWramByte(AgesWramAddress.wUnappraisedRingsEnd);
        byte gameIdHighBefore = _saveData.ReadWramByte(0xc601);
        byte shortSecretBefore = _saveData.ReadWramByte(AgesWramAddress.wShortSecretIndex);
        bool beganBefore = _saveData.HasGlobalFlag(fairyData.BeganFlag);

        try
        {
            _dialogue.Close();
            _saveData.SetLinkedGame(true);
            _saveData.WriteWramByte(
                AgesWramAddress.wEssencesObtained, (byte)(essencesBefore | 0x02));
            _saveData.WriteWramByte(AgesWramAddress.wUnappraisedRingsEnd, 0x34);
            _saveData.WriteWramByte(0xc601, 0x12);
            _saveData.SetGlobalFlag(fairyData.BeganFlag, value: false);
            _saveData.CommitInventoryChange();

            LoadValidationRoom(0, 0x83);
            NpcCharacter fairy = _entities.Entities<NpcCharacter>().Single(
                npc => npc.Record.Id == 0xd5 && npc.Record.SubId == 0x00);
            // State zero executes sound/puff in its two script visits; then
            // wait 32 and setmusic each yield before the visibility command.
            for (int update = 0; update < 34; update++)
                _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
            FailIf(fairy.Visible,"Great Fairy cold initialization revealed before the source music yield.");
            _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
            FailIf(
                !fairy.Visible,
                "The linked+D2 Great Fairy predicate did not survive " +
                "actual room loading and its appearance wait.");

            _player.WarpTo(new Vector2(0x28, 0x46), recordSafe: false);
            _player.Face(Vector2I.Up);
            ApproachTileWall();
            FailIf(
                !_interactions.TryInteract(_player) ||
                !_dialogue.CurrentMessage.Contains(
                    "Ancient Cave", StringComparison.Ordinal) ||
                !_dialogue.CurrentMessage.Contains(
                    "Crumbles", StringComparison.Ordinal),
                "Room 0:83's $dc:$02 sign did not open its imported text.");
            _dialogue.Close();
            _interactions.Update(1.0 / 60.0, _player);

            _player.WarpTo(
                fairy.Position + Vector2.Down * 12.0f, recordSafe: false);
            _player.Face(Vector2I.Up);
            void CompleteLinkedChoiceWait()
            {
                for (int update = 0; update <= 20; update++)
                    _interactions.Update(1.0 / 60.0, _player);
            }
            FailIf(
                !_interactions.TryInteract(_player) ||
                !_dialogue.ChoiceActive ||
                !_dialogue.CurrentMessage.Contains(
                    "Labrynna", StringComparison.Ordinal),
                "The Great Fairy did not open TX_4d1e's Yes/No offer.");
            _dialogue.SubmitChoiceForValidation(1);
            CompleteLinkedChoiceWait();
            FailIf(
                _dialogue.ChoiceActive ||
                !_dialogue.CurrentMessage.Contains(
                    "Come back", StringComparison.Ordinal),
                "Choosing No did not follow linkedGameNpcScript to TX_4d1f.");
            _dialogue.Close();
            _interactions.Update(1.0 / 60.0, _player);

            FailIf(!_interactions.TryInteract(_player), "The Great Fairy offer loop could not be restarted.");
            _dialogue.SubmitChoiceForValidation(0);
            CompleteLinkedChoiceWait();
            _interactions.Update(1.0 / 60.0, _player);
            FailIf(
                !_dialogue.ChoiceActive ||
                !_dialogue.CurrentMessage.Contains(
                    "sunken", StringComparison.Ordinal) ||
                !_dialogue.CurrentMessage.Contains(
                    "Temple", StringComparison.Ordinal),
                "Choosing Yes did not open TX_4d20's confirmation.");
            _dialogue.SubmitChoiceForValidation(1);
            CompleteLinkedChoiceWait();
            FailIf(
                !_dialogue.ChoiceActive || _dialogue.SelectedChoice != 1,
                "Choosing No did not repeat the Great Fairy confirmation.");
            _dialogue.SubmitChoiceForValidation(0);
            CompleteLinkedChoiceWait();
            FailIf(
                !_dialogue.ChoiceActive ||
                _dialogue.CurrentMessage.Contains(
                    "\\secret1", StringComparison.Ordinal) ||
                !_saveData.HasGlobalFlag(fairyData.BeganFlag) ||
                _saveData.ReadWramByte(AgesWramAddress.wShortSecretIndex) != 0x26,
                "The Great Fairy did not generate/substitute the Temple " +
                "secret and set GLOBALFLAG_BEGAN_TEMPLE_SECRET.");
            _dialogue.SubmitChoiceForValidation(1);
            CompleteLinkedChoiceWait();
            FailIf(
                !_dialogue.ChoiceActive || _dialogue.SelectedChoice != 1,
                "Choosing No did not repeat TX_4d21's generated secret.");
            _dialogue.SubmitChoiceForValidation(0);
            CompleteLinkedChoiceWait();
            FailIf(
                _dialogue.ChoiceActive ||
                !_dialogue.CurrentMessage.Contains(
                    "Thank you", StringComparison.Ordinal),
                "Confirming the Temple secret did not show TX_4d22.");
            _dialogue.Close();
            _interactions.Update(1.0 / 60.0, _player);
        }
        finally
        {
            _dialogue.Close();
            LoadValidationRoom(0, 0x11);
            _saveData.SetLinkedGame(linkedBefore);
            _saveData.WriteWramByte(AgesWramAddress.wEssencesObtained, essencesBefore);
            _saveData.WriteWramByte(AgesWramAddress.wUnappraisedRingsEnd, gameIdLowBefore);
            _saveData.WriteWramByte(0xc601, gameIdHighBefore);
            _saveData.WriteWramByte(AgesWramAddress.wShortSecretIndex, shortSecretBefore);
            _saveData.SetGlobalFlag(fairyData.BeganFlag, beganBefore);
            _saveData.CommitInventoryChange();
        }
    }

    [Godot.IgnoreMember]
    private void ValidateRoom083PickupDispatchRom() => ValidateRoom083WingDungeonCollapse(compareNative: true);

    [Godot.IgnoreMember]
    private void ValidateRoom083WingDungeonCollapse(bool compareNative = false)
    {
        bool roomFlagBefore = _saveData.HasRoomFlag(
            0, 0x83, OracleSaveData.RoomFlag80);
        bool linkedRoomFlagBefore = _saveData.HasRoomFlag(
            0, 0x73, OracleSaveData.RoomFlag80);
        bool remoteRoomFlagBefore = _saveData.HasRoomFlag(
            0, 0x83, OracleSaveData.RoomFlag40);
        int makuStateBefore = _saveData.MakuTreeState;
        int makuMapTextBefore = _saveData.MakuMapTextPresent;
        bool linkedBefore = _saveData.IsLinkedGame;
        WingDungeonCollapseEvent collapse =
            _roomEvents.Get<WingDungeonCollapseEvent>();
        RemoteMakuWingDungeonEvent remoteMaku =
            _roomEvents.Get<RemoteMakuWingDungeonEvent>();
        BraceletDatabaseRecord braceletData = new BraceletDatabase(AgesGameContent.AssetRoot).Data;
        Vector2 rock = new(0x38, 0x48);

        try
        {
            _saveData.SetRoomFlag(
                0, 0x83, OracleSaveData.RoomFlag80, value: false);
            _saveData.SetRoomFlag(
                0, 0x73, OracleSaveData.RoomFlag80, value: false);
            _saveData.SetRoomFlag(
                0, 0x83, OracleSaveData.RoomFlag40, value: false);
            _saveData.SetLinkedGame(false);
            _saveData.SetMakuMapTextPresent(0);
            _inventory.GiveTreasure(
                _treasures.GetObject("TREASURE_OBJECT_BRACELET_00"));
            _inventory.EquipB(TreasureId.Bracelet);
            LoadValidationRoom(0, 0x83);
            byte[] facadeAttributes = ReadRoom083FacadeAttributes();
            FailIf(
                _inventory.BraceletLevel < 1 ||
                _currentRoom.GetMetatile(rock) != 0xc3 ||
                collapse.Stage != WingDungeonCollapseStage.AwaitingRockLift,
                "Room 0:83 did not arm $dc:$02 over its source $c3 rock.");
            var placement = _entities.EntityAdapters<WingDungeonCollapseRoomEntity>().Single();
            FailIf(_runtimeState.ReadWramByte(AgesWramAddress.wDiggingUpEnemiesForbidden) != 0,
                "The digging gate must not be written before the physical interaction visit.");
            _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
            FailIf(_runtimeState.ReadWramByte(AgesWramAddress.wDiggingUpEnemiesForbidden) !=
                0xd0 + _entities.InteractionSlots.RequireIndex(placement),
                "Room 0:83 $dc:$02 did not publish its digging gate during the physical visit.");

            _player.WarpTo(rock + Vector2.Left * 10, recordSafe: false);
            _player.Face(Vector2I.Right);
            PublishWallProbesForValidation(_player);
            _sound.ClearPlayRequestAudit();
            FailIf(
                !_playerWorld.TryUseBracelet(
                    _player, primaryButton: false) ||
                _bracelet.State != BraceletState.GrabbingWall,
                "The Power Bracelet could not grab room 0:83's $c3 rock.");
            for (int update = 0;
                 update < braceletData.GrabPullFrames - 1;
                 update++)
            {
                FailIf(
                    !_playerWorld.UpdateBracelet(
                        _player,
                        Vector2.Left,
                        primaryHeld: false,
                        secondaryHeld: true,
                        itemButtonJustPressed: false) ||
                    _currentRoom.GetMetatile(rock) != 0xc3,
                    "Room 0:83's rock moved before the Bracelet's " +
                    "11-update pull boundary.");
            }
            FailIf(
                !_playerWorld.UpdateBracelet(
                    _player,
                    Vector2.Left,
                    primaryHeld: false,
                    secondaryHeld: true,
                    itemButtonJustPressed: false) ||
                _bracelet.State != BraceletState.Lifting ||
                _currentRoom.GetMetatile(rock) != 0x3a ||
                collapse.Stage !=
                    WingDungeonCollapseStage.AwaitingRockLift,
                "Bracelet must leave ground $3a and state zero until the $dc:$02 visit.");

            // The rock replacement is observed by the placed $dc state-zero
            // handler before its state-one grab admission.
            BraceletRom? stateZeroRom = null;
            int placementAddress = 0xd040 + _entities.InteractionSlots.RequireIndex(placement) * 256;
            if (compareNative)
            {
                stateZeroRom = new BraceletRom(_currentRoom, _player.PrecisePosition, ObjectDirection.Right, 0xff);
                stateZeroRom.LoadSave(_saveData);
                stateZeroRom[0xcc2d] = 0; stateZeroRom[0xcc30] = 0x83;
                stateZeroRom[placementAddress] = 1;
                stateZeroRom[placementAddress + 1] = 0xdc;
                stateZeroRom[placementAddress + 2] = 2;
                stateZeroRom[placementAddress + 0x0b] = (byte)rock.Y;
                stateZeroRom[placementAddress + 0x0d] = (byte)rock.X;
                FailIf(stateZeroRom[0xcf43] != 0x3a,
                    "State-zero ROM fixture must begin after the unmodified Bracelet ground write.");
                stateZeroRom.AdvanceInteractions(_entities.FrameCounter);
            }
            _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
            FailIf(_currentRoom.GetMetatile(rock) != 0x1c ||
                collapse.Stage != WingDungeonCollapseStage.AwaitingPickup ||
                stateZeroRom is not null && (stateZeroRom[0xcf43] != _currentRoom.GetMetatile(rock) ||
                    stateZeroRom[placementAddress + 4] != _runtimeState.ReadWramByte(placementAddress + 4) ||
                    stateZeroRom[0xccde] != _runtimeState.ReadWramByte(AgesWramAddress.wDiggingUpEnemiesForbidden)),
                "$dc:$02 must exactly reproduce ground, state and digging gate on its own physical visit.");
            int liftUpdates = braceletData.LiftLowFrames +
                braceletData.LiftMidFrames +
                braceletData.LiftHighFrames;
            for (int update = 0; update < liftUpdates - 1; update++)
            {
                FailIf(
                    !_playerWorld.UpdateBracelet(
                    _player,
                    Vector2.Zero,
                    primaryHeld: false,
                    secondaryHeld: false,
                    itemButtonJustPressed: false),
                    "Room 0:83's Bracelet lift ended before grab state $83.");
            }
            bool stillLifting = _playerWorld.UpdateBracelet(
                _player, Vector2.Zero, primaryHeld: false, secondaryHeld: false,
                itemButtonJustPressed: false);
            FailIf(stillLifting || collapse.Stage != WingDungeonCollapseStage.AwaitingPickup,
                "The Bracelet parent may finish lifting, but the original interaction owns pickup admission.");
            // The later Link direction write belongs to the same main visit.
            _player.Face(Vector2I.Left);
            var controller = _entities.EntityAdapters<WingDungeonCollapseRoomEntity>().Single();
            int address = 0xd040 + _entities.InteractionSlots.RequireIndex(controller) * 256;
            BraceletRom? native = null;
            if (compareNative)
            {
                native = new BraceletRom(_currentRoom, _player.PrecisePosition, 3, 0xff);
                native.LoadSave(_saveData);
                native.SetNativeByte(_runtimeState.FieldAddress("wLinkGrabState"), 0x83);
                native[0xd024] = 0x80;
                native[address] = 1; native[address + 1] = 0xdc; native[address + 2] = 2; native[address + 4] = 1;
                native[address + 0x0b] = 0x48; native[address + 0x0d] = 0x38;
                native.Word(0xd018, 0xdc00);
                native[0xd200] = 3; native[0xd201] = 0x16;
                native[0xdc00] = 3; native[0xdc01] = 0x16; native[0xdc02] = 0xc3; native[0xdc04] = 2;
                native.AdvanceInteractions(_entities.FrameCounter);
            }
            _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
            FailIf(collapse.Stage != WingDungeonCollapseStage.PickupWait || collapse.Counter != 30 ||
                !_player.CutsceneControlled || !_player.IsCarryingObject || _player.FacingVector != Vector2I.Right ||
                _sound.PlayRequestsFor(SoundId.SndCtrlStopMusic) != 1,
                "The native interaction visit, not the Bracelet callback, must face Link right and begin its 30-update hold.");
            if (native is not null)
            {
                FailIf(native[0xd008] != 1 || native[address + 4] != 2 || native[address + 6] != 30 ||
                    _runtimeState.ReadWramByte(address + 4) != native[address + 4] ||
                    _runtimeState.ReadWramByte(address + 6) != native[address + 6],
                    "Clean-ROM $dc:$02 state-one dispatch must preserve the direction and original counter.");
                var linkSlot = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["special"][0];
                foreach (var (field, offset) in new (string, int)[] { ("id", 1), ("state", 4), ("substate", 5), ("collision_type", 0x24) })
                    FailIf(!linkSlot.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != native[0xd000 + offset],
                        $"Wing collapse must retain normal Link {field}: {value}/{native[0xd000 + offset]}.");
                FailIf(_runtimeState.ReadField("wDisabledObjects") != native[0xcc8a] ||
                    _runtimeState.ReadField("wMenuDisabled") != native.ReadNativeByte(_runtimeState.FieldAddress("wMenuDisabled")),
                    "Wing collapse uses the source's actual disable and menu masks, not a cutscene identity override.");
            }

            AdvanceRoom083Collapse(collapse, 29);
            if (native is not null)
                for (int visit = 0; visit < 29; visit++) native.AdvanceInteractions(_entities.FrameCounter);
            FailIf(
                collapse.Stage != WingDungeonCollapseStage.PickupWait ||
                collapse.Counter != 1 ||
                !_player.IsCarryingObject,
                "The lifted rock or pickup wait ended before update 30.");
            AdvanceRoom083Collapse(collapse, 1);
            if (native is not null)
            {
                native.AdvanceInteractions(_entities.FrameCounter);
                var tile = _bracelet.LiftedObject;
                FailIf(native[0xdc04] != 2 || native[0xdc05] != 3 || native[0xdc09] != 0xff ||
                    native[0xd200] != 0 || native[address + 5] != 1 || native[address + 6] != 60 ||
                    tile is not { NativeDropPending: true } ||
                    _runtimeState.ReadWramByte(address + 5) != native[address + 5] ||
                    _runtimeState.ReadWramByte(address + 6) != native[address + 6],
                    "The original terminal pickup visit marks the retained child for next-ITEM dispatch and starts the shake.");
                for (int visit = 0; visit < 59; visit++)
                {
                    native.AdvanceInteractions(_entities.FrameCounter);
                    native.AdvanceScreenShake();
                    AdvanceRoom083Collapse(collapse, 1);
                }
                FailIf(native[address + 6] != 1 || collapse.Counter != native[address + 6] ||
                    _entities.ScreenShakeCounter != native[0xcd18] ||
                    _entities.HorizontalScreenShakeCounter != native[0xcd19],
                    $"The native two-axis camera pass consumes the source $28 shake counter; port={_entities.ScreenShakeCounter}, ROM={native[0xcd18]}.");
                return;
            }
            NpcCharacter exclamation =
                _entities.Entities<NpcCharacter>().Single(npc =>
                    npc.Record.Id == 0x9f &&
                    npc.Record.SubId == 0x00 &&
                    npc.Active);
            FailIf(
                collapse.Stage !=
                    WingDungeonCollapseStage.PreCollapseShake ||
                collapse.Counter != 60 ||
                exclamation.Position != new Vector2(0x38, 0x40) ||
                _player.IsCarryingObject ||
                _sound.PlayRequestsFor(SoundId.SndClink) != 1,
                "Update 30 did not create the 60-update exclamation and " +
                "drop Link's held rock.");

            AdvanceRoom083Collapse(collapse, 59);
            FailIf(
                collapse.Counter != 1 ||
                collapse.Stage !=
                    WingDungeonCollapseStage.PreCollapseShake ||
                _entities.ScreenShakeCounter != 0x27,
                "The pre-collapse interaction lost its 60-update/$28 source shake, " +
                "including the subsequent native camera decrement.");
            AdvanceRoom083Collapse(collapse, 1);
            FailIf(
                collapse.Stage != WingDungeonCollapseStage.CollapseStart ||
                _saveData.HasRoomFlag(
                    0, 0x83, OracleSaveData.RoomFlag80),
                "The room flag was written before CUTSCENE_D2_COLLAPSE " +
                "began on the following update.");
            AdvanceRoom083Collapse(collapse, 1);
            FailIf(
                collapse.Stage != WingDungeonCollapseStage.InitialWait ||
                collapse.Counter != 60 ||
                !_saveData.HasRoomFlag(
                    0, 0x83, OracleSaveData.RoomFlag80) ||
                !_saveData.HasRoomFlag(
                    0, 0x73, OracleSaveData.RoomFlag80),
                "CUTSCENE_D2_COLLAPSE did not set room $83/$73 flag $80 " +
                "and begin its 60-update tilemap hold.");

            AdvanceRoom083Collapse(collapse, 59);
            FailIf(
                collapse.Counter != 1 ||
                _sound.PlayRequestsFor(
                    SoundId.SndDoorClose) != 0,
                "The first collapsing map appeared before the source " +
                "60-update hold.");
            AdvanceRoom083Collapse(collapse, 1);
            FailIf(
                collapse.Stage != WingDungeonCollapseStage.FirstPhase ||
                collapse.DustCounter != 0x6a,
                "The collapse did not allocate INTERAC_97 at update 60.");
            AdvanceRoom083Collapse(collapse, 1);
            AssertRoom083CollapseMap(
                collapse.Maps[0], facadeAttributes);
            FailIf(
                collapse.Stage != WingDungeonCollapseStage.PhaseWait ||
                collapse.Counter != 30 ||
                collapse.Phase != 1 ||
                collapse.DustCounter != 0x69 ||
                _entities.Entities<StationaryDebrisEffect>().Count == 0 ||
                _sound.PlayRequestsFor(
                    SoundId.SndDoorClose) != 1,
                "The first 6x6 collapse map, door-close sound, or " +
                "INTERAC_97 puff boundary diverged.");

            for (int phase = 1; phase < collapse.Maps.Count; phase++)
            {
                AdvanceRoom083Collapse(collapse, 29);
                FailIf(collapse.Counter != 1, $"Collapse phase {phase} ended before update 30.");
                AdvanceRoom083Collapse(collapse, 1);
                AssertRoom083CollapseMap(
                    collapse.Maps[phase], facadeAttributes);
                FailIf(
                    _sound.PlayRequestsFor(
                    SoundId.SndDoorClose) != phase + 1,
                    $"Collapse phase {phase} did not request " +
                    "SND_DOORCLOSE exactly once.");
            }

            FailIf(
                collapse.Stage != WingDungeonCollapseStage.FinalWait ||
                collapse.Counter != 60,
                "The collapsed entrance did not begin its final " +
                "60-update hold.");
            AssertRoom083FinalFacade();
            AdvanceRoom083Collapse(collapse, 59);
            FailIf(
                collapse.Stage != WingDungeonCollapseStage.FinalWait ||
                collapse.Counter != 1,
                "The collapsed entrance released input before the final wait.");
            AdvanceRoom083Collapse(collapse, 1);
            FailIf(
                collapse.Stage != WingDungeonCollapseStage.Finish ||
                !_player.CutsceneControlled,
                "CUTSCENE_D2_COLLAPSE skipped its terminal state-4 update.");
            AdvanceRoom083Collapse(collapse, 1);
            FailIf(
                collapse.Stage != WingDungeonCollapseStage.Completed ||
                _player.CutsceneControlled ||
                _runtimeState.ReadField("wDisabledObjects") != 0x81 ||
                _runtimeState.ReadField("wMenuDisabled") != 0x80 ||
                _sound.PlayRequestsFor(_sound.Data.RoomMusic(0, 0x83)) != 1 ||
                _sound.ActiveMusic != SoundId.MusMakuTree ||
                remoteMaku.Stage != RemoteMakuEventStage.Running ||
                remoteMaku.Record.Var03 != 1 ||
                remoteMaku.Record.StandardTextId != 0x05b1,
                "Wing Dungeon collapse must restore room music before the newly " +
                "allocated $8a:$00/v$01 runs disableinput and setmusic on the same object pass. " +
                $"Stage={remoteMaku.Stage}, disabled objects={_runtimeState.ReadField("wDisabledObjects"):x2}, " +
                $"menu={_runtimeState.ReadField("wMenuDisabled"):x2}, " +
                $"music={_sound.ActiveMusic}, room requests={_sound.PlayRequestsFor(_sound.Data.RoomMusic(0, 0x83))}.");

            for (int update = 0;
                 update < 700 && !_dialogue.IsOpen;
                 update++)
            {
                StepRoomEventFrames(1);
            }
            FailIf(
                !_dialogue.IsOpen ||
                !_dialogue.CurrentMessage.Contains(
                    "support", StringComparison.Ordinal) ||
                !_dialogue.CurrentMessage.Contains(
                    "Nayru's House", StringComparison.Ordinal) ||
                _saveData.MakuMapTextPresent != 0xb1,
                "The post-collapse remote Maku object did not show " +
                "TX_05b1 and map-text byte $b1.");
            _dialogue.Close();
            for (int update = 0;
                 update < 100 && remoteMaku.HasState;
                 update++)
            {
                StepRoomEventFrames(1);
            }
            FailIf(
                remoteMaku.HasState ||
                _player.CutsceneControlled ||
                !_saveData.HasRoomFlag(
                    0, 0x83, OracleSaveData.RoomFlag40) ||
                _saveData.MakuTreeState != makuStateBefore + 1,
                "TX_05b1's shared remote-Maku lane did not restore input, " +
                "set room flag $40, and increment wMakuTreeState.");

            LoadValidationRoom(0, 0x11);
            LoadValidationRoom(0, 0x83);
            FailIf(
                _currentRoom.GetMetatile(rock) != 0x1c ||
                collapse.HasState,
                "Room 0:83 did not restore its collapsed state or retired " +
                "$dc:$02 after re-entry.");
            AssertRoom083CollapseMap(
                collapse.Maps[^1], facadeAttributes);
            AssertRoom083FinalFacade();
        }
        finally
        {
            LoadValidationRoom(0, 0x11);
            _saveData.SetRoomFlag(
                0, 0x83, OracleSaveData.RoomFlag80, roomFlagBefore);
            _saveData.SetRoomFlag(
                0, 0x73, OracleSaveData.RoomFlag80, linkedRoomFlagBefore);
            _saveData.SetRoomFlag(
                0, 0x83, OracleSaveData.RoomFlag40, remoteRoomFlagBefore);
            _saveData.SetMakuTreeState(makuStateBefore);
            _saveData.SetMakuMapTextPresent(makuMapTextBefore);
            _saveData.SetLinkedGame(linkedBefore);
        }
    }

    private void AdvanceRoom083Collapse(
        WingDungeonCollapseEvent collapse,
        int updates)
    {
        for (int update = 0; update < updates; update++)
        {
            // Match the native main-thread/object-pass order. The placed
            // trigger owns the first two states; the selected cutscene runs
            // its handler before objects, including its new emitter/actors.
            collapse.AdvanceBeforeObjects();
            _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
            _entities.UpdateHeldObjectPosition(_player);
            if (_runtimeState.ReadField("wCutsceneTrigger") == 0x1a)
                NativeCutsceneRequest.TrySelect(_runtimeState, _ => { });
        }
    }

    private void AssertRoom083CollapseMap(
        WingDungeonCollapseMapRecord map,
        IReadOnlyList<byte> expectedAttributes)
    {
        int index = 0;
        for (int y = 0; y < 6; y++)
        for (int x = 0; x < 6; x++)
        {
            byte actual =
                _currentRoom.GetBackgroundSubtileForValidation(8 + x, y);
            byte expected = map.TileIds[index++];
            byte attribute =
                _currentRoom.GetBackgroundAttributeForValidation(8 + x, y);
            FailIf(
                actual != expected ||
                attribute != expectedAttributes[index - 1],
                $"Wing Dungeon collapse phase {map.Phase} BG tile " +
                $"({x},{y}) was ${actual:x2}/attr ${attribute:x2}, " +
                $"expected ${expected:x2}/attr " +
                $"${expectedAttributes[index - 1]:x2}.");
        }
    }

    private byte[] ReadRoom083FacadeAttributes()
    {
        var attributes = new byte[36];
        int index = 0;
        for (int y = 0; y < 6; y++)
        for (int x = 0; x < 6; x++)
        {
            attributes[index++] =
                _currentRoom.GetBackgroundAttributeForValidation(8 + x, y);
        }
        return attributes;
    }

    private void AssertRoom083FinalFacade()
    {
        WingDungeonCollapseRecord record =
            _roomEvents.Get<WingDungeonCollapseEvent>().Record;
        int index = 0;
        for (int y = 0; y < record.FacadeHeight; y++)
        for (int x = 0; x < record.FacadeWidth; x++)
        {
            Vector2 center = new(
                (4 + x) * OracleRoomData.MetatileSize + 8,
                y * OracleRoomData.MetatileSize + 8);
            TerrainInfo terrain = _currentRoom.GetTerrainInfo(center);
            FailIf(
                terrain.Tile != record.FinalTiles[index] ||
                terrain.Collision != record.FinalCollisions[index],
                $"Collapsed Wing Dungeon facade ({x},{y}) was " +
                $"tile/collision ${terrain.Tile:x2}/" +
                $"${terrain.Collision:x2}, expected " +
                $"${record.FinalTiles[index]:x2}/" +
                $"${record.FinalCollisions[index]:x2}.");
            index++;
        }
    }
}
