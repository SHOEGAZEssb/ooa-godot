
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidatePalaceRalphRom()
    {
        ValidatePalaceRalphIncomingSlots();
        foreach (bool batched in new[] { false, true })
        {
            ReinitializeGameplayForValidation();
            _inventory.GiveTreasure(TreasureId.Sword, 1);
            _inventory.GiveTreasure(TreasureId.Essence, 5);
            _saveData.SetGlobalFlag(AgesGlobalFlag.Flag0b);
            LoadValidationRoom(1, 0x36);
            _player.WarpTo(new(0x50, 0x7f));
            FailIf(_collision.Collides(_player.Position), "Ralph scroll approach must use the $1:$36 south aisle.");
            _transitions.BeginValidationScroll(_player, Vector2I.Down, 0x46);
            StepGameplayUpdates(_transitions.ScrollTotalFrames, Vector2.Zero, batched: batched);
            _inventory.EquipA(0); _inventory.EquipB(0);
            NpcCharacter ralph = _entities.Entities<NpcCharacter>().Single(npc => npc.Record.Id == 0x37);
            var palace = _roomEvents.Get<DekuForestPalaceEvent>();
            var trace = new ValidationCutsceneTrace();
            _roomEvents.CommandTraceSink = trace;
            var rom = new SomariaRom(_saveData, _random.CaptureState(), _currentRoom, 0,
                (int)_player.Position.X, (int)_player.Position.Y) { CompanionDispatchEnabled = true };
            rom.InitializeLinkGameplay();
            rom.InitializeLinkWalkingAnimation();
            rom[0xcd02] = 2; // native entry direction for $1:$36 -> $1:$46.
            const int slot = 0xd440; // isolated native actor; the dispatcher still allocates its effect in slot order.
            rom[slot] = 1; rom[slot + 1] = 0x37; rom[slot + 2] = 9;
            rom[slot + 0x0b] = (byte)ralph.Position.Y;
            rom[slot + 0x0d] = (byte)ralph.Position.X;
            rom.Update(0, 0, 0);
            FailIf(rom[slot] == 0 || !ralph.Active || !palace.BlocksGameplay || !palace.MenusDisabled ||
                _runtimeState.ReadWramByte(AgesWramAddress.wDisabledObjects) != rom[0xcc8a] ||
                _runtimeState.ReadWramByte(AgesWramAddress.wMenuDisabled) != rom[0xcc02] ||
                unchecked((byte)(int)_player.InvincibilityFrames) != rom[0xd02b],
                $"1:46 Ralph $37:$09 must claim input/menu with essence bit $20 before flag $32: " +
                $"ROM=${rom[slot]:x2}, port={ralph.Active}, blocks={palace.BlocksGameplay}, menu={palace.MenusDisabled}, " +
                $"essences=${_inventory.Essences:x2}, completed={_saveData.HasGlobalFlag(0x32)}.");
            Vector2 link = _player.Position;
            int updates = 0, texts = 0, textHold = 0, lastGeneration = 0;
            int[] expectedTexts = [0x2a16, 0x2a17, 0x2a18];
            StepGameplayUpdates(190, Vector2.Right, ["move_right"], batched: batched, afterUpdate: () =>
            {
                rom.UpdateGameplay(0, 0x10, 8, ++updates);
                FailIf(unchecked((byte)(int)_player.InvincibilityFrames) != rom[0xd02b] ||
                    _runtimeState.ReadWramByte(AgesWramAddress.wDisabledObjects) != rom[0xcc8a] ||
                    _runtimeState.ReadWramByte(AgesWramAddress.wMenuDisabled) != rom[0xcc02],
                    $"Ralph state08 masks/protection differ at update {updates}: protection {_player.InvincibilityFrames}/{rom[0xd02b]:x2}.");
                FailIf(ralph.Active != (rom[slot] != 0) ||
                    ralph.Active && (ralph.Position != new Vector2(rom[slot + 0x0d], rom[slot + 0x0b])),
                    $"1:46 Ralph differs from ROM at update {updates}: port={ralph.Position}/{ralph.Active}, " +
                    $"ROM=({rom[slot + 0x0d]}, {rom[slot + 0x0b]})/{rom[slot] != 0}, " +
                    $"ptr=${rom.Word(slot + 0x18):x4}, counters={rom[slot + 6]}/{rom[slot + 7]}, " +
                    $"trace={string.Join(';', trace.Entries.TakeLast(5))}.");
                if (rom.TextGeneration != lastGeneration)
                {
                    FailIf(texts >= 3 || rom.Word(0xcba2) != expectedTexts[texts] + 0x400 || !_dialogue.IsOpen,
                        $"Ralph native dialogue boundary {texts} differs at update {updates}: ROM TX_${rom.Word(0xcba2):x4}.");
                    texts++; lastGeneration = rom.TextGeneration; textHold = 3;
                }
                if (textHold > 0 && --textHold == 0) { _dialogue.Close(); rom[0xcba0] = 0; }
                if (ralph.Active)
                    FailIf(_player.Position != link || !palace.MenusDisabled,
                        $"Ralph input ownership leaked at update {updates}.");
                else if (rom[0xd004] == 1)
                    FailIf(_player.ScriptedLinkAnimationMode.HasValue || _player.LinkAnimationCounter != rom[0xd020] ||
                        _player.Position != new Vector2(rom.Word(0xd00c) / 256f, rom.Word(0xd00a) / 256f),
                        $"Ralph completion must restore native standing/walking animation: update={updates}, mode={_player.ScriptedLinkAnimationMode}, " +
                        $"animation counter={_player.LinkAnimationCounter}/{rom[0xd020]}, " +
                        $"position={_player.Position}, ROM=({rom.Word(0xd00c) / 256f},{rom.Word(0xd00a) / 256f}).");
            });
            FailIf(texts != 3 || ralph.Active || palace.BlocksGameplay || palace.MenusDisabled ||
                !_saveData.HasGlobalFlag(0x32) || rom[0xcc8a] != 0 || rom[0xcc02] != 0,
                "Ralph must finish three dialogues, enter the palace, persist flag $32, and restore controls.");
            ValidatePalacePostRalphSword(rom, batched, "Ralph $37:$09");
            LoadValidationRoom(1, 0x46);
            FailIf(_entities.Entities<NpcCharacter>().Any(npc => npc.Active && npc.Record.Id == 0x37) || palace.BlocksGameplay,
                "Flag $32 must suppress Ralph on palace re-entry.");
            _saveData.SetGlobalFlag(0x32, false);
            LoadValidationRoom(1, 0x46);
            palace.Cancel();
            FailIf(palace.BlocksGameplay || palace.MenusDisabled || _saveData.HasGlobalFlag(0x32),
                "Cancelling Ralph must release controls without completing his script.");
        }
    }

    [Godot.IgnoreMember]
    private void ValidatePalaceRalphIncomingSlots()
    {
        ReinitializeGameplayForValidation();
        _inventory.GiveTreasure(TreasureId.Essence,5);
        _inventory.GiveTreasure(TreasureId.MysterySeeds,0x20);
        _saveData.SetGlobalFlag(AgesGlobalFlag.Flag0b,false);
        _saveData.SetGlobalFlag(0x32,false);
        LoadValidationRoom(1,0x47);
        StepGameplayUpdates(2,Vector2.Zero);
        _player.WarpTo(new(6,76));
        _player.Face(Vector2I.Up);
        _transitions.BeginValidationScroll(_player,Vector2I.Left,0x46);
        var palace=_roomEvents.Get<DekuForestPalaceEvent>();
        var native=new SomariaRom(_saveData,_random.CaptureState(),_currentRoom,0,
            (int)_player.PrecisePosition.X,(int)_player.PrecisePosition.Y);
        native[0xcc05]=1; native[0xcd02]=3;
        native.InitializeRoomInteractions();
        var ralph=_entities.EntityAdapters<NativeEventScriptNpcRoomEntity>().Single(actor=>actor.Npc.Record is {Id:0x37,SubId:9});
        var red=_entities.Entities<NpcCharacter>().Single(actor=>actor.Record is {Id:0x40,SubId:0x0b});
        int ralphSlot=_entities.InteractionSlot(ralph.Npc),redSlot=_entities.InteractionSlot(red);
        int ralphAddress=0xd040+ralphSlot*256,redAddress=0xd040+redSlot*256;
        FailIf(ralphSlot!=5||redSlot!=6||native[ralphAddress+1]!=0x37||native[redAddress+1]!=0x40||
            !ralph.NativeInitializationPending||palace.BlocksGameplay||_player.FacingVector!=Vector2I.Up,
            $"Room $1:46 initialization must reserve original Ralph/red slots and retain Link's previous facing before the first visit: slots={ralphSlot}/{redSlot}, facing={_player.FacingVector}.");
        StepGameplayUpdates(1,Vector2.Zero);
        native[0xcd00]=8; native.AdvanceInteractions();
        FailIf(native[0xd02b] != 0 || _player.InvincibilityFrames != 0 ||
            native[0xcc8a] != 1 || native[0xcc02] != 1 ||
            _runtimeState.ReadWramByte(AgesWramAddress.wDisabledObjects) != native[0xcc8a] ||
            _runtimeState.ReadWramByte(AgesWramAddress.wMenuDisabled) != native[0xcc02],
            "Ralph's physical state-zero visit writes native masks $01 without granting script protection.");
        FailIf(native[ralphAddress+4]!=1||native[redAddress+4]!=1||
            ralph.NativeInitializationPending||_entities.InteractionSlot(ralph.Npc)!=ralphSlot||_entities.InteractionSlot(red)!=redSlot||
            _entities.InteractionSlots.Resolve(3) is not null||_entities.InteractionSlots.Resolve(4) is not null||
            ralph.Npc.NativeDrawFlags!=native[ralphAddress+0x1a]||
            _player.FacingVector!=Vector2I.Left||native[0xd008]!=3||!palace.BlocksGameplay||!palace.MenusDisabled,
            "Room $1:46 source state-zero actor retirement, slot identity, and Link control/facing must match on the next visit.");
    }

    private void ValidatePalacePostRalphSword(SomariaRom rom, bool batched, string context)
    {
        EquipSomariaMotionItem(rom, TreasureId.Sword, true);
        for (int swing = 0; swing < 2; swing++)
        {
            StepGameplayUpdates(1, Vector2.Zero, ["attack"], ["attack"], batched, afterUpdate: () =>
                rom.UpdateGameplay(1, 1, 0xff, _entities.FrameCounter));
            FailIf(!_player.IsAttacking || rom[0xd200] == 0 || rom[0xd201] != 0x05 ||
                _player.ScriptedLinkAnimationMode.HasValue,
                $"{context} must restore sword animation after completion (swing {swing}, batch={batched}).");
            StepGameplayUpdates(40, Vector2.Zero, batched: batched, afterUpdate: () =>
                rom.UpdateGameplay(0, 0, 0xff, _entities.FrameCounter));
            FailIf(_player.IsAttacking || rom[0xd200] != 0 || _player.ScriptedLinkAnimationMode.HasValue,
                $"{context} sword must return to ordinary animation before repeating (swing {swing}, batch={batched}).");
        }
    }
}
