namespace Oracles;

// datingRosaEvent.s $31:$00 becomes $01 without freeing the interaction.
internal sealed class RosaDate(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data,
    NativeObjectInstruction source, OracleRoomData room) : NativeNpcRoomEntity(
        data.Create(source, room, session.World.SpritePalettes, facingAnimationOffset:
            session.Save.HasGlobalFlag(SeasonsGlobalFlag.DatedRosa) ? 0 : MissingRibbon),
        session.Memory, session.Link, index => data.Animation(source.Id, index), data.Text),
    IScrollPersistentRoomEntity, IAlwaysUpdateDuringScreenTransitionRoomEntity, INativeLinkFollower
{
    internal const int AnimationOffset = 0x77;
    private const int MissingRibbon = 4, Follower = 1, RosaPage = 0x29;
    private const int Enabled = 0x40, SubId = 0x42, State = 0x44, Substate = 0x45, JumpDelay = 0x46;
    private const int Direction = 0x48, Angle = 0x49, Height = 0x4e, SpeedZ = 0x54;
    private const int PreviousY = 0x70, PreviousX = 0x71, Animation = 0x72, OnBeach = 0x73;
    private const int Following = 1, ReturnToBeach = 2, Leave = 3;
    private const int ReservedAlwaysUpdate = 0x83, InteractionType = 0x40;
    private readonly LinkWalkPath _path = new();
    private OracleRoomData _current = room;
    private bool IsFollower => !Finished && ReadByte(SubId) == Follower;
    public bool PersistsAcrossScroll => IsFollower;
    public override bool UpdatesDuringDialogue => IsFollower;
    public override bool UpdatesDuringRoomEntityFreeze => IsFollower;
    public void UpdateDuringScreenTransition(RoomEntityFrame frame)
    {
        if (IsFollower) UpdateFrame(frame, []);
    }

    // bank0.initializeRoom calls updateRosaDateStatus before parseObjectData.
    internal static RosaDate? RestoreFollower(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data, OracleRoomData room)
    {
        const int overworld = 0, indoors = 3, piratePortal = 0xab, danceHall = 0x95;
        if (room.Group == overworld || room.Group == indoors && room.Id == piratePortal)
        {
            session.Save.SetGlobalFlag(SeasonsGlobalFlag.DatingRosa, false);
            return null;
        }
        if (room.Group == indoors && room.Id == danceHall ||
            session.Entities.FindNativeInteractionWithId(SeasonsInteractionId.DatingRosa) >= 0 ||
            !session.Entities.InteractionSlotAvailable) return null;
        var spawn = new NativeObjectInstruction(0, 0, 2, false, 0, SeasonsInteractionId.DatingRosa, Follower,
            0, 0, 0, 0, 0, 0, "roomInitialization.s:updateRosaDateStatus");
        return new(session, data, spawn, room);
    }

    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (IsFollower)
        {
            Script?.Cancel();
            Script = null;
            Npc.SetBlocksLink(false);
            Npc.SetScriptButtonSensitive(false);
            WriteByte(Enabled, ReservedAlwaysUpdate);
            WriteByte(OnBeach, 1);
            session.Memory.SetField("wFollowingLinkObjectType", InteractionType);
            session.Memory.SetField("wFollowingLinkObject", Npc.NativeState!.Page);
            _path.Reset(frame.Player.FacingVector, frame.Player.Position);
            SetPathPosition(OracleObjectMath.ToPixelPosition(frame.Player.Position), frame.Player.FacingVector);
            RememberPosition();
            WriteByte(Animation, 0);
            SetAnimation(ReadByte(Direction));
            Npc.SetScriptVisible(true);
            Npc.UpdateDrawPriority(frame.Player, withTerrainEffects: true);
            return false;
        }
        if (session.Save.HasGlobalFlag(SeasonsGlobalFlag.DatingRosa))
        {
            Delete();
            return false;
        }
        const int faceCooldown = 0x6b;
        WriteByte(faceCooldown, 0);
        WriteByte(Angle, byte.MaxValue);
        WriteByte(AnimationOffset, session.Save.HasGlobalFlag(SeasonsGlobalFlag.DatedRosa) ? 0 : MissingRibbon);
        Npc.SetScriptVisible(true);
        Script?.Cancel();
        Script = new RosaDateScriptHost(this, session, data, "rosaScript_goOnDate");
        SetHighTextIndex(RosaPage);
        _current.SetPackedLayoutWithoutGraphics((byte)_current.GetPackedPosition(Npc.Position), 0);
        Npc.FaceLinkAndAnimateOneUpdate(frame.Player);
        return false;
    }

    internal void TradeRibbon()
    {
        // The helper changes the animation offset before the script's setanimation $02.
        WriteByte(AnimationOffset, 0);
        Npc.SetDirectionalAnimations(data.Animation(source.Id, 0), data.Animation(source.Id, 1),
            data.Animation(source.Id, 2), data.Animation(source.Id, 3));
    }

    internal void BeginDate()
    {
        // rosa_startDate only changes the subtype/state, preserving the current
        // animation until the follower handler's own initialization visit.
        WriteByte(SubId, Follower);
        WriteByte(State, 0);
        WriteByte(Substate, 0);
        session.Sound.PlaySound(SeasonsSoundId.MusRosaDate);
    }

    public void EnterRoom(OracleRoomData destination)
    {
        _current = destination;
        var direction = session.Transitions.ScrollDirection;
        if (direction != Vector2I.Zero && ReadByte(State) == Following)
            SetPathPosition(_path.ResetAfterScroll(direction, session.Link.Position), direction);
    }

    private void SetPathPosition(Vector2 position, Vector2I direction)
    {
        session.Memory.SetField("wLinkPathIndex", (byte)_path.Index);
        WriteByte(Direction, CarriedObjectMotion.DirectionIndex(direction));
        // checkUpdateFollowingLinkObject writes direction and high Y/X only.
        WriteByte(0x4b, unchecked((byte)Mathf.FloorToInt(position.Y)));
        WriteByte(0x4d, unchecked((byte)Mathf.FloorToInt(position.X)));
    }

    private void RememberPosition()
    {
        WriteByte(PreviousY, (int)Npc.Position.Y);
        WriteByte(PreviousX, (int)Npc.Position.X);
    }

    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (!IsFollower) return false;
        switch (ReadByte(State))
        {
            case Following: Follow(frame.Player); break;
            case ReturnToBeach: EndAtBeach(frame.Player); break;
            case Leave: LeaveHouse(); break;
            default: throw new InvalidOperationException($"datingRosaEvent.s: unknown follower state ${ReadByte(State):x2}.");
        }
        return true;
    }

    private void Follow(Player player)
    {
        Npc.UpdateDrawPriority(player, withTerrainEffects: true);
        if (!session.Entities.ScreenTransitionActive && CheckDestination()) return;
        // The native handler retains register C when Y changes before it reads X.
        int previousXOnYChange = 0x20; // gravity argument to objectUpdateSpeedZ_paramC
        if (AdvanceHeight())
        {
            const int hopDelayUpdates = 16, hopSpeedZ = -0x1c0, disabledLinkMask = 0x81;
            int delay = ReadByte(JumpDelay);
            if (delay != 0)
            {
                WriteByte(JumpDelay, delay - 1);
                if (delay == 1)
                {
                    Npc.NativeState!.SetWord(SpeedZ, hopSpeedZ);
                    previousXOnYChange = hopSpeedZ & 0xff; // objectSetSpeedZ's C register
                }
            }
            else if ((session.DisabledObjects & disabledLinkMask) == 0 && session.Memory.ReadField("wMenuDisabled") == 0 &&
                player.NativeInAirForInteraction)
                WriteByte(JumpDelay, hopDelayUpdates);
        }
        if (ReadByte(Animation) != ReadByte(Direction))
        {
            int direction = ReadByte(Direction);
            WriteByte(Animation, direction);
            SetAnimation(direction);
            // interactionSetAnimation leaves C equal to the first OAM offset.
            previousXOnYChange = data.NativeTable($"rosa-facing-frame-{direction}")[1];
        }
        int y = (int)Npc.Position.Y & byte.MaxValue, x = (int)Npc.Position.X & byte.MaxValue;
        if (ReadByte(PreviousY) != y)
        {
            WriteByte(PreviousY, y);
            WriteByte(PreviousX, previousXOnYChange);
            Npc.AdvanceAnimationUpdates(1);
        }
        else if (ReadByte(PreviousX) != x)
        {
            RememberPosition();
            Npc.AdvanceAnimationUpdates(1);
        }
    }

    public void UpdateFollowingLink(Player player)
    {
        // bank1.checkUpdateFollowingLinkObject is the later object tail, after
        // the boundary clamp/scroll motion and all interactions have run.
        if (IsFollower && _path.Advance(player.FacingVector, player.PrecisePosition, out var previous))
            SetPathPosition(previous.Position, previous.Direction);
    }

    private bool AdvanceHeight()
    {
        const int gravity = 0x20;
        var state = Npc.NativeState!;
        int z = (short)state.Word(Height), speed = (short)state.Word(SpeedZ);
        bool landed = OracleObjectMath.UpdateSpeedZ(ref z, ref speed, gravity);
        state.SetWord(Height, z);
        state.SetWord(SpeedZ, speed);
        Npc.SetScriptDrawOffset(new(0, z >> 8));
        return landed;
    }

    private bool CheckDestination()
    {
        const int beach = 1, houses = 3, cave = 4, firstSideViewGroup = 6;
        if (_current.Group >= firstSideViewGroup) WriteByte(State, Leave);
        string? name = _current.Group switch { beach => "rosa-beach", houses => "rosa-houses", cave => "rosa-cave", _ => null };
        if (name is null) return false;
        var table = data.NativeTable(name);
        for (int i = 0; i < table.Length; i += 2)
        {
            if (_current.Id != table[i]) continue;
            switch (table[i + 1])
            {
                case 0:
                    if (ReadByte(OnBeach) != 0 || (session.Memory.ReadField("wScrollMode") & 1) == 0) return false;
                    WriteByte(State, ReturnToBeach);
                    return true;
                case 1: WriteByte(OnBeach, 0); break;
                case 2: WriteByte(State, Leave); break;
                default: throw new InvalidOperationException($"datingRosaEvent.s: bad room action ${table[i+1]:x2}.");
            }
        }
        return false;
    }

    private void StopFollowing()
    {
        session.Memory.SetField("wFollowingLinkObjectType", 0);
        session.Memory.SetField("wFollowingLinkObject", 0);
    }

    public override void ReleaseNativeInteractionSlot()
    {
        if (Npc.NativeState is { } state && session.Memory.ReadField("wFollowingLinkObject") == state.Page)
            StopFollowing();
        base.ReleaseNativeInteractionSlot();
    }

    private void LeaveHouse()
    {
        if ((session.Memory.ReadField("wScrollMode") & 1) == 0) return;
        if (ReadByte(Substate) == 0)
        {
            WriteByte(Substate, 1);
            StopFollowing();
            session.Save.SetGlobalFlag(SeasonsGlobalFlag.DatingRosa, false);
            const int farewell = 0x291a;
            session.ShowText(farewell, data.Text(farewell));
        }
        else if (!session.Dialogue.IsOpen) Delete();
    }

    private void EndAtBeach(Player player)
    {
        const int homeY = 0x48, homeX = 0x58;
        switch (ReadByte(Substate))
        {
            case 0:
                StopFollowing();
                session.Save.SetGlobalFlag(SeasonsGlobalFlag.DatingRosa, false);
                session.Memory.SetField("wDisabledObjects", 1);
                player.Face(Vector2I.Down);
                WriteByte(Substate, 1);
                SetHighTextIndex(RosaPage);
                Script = new RosaDateScriptHost(this, session, data, "rosaScript_dateEnded");
                break;
            case 1:
                AdvanceHeight();
                Npc.AdvanceAnimationUpdates(1);
                Npc.UpdateDrawPriority(player, withTerrainEffects: true);
                Script!.AdvanceObjectUpdate(player);
                if (Script.HasState) break;
                WriteByte(Substate, 2);
                WriteByte(Angle, OracleObjectMovement.Shared.RelativeAngle(Npc.Position, new(homeX, homeY)));
                break;
            case 2:
                Npc.AdvanceAnimationUpdates(1);
                Move(ObjectSpeed.Speed100, ReadByte(Angle));
                if (Npc.Position.Y < homeY) break;
                for (int offset = SubId; offset <= JumpDelay + 1; offset++) WriteByte(offset, 0);
                WriteByte(Enabled, 1);
                session.Memory.SetField("wDisabledObjects", 0);
                session.Sound.PlaySound(SeasonsSoundId.MusSubrosia);
                break;
        }
    }
}
