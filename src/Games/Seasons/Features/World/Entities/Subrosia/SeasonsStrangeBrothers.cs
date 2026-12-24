namespace Oracles;

// stealingFeather.s and subrosian.s share wTmpcfc0, but each slot runs its own native tail.
internal sealed class SeasonsStrangeBrothers : NativeNpcRoomEntity, IAlwaysUpdateDuringScreenTransitionRoomEntity
{
    internal const int Feather = 0, Trigger = 1, Reset = 2;
    internal const int FirstBrother = 0x10, SecondBrother = 0x11, FirstInHouse = 0x12, SecondInHouse = 0x13;
    private const int Enabled = 0x40, State = 0x44, Substate = 0x45, Counter1 = 0x46, Counter2 = 0x47,
        Angle = 0x49, Y = 0x4b, X = 0x4d, Height = 0x4f, Speed = 0x50, RestHeight = 0x52, SpeedZ = 0x54,
        Visibility = 0x5a, OamFlags = 0x5c, RadiusY = 0x66, RadiusX = 0x67;
    private const int InitialState = 1, Floating = 2, Chasing = 3, AlwaysUpdate = 0x80;
    private const int TerrainEffects = 0x40, VisibleWithTerrain = 0xc0, VisibleBehindLink = 0x82;
    private const int Collided = 2, FeatherReady = 4, FeatherTaken = 0x80, FeatherX = 0xcfc1;
    private const int JumpSpeed = -0x200;
    private readonly SeasonsGameplaySession _session;
    private readonly SeasonsTalkNpcDatabase _data;
    private readonly OracleRoomData _room;

    internal SeasonsStrangeBrothers(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data,
        NativeObjectInstruction source, OracleRoomData room)
        // stealingFeather $01/$02 never call interactionInitGraphics.
        : base(source.Id == SeasonsInteractionId.StealingFeather && source.SubId is Trigger or Reset
                ? NpcCharacter.CreateLogicOnly(room, source) : data.Create(source, room, session.World.SpritePalettes),
            session.Memory, session.Link, index => data.Animation(source.Id, index), data.Text)
    {
        _session = session;
        _data = data;
        _room = room;
        Npc.SetBlocksLink(false);
    }

    private int Signals
    {
        get => _session.Memory.ReadField("wTmpcfc0");
        set => _session.Memory.SetField("wTmpcfc0", (byte)value);
    }

