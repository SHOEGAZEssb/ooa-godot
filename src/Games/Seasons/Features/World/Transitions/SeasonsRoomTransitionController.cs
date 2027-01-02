
namespace Oracles;

internal sealed partial class SeasonsRoomTransitionController : RoomTransitionController
{
    internal void FlashMoblinHouse(bool white) => SetFade(white ? 1 : 0);
    private readonly SeasonsWorldData _data;
    internal override bool TryGetScreenTransitionDestination(Vector2I direction,out int targetId)
    {
        if(SeasonsLostWoodsTransitions.Shared.TryResolve(_entities.RuntimeState,_rooms.ActiveGroup,
            _rooms.CurrentRoom.Id,direction,out targetId))return true;
        return base.TryGetScreenTransitionDestination(direction,out targetId);
    }
    private protected override void CommitScreenTransition(Vector2I direction)=>
        SeasonsLostWoodsTransitions.Shared.Commit(_entities.RuntimeState,_rooms.ActiveGroup,_rooms.CurrentRoom.Id,direction);
    private bool _trampolineContinuation;
    private protected override bool RetainLinkStateOnWarpFinish => _trampolineContinuation;
    // checkDarkenRoom skips the solved Snake's Remains entrance.
    private protected override bool SkipDungeonDarkening(OracleRoomData room) =>
        room is { Group: 4, Id: 0x39 } && _rooms.SaveData.HasRoomFlag(room.Group, room.Id, OracleSaveData.RoomFlag80);
    internal bool BeginMountedWarp()
    {
        var memory = _entities.RuntimeState;
        if (memory.ReadField("wWarpTransition2") != SeasonsWaterfallWarpRoomEntity.FadeRequest ||
            !CompanionRuntimeState.ControlsLink(memory)) return false;
        // applyWarpTransition2 increments $03 for a rider. cutscene04 skips
        // applyWarpDest_b04, so the room byte is direct even without bit 7.
        memory.SetField("wWarpTransition2", 0);
        BeginWarp(_player, new(_rooms.ActiveGroup, _rooms.CurrentRoom.Id, -1, 0, WarpSourceTransition.FadeOut,
            memory.ReadField("wWarpDestGroup"), memory.ReadField("wWarpDestRoom"), memory.ReadField("wWarpDestPos"),
            0, WarpDestinationTransition.Basic, DirectFadeOut: true, PreserveDestinationSeason: true,
            NativeSource: "specialWarp.s:$1f:cutscene04", MountedArrival: true), false);
        return true;
    }
    private protected override bool IsFallingArrival(WarpTransitionHandler handler) =>
        handler is WarpTransitionHandler.HollyFall or WarpTransitionHandler.Trampoline || base.IsFallingArrival(handler);

