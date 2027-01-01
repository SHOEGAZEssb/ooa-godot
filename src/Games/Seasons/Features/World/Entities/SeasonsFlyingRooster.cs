namespace Oracles;

// flyingRooster.s: the Bracelet moves the held sprite after the interaction pass.
// the rooster's low bytes accumulate motion even while Link retains his own.
internal sealed class SeasonsFlyingRooster : NativeNpcRoomEntity, INativeBraceletRoomEntity, INativeLinkHeldRelation
{
    private const int Enabled = 0x40, State = 0x44, Substate = 0x45, Counter = 0x46, Angle = 0x49;
    private const int Y = 0x4b, X = 0x4d, Z = 0x4e, Speed = 0x50, Visible = 0x5a;
    private const int HomeY = 0x70, HomeX = 0x71, Ceiling = 0x72, HopTimer = 0x73, HopDown = 0x74, TargetX = 0x75;
    private const int Waiting = 1, Grabbed = 2, Flying = 3, Crossing = 4, Returning = 5, Stalled = 6;
    private const int JustGrabbed = 0, Lifting = 1, Centering = 2, Dropped = 3, Takeoff = 4;
    private const int LinkRelatedObject = 0xd018, HeldFlag = 2, Cliff = 0;
    private const int HopFrames = 8, StallFrames = 60, LiftPixels = 8, LandingDistance = 32;
    private const int CliffEdgeX = 0x30, CliffGroundY = 0x68, MinimumGroundY = 0x58;
    private const int HopGravity = 0x10, FlightGravity = 0x20, HopSpeedZ = -0x100;
    private const int CliffFlapSpeedZ = -0xb0, MountainFlapSpeedZ = -0xd0;
    private const int GrabRadius = 2, LinkRadius = 6, ItemButtons = 3, TerrainEffects = 0x40;
    private readonly SeasonsGameplaySession _session;
    private readonly BraceletGrabGeometry _grab = new(SeasonsGameContent.AssetRoot);
    private readonly byte[] _destinations, _angles;
    private Action<INativeBraceletRoomEntity> _publish = null!;
    private bool _releaseParentPending;
    private NativeInteractionState Slot => Npc.NativeState!;
    private Player Link => _session.Link;
    private int Variant => Npc.Record.SubId;
    bool INativeLinkHeldRelation.IsHeldBy(Player player) => player == Link && !Finished &&
        Slot[State] == Grabbed && Slot[Substate] is JustGrabbed or Lifting or Centering &&
        (Slot[Enabled] & HeldFlag) != 0;
    private int VisualY => ((int)Link.Position.Y + Link.ScriptedZHigh) & 0xff;
    private Vector2 Home => new(Slot[HomeX], Slot[HomeY]);

