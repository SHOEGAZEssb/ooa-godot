namespace Oracles;

internal sealed class SeasonsNpcSpringBloomRoomEntity : NpcCharacterRoomEntityAdapter,
    IFixedRoomEntity, INativeInteractionRoomEntity, IRoomEntityLifetime,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze, IAlwaysUpdateDuringScreenTransitionRoomEntity,
    INativeObjectGraphicsInitialization
{
    internal const int SignalAddress = 0xccc3;
    private const byte HoldMask = 0x83, LinkIndex = 0xd0, StandingAnimation = 0x10;
    private const int ReleasePose = 6, Marker = 0xff;
    private readonly SeasonsGameplaySession _session;
    private readonly SeasonsTalkNpcDatabase _data;
    internal int State { get; private set; }
    public bool Finished { get; private set; }
    public bool NativeInitializationPending => State == 0 && !Finished;
    public byte? PendingGraphicsHeader => NativeInitializationPending && _session.Memory.ReadField("wRoomStateModifier") == 0
        ? InteractionGraphicsHeaders.For(SeasonsGameContent.AssetRoot).Get(SeasonsInteractionId.SpringbloomFlower, 0) : null;
    public bool UpdatesDuringDialogue => State is 3 or 4;
    public bool UpdatesDuringRoomEntityFreeze => UpdatesDuringDialogue;

    internal SeasonsNpcSpringBloomRoomEntity(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data,
        NativeObjectInstruction source, OracleRoomData room)
        : this(session, data, data.Create(source, room, session.World.SpritePalettes)) { }

    private SeasonsNpcSpringBloomRoomEntity(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data, NpcCharacter npc)
        : base(npc, npc.SetTransitionDrawOffset) { _session = session; _data = data; }

    private void Animation(int index) => Entity.SetScriptAnimation(_data.Animation(SeasonsInteractionId.SpringbloomFlower, index));
    private void ShowBehind() => Entity.SetFixedDrawPriority(ObjectDrawPriority.FixedLowPriorityZIndex);
    private bool Touching(Player player) =>
        RoomEntityManager.ObjectCollisionZOverlaps(player.EnemyContactZ, 0, 7) &&
        Player.EnemyCollisionOverlaps(player.EnemyContactPosition, Entity.ObjectCollisionBounds);

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) => Advance(frame.Player);
    public void UpdateDuringScreenTransition(RoomEntityFrame frame)
    {
        if (UpdatesDuringRoomEntityFreeze) Advance(frame.Player);
    }

    private void Advance(Player player)
    {
        var memory = _session.Memory;
        if (State == 0)
        {
            if (memory.ReadField("wRoomStateModifier") != 0)
            {
                Finished = true;
                Entity.SetActive(false);
                return;
            }
            State = 1;
            Entity.SetScriptVisible(true);
            ShowBehind();
        }
        if (State == 1)
        {
            if (memory.ReadWramByte(SignalAddress) != 0) State = 5;
            else
            {
                if (memory.ReadField("wWarpsDisabled") != 0 ||
                    (memory.ReadField("wLinkObjectIndex") & 1) != 0 || !Touching(player)) return;
                State = 2;
                memory.SetWramByte(SignalAddress, 2);
            }
            Animation(1);
            return;
        }

        if (State == 3) memory.SetField("wcc50", StandingAnimation);
        Entity.AdvanceAnimationUpdates(1);
        int parameter = Entity.CurrentAnimationParameter;
        switch (State)
        {
            case 2:
                if (parameter == 0) return;
                // springBloomFlower.s rechecks control and overlap only at the closing marker.
                if (memory.ReadField("wLinkObjectIndex") != LinkIndex || player.ActiveTransformation != 0 ||
                    !player.NativeObjectVulnerable || !player.NativeInteractionCollisionsEnabled || !Touching(player))
                {
                    ResetFlower();
                    return;
                }
                State = 3;
                player.ClearNativeItemParents();
                player.DropHeldItemsForScript();
                player.ResetLinkInvincibility();
                _session.DisabledObjects = HoldMask;
                memory.SetField("wWarpsDisabled", HoldMask);
                player.RequestNativeState08Control(this);
                ApplyPose(player, 0);
                player.SetScriptedCoordinateHigh(true, (int)Entity.Position.X);
                player.SetScriptedZHigh(0);
                _session.Sound.PlaySound(SoundId.SndBombLand);
                Animation(2);
                return;
            case 3:
                if (parameter == 0) return;
                ApplyPose(player, parameter == Marker ? ReleasePose : parameter + 1);
                if (parameter != Marker) return;
                _session.DisabledObjects = 0;
                State = 4;
                memory.SetField("wLinkForceState", Player.SpringLaunchState);
                ShowBehind();
                return;
            case 4:
            case 7:
                if (parameter == Marker) ResetFlower();
                return;
            case 5:
                if (parameter == 0) return;
                _session.Sound.PlaySound(SoundId.SndBombLand);
                State = 6;
                Animation(2);
                return;
            case 6:
                if (parameter == Marker)
                {
                    Entity.ConsumeAnimationParameter();
                    memory.SetWramByte(SignalAddress, 0);
                    ShowBehind();
                    State = 7;
                    return;
                }
                memory.SetWramByte(SignalAddress, (byte)parameter);
                if (parameter >= 2) Entity.SetFixedDrawPriority(ObjectDrawPriority.BehindLinkZIndex);
                return;
        }
    }

    private void ApplyPose(Player player, int pose)
    {
        // func_5cf2 consumes each animation parameter once, preserving Link.yl.
        var poses = _data.NativeTable("spring-flower-poses");
        int offset = pose * 2;
        Entity.ConsumeAnimationParameter();
        player.SetScriptedCoordinateHigh(false, (int)Entity.Position.Y + unchecked((sbyte)poses[offset]));
        Entity.SetFixedDrawPriority(ObjectDrawPriority.FromVisible(poses[offset + 1]));
    }

    private void ResetFlower()
    {
        State = 1;
        _session.Memory.SetWramByte(SignalAddress, 0);
        ShowBehind();
        Animation(0);
    }

    public override ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (NativeInitializationPending) Advance(_session.Link);
        return Finished ? ScreenTransitionPresentation.Hidden : ScreenTransitionPresentation.Visible;
    }
}
