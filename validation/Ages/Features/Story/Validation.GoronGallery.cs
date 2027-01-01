
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateGoronElderAdmissionRom()
    {
        ReinitializeGameplayForValidation();
        _saveData.SetGlobalFlag(AgesGlobalFlag.FinishedGame,false);
        LoadValidationRoom(3,0xe7);
        _player.WarpTo(new(80,112));
        var native=new BraceletRom(_currentRoom,_player.PrecisePosition,ObjectDirection.Up,0xff);
        native.LoadSave(_saveData);
        native[0xcc2d]=3; native[0xcc30]=0xe7; native[0xcd00]=1;
        native.ParseObjectAddress(0x640d); // group3Mape7ObjectData, bank $12
        const int address=0xd340;
        FailIf(native[address]!=1||native[address+1]!=0x8b||native[address+2]!=2||
            _entities.InteractionSlots.Resolve(3) is not GoronCaveRoomEntity {NativeInitializationPending:true},
            "The original allocates the Elder before its state-zero FINISHEDGAME guard.");
        var elder=(GoronCaveRoomEntity)_entities.InteractionSlots.Resolve(3)!;
        var keeper=(GoronCaveRoomEntity)_entities.InteractionSlots.Resolve(2)!;
        var captured = TasObjectSlots.Capture(_gameplaySession!, _player, true).Slots["interaction"];
        FailIf(!elder.NativeEnabledKnown || !keeper.NativeEnabledKnown ||
            Convert.ToInt32(captured[3].fields["enabled"]) != native[address] ||
            Convert.ToInt32(captured[2].fields["enabled"]) != native[0xd240],
            "The original gallery keeper and rejected Elder publish their actual allocated enabled bytes.");
        FailIf(elder.PendingGraphicsHeader is not null,
            "The rejected Elder must not request graphics before the native global flag guard.");
        native[0xd240]=0; // isolate only the Elder's flag guard.
        native.AdvanceInteractions(_entities.FrameCounter);
        _entities.UpdateNativeInteractionPass(_player,_entities.FrameCounter,lcdDisabled:true);
        FailIf(native[address]!=0||_entities.InteractionSlots.Resolve(3)!=null ||
            elder.NativeEnabledKnown || _runtimeState.ReadWramByte(address) != native[address],
            "Subid02 must retire its slot at its first original interaction visit, not at room entry.");
    }

    [Godot.IgnoreMember]
    private void ValidateGoronGallery()
    {
        LoadValidationRoom(3,0xe7); StepGameplayUpdates(4,Vector2.Zero);
        var cave=_roomEvents.Get<GoronCaveEvent>();
        var keeper=cave.Actors.Single(a=>a.Actor.Record.Id==0x30);
        FailIf(cave.Actors.Any(a=>a.Actor.Record.Id==0x8b&&a.Actor.Active),"Goron Elder gallery attendant appeared before finished-game flag $14.");
        var data=new ShootingGalleryEventDatabase(1);
        int[] positions=[0x21,0x32,0x12,0x23,0x04,0x05,0x26,0x37,0x17,0x28];
        FailIf(!Enumerable.Range(0,10).Select(i=>data.Target(i).PackedPosition).SequenceEqual(positions),
            "Goron gallery target positions differ from shootingGallery_targetPositions_goron.");
        _inventory.AddRupees(100);
        int b=_inventory.EquippedB,a=_inventory.EquippedA;
        ApproachGoronFromFloor(keeper);
        StepGameplayUpdates(1,Vector2.Zero,["attack"],["attack"]);
        for(int frame=0;frame<900&&keeper.Gallery!.Session is null;frame++)
        {
            if(_dialogue.IsOpen)
            { if(_dialogue.ChoiceActive) _dialogue.SubmitChoiceForValidation(0); else _dialogue.Close(); }
            StepGameplayUpdates(1,Vector2.Zero);
        }
        FailIf(keeper.Gallery!.Session is null||_inventory.Rupees!=80,"Goron gallery did not charge 20 rupees and spawn the native ball game.");
        for(int frame=0;frame<6500;frame++)
        {
            if(_dialogue.IsOpen)
            {
                if(_dialogue.ChoiceActive) { _dialogue.SubmitChoiceForValidation(1); break; }
                _dialogue.Close();
            }
            StepGameplayUpdates(1,Vector2.Zero);
        }
        StepGameplayUpdates(40,Vector2.Zero);
        if(_dialogue.IsOpen) _dialogue.Close();
        StepGameplayUpdates(40,Vector2.Zero);
        FailIf(keeper.Gallery.Session is not {GameComplete:true,Round:10}||_inventory.HasTreasure(TreasureId.LavaJuice)||
            _inventory.EquippedB!=b||_inventory.EquippedA!=a||cave.BlocksGameplay,
            "Goron gallery zero-hit game did not complete ten rounds, withhold Lava Juice, restore equipment, and release input.");
        ApproachGoronFromFloor(keeper); StepGameplayUpdates(1,Vector2.Zero,["attack"],["attack"]);
        var previousSession=keeper.Gallery.Session;
        for(int i=0;i<900&&keeper.Gallery.Session==previousSession;i++) AdvanceGoronDialogue(1);
        StepGameplayUpdates(1,Vector2.Zero);
        // independent source boundary: scriptHelp cpScore $07 means 100.
        // Ball scoring is covered separately; start here at its script handoff.
        keeper.Gallery.Session!.Score=100; keeper.Gallery.Session.GameComplete=true;
        AdvanceGoronDialogue(500,1);
        FailIf(!_inventory.HasTreasure(TreasureId.LavaJuice)||_inventory.EquippedA!=a||_inventory.EquippedB!=b,
            "Goron gallery score 100 did not award Lava Juice and restore equipment.");
        _saveData.SetGlobalFlag(AgesGlobalFlag.FinishedGame);
        LoadValidationRoom(3,0xe7); StepGameplayUpdates(4,Vector2.Zero);
        var elder=cave.Actors.Single(actor=>actor.Actor.Record.Id==0x8b);
        ApproachGoronFromFloor(elder);
        StepGameplayUpdates(1,Vector2.Zero,["attack"],["attack"]);
        for(int frame=0;frame<8&&!_dialogue.IsOpen;frame++) StepGameplayUpdates(1,Vector2.Zero);
        FailIf(!_dialogue.ChoiceActive,"Postgame Goron Elder did not offer its secret conversation.");
        _dialogue.SubmitChoiceForValidation(1); StepGameplayUpdates(31,Vector2.Zero);
        if(_dialogue.IsOpen) _dialogue.Close(); StepGameplayUpdates(3,Vector2.Zero);
        FailIf(_saveData.HasGlobalFlag(GlobalFlag.BeganElderSecret)||cave.BlocksGameplay,"Declining the Elder secret committed a flag or retained input.");
        ApproachGoronFromFloor(elder); StepGameplayUpdates(1,Vector2.Zero,["attack"],["attack"]);
        for(int i=0;i<100&&!_secretEntry.IsActive;i++) AdvanceGoronDialogue(1);
        FailIf(!_secretEntry.IsActive,"Elder did not open the shared secret-entry screen.");
        for(int i=0;i<22;i++) _secretEntry.Update(1.0/60.0);
        _secretEntry.Submit(LinkedGameNpcDatabase.For(AgesGameContent.AssetRoot).GenerateSecretValues(0x08,_saveData));
        for(int i=0;i<22;i++) _secretEntry.Update(1.0/60.0);
        for(int i=0;i<1200&&elder.Gallery!.Session is null;i++) AdvanceGoronDialogue(1);
        FailIf(!_saveData.HasGlobalFlag(GlobalFlag.BeganElderSecret)||elder.Gallery!.Session is null||
            _inventory.EquippedA!=TreasureId.BiggoronSword||_inventory.EquippedB!=TreasureId.BiggoronSword,
            "Accepted Elder secret did not begin the Biggoron-sword gallery with both equipment slots reserved.");
        StepGameplayUpdates(1,Vector2.Zero);
        elder.Gallery.Session!.Score=300; elder.Gallery.Session.GameComplete=true;
        AdvanceGoronDialogue(500,1);
        FailIf(!_inventory.HasTreasure(TreasureId.BiggoronSword)||!_saveData.HasGlobalFlag(GlobalFlag.DoneElderSecret)||
            _inventory.EquippedA!=TreasureId.BiggoronSword||_inventory.EquippedB!=TreasureId.BiggoronSword,
            $"Elder gallery score 300: sword {_inventory.HasTreasure(TreasureId.BiggoronSword)}, flag {_saveData.HasGlobalFlag(GlobalFlag.DoneElderSecret)}, equips {_inventory.EquippedA:x2}/{_inventory.EquippedB:x2} versus {a:x2}/{b:x2}, score {elder.Gallery.Score}, blocked {cave.BlocksGameplay}.");
        ApproachGoronFromFloor(elder); StepGameplayUpdates(1,Vector2.Zero,["attack"],["attack"]);
        AdvanceGoronDialogue(8);
        cave.Cancel();
        FailIf(_inventory.EquippedA!=TreasureId.BiggoronSword||_inventory.EquippedB!=TreasureId.BiggoronSword||_player.CutsceneControlled,
            "Cancelling the Elder gallery failed to restore equipment and input.");
    }
}