    // link.s:warpTransition7. warpVar1 and warpVar2 alias Link.substate and counter1.
    private protected override bool AdvanceDestinationFall(bool initializing)
    {
        if (_warps.HandlerFor(_pendingWarp.DestinationTransition) == WarpTransitionHandler.Trampoline)
        {
            if (initializing && _player.ResumeTrampolineFromArrival())
            {
                _trampolineContinuation = true;
                return true;
            }
            if (_trampolineContinuation)
            {
                _player.AdvanceTrampoline((int)WorldToGameplayScreen(_player.Position).Y, LaunchToFloorAbove,
                    frames => _entities.BeginScreenShake(frames));
                return true;
            }
            return _player.AdvanceTrampolineArrival(initializing);
        }
        if (_warps.HandlerFor(_pendingWarp.DestinationTransition) != WarpTransitionHandler.HollyFall)
            return base.AdvanceDestinationFall(initializing);

        var memory = _entities.RuntimeState;
        const int substate = 0xd005, counter = 0xd006;
        if (initializing)
        {
            // warpTransition7 moves in the room plane, with no vertical velocity.
            _player.BeginRoomWarpFall(0, nativeWarpArrival: true, initialSpeedZ: 0);
            _player.SetNativeLinkVisibilityBit(false);
            memory.SetWramByte(0xd004, Player.WarpingState);
            memory.SetWramByte(0xd009, 0x10);
            memory.SetWramByte(0xd010, ObjectSpeed.Speed100);
            _player.SetScriptedLinkAnimationMode(0x04);
            memory.SetWramByte(substate, 1);
            memory.SetWramByte(counter, 120);
            _sound.PlaySound(SoundId.SndLinkFall);
            return false;
        }

        int state = memory.ReadWramByte(substate);
        if (state == 2) LinkNativeAnimationDatabase.For(AssetRoot).Animate(memory);
        if (state == 3) _deathRespawnPoints.RecordCurrentPoint();
        byte remaining = (byte)(memory.ReadWramByte(counter) - 1);
        memory.SetWramByte(counter, remaining);
        if (remaining != 0)
        {
            if (state == 2) _player.AdvanceInteractionVelocity(memory.ReadWramByte(0xd010), memory.ReadWramByte(0xd009));
            return false;
        }
        switch (state)
        {
            case 1:
                _player.SetNativeLinkVisibilityBit(true);
                memory.SetWramByte(substate, 2);
                memory.SetWramByte(counter, 0x30);
                _entities.BeginScreenShake(0x10);
                _sound.PlaySound(SoundId.SndScentSeed);
                return false;
            case 2:
                memory.SetWramByte(substate, 3);
                memory.SetWramByte(counter, 0x1e);
                _player.SetScriptedLinkAnimationMode(0x02);
                _sound.PlaySound(SoundId.SndSplash);
                return false;
            case 3:
                _player.EndRoomWarpFall();
                memory.SetWramByte(substate, 0);
                memory.SetWramByte(0xd004, 1);
                memory.SetWramByte(0xd035, 0);
                _player.SetScriptedLinkAnimationMode(0x10);
                return true;
            default: throw new InvalidOperationException($"warpTransition7: unexpected Link substate ${state:x2}.");
        }
    }

    internal void LaunchToFloorAbove()
    {
        const int fromTrampoline = 0x06;
        var room = _rooms.CurrentRoom;
        int packed = room.GetPackedPosition(_player.Position);
        var destination = _rooms.DungeonMaps.DungeonStairDestination(_rooms.CurrentDungeonIndex, room.Id, 1);
        RequestNativeFadeOutWarp(new Warp(room.Group, room.Id, packed, 0, WarpSourceTransition.FadeOut,
            room.Group, destination.Room, packed, 0, fromTrampoline), linkHandlerRequest: true);
    }

    internal void BeginSeasonChange(Player player)
    {
        // cutscene01 consumes wcc4c after objects; CUTSCENE_05 reloads the same room.
        BeginRoomReload(player);
    }

    private protected override void BeforeDestinationLoad()
    {
        if (_entities.RuntimeState.ReadField("wcc4c") == 0) return;
        OracleRoomData room = _rooms.CurrentRoom;
        byte[] layout = room.Layout;
        int stump = Array.IndexOf(layout, (byte)0x20);
        if (stump >= 0)
        {
            int position = (stump / room.WidthInTiles << 4) | stump % room.WidthInTiles;
            int[] probes = [position - 1, position + 1, position + 0x10, position - 0x10];
            byte[] collisions = room.CaptureStorageCollisions();
            int selected = probes.FirstOrDefault(probe =>
            {
                int x = probe & 15, y = unchecked((byte)probe) >> 4;
                return x >= room.WidthInTiles || y >= room.HeightInTiles || collisions[y * room.WidthInTiles + x] == 0;
            }, probes[^1]);
            int y = (selected >> 4) * 16 + 8, x = (selected & 15) * 16 + 8;
            _entities.RuntimeState.SetField("wRememberedCompanionY", (byte)y); _entities.RuntimeState.SetField("wRememberedCompanionX", (byte)x);
            if (_entities.RuntimeState.ReadWramByte(0xd100) != 0 &&
                _entities.RuntimeState.ReadWramByte(0xd101) is not (SpecialObjectId.Minecart or SpecialObjectId.Maple))
            {
                _entities.RuntimeState.SpecialObjectSlotState = AnimalCompanionState.Initializing; _entities.RuntimeState.SetWramByte(0xd103, 0);
                _entities.RuntimeState.SetWramByte(0xd10b, (byte)y); _entities.RuntimeState.SetWramByte(0xd10d, (byte)x);
                _entities.RuntimeState.SetWramByte(0xd10f, 0);
            }
            else _entities.RuntimeState.SetField("wRememberedCompanionId", 0);
        }
        else _entities.RuntimeState.SetField("wRememberedCompanionId", 0);
        _entities.RuntimeState.SetField("wcc4c", 0);
    }