    public override bool UpdatesDuringDialogue => (ReadByte(Enabled) & AlwaysUpdate) != 0;
    public override bool UpdatesDuringRoomEntityFreeze => UpdatesDuringDialogue;
    public void UpdateDuringScreenTransition(RoomEntityFrame frame)
    {
        if (!Finished && UpdatesDuringDialogue) UpdateFrame(frame, []);
    }

    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        WriteByte(RadiusY, 0);
        WriteByte(RadiusX, 0);
        switch (Npc.Record.SubId)
        {
            case Reset:
                _session.Save.SetGlobalFlag(SeasonsGlobalFlag.SawStrangeBrothersInHouse, false);
                _session.Save.SetGlobalFlag(SeasonsGlobalFlag.StrangeBrothersHidingInProgress, false);
                _session.Save.SetGlobalFlag(SeasonsGlobalFlag.JustCaughtByStrangeBrothers, false);
                Delete();
                break;
            case Trigger:
                if (_session.Save.HasRoomFlag(_room.Group, _room.Id, OracleSaveData.RoomFlag40)) Delete();
                else Script = new EncounterScript(this, _session, _data, ReadByte(State));
                break;
            case Feather:
                const int launchSpeed = -0x280, flightUpdates = 60;
                WriteByte(OamFlags, Npc.Record.Palette);
                SetAnimation(0);
                _session.Inventory.LoseTreasure(TreasureId.Feather);
                SetSpeedZ(launchSpeed);
                WriteByte(Speed, ObjectSpeed.Speed60);
                WriteByte(Angle, ObjectAngle.Left);
                WriteByte(Counter1, flightUpdates);
                WriteByte(Enabled, ReadByte(Enabled) | AlwaysUpdate);
                Show(VisibleWithTerrain);
                break;
            case FirstBrother or SecondBrother or FirstInHouse or SecondInHouse:
                SetAnimation(0);
                WriteByte(Angle, 0xff);
                Script = new EncounterScript(this, _session, _data, 0);
                Script.AdvanceObjectUpdate(frame.Player);
                Script.AdvanceObjectUpdate(frame.Player);
                if (!Finished) Show(VisibleBehindLink);
                break;
            default:
                throw new NotSupportedException($"Unsupported Strange Brothers actor ${Npc.Record.Id:x2}:${Npc.Record.SubId:x2}.");
        }
        return false;
    }

    private void Show(int visibility)
    {
        WriteByte(Visibility, visibility);
        Npc.SetFixedDrawPriority(ObjectDrawPriority.FromVisible(visibility), withTerrainEffects: (visibility & TerrainEffects) != 0);
        Npc.SetScriptVisible(true);
    }

    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        switch (Npc.Record.SubId)
        {
            case Trigger:
                if (ReadByte(State) == InitialState) return false;
                TossLink(frame);
                return true;
            case Feather:
                UpdateFeather(frame.Counter);
                return true;
        }

        if (ReadByte(State) == InitialState)
        {
            if (_room.Group == 1)
            {
                // the feather encounter starts in the zero padding past the right edge.
                byte position = (byte)_room.GetPackedPosition(Npc.Position);
                if (_room.ReadNativeLayoutByte(position, _session.Memory) != 0)
                    _room.SetPackedLayoutWithoutGraphics(position, 0);
            }
            const int gravity = 0x20;
            AdvanceScriptedJump(gravity);
            Script!.AdvanceObjectUpdate(frame.Player);
            if (!Finished)
            {
                Npc.ClearFixedDrawPriority();
                Npc.FaceLinkAndAnimateOneUpdate(frame.Player);
                WriteByte(Visibility, VisibleWithTerrain | ObjectDrawPriority.ToVisibleBucket(Npc.ZIndex));
            }
            return true;
        }
        if (ReadByte(State) == Chasing)
        {
            int angle = OracleObjectMovement.Shared.RelativeAngle(Npc.Position.Floor(), frame.Player.Position);
            WriteByte(Angle, angle);
            Move(ReadByte(Speed), angle);
        }
        else if (TouchesLink(frame.Player)) Signals |= Collided;
        Npc.AdvanceAnimationUpdates(2);
        return false;
    }

    protected override void AdvanceNpc(RoomEntityFrame frame)
    {
        const int hoppingGravity = 0x60;
        if (Npc.Record.Id == SeasonsInteractionId.Subrosian && AdvanceScriptedJump(hoppingGravity))
            SetSpeedZ(JumpSpeed);
    }

    private bool TouchesLink(Player link)
    {
        const int blockedGrabMask = 0xbe, heightRadius = 7;
        return !link.IsDying && _session.Memory.ReadField("wLinkDeathTrigger") == 0 &&
            (_session.Memory.ReadField("wLinkGrabState") & blockedGrabMask) == 0 &&
            RoomEntityManager.ObjectCollisionZOverlaps(link.EnemyContactZ, ReadByte(Height), heightRadius) &&
            Player.EnemyCollisionOverlaps(link.EnemyContactPosition, Npc.ObjectCollisionBounds);
    }

    private void TossLink(RoomEntityFrame frame)
    {
        const int gravity = 0x40, turnY = 8, downRight = 0x0c, knockedOut = 2;
        var link = frame.Player;
        if (ReadByte(Substate) == 0)
        {
            WriteByte(Substate, 1);
            SetSpeedZ(JumpSpeed);
            Npc.Position = link.Position;
        }
        if ((frame.Counter & 1) != 0)
        {
            var facing = link.FacingVector;
            link.Face(new(-facing.Y, facing.X));
        }
        Move(ReadByte(Speed), ReadByte(Angle));
        if (ReadByte(Y) < turnY) WriteByte(Angle, downRight);
        bool landed = AdvanceScriptedJump(gravity);
        // objectCopyPosition copies only the three high bytes.
        link.SetScriptedPosition(link.PrecisePosition - link.PrecisePosition.Floor() + Npc.Position.Floor());
        link.SetScriptedZHigh((byte)ReadByte(Height));
        if (!landed) return;
        int speed = (short)Npc.NativeState!.Word(SpeedZ);
        if (!OracleObjectMath.NegateAndHalveSpeedZ(ref speed))
        {
            SetSpeedZ(speed);
            return;
        }
        _session.Memory.SetField("wcc50", knockedOut);
        // the second brother owns enableinput after TX_0036.
        ((EncounterScript)Script!).LeaveControlWithBrothers();
        Delete();
    }

    private void UpdateFeather(int frame)
    {
        const int gravity = 0x14, leftLimit = 0x18, bobPeriod = 4;
        if (ReadByte(State) == InitialState)
        {
            Move(ReadByte(Speed), ReadByte(Angle));
            if (ReadByte(X) < leftLimit) WriteByte(X, leftLimit);
            Npc.AdvanceAnimationUpdates(1);
            AdvanceScriptedJump(gravity);
            WriteByte(Counter1, ReadByte(Counter1) - 1);
            if (ReadByte(Counter1) != 0) return;
            WriteByte(RestHeight, ReadByte(Height));
            WriteByte(State, Floating);
            _session.Memory.SetWramByte(FeatherX, (byte)ReadByte(X));
            Signals |= FeatherReady;
            SetAnimation(0);
        }
        if ((Signals & FeatherTaken) != 0) { Delete(); return; }
        if (frame % bobPeriod != 0) return;
        var offsets = _data.NativeTable("feather-height");
        WriteByte(Counter1, ReadByte(Counter1) + 1);
        WriteByte(Height, ReadByte(RestHeight) + offsets[ReadByte(Counter1) % offsets.Length]);
        Npc.SetScriptDrawOffset(new(0, unchecked((sbyte)ReadByte(Height))));
    }

    private sealed class EncounterScript(SeasonsStrangeBrothers actor, SeasonsGameplaySession session,
        SeasonsTalkNpcDatabase data, int state) : SeasonsTalkNpcScriptHost(actor, session, data,
            data.Program(actor.Npc.Record.Id, actor.Npc.Record.SubId, state))
    {
        internal void LeaveControlWithBrothers() => RelinquishInputControl();

        public override void SetActorCollisionRadii(string name, int radiusY, int radiusX)
        {
            base.SetActorCollisionRadii(name, radiusY, radiusX);
            ScriptActor.SetBlocksLink(false);
        }

        // subrosian.s states 2 and 3 ignore carry and keep hopping offscreen.
        public override void ScriptEnded()
        {
            if (Owner.ReadByte(State) == InitialState) Owner.Delete();
        }

        // each helper returns independently on allocation failure, without retry.
        private void Spawn(string symbol, int subId, int y, int x) =>
            Entities.TryCreateInteraction(new SeasonsScriptInteractionSpawn(symbol, subId, y, x, CurrentCommand!.Source));

        private void ApproachFeather(int offset) =>
            Owner.WriteByte(Counter2, Session.Memory.ReadWramByte(FeatherX) + offset - Owner.ReadByte(X));

        public override void RunNativeHandler(string handler)
        {
            const int brotherSpacing = 14, aboveLink = 8, exitUpdates = 16, normalPose = 0x10;
            switch (handler)
            {
                case "asm15 scriptHelp.stealingFeather_spawnStrangeBrothers":
                    const int firstY = 0x30, firstX = 0xa8, secondY = 0x34, secondX = 0xb8;
                    Spawn("INTERAC_SUBROSIAN", FirstBrother, firstY, firstX);
                    Spawn("INTERAC_SUBROSIAN", SecondBrother, secondY, secondX);
                    return;
                case "asm15 scriptHelp.stealingFeather_spawnSelfWithSubId0":
                    Spawn("INTERAC_STEALING_FEATHER", Feather, (int)ScriptPlayer.Position.Y, (int)ScriptPlayer.Position.X);
                    return;
                case "asm15 scriptHelp.subrosianFunc_58c4": Owner.WriteByte(Y, (int)ScriptPlayer.Position.Y); return;
                case "asm15 scriptHelp.subrosian_setYAboveLink": Owner.WriteByte(Y, (int)ScriptPlayer.Position.Y - aboveLink); return;
                case "asm15 objectSetVisiblec1": actor.Show(VisibleWithTerrain | 1); return;
                case "asm15 scriptHelp.subrosianFunc_58d4": ApproachFeather(-brotherSpacing); return;
                case "asm15 scriptHelp.subrosianFunc_58dc": ApproachFeather(brotherSpacing); return;
                case "asm15 scriptHelp.subrosianFunc_5968":
                    Owner.WriteByte(Counter2, (Owner.ReadByte(X) >> 1) + exitUpdates);
                    return;
                case "updatelinkrespawnposition": ScriptPlayer.SetLocalRespawnPosition(ScriptPlayer.Position); return;
                case "asm15 setDeathRespawnPoint": Session.Checkpoints.RecordCurrentPoint(); return;
                case "asm15 scriptHelp.subrosian_giveFoolsOre":
                    Session.Inventory.GiveTreasure(TreasureId.FoolsOre, 0);
                    Session.Sound.PlaySound(Entities.Treasures.GetBehaviour(TreasureId.FoolsOre).Sound);
                    return;
                case "asm15 scriptHelp.subrosian_knockLinkOut":
                    Session.Memory.SetField("wcc50", normalPose);
                    ScriptPlayer.Face(Vector2I.Left);
                    return;
                default: base.RunNativeHandler(handler); return;
            }
        }
    }
}
