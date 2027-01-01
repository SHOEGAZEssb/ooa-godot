namespace Oracles;

internal sealed partial class RodOfSeasonsWeapon : TransitionOffsetNode2D
{
    private readonly SeasonsGameplaySession _session;
    private readonly EnemyAnimationPlayer _visual;
    private readonly RodOfSeasonsDatabase _data;
    private OracleRuntimeState Memory => _session.Memory;
    private NativeObjectSlotBytes Slot => new(Memory, 0xd600);
    internal bool Finished { get; private set; }
    internal bool Initializing => Read(4) == 0;
    internal int ZHigh => unchecked((sbyte)Read(0x0f));
    internal int CollisionType => Read(0x24) & 0x7f;
    internal void RecordContact(SwordContactFlags flags) => Write(0x2a, Read(0x2a) | (byte)flags);

    // collisionEffects.s: LINKDMG_10 writes the reserved item before the next itemCode07 pass.
    internal void RecordRecoil(SwordAttackerKnockback response)
    {
        const int bumpInvincibility = -8;
        Write(0x2b, bumpInvincibility);
        Write(0x2c, OracleObjectMovement.Shared.RelativeAngle(response.SourcePosition, _session.Link.Position));
        Write(0x2d, response.Frames);
    }

    internal Rect2 Bounds => new(Position - new Vector2(Read(0x27), Read(0x26)), new Vector2(Read(0x27), Read(0x26)) * 2);
    internal RodOfSeasonsWeapon(SeasonsGameplaySession session, RodOfSeasonsDatabase data)
    {
        _session = session; _data = data; AssetRoot = SeasonsGameContent.AssetRoot;
        Slot.Clear();
        Write(0, 1); Write(1, ItemId.RodOfSeasons); Write(0x17, 0xd2);
        session.Link.CaptureNativeItemChildPose().WriteTo(Memory, 0xd600);
        _visual = new(this, 8);
        // OBJ tile $52 is the first tile of this weapon-only sheet.
        _visual.Load(OracleGraphicsCache.LoadTwoBitSpriteSheet(AssetRoot + "rod/weapon.2bpp", 160), data.WeaponPoses,
            0, data.Flags & 7, positionedOam: true);
        _visual.SetAnimation(0); ZIndex = ObjectDrawPriority.BehindLinkZIndex; Visible = false;
        Write(0x24, data.Collision); Write(0x28, -data.Damage); Write(0x3a, -data.Damage); Write(0x29, data.Health);
        Write(0x1b, data.Flags); Write(0x1c, data.Flags); Write(0x1d, data.TileBase);
    }
    internal void UpdateFrame()
    {
        int frames = Read(0x2d);
        if (frames != 0)
        {
            Write(0x2d, 0);
            _session.Link.TransferItemKnockback(frames, Read(0x2c));
        }
        if (Initializing)
        {
            Write(4, 1); Write(0, 3); Write(6, 0x10); Write(0x1a, 0x82);
            Visible = true; _session.Sound.PlaySound(SoundId.SndSwordSlash); return;
        }
        Write(6, Read(6) - 1);
        if (Read(6) == 0 && Memory.ReadField("wActiveTileType") == (int)TerrainType.Stump)
            _session.Entities.TryAllocateInteraction(() => new SeasonsUsedRodRoomEntity(_session, Position, Read(9)));
    }
    internal void UpdatePost(bool parentActive)
    {
        if (!parentActive)
        {
            Finished = true; Visible = false;
            if (Read(1) == ItemId.RodOfSeasons)
                Slot.Clear();
            return;
        }
        // postUpdate.s:updateSwingableItemAnimation; Rod never breaks terrain.
        int parameter = Memory.ReadWramByte(0xd221) & 0x1f;
        int direction = OracleObjectMath.StrictCardinalDirectionIndex(_session.Link.FacingVector);
        var (pose, arcIndex) = LinkItemDatabase.SwingableItemPose(_data.Table("swing"), parameter, direction, "ITEM$07");
        _visual.SetAnimation(pose); Write(0x30, arcIndex);
        Write(0x20, _visual.RemainingUpdates);
        Write(0x21, _visual.CurrentParameter);
        SwordArc arc = LinkItemDatabase.For(AssetRoot).SwordArc(arcIndex);
        Write(0x26, arc.RadiusY); Write(0x27, arc.RadiusX);
        Write(0x0b, (int)_session.Link.Position.Y + arc.OffsetY); Write(0x0d, (int)_session.Link.Position.X + arc.OffsetX);
        Write(0x0f, _session.Link.EnemyContactZ - 2);
        Position = new(Read(0x0d), Read(0x0b)); QueueRedraw();
    }
    public override void _Draw() => DrawTexture(_visual.CurrentTexture, SourceOamDrawOffset + _visual.CurrentOffset + Vector2.Down * ZHigh);
    private int Read(int offset) => Slot.Read(offset);
    private void Write(int offset, int value) => Slot.Write(offset, value);
}