    internal SeasonsFlyingRooster(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data,
        NativeObjectInstruction source, OracleRoomData room)
        : base(data.Create(source, room, session.World.SpritePalettes), session.Memory, session.Link,
            index => data.Animation(source.Id, index), data.Text)
    {
        _session = session;
        InitializationGraphics = () => session.Memory.ReadField("wLinkDeathTrigger") == 0
            ? InteractionGraphicsHeaders.For(SeasonsGameContent.AssetRoot).Get(source.Id, source.SubId) : null;
        _destinations = data.NativeTable("rooster-destinations");
        _angles = data.NativeTable("rooster-angles");
        if (_destinations.Length != 4 || _angles.Length != 2)
            throw new InvalidOperationException($"{source.Source}: INTERAC $8c requires two cliff records and angles.");
        Npc.SetBlocksLink(false);
    }

    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (_session.Memory.ReadField("wLinkDeathTrigger") != 0)
        {
            Slot[State] = 0;
            Npc.AdvanceAnimationUpdates(1);
            return false;
        }
        Npc.SetCollisionRadii(GrabRadius, GrabRadius);
        Slot[Speed] = ObjectSpeed.Speed60;
        Slot[HomeY] = Slot[Y];
        Slot[HomeX] = Slot[X];
        Slot[Ceiling] = _destinations[Variant * 2];
        Slot[TargetX] = _destinations[Variant * 2 + 1];
        SetAnimation(1);
        SetVisibility(0xc2);
        return false;
    }

    private void SetVisibility(int flags)
    {
        Slot[Visible] = flags;
        Npc.SetFixedDrawPriority(ObjectDrawPriority.FromVisible(flags), (flags & TerrainEffects) != 0);
        Npc.SetScriptVisible(true);
    }

    public void BindGrabbablePublisher(Action<INativeBraceletRoomEntity> publish) => _publish = publish;

    public bool TryUseBracelet(Player player, Vector2I releaseDirection)
    {
        if (Finished || Slot[State] != Waiting || player.IsCarryingObject || !player.IsOnGroundForBracelet ||
            player.Inventory.BraceletLevel == 0 || !_grab.Overlaps(
                new(player.EnemyContactPosition - Vector2.One * LinkRadius, Vector2.One * (2 * LinkRadius)),
                player.EnemyContactZ, OracleObjectMath.StrictCardinalDirectionIndex(player.FacingVector),
                Npc.ObjectCollisionBounds, (sbyte)Slot[Z + 1], false)) return false;
        Slot[Enabled] |= HeldFlag;
        Slot[State] = Grabbed;
        Slot[Substate] = JustGrabbed;
        _session.Memory.SetWramByte(LinkRelatedObject, Enabled);
        _session.Memory.SetWramByte(LinkRelatedObject + 1, Slot.Page);
        player.BeginCarriedObjectPose(InterruptLift);
        return true;
    }

    private void InterruptLift()
    {
        // bank0.dropLinkHeldItem signals the state-2 object before its next visit.
        Slot[Substate] = Dropped;
        Slot[Angle] = 0xff;
        _session.Memory.SetField("wLinkGrabState", 0);
        _session.Memory.SetField("wLinkGrabState2", 0);
    }

    public void UpdateHeldPosition(Player player)
    {
        if (Finished || Slot[State] is not (Grabbed or Flying or Crossing or Stalled) || !player.IsCarryingObject) return;
        var offset = CarriedObjectMotion.HeldOffset(player);
        Slot[Y] = (int)player.Position.Y;
        Slot[X] = (int)player.Position.X + offset.X;
        Slot[Z + 1] = player.ScriptedZHigh + offset.Y;
        ProjectPosition();
    }

    private void ProjectPosition()
    {
        Npc.ProjectNativePosition();
        Npc.SetScriptDrawOffset(new(0, (sbyte)Slot[Z + 1]));
    }

    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        Npc.AdvanceAnimationUpdates(1);
        if (_session.Memory.ReadField("wLinkDeathTrigger") != 0) return true;
        switch (Slot[State])
        {
            case Waiting:
                _publish(this);
                if (AdvanceScriptedJump(HopGravity)) SetSpeedZ(HopSpeedZ);
                break;
            case Grabbed:
                Lift();
                break;
            case Flying:
                Fly();
                break;
            case Crossing:
                MoveRider();
                if (Slot[X] == Slot[TargetX] + LandingDistance) Release();
                else if (Slot[X] % OracleRoomData.MetatileSize == 0)
                {
                    Link.SetScriptedCoordinateHigh(false, VisualY + LiftPixels);
                    SetHeight(-LiftPixels);
                    Link.ScriptedAirShadowEnabled = true;
                    Link.PublishNativeLinkVisibility((byte)(_session.Memory.ReadWramByte(0xd01a) | TerrainEffects));
                    SetVisibility(Slot[Visible] & ~TerrainEffects);
                }
                break;
            case Stalled:
                Npc.AdvanceAnimationUpdates(1);
                if (--Slot[Counter] == 0) Release();
                break;
            case Returning:
                ReturnHome();
                break;
            default:
                throw new InvalidOperationException($"flyingRooster.s: INTERAC $8c:${Variant:x2} state ${Slot[State]:x2}.");
        }
        ProjectPosition();
        return true;
    }

    private void SetHeight(int pixels) => Link.SetScriptedZHigh(unchecked((byte)pixels));

    private void Lift()
    {
        _session.Memory.SetField("wLinkGrabState", (byte)Link.NativeBraceletGrabState);
        switch (Slot[Substate])
        {
            case JustGrabbed:
                Slot[Substate] = Lifting;
                _session.Memory.SetField("wDisableScreenTransitions", 1);
                _session.Memory.SetField("wMenuDisabled", 1);
                // the interaction overrides the first low lift row for this visit only.
                _session.Memory.SetField("wLinkGrabState2", Player.RoosterFullyLifted);
                Link.SetBraceletEntityLiftFrame(null);
                break;
            case Lifting:
                if (Link.IsCarryingObject) _session.Memory.SetField("wLinkGrabState2", Link.RoosterLiftRow);
                if (_session.Memory.ReadField("wLinkInAir") != 0 || (Link.NativeBraceletGrabState & 7) != 3) break;
                Link.Face(Vector2I.Right);
                _session.DisabledObjects = 1;
                Link.ScriptedAirShadowEnabled = true;
                SetHeight(Link.TopDownAirZ - 1);
                if (Link.TopDownAirZ == -LiftPixels) Slot[Substate] = Centering;
                break;
            case Centering:
                Slot[Angle] = OracleObjectMovement.Shared.RelativeAngle(Link.Position, Home);
                MoveRider();
                if (Link.Position != Home) break;
                Slot[Enabled] &= ~HeldFlag;
                Slot[Substate] = Takeoff;
                Slot[Angle] = _angles[Variant];
                _session.Memory.SetField("wDisableScreenTransitions", 0);
                break;
            case Dropped:
                // @releaseFromLink clears the menu lock. Only reaching base clears the transition lock.
                Release();
                break;
            case Takeoff:
                if (Variant == Cliff)
                {
                    MoveRider();
                    if (Slot[X] < CliffEdgeX) break;
                    Rebase(CliffGroundY);
                    Link.ScriptedAirShadowEnabled = false;
                    Link.PublishNativeLinkVisibility((byte)(_session.Memory.ReadWramByte(0xd01a) & ~TerrainEffects));
                    SetVisibility(Slot[Visible] & ~TerrainEffects);
                }
                Slot[State] = Flying;
                break;
            default:
                throw new InvalidOperationException($"flyingRooster.s: invalid $8c lift phase ${Slot[Substate]:x2}.");
        }
    }

    private void Rebase(int groundY)
    {
        SetHeight(VisualY - groundY);
        Link.SetScriptedCoordinateHigh(false, groundY);
    }

    private void MoveRider()
    {
        Slot[Y] = (int)Link.Position.Y;
        Slot[X] = (int)Link.Position.X;
        Move(Slot[Speed], Slot[Angle]);
        Link.SetNativeCutsceneCoordinates((byte)Slot[Y], (byte)Slot[X]);
    }

    private void Fly()
    {
        MoveRider();
        if (Slot[Y] < MinimumGroundY) Link.SetScriptedCoordinateHigh(false, Slot[Y] + 1);
        if (Slot[X] > Slot[TargetX])
        {
            if (VisualY <= Slot[Ceiling] + LiftPixels)
            {
                Slot[Angle] = ObjectAngle.Right;
                Slot[State] = Crossing;
                return;
            }
            if (Variant == Cliff)
            {
                Rebase(ScreenBoundaryController.Bottom(_session.Room));
                SeasonsRoosterFall.Spawn(_session);
            }
            Slot[State] = Stalled;
            Slot[Counter] = StallFrames;
            return;
        }

        Slot.SetWord(Z, Link.ItemCreationZFixed);
        AdvanceScriptedJump(FlightGravity);
        Link.SetCutsceneDrawZFixed((short)Slot.Word(Z));
        if (VisualY <= Slot[Ceiling]) SetHeight(Slot[Ceiling] - (int)Link.Position.Y);
        else if (Link.TopDownAirZ >= -LiftPixels)
        {
            SetHeight(-LiftPixels);
            SetSpeedZ(0);
        }
        else SetHeight(Link.TopDownAirZ);

        if ((_session.Memory.ReadField("wGameKeysJustPressed") & ItemButtons) == 0) return;
        SetSpeedZ(Variant == Cliff ? CliffFlapSpeedZ : MountainFlapSpeedZ);
        _session.Entities.RequestSound(SoundId.SndChicken);
        Npc.AdvanceAnimationUpdates(1);
    }

    private void Release()
    {
        _session.DisabledObjects = 0;
        _session.Memory.SetField("wMenuDisabled", 0);
        Slot[State] = Returning;
        Slot[HopTimer] = HopFrames;
        Slot[HopDown] = 0;
        SetAnimation(0);
        Link.ReleaseFlyingRooster();
        _releaseParentPending = true;
    }

    public override void ReleaseNativeInteractionSlot()
    {
        if (!Finished && Slot[State] is Grabbed or Flying or Crossing or Stalled)
        {
            _session.Memory.SetField("wDisableScreenTransitions", 0);
            Link.ScriptedAirShadowEnabled = null;
            Release();
        }
        ClearReleasedParent();
        base.ReleaseNativeInteractionSlot();
    }

    private void ClearReleasedParent()
    {
        // the Bracelet parent sees the cleared grab on the following update.
        if (!_releaseParentPending) return;
        _releaseParentPending = false;
        ParentItemAnimationState.Clear(_session.Memory, 2, TreasureId.Bracelet);
    }

    private void ReturnHome()
    {
        ClearReleasedParent();
        if (--Slot[HopTimer] == 0)
        {
            Slot[HopTimer] = HopFrames;
            Slot[HopDown] ^= 1;
        }
        else if ((Slot[HopTimer] & 1) == 0)
            Slot[Z + 1] += Slot[HopDown] == 0 ? -1 : 1;
        Slot[Angle] = OracleObjectMovement.Shared.RelativeAngle(Npc.Position, Home);
        Move(Slot[Speed], Slot[Angle]);
        if (Slot[Y] != Slot[HomeY] || Slot[X] != Slot[HomeX]) return;
        Slot[State] = Waiting;
        SetVisibility(Slot[Visible] | TerrainEffects);
        Slot[Speed] = ObjectSpeed.Speed60;
        SetAnimation(1);
    }
}
