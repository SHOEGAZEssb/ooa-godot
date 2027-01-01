namespace Oracles;

// bombFlower.s, INTERAC_BOMB_FLOWER $6f:$00. The Bracelet owns the lift animation.
internal sealed class SeasonsBombFlowerRoomEntity : NativeNpcRoomEntity, INativeBraceletRoomEntity, ISeasonsPaletteUpdate
{
    private const int Enabled = 0x40, Angle = 0x49, Held = 2, LinkRelatedObject = 0xd018;
    private readonly SeasonsGameplaySession _session;
    private readonly OracleRoomData _room;
    private readonly SeasonsTalkNpcDatabase _data;
    private readonly BraceletGrabGeometry _grab = new(SeasonsGameContent.AssetRoot);
    private Action<INativeBraceletRoomEntity>? _publish;

    internal SeasonsBombFlowerRoomEntity(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data,
        NativeObjectInstruction source, OracleRoomData room)
        : base(data.Create(source, room, session.World.SpritePalettes), session.Memory, session.Link,
            index => data.Animation(source.Id, index), data.Text)
    {
        _session = session;
        _room = room;
        _data = data;
        Npc.SetScriptVisible(false);
        Npc.SetScriptButtonSensitive(false);
    }

    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (Npc.Record.SubId == 1)
        {
            SetVisible(0x82);
            SetAnimation(0);
            Npc.SetBlocksLink(false);
            Script = new SeasonsSmelterScriptHost(this, _session, _data, "bombflower_unblockAutumnTemple");
            return false;
        }
        if (_session.Save.HasRoomFlag(_room.Group, _room.Id, 0x20) ||
            _session.Inventory.HasTreasure(TreasureId.BombFlower))
        {
            Delete();
            return false;
        }
        Npc.SetCollisionRadii(4, 4);
        Npc.SetBlocksLink(true);
        SetVisible(0x82);
        return false;
    }

    public void BindGrabbablePublisher(Action<INativeBraceletRoomEntity> publish) => _publish = publish;

    public bool TryUseBracelet(Player player, Vector2I releaseDirection)
    {
        if (Finished || Npc.Record.SubId != 0 || ReadByte(0x44) != 1 || player.IsCarryingObject || !player.IsOnGroundForBracelet ||
            player.Inventory.BraceletLevel == 0 || !_grab.Overlaps(
                new(player.EnemyContactPosition - new Vector2(6, 6), new(12, 12)), player.EnemyContactZ,
                OracleObjectMath.StrictCardinalDirectionIndex(player.FacingVector), Npc.ObjectCollisionBounds, 0, false))
            return false;
        WriteByte(Enabled, ReadByte(Enabled) | Held);
        _session.Memory.SetWramByte(LinkRelatedObject, Enabled);
        _session.Memory.SetWramByte(LinkRelatedObject + 1, Npc.NativeState!.Page);
        player.BeginCarriedObjectPose();
        WriteByte(0x44, 2);
        Npc.SetBlocksLink(false);
        return true;
    }

    public void UpdateHeldPosition(Player player)
    {
        if (Finished || Npc.Record.SubId != 0 || ReadByte(0x44) != 2 || ReadByte(0x45) != 1 || !player.IsCarryingObject) return;
        Vector2I offset = player.BraceletEntityOffset ?? CarriedObjectMotion.HeldOffset(player);
        // updateGrabbedObjectPosition keeps the floor Y and writes the lift to zh.
        Npc.Position = OracleObjectMath.ToPixelPosition(player.Position) + Vector2.Right * offset.X;
        SetZHigh(player.EnemyContactZ + offset.Y);
    }

    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (Npc.Record.SubId == 1)
        {
            int state = ReadByte(0x44);
            if (state == 3) Npc.SetScriptVisible(false);
            else Npc.AdvanceAnimationUpdates(state == 2 ? 2 : 1);
            Script!.AdvanceObjectUpdate(frame.Player);
            return true;
        }
        if (ReadByte(0x44) == 1)
        {
            _room.SetPackedLayoutWithoutGraphics((byte)_room.GetPackedPosition(Npc.Position), 0);
            _publish?.Invoke(this);
            return true;
        }

        var player = frame.Player;
        switch (ReadByte(0x45))
        {
            case 0:
                WriteByte(0x45, 1);
                _session.Memory.SetField("wDisabledObjects", 0x1c);
                _session.Memory.SetField("wLinkGrabState2", 0);
                SetAnimation(0);
                SetVisible(0x81);
                _room.SetPositionTileAndCollision(Npc.Position, 0xe1, null, (long)_session.AnimationTicks);
                break;
            case 1:
                if (player.NativeBraceletGrabState != 0x83 || player.IsDying ||
                    _session.Memory.ReadField("wLinkDeathTrigger") != 0) break;
                WriteByte(0x45, 2);
                _session.Memory.SetField("wDisabledObjects", 0x81);
                _session.Memory.SetField("wMenuDisabled", 0x81);
                // dropLinkHeldItem releases the grip. Link state $04 clears the parent on its own visit.
                WriteByte(Angle, 0xff);
                player.EndCarriedObjectPose();
                _session.Save.SetRoomFlag(_room.Group, _room.Id, 0x20);
                player.RequestGetItemState(1);
                var treasure = TreasureDatabase.For(SeasonsGameContent.AssetRoot).GetObject(TreasureId.BombFlower, 0);
                _session.ShowText(treasure.TextId, treasure.Message);
                _session.Inventory.GiveTreasure(treasure);
                break;
            case 2 or 3:
                if (_session.Dialogue.IsOpen) break;
                _session.Memory.SetField("wDisabledObjects", 0);
                _session.Memory.SetField("wMenuDisabled", 0);
                player.SetLocalRespawnPosition(player.Position);
                Delete();
                break;
        }
        return true;
    }

    void ISeasonsPaletteUpdate.AdvancePaletteBeforeObjects()
    {
        if (Script is SeasonsSmelterScriptHost { Fading: true } && _session.Transitions.NativePaletteFadeActive)
            _session.Transitions.AdvanceNativeWhiteFade();
    }

    public override void ReleaseNativeInteractionSlot()
    {
        if (Script is SeasonsSmelterScriptHost { Fading: true })
            _session.Transitions.CancelNativeWhiteFade(clearPresentation: true);
        base.ReleaseNativeInteractionSlot();
    }

    private void SetVisible(int flags)
    {
        WriteByte(0x5a, flags);
        Npc.SetFixedDrawPriority(ObjectDrawPriority.FromVisible(flags));
        Npc.SetScriptVisible(true);
    }
}
