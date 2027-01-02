namespace Oracles;

// INTERAC $68 in Sword & Shield Maze. The shared Bracelet child owns the
// throw; a crystal touching a native lava hole starts the lower-floor event.
internal sealed class SeasonsGrabbableIce : NativeNpcRoomEntity, INativeBraceletRoomEntity,
    INativeLinkHeldRelation, IBraceletChildRoomEntity, IReservedBraceletCollisionRoomEntity, IScrollPersistentRoomEntity
{
    private const int Enabled = 0x40, State = 0x44, Substate = 0x45, Counter = 0x46, Angle = 0x49;
    private const int LinkRelated = 0xd018, ReturnPosition = 0xcfd0, Radius = 6;
    private readonly SeasonsGameplaySession _session;
    private OracleRoomData _room;
    private readonly BossBraceletData _data;
    private NativeBraceletThrow _throw;
    private Action<INativeBraceletRoomEntity>? _publish;
    private Player? _holder;
    private NativeInteractionState Slot => Npc.NativeState!;

    internal SeasonsGrabbableIce(SeasonsGameplaySession session, SeasonsTalkNpcDatabase npcs,
        NativeObjectInstruction source, OracleRoomData room, BossBraceletData data)
        : base(npcs.Create(source, room, session.World.SpritePalettes), session.Memory, session.Link,
            index => npcs.Animation(source.Id, index), npcs.Text)
    {
        _session = session; _room = room; _data = data;
        Npc.SetBlocksLink(false); Npc.SetScriptVisible(false);
        InitializationGraphics = () => InteractionGraphicsHeaders.For(room.AssetRoot).Get(source.Id, source.SubId);
        _throw = CreateThrow(room);
    }

    private NativeBraceletThrow CreateThrow(OracleRoomData room) => new(room, 0, () => !Finished && Slot[State] == 2 && Slot[Substate] < 2,
            () => !Finished && Slot[State] == 2 && Slot[Substate] == 2,
            () => Npc.Position, () => (short)Slot.Word(0x4e), CopyHeld,
            angle => { Slot[Substate] = 2; Slot[Angle] = angle; }, () => Slot[Substate] = 3,
            (position,speed,angle) => NativeObjectMovement.ApplySpeed(_session.Memory,position,speed,angle),
            _data.Weights,_data.Bomb, angle => Slot[Angle] = angle);
    public bool PersistsAcrossScroll => !Finished && Slot is not null && NativeObjectEnabledState.IsRetained(Slot[Enabled]);
    public void EnterRoom(OracleRoomData room) { _room = room; _throw = CreateThrow(room); }
    bool INativeLinkHeldRelation.IsHeldBy(Player player) => _holder == player && !Finished && Slot[State] == 2 && Slot[Substate] < 2;
    public void BindGrabbablePublisher(Action<INativeBraceletRoomEntity> publish) => _publish = publish;
    private void Show(int flags)
    {
        Slot[0x5a] = flags;
        Npc.SetFixedDrawPriority(ObjectDrawPriority.FromVisible(flags), (flags & 0x40) != 0);
        Npc.SetScriptVisible(flags != 0);
    }
    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    { Npc.SetCollisionRadii(Radius, Radius); Show(0xc2); return false; }
    public bool TryUseBracelet(Player player, Vector2I releaseDirection)
    {
        int facing = OracleObjectMath.StrictCardinalDirectionIndex(player.FacingVector);
        if (_holder == player)
        {
            _throw.Begin(facing, releaseDirection == Vector2I.Zero ? 0xff :
                OracleObjectMath.StrictCardinalDirectionIndex(releaseDirection) * 8, RingEffects.UsesStrongThrow(player.Inventory));
            _holder = null; player.EndCarriedObjectPose(); return true;
        }
        if (Finished || Slot[State] != 1 || player.IsCarryingObject || !player.IsOnGroundForBracelet ||
            player.Inventory.BraceletLevel == 0 || !_data.Grab.Overlaps(new(player.EnemyContactPosition - Vector2.One * Radius, Vector2.One * Radius * 2),
                player.EnemyContactZ, facing, Npc.ObjectCollisionBounds, (sbyte)Slot[0x4f], false)) return false;
        Slot[Enabled] |= 2; Slot[State] = 2; Slot[Substate] = 0;
        _session.Memory.SetWramByte(LinkRelated, Enabled); _session.Memory.SetWramByte(LinkRelated + 1, Slot.Page);
        _holder = player; player.BeginCarriedObjectPose(Drop); return true;
    }
    private void Drop()
    {
        if (_holder is null) return;
        _holder = null;
        Slot[Substate] = 3; Slot[Angle] = 0xff;
    }
    private void CopyHeld(Vector2 xy, int z)
    { Slot.SetPositionHighBytes(xy, z); Npc.ProjectNativePosition(); Npc.SetScriptDrawOffset(new(0,z)); }
    public void UpdateHeldPosition(Player player)
    {
        if (_holder != player) return;
        if (!player.IsCarryingObject) { Drop(); return; }
        if (CarriedObjectMotion.ActiveLiftPose(player) is { } held) CopyHeld(held.Position, held.ZHigh);
        else _throw.Hold(player);
    }
    public void UpdateBraceletChild(Player player, bool frozen = false)
    {
        if (!frozen && _holder is not null && !_holder.IsCarryingObject) Drop();
        _throw.Update(_session.Sound.PlaySound, frozen);
    }
    public bool ReservedBraceletChildActive => _throw.Active;
    public NativeBraceletThrow NativeThrow => _throw;
    public void WriteReservedBraceletAngle(int angle) => _throw.SetAngle(angle);
    public bool TryGetReservedBraceletCollision(out ReservedBraceletCollision collision)
    {
        collision = new(new(_throw.Position.Floor() - Vector2.One * Radius, Vector2.One * Radius * 2),
            _throw.ZFixed >> 8, _data.Bracelet.CollisionZRadius, _data.Bracelet.Damage);
        return _throw.Active;
    }
    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        switch (Slot[State])
        {
            case 1:
                AdvanceScriptedJump(0x20);
                if (_session.Memory.ReadField("wLinkInAir") == 0 && (_session.Memory.ReadField("wLinkObjectIndex") & 1) == 0)
                    LinkObjectBlocking.PreventPassing(frame.Player,Npc.Position,Radius,Radius);
                _publish?.Invoke(this); CheckHazard(); break;
            case 2:
                switch (Slot[Substate])
                {
                    case 0: Slot[Substate] = 1; _session.Memory.SetField("wLinkGrabState2",0); Show(0x81); break;
                    case 2:
                        if (!_room.WithinNativeObjectBoundary(Npc.Position)) { Delete(); return true; }
                        Show(0xc1); Slot[Enabled] &= ~2;
                        if (Slot[0x4f] == 0) CheckHazard(); break;
                    case 3: Slot[Enabled] &= ~2; Slot[Substate] = 0; Slot[State] = 1; Show(0x82); break;
                }
                break;
            case 3:
                Slot[Counter]--;
                if (Slot[Counter] == 0) BeginFreezing(frame.Player);
                break;
        }
        return true;
    }
    private void CheckHazard()
    {
        if ((sbyte)Slot[0x4f] < 0) return;
        var terrain = _room.GetTerrainInfo(Npc.Position + Vector2.Down * 5);
        if (terrain.Hazard == HazardType.None) return;
        if ((terrain.NativeHazardFlags & 0x40) == 0 || _session.Save.HasRoomFlag(_room.Group,_room.Id,0x40))
        {
            _session.Entities.SpawnItemHazardEffect(Npc.Position, terrain.Hazard == HazardType.Water ? HazardType.Water : HazardType.Hole);
            Delete(); return;
        }
        Show(0); Slot[State] = 3; Slot[Counter] = 30;
        _session.Entities.SpawnItemHazardEffect(Npc.Position,HazardType.Hole);
    }
    private void BeginFreezing(Player link)
    {
        var memory = _session.Memory;
        if (link.NativeDispatchState != 1 || memory.ReadField("wLinkDeathTrigger") != 0 ||
            memory.ReadField("wLinkObjectIndex") != 0xd0) { Delete(); return; }
        link.ResetLinkInvincibility();
        memory.SetField("wMenuDisabled",0x80); memory.SetField("wDisableWarpTiles",0x80);
        memory.SetField("wDisableScreenTransitions",0x80);
        _session.Save.SetRoomFlag(_room.Group,_room.Id,0x40);
        int crystal = _room.GetPackedPosition(Npc.Position);
        int back = memory.ReadField("wActiveTilePos");
        if (memory.ReadField("wActiveTileIndex") == 0xd0)
        {
            back = crystal + 0x10;
            foreach (int candidate in new[] { crystal - 0x10, crystal + 1 })
                if (_room.GetPackedStorageMetatile((byte)candidate) == 0) { back = candidate; break; }
        }
        memory.SetWramByte(ReturnPosition,(byte)back);
        int destination = _session.Rooms.DungeonMaps.DungeonHoleDestination(_session.Rooms.CurrentDungeonIndex,_room.Id).Room;
        _session.Transitions.RequestNativeFadeOutWarp(new(_room.Group,_room.Id,crystal,0,0,_room.Group,destination,
            _room.Id == 0x7f ? 0x27 : crystal,0,WarpDestinationTransition.Invisible,DirectFadeOut:true,
            NativeSource:"swordShieldMazeGrabbableIce.s:state3"));
        _throw.Cancel(); Delete();
    }
    public override void ReleaseNativeInteractionSlot()
    { _throw.Cancel(); if (_holder is { } holder) { Drop(); holder.EndCarriedObjectPose(); } base.ReleaseNativeInteractionSlot(); }
    protected override void AdvanceNpc(RoomEntityFrame frame) { }
}
