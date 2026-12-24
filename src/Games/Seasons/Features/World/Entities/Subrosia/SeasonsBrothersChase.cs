namespace Oracles;

// subrosiansHiding.s: $6d:$00 survives the scroll. Each room gets two fresh script cursors.
internal sealed class SeasonsBrothersChase : NativeNpcRoomEntity, IScrollPersistentRoomEntity,
    IAlwaysUpdateDuringScreenTransitionRoomEntity
{
    private const int Enabled = 0x40, State = 0x44, Step = 0x46, Angle = 0x49, Speed = 0x50,
        Visibility = 0x5a, OamFlags = 0x5c, Departed = 0x7a, Detected = 0x7b;
    private const int Controller = 0, First = 1, Second = 2, Waiting = 1, Following = 2, Caught = 3;
    private const int Persistent = 0x83, BothGone = 3, Spotted = 0xff, Ready = 2;
    private const int Pattern = 0xcfd0, LastRoom = 0xcfd1;
    private readonly SeasonsGameplaySession _session;
    private readonly SeasonsTalkNpcDatabase _data;
    private readonly NativeObjectInstruction _source;
    private readonly NativeScriptInputControl _control;

    internal SeasonsBrothersChase(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data,
        NativeObjectInstruction source, OracleRoomData room)
        // subrosiansHiding.s $00 is a retained controller, not an animated actor.
        : base(source.SubId == Controller ? NpcCharacter.CreateLogicOnly(room, source) : data.Create(source, room, session.World.SpritePalettes),
            session.Memory, session.Link, index => data.Animation(source.Id, index), data.Text)
    {
        _session = session;
        _source = source;
        _data = data;
        _control = new(session.Memory);
        Npc.SetBlocksLink(false);
    }

    private int Signals
    {
        get => _session.Memory.ReadField("wTmpcfc0");
        set => _session.Memory.SetField("wTmpcfc0", (byte)value);
    }
    public bool PersistsAcrossScroll => !Finished && NativeObjectEnabledState.IsRetained(ReadByte(Enabled));
    public void EnterRoom(OracleRoomData room) { }
    public override bool UpdatesDuringDialogue => true;
    public override bool UpdatesDuringRoomEntityFreeze => true;
    public void UpdateDuringScreenTransition(RoomEntityFrame frame) => UpdateFrame(frame, []);

    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (_source.SubId == Controller)
        {
            if (_session.Save.HasGlobalFlag(SeasonsGlobalFlag.StrangeBrothersHidingInProgress))
            {
                Delete();
                return false;
            }
            WriteByte(Enabled, Persistent);
            _session.Memory.SetWramByte(LastRoom, (byte)_session.RoomId);
            _session.Save.SetGlobalFlag(SeasonsGlobalFlag.StrangeBrothersHidingInProgress);
            SpawnPair();
            return false;
        }
        const int behindLink = 0xc2;
        SetAnimation(0);
        WriteByte(Speed, ObjectSpeed.Speed100);
        WriteByte(OamFlags, _source.SubId == First ? 2 : 1);
        Script = new ChaseScript(this, _session, _data, _source);
        Script.AdvanceObjectUpdate(frame.Player);
        Script.AdvanceObjectUpdate(frame.Player);
        WriteByte(Visibility, behindLink);
        Npc.SetFixedDrawPriority(ObjectDrawPriority.FromVisible(behindLink), withTerrainEffects: true);
        Npc.SetScriptVisible(true);
        return false;
    }

    private void SpawnPair()
    {
        int step = ReadByte(Step);
        _control.SetScreenTransitionsDisabled(1);
        for (int subId = First; subId <= Second; subId++)
        {
            var child = _source with { SubId = subId, Var03 = step };
            SeasonsHiderSpawn.Create(_session.Entities, child,
                () => new SeasonsBrothersChase(_session, _data, child, _session.Room));
        }
        // both spawns precede the draw, even on the last screen and with a full pool.
        int pattern = _session.Inventory.HasTreasure(TreasureId.Feather) ? _session.Random.Next().Value & 1 : 1;
        _session.Memory.SetWramByte(Pattern, (byte)pattern);
        if (step == _data.NativeTable("brothers-rooms").Length - 1) EndRoute();
    }

    private void EndRoute()
    {
        _session.Memory.SetField("wcc84", 0);
        // on success $6b:$16 will hold the remaining transition lock until the dig.
        _control.Relinquish();
        Delete();
    }

    private void UpdateController()
    {
        var memory = _session.Memory;
        switch (ReadByte(State))
        {
            case Waiting:
                if ((memory.ReadField("wScrollMode") & 1) == 0 || memory.ReadField("wcc84") != Ready) return;
                Signals = 0;
                WriteByte(State, Following);
                _session.Save.SetGlobalFlag(SeasonsGlobalFlag.JustCaughtByStrangeBrothers, false);
                _session.Sound.PlayNativeSound(SeasonsSoundId.MusHideAndSeek);
                return;
            case Following:
                if (Signals == Spotted)
                {
                    const int caughtText = 0x2804;
                    WriteByte(State, Caught);
                    _control.SetMenuDisabled(1);
                    _session.ShowText(caughtText, _data.Text(caughtText));
                    return;
                }
                if ((Signals & BothGone) == BothGone)
                {
                    WriteByte(Departed, BothGone);
                    _control.SetScreenTransitionsDisabled(0);
                    Signals = 0;
                }
                if (_session.RoomId == memory.ReadWramByte(LastRoom)) return;
                memory.SetWramByte(LastRoom, (byte)_session.RoomId);
                var rooms = _data.NativeTable("brothers-rooms");
                if (_session.RoomId != rooms[0] && ReadByte(Departed) == BothGone)
                {
                    WriteByte(Departed, 0);
                    WriteByte(Step, ReadByte(Step) + 1);
                    if (_session.RoomId == rooms[ReadByte(Step)]) { SpawnPair(); return; }
                }
                _session.Sound.PlayNativeSound(_session.Sound.NativeActiveMusic);
                EndRoute();
                return;
            case Caught:
                if (Signals != 0) return;
                _session.Save.SetGlobalFlag(SeasonsGlobalFlag.JustCaughtByStrangeBrothers);
                _session.Save.SetGlobalFlag(SeasonsGlobalFlag.StrangeBrothersHidingInProgress, false);
                _control.SetScreenTransitionsDisabled(0);
                _session.Transitions.RequestNativeFadeOutWarp(SeasonsInteractionWarps.Create(_source, _session.Room, _session.Link.Position));
                _control.Relinquish();
                Delete();
                return;
            default: throw new NotSupportedException($"$6d:$00 controller state ${ReadByte(State):x2}.");
        }
    }

    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (_source.SubId == Controller) { UpdateController(); return true; }
        const int patrolling = 1, fleeing = 2, escapeSpeed = 0x64;
        if (ReadByte(State) == patrolling)
        {
            if (_session.Memory.ReadField("wLinkPlayingInstrument") != 0 || ReadByte(Detected) != 0 || Signals == Spotted)
            {
                Signals = Spotted;
                _session.DisabledObjects = 1;
                WriteByte(State, fleeing);
                WriteByte(Speed, escapeSpeed);
                int toward = OracleObjectMovement.Shared.RelativeAngle(Npc.Position.Floor(), frame.Player.Position);
                SeasonsTalkNpcScriptHost.SetAngleAndAnimation(this, (toward + ObjectAngle.HalfTurn) & ObjectAngle.Mask);
                return true;
            }
            Npc.AdvanceAnimationUpdates(2);
            Script!.AdvanceObjectUpdate(frame.Player);
            if (!Finished) Hop();
            return true;
        }
        Npc.AdvanceAnimationUpdates(2);
        Hop();
        if (_session.Dialogue.IsOpen) return true;
        Move(ReadByte(Speed), ReadByte(Angle));
        if (!OracleObjectMath.IsInsideOriginalScreenBoundary(Npc.Position))
        {
            Signals = 0;
            Delete();
        }
        return true;
    }

    private void Hop()
    {
        const int gravity = 0x60, jumpVelocity = -0x200;
        if (AdvanceScriptedJump(gravity)) SetSpeedZ(jumpVelocity);
    }

    public override void ReleaseNativeInteractionSlot()
    {
        _control.Cancel();
        base.ReleaseNativeInteractionSlot();
    }

    private sealed class ChaseScript(SeasonsBrothersChase actor, SeasonsGameplaySession session,
        SeasonsTalkNpcDatabase data, NativeObjectInstruction source) : SeasonsTalkNpcScriptHost(actor, session, data,
            data.Program(source.Id, source.SubId, source.Var03))
    {
        public override void RunNativeHandler(string handler)
        {
            switch (handler)
            {
                case "asm15 scriptHelp.subrosianHiding_store02Intocc9e":
                    Session.Memory.SetField("wcc84", Ready);
                    return;
                case "asm15 scriptHelp.subrosianHiding_createDetectionHelper":
                    DetectionHelperRoomEntity.TryCreate(Entities, Owner);
                    return;
                case "asm15 scriptHelp.strangeBrothersFunc_15_5d9a":
                    foreach (var bomb in Entities.Entities<BombEffect>())
                        if (bomb is not BombchuItem) bomb.HideAndRequestDeletion();
                    return;
                case "asm15 scriptHelp.strangeBrothersFunc_15_5dc4":
                    BuryPrize();
                    return;
                default: base.RunNativeHandler(handler); return;
            }
        }

        private void BuryPrize()
        {
            const int maturity = 30, eighthWin = 8, seedThreshold = 0x60;
            const int buried = 2, buriedRing = 3, prizeY = 0x48, prizeX = 0x28;
            const string counter = "wNumTimesPlayedStrangeBrothersGame";
            var save = Session.Save;
            save.AddGashaMaturity(maturity);
            int wins = Math.Min(byte.MaxValue, save.ReadField(counter) + 1);
            save.WriteField(counter, (byte)wins);
            var room = Session.Room;
            var spot = source with { X = prizeX, Y = prizeY, Source = "scriptHelper.s:strangeBrothersFunc_15_5dc4" };
            int treasure = TreasureId.Feather, subId = buried, ring = -1;
            if (save.HasRoomFlag(room.Group, room.Id, OracleSaveData.RoomFlagItem))
            {
                treasure = TreasureId.GashaSeed;
                if (wins == eighthWin)
                {
                    var choices = NpcData.NativeTable("brothers-rings");
                    int start = Session.Random.Next().Value % choices.Length;
                    for (int i = 0; i < choices.Length; i++)
                    {
                        int candidate = choices[(start + i) % choices.Length];
                        if (Session.Inventory.HasAppraisedRing(candidate)) continue;
                        ring = candidate;
                        treasure = TreasureId.Ring;
                        subId = buriedRing;
                        break;
                    }
                }
                else if (Session.Random.Next().Value >= seedThreshold)
                {
                    var ore = spot with { Id = SeasonsInteractionId.Miscellaneous1, SubId = SeasonsBuriedPrize.Ore, Var03 = 1 };
                    Entities.TryAllocateInteraction(() => new SeasonsBuriedPrize(Session, room, ore));
                    return;
                }
            }
            var grant = GroundTreasureGrantRequest.FromPlacedObject(room, spot, Entities.Treasures.GetObject(treasure, subId));
            if (ring < 0)
            {
                Entities.TryCreateGroundTreasure(grant);
                return;
            }
            grant = grant with { InventoryWrite = GroundTreasureInventoryWrite.UnappraisedRing, InventoryParameter = ring };
            if (!Entities.TryCreateGroundTreasure(grant))
            {
                // $5dee calls $5e0a even if createRingTreasure returned HL=$e040.
                Entities.WriteSoundAllocationAlias(0xc04b, prizeY);
                Entities.WriteSoundAllocationAlias(0xc04d, prizeX);
            }
            save.SetGlobalFlag(SeasonsGlobalFlag.StrangeBrothersRing);
        }
    }
}
