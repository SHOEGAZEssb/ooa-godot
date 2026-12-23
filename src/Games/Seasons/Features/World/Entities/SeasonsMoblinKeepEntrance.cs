namespace Oracles;

// moblinKeepScenes.s runs one of three scripts from the same invisible slot.
internal sealed class SeasonsMoblinKeepEntrance : NativeNpcRoomEntity
{
    private const byte MinimumEntryX = 0x3d, TextGroup = 0x3f;
    private const byte Toll = 0, AfterDestruction = 2, Escape = 4;
    private const int SpawnStride = 4;
    private readonly SeasonsGameplaySession _session;
    private readonly SeasonsTalkNpcDatabase _data;
    private readonly OracleRoomData _room;
    private readonly NativeObjectInstruction _source;

    internal SeasonsMoblinKeepEntrance(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data,
        OracleRoomData room, NativeObjectInstruction source)
        : base(data.CreateUninitializedActor(source, room, session.World.SpritePalettes), session.Memory, session.Link,
            index => data.Animation(source.Id, index), data.Text)
    {
        _session = session;
        _data = data;
        _room = room;
        _source = source;
        Npc.SetScriptVisible(false);
    }

    // setcollisionradii defines a trigger area. Only the spawned king prevents passing.
    public override bool BlocksLink(Vector2 center) => false;

    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        var memory = _session.Memory;
        var position = CompanionRuntimeState.ControlsLink(memory) ? CompanionRuntimeState.Read(memory).Position : frame.Player.Position;
        bool destroyed = _session.Save.HasGlobalFlag(SeasonsGlobalFlag.MoblinsKeepDestroyed);
        if (_source.SubId == Toll && (destroyed || OracleObjectPosition.HighByte(position.X) < MinimumEntryX) ||
            _source.SubId == AfterDestruction && (!destroyed ||
                _session.Save.HasRoomFlag(_room.Group, _room.Id, OracleSaveData.RoomFlag40)))
        {
            Delete();
            return false;
        }
        // the controller never calls interactionInitGraphics. Its script supplies both radii.
        Npc.SetCollisionRadii(0, 0);
        SetHighTextIndex(TextGroup);
        Script = new KeepScript(this, _session, _data, _data.Program(_source.Id, 0, _source.SubId));
        if (_source.SubId == Toll) SpawnKing(0);
        if (_source.SubId == AfterDestruction) _session.Checkpoints.RecordCurrentPoint();
        return true;
    }

    private void SpawnKing(int index)
    {
        var spawn = _data.NativeTable("keep-king");
        int offset = index * SpawnStride;
        var child = _source with { Id = SeasonsInteractionId.KingMoblin, SubId = spawn[offset],
            Y = spawn[offset + 1], X = spawn[offset + 2] };
        _session.Entities.TryAllocateInteraction(() => new KeepActor(_session, _data, _room, child));
    }

    private void SetUpEscape()
    {
        const int linkY = 0x18, linkX = 0x48;
        _session.Link.RequestNativeScriptFacing(this, ObjectDirection.Down);
        _session.Link.SetScriptedCoordinateHigh(false, linkY);
        _session.Link.SetScriptedCoordinateHigh(true, linkX);
        SpawnKing(1);
        var guards = _data.NativeTable("keep-moblins");
        for (int i = 0; i < guards.Length; i += SpawnStride)
        {
            var child = _source with { Id = SeasonsInteractionId.Moblin, SubId = Escape, Var03 = guards[i],
                Y = guards[i + 1], X = guards[i + 2] };
            if (_session.Entities.TryAllocateInteraction(() => new KeepActor(_session, _data, _room, child)) == null) break;
        }
    }

    protected override void AdvanceNpc(RoomEntityFrame frame) { }

    private sealed class KeepScript(SeasonsMoblinKeepEntrance scene, SeasonsGameplaySession session,
        SeasonsTalkNpcDatabase data, IReadOnlyList<CutsceneCommand> commands)
        : SeasonsTalkNpcScriptHost(scene, session, data, commands)
    {
        public override void RunNativeHandler(string handler)
        {
            switch (handler)
            {
                case "asm15 scriptHelp.moblinKeepScene_faceLinkUp":
                    ScriptPlayer.RequestNativeScriptFacing(Owner, ObjectDirection.Up);
                    return;
                case "asm15 setUpCharactersAfterMoblinKeepDestroyed": scene.SetUpEscape(); return;
                case "asm15 clearFadingPalettes": Session.Transitions.FlashMoblinHouse(true); return;
                case "asm15 clearPaletteFadeVariablesAndRefreshPalettes": Session.Transitions.FlashMoblinHouse(false); return;
                case "asm15 scriptHelp.moblinKeepScene_warpOutOfMoblinKeep":
                    var warp = NpcData.NativeTable("keep-warp");
                    const int delayedFade = 0x83, groupMask = 7;
                    if (warp[4] != delayedFade) throw UnsupportedCommand($"Keep warp transition ${warp[4]:x2}");
                    Session.Save.SetGlobalFlag(SeasonsGlobalFlag.MoblinsKeepDestroyed);
                    Session.Save.SetGlobalFlag(SeasonsGlobalFlag.DontDisplaySeasonInfo);
                    Session.Transitions.RequestNativeFadeOutWarp(new(Rooms.ActiveGroup, Session.RoomId, -1, 0,
                        WarpSourceTransition.FadeOut, warp[0] & groupMask, warp[1], warp[3], 0, warp[2],
                        DirectFadeOut: true, NativeFadeDelay: 4, NativeSource: handler));
                    RelinquishInputControl();
                    PlaySound(SoundId.SndBigExplosion2);
                    return;
                default: base.RunNativeHandler(handler); return;
            }
        }
    }

    private sealed class KeepActor(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data,
        OracleRoomData room, NativeObjectInstruction source)
        : NativeNpcRoomEntity(data.Create(source, room, session.World.SpritePalettes), session.Memory, session.Link,
            index => data.Animation(source.Id, index), data.Text)
    {
        protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
        {
            Npc.SetScriptVisible(true);
            if (source.SubId == Escape)
            {
                bool king = source.Id == SeasonsInteractionId.KingMoblin;
                Script = new SeasonsTalkNpcScriptHost(this, session, data, data.Program(king ? "script73cd" : "script7421"));
                if (!king) SetAnimation(source.Var03 == 0 ? ObjectDirection.Right : ObjectDirection.Left);
                Npc.AnimateAsNpcOneUpdate(frame.Player);
                return false;
            }
            return true;
        }

        protected override void AdvanceNpc(RoomEntityFrame frame)
        {
            const int stepPeriod = 16;
            if (source is { Id: SeasonsInteractionId.KingMoblin, SubId: Escape } &&
                (session.Memory.ReadField("wTmpcfc0") & 1) != 0 && frame.Counter % stepPeriod == 0)
                session.Sound.PlaySound(SoundId.SndDoorClose);
            Npc.AnimateAsNpcOneUpdate(frame.Player);
        }
    }
}