    internal SeasonsRoomTransitionController(RoomSession rooms, SeasonsWorldData data, GameplaySceneGraph scene,
        RoomEntityManager entities, DeathRespawnPointController checkpoints, OracleSoundEngine sound)
        : base(RequireSeasons(rooms),WarpDatabase.For(rooms.AssetRoot),scene.RoomView,scene.RoomLoadReveal,
            scene.Player,scene.RoomCamera,scene.WarpFade,scene.Hud,scene.Dialogue,entities,checkpoints,sound)
        => _data = data;

    private static RoomSession RequireSeasons(RoomSession rooms) => rooms.SaveData.Game == OracleGame.Seasons ? rooms :
        throw new ArgumentException("Seasons transition rules require Seasons room content.",nameof(rooms));

    private protected override bool CanBeginWarp(Player player, Warp warp, bool sourceAlreadyHandled)
    {
        // probe support without committing the index: applyWarpDest still resolves live Maku growth at the load boundary.
        var destination = _warps.ResolveDestination(warp, _rooms.SaveData);
        string? reason = _data.UnavailableRoomReason(destination.DestinationGroup, destination.DestinationRoom);
        if (reason is null)
        {
            try { RequireOrdinaryHandlers(destination, sourceAlreadyHandled); }
            catch (NotSupportedException error) { reason = error.Message; }
        }
        if (reason is null) return true;
        GD.Print($"{warp.NativeSource ?? AssetRoot}: warp to ${destination.DestinationGroup:x1}:{destination.DestinationRoom:x2} unavailable: {reason}");
        _dialogue.ShowMessage("This area is not\navailable yet.",
            DialogueScreenContext.Gameplay(player.Position.Y, -WorldToGameplayScreen(Vector2.Zero).Y));
        DeactivateWarpAtPlayerPosition(player);
        return false;
    }

    private protected override void PrepareRoomPackTransition(int targetId)
    {
        // bank1.checkRoomPack commits the pack/season before CUTSCENE_05's fade.
        int pack = _data.RoomPack(targetId);
        _entities.RuntimeState.SetField("wLoadingRoomPack",(byte)pack);
        _entities.RuntimeState.SetField("wRoomPack",(byte)pack);
        bool spring = _rooms.SaveData.HasGlobalFlag(SeasonsGlobalFlag.SeasonAlwaysSpring);
        int season = pack == 0 ? spring ? 0 : _entities.Random.Next().Value & 3 :
            _data.DefaultSeason(spring && pack < 0xf0 ? pack & 15 : pack,_rooms.SaveData.ReadField("wAnimalCompanion"));
        _entities.RuntimeState.SetField("wRoomStateModifier",(byte)season);
    }

    private protected override OracleRoomData LoadDestinationRoom(Warp warp)
    {
        if (warp.DestinationGroup == 0)
        {
            int pack = _data.RoomPack(warp.DestinationRoom);
            _entities.RuntimeState.SetField("wLoadingRoomPack",(byte)pack);
            _entities.RuntimeState.SetField("wRoomPack",(byte)pack);
            // applyWarpDest_b04 checks the source group and source dungeon index.
            int sourceGroup = _rooms.ActiveGroup;
            if (!RoomPackTransitionActive && !warp.PreserveDestinationSeason &&
                (sourceGroup < 3 || sourceGroup > 3 && _rooms.CurrentDungeonIndex >= 0))
                _data.ApplyWarpSeason(pack, _rooms.SaveData, _entities.RuntimeState);
        }
        return base.LoadDestinationRoom(warp);
    }
}
