
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateDimitriUnmountedHole()
    {
        _saveData.WriteWramByte(AgesWramAddress.wDimitriState, 0x80);
        LoadValidationRoom(0, 0x2a);
        for (int y = 8; y < 128; y += 16)
        for (int x = 8; x < 160; x += 16)
            _rooms.CurrentRoom.SetPositionTileAndCollision(new Vector2(x, y), 0, 0, 0);
        _player.WarpTo(new Vector2(8, 8), recordSafe: false);
        _player.SetLocalRespawnCoordinates(new Vector2(40, 40));
        int health = _player.HealthQuarters;
        _entities.Spawn(
            new DimitriCompanionSpawn(new Vector2(72, 56), ObjectDirection.Down, 0, 0x2a));
        // Ages state0 yields once, then initializes; the hazard belongs to state1.
        _entities.AdvanceEntityFrames(2.0 / 60.0, _player);
        var dimitri=_entities.Entities<DimitriCompanionRoomEntity>().Single();
        FailIf(_runtimeState.ReadWramByte(0xd104) != 1 || dimitri.LinkRiding,
            "Dimitri must finish native state0 as an unmounted state-$01 owner.");
        _rooms.CurrentRoom.SetPositionTileAndCollision(new Vector2(72, 56), 0xf3, 0, 0);
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(dimitri.Phase != DimitriPhase.Hazard || dimitri.LinkRiding || _player.CompanionRideActive,
            "Unmounted Dimitri entering a hole must not take over Link's companion pose.");
        for (int update = 0; update < 240 && dimitri.Phase == DimitriPhase.Hazard; update++)
            _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(dimitri.Phase != DimitriPhase.Waiting || dimitri.PrecisePosition != new Vector2(40, 40) ||
            _player.HealthQuarters != health || _player.PrecisePosition != new Vector2(8, 8),
            "companionRespawn damaged or moved unmounted Link, or failed to restore Dimitri's local respawn coordinates.");
        GD.Print("Validated unmounted Dimitri hole animation and respawn without Link damage or forced mounting.");
    }

    [Godot.IgnoreMember]
    private void ValidateDimitriCliff()
    {
        _saveData.WriteWramByte(AgesWramAddress.wDimitriState, 0x80);
        LoadValidationRoom(0, 0x2a);
        for (int y = 8; y < 128; y += 16)
        for (int x = 8; x < 160; x += 16)
            _rooms.CurrentRoom.SetPositionTileAndCollision(new Vector2(x, y), 0, 0, 0);
        _rooms.CurrentRoom.SetPositionTileAndCollision(new Vector2(72, 72), 0xd4, 3, 0);
        var dimitri = _entities.Spawn<DimitriCompanionRoomEntity>(
            new DimitriCompanionSpawn(new Vector2(72, 64), ObjectDirection.Down, 0, 0x2a, Riding: true));
        CompanionRuntimeState.BeginAnimalRide(_entities.RuntimeState, _saveData, SpecialObjectId.Dimitri, new Vector2(72, 64), ObjectDirection.Down);
        Input.BeginOriginalUpdate(new ApplicationInputSnapshot(pressed: ["move_down"], justPressed: [], movement: Vector2.Down));
        try
        {
            _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
            _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
            _entities.AdvanceEntityFrames(1.0 / 60.0, _player); // angle change, wall probe, then cliff gate.
        }
        finally { Input.EndOriginalUpdate(); }
        FailIf(dimitri.Phase != DimitriPhase.CliffJump || dimitri.Counter != 20,
            "Dimitri did not recognize the native downward vine-top cliff after the angle-change update.");
        Vector2 start = dimitri.PrecisePosition;
        _sound.ClearPlayRequestAudit();
        for (int update = 0; update < 19; update++) _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(dimitri.PrecisePosition != start || dimitri.Counter != 1 ||
            _sound.PlayRequestsFor(SoundId.SndJump) != 0,
            "Dimitri cliff anticipation moved or played its jump sound before counter $14 expired.");
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(dimitri.PrecisePosition != start || _sound.PlayRequestsFor(SoundId.SndJump) != 1,
            "Dimitri cliff counter-zero update must play the sound without moving yet.");
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(dimitri.PrecisePosition.Y != start.Y + 2 || dimitri.ZFixed >= 0,
            "Dimitri cliff launch did not apply SPEED_200 and the source vertical impulse.");
        for (int update = 0; update < 30 && dimitri.Phase == DimitriPhase.CliffJump; update++)
            _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(dimitri.Phase != DimitriPhase.Riding,
            "Dimitri did not leave cliff state after the rear collision probes crossed the wall.");
        GD.Print("Validated Dimitri vine-top cliff, $14 anticipation, counter-zero sound, fixed-point launch and rear-wall exit.");
    }

    [Godot.IgnoreMember]
    private void ValidateDimitriFlute()
    {
        var data = new FluteDatabase(AgesGameContent.AssetRoot);
        var collisions = new DimitriDatabase(AgesGameContent.AssetRoot);
        FailIf(collisions.AcceptsMouthCollision(0x16) || !collisions.AcceptsMouthCollision(0x1b) ||
            !collisions.AcceptsMouthCollision(0x1d),
            "Dimitri mouth lost the Beamos/rock-cover exclusion or Spiny Beetle/Armos collision gates.");
        FailIf(data.Duration(0) != 95 || data.Duration(2) != 255,
            "Flute terminal parameters no longer delimit the source $5f/$ff update songs.");
        _saveData.WriteWramByte(AgesWramAddress.wDimitriState, 0x80);
        _saveData.WriteWramByte(AgesWramAddress.wFluteIcon, 2);
        _inventory.GiveTreasure(TreasureId.Flute, 0x0c);
        LoadValidationRoom(0, 0x2a);
        FailIf(!data.Callable(0x2a), "Flute fixture 0:2a must be in the source callable-room bitmap.");
        for (int y = 8; y < 128; y += 16)
        for (int x = 8; x < 160; x += 16)
            _rooms.CurrentRoom.SetPositionTileAndCollision(new Vector2(x, y), 0, 0, 0);
        _player.WarpTo(new Vector2(72, 72), recordSafe: false);
        foreach (var enemy in _entities.Entities<EnemyCharacter>()) enemy.FinishGale();
        StepGameplayUpdates(1,Vector2.Zero);
        int notes = _harp.NoteSpawnCount, random = _entities.RandomCalls;
        _inventory.EquipB(TreasureId.Flute);
        StepGameplayUpdates(1,Vector2.Zero,held:["item"],pressed:["item"]);
        FailIf(!_harp.IsPlayingFlute || !_player.IsUsingHarp || !_player.HarpPoseActive,
            "Equipped Dimitri flute did not allocate the shared instrument parent and native Link pose.");
        for (int update = 2; update <= 255; update++)
        {
            StepGameplayUpdates(1,Vector2.Zero,held:["item"]);
            FailIf(update < 255 && !_player.IsUsingHarp,
                $"Dimitri flute finished before source update $ff (update {update}).");
        }
        FailIf(_player.IsUsingHarp || _player.HarpPoseActive || _harp.IsPlayingFlute,
            "Dimitri flute retained the instrument parent or Link pose after update $ff.");
        FailIf(_harp.NoteSpawnCount != notes + 7 || _entities.RandomCalls != random + 7,
            "Dimitri's flute must consume one shared RNG byte at each of seven $20-update note boundaries.");
        var dimitri = _entities.Entities<DimitriCompanionRoomEntity>().Single();
        FailIf(dimitri.Phase != DimitriPhase.FlutePending || dimitri.PrecisePosition != new Vector2(72, -8),
            "Flute entrance search did not prefer the two clear top-edge tiles at Link's column.");
        StepGameplayUpdates(1,Vector2.Zero);
        FailIf(dimitri.Phase != DimitriPhase.FluteEntering || dimitri.Counter != 60,
            "Dimitri flute entry did not initialize its separate sixty-update movement counter.");
        StepGameplayUpdates(59,Vector2.Zero);
        FailIf(dimitri.Phase != DimitriPhase.FluteEntering || dimitri.Counter != 1,
            $"Dimitri ended a clear flute entrance before update $3c: {dimitri.Phase}, counter {dimitri.Counter}, position {dimitri.PrecisePosition}.");
        StepGameplayUpdates(1,Vector2.Zero);
        FailIf(dimitri.Phase != DimitriPhase.Waiting || dimitri.Direction != 2,
            "Dimitri did not become available after the flute entrance.");
        GD.Print("Validated Dimitri flute source duration, note RNG, ordered entrance search and $3c movement boundary.");
    }

    [Godot.IgnoreMember]
    private void ValidateDimitriCarrying()
    {
        _saveData.WriteWramByte(AgesWramAddress.wDimitriState, 0x80);
        _inventory.GiveTreasure(TreasureId.Bracelet, 1);
        LoadValidationRoom(0, 0x2a);
        for (int y = 8; y < 128; y += 16)
        for (int x = 8; x < 160; x += 16)
            _rooms.CurrentRoom.SetPositionTileAndCollision(new Vector2(x, y), 0, 0, 0);
        _runtimeState.SetWramByte(0xd104,1); // declared initialized state1 for this Bracelet component fixture.
        _runtimeState.SetWramByte(0xd108,2);_runtimeState.SetWramByte(0xd109,2);
        var dimitri = _entities.Spawn<DimitriCompanionRoomEntity>(
            new DimitriCompanionSpawn(new Vector2(72, 56), ObjectDirection.Down, 0, 0x2a));
        _player.WarpTo(new Vector2(72, 72), recordSafe: false);
        _player.Face(Vector2I.Up);
        _entities.UpdateSpecialObjectsBeforePlayer(_player);
        FailIf(!_bracelet.TryUse(_player, primaryButton: false) || !_player.IsCarryingObject ||
            dimitri.Phase != DimitriPhase.Carried || _runtimeState.ReadWramByte(0xd105) != 0,
            "Dimitri did not enter native substate zero through the shared Bracelet parent.");
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(_runtimeState.ReadWramByte(0xd105) != 1 || (_saveData.ReadWramByte(AgesWramAddress.wCompanionTutorialTextShown) & 4) == 0 ||
            dimitri.AnimationIndex != 0x1a || _player.BraceletObjectWeight != 4,
            "Dimitri's next special-object visit must publish curled pose, weight and tutorial flag.");
        for (int update = 0; update < 40; update++)
        {
            _bracelet.Update(_player, Vector2.Zero, false, true, false);
            _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        }
        FailIf(dimitri.ZFixed >= 0 || dimitri.LinkRiding,
            "Carried Dimitri lost his held Z or incorrectly mounted Link.");
        int heldZ = dimitri.ZFixed;
        Vector2 scrollPosition = _player.PrecisePosition;
        dimitri.BeginScreenTransition(_rooms.CurrentRoom);
        dimitri.SetScreenTransitionPosition(scrollPosition, new Vector2(-32, 0), _player);
        FailIf(dimitri.PrecisePosition.X != scrollPosition.X + CarriedObjectMotion.HeldOffset(_player).X ||
            _player.PrecisePosition != scrollPosition || dimitri.ZFixed != heldZ,
            "Carried Dimitri mixed camera scroll into world position or changed held height.");
        dimitri.FinishScreenTransition(scrollPosition, _player);
        FailIf(!_player.IsCarryingObject || dimitri.Phase != DimitriPhase.Carried || dimitri.LinkRiding,
            "Carried Dimitri lost the Bracelet pose or mounted Link after a screen transition.");
        FailIf(!dimitri.TryUseBracelet(_player, Vector2I.Right) || _player.IsCarryingObject,
            "Dimitri could not be thrown from the shared held state.");
        Vector2 start = dimitri.PrecisePosition;
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(dimitri.Phase != DimitriPhase.Thrown || dimitri.PrecisePosition.X <= start.X,
            "Thrown Dimitri did not consume the Bracelet's fixed-point horizontal velocity.");
        for (int update = 0; update < 200 && dimitri.Phase is DimitriPhase.Thrown or DimitriPhase.ThrownLanding; update++)
            _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(dimitri.Phase is not (DimitriPhase.Waiting or DimitriPhase.AwaitingDistance) ||
            dimitri.ZFixed != 0 || dimitri.PrecisePosition.X > 155,
            "Thrown Dimitri did not settle at the native small-group boundary.");
        _bracelet.Interrupt(_player, discard: true);
        GD.Print("Validated shared Bracelet lift, Dimitri curled pose/tutorial flag, source throw motion, bounce/landing and group-zero boundary.");
    }

    [Godot.IgnoreMember]
    private void ValidateDimitriWaterReturn()
    {
        _saveData.WriteWramByte(AgesWramAddress.wDimitriState, 0x80);
        _inventory.GiveTreasure(TreasureId.Bracelet, 1);
        LoadValidationRoom(0, 0x2a);
        for (int y = 8; y < 128; y += 16)
        for (int x = 8; x < 160; x += 16)
            _rooms.CurrentRoom.SetPositionTileAndCollision(new Vector2(x, y), x >= 88 ? (byte)0xfe : (byte)0, 0, 0);
        _runtimeState.SetWramByte(0xd104,1); // declared initialized state1 for this throw/return component fixture.
        _runtimeState.SetWramByte(0xd108,2);_runtimeState.SetWramByte(0xd109,2);
        var dimitri = _entities.Spawn<DimitriCompanionRoomEntity>(
            new DimitriCompanionSpawn(new Vector2(72, 56), ObjectDirection.Down, 0, 0x2a));
        _player.WarpTo(new Vector2(72, 72), recordSafe: false);
        _player.Face(Vector2I.Up);
        _entities.UpdateSpecialObjectsBeforePlayer(_player);
        FailIf(!_bracelet.TryUse(_player, primaryButton: false), "Dimitri water-return fixture could not lift him.");
        for (int update = 0; update < 40; update++)
        {
            _bracelet.Update(_player, Vector2.Zero, false, true, false);
            _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        }
        FailIf(!dimitri.TryUseBracelet(_player, Vector2I.Right), "Dimitri water-return fixture could not throw him.");
        for (int update = 0; update < 100 && dimitri.Phase == DimitriPhase.Thrown; update++)
            _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(dimitri.Phase != DimitriPhase.ReturningToLand || dimitri.Direction != 3 || !dimitri.InWater,
            "Thrown Dimitri did not enter state $0b facing the saved throw origin.");
        _sound.ClearPlayRequestAudit();
        for (int update = 0; update < 180 && dimitri.Phase == DimitriPhase.ReturningToLand; update++)
            _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(dimitri.Phase != DimitriPhase.Waiting || dimitri.InWater || dimitri.ZFixed != 0 ||
            dimitri.AnimationIndex != dimitri.Direction || _sound.PlayRequestsFor(SoundId.SndLinkSwim) != 0,
            $"Dimitri did not swim back to land: phase={dimitri.Phase}, water={dimitri.InWater}, Z={dimitri.ZFixed}, animation={dimitri.AnimationIndex}, dir={dimitri.Direction}, sounds={_sound.PlayRequestsFor(SoundId.SndLinkSwim)}.");
        _bracelet.Interrupt(_player, discard: true);
        GD.Print("Validated thrown Dimitri water detection, cardinal return angle and autonomous return to land.");
    }
}
