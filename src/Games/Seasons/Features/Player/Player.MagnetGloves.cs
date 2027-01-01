namespace Oracles;

public partial class Player
{
    private EnemyAnimationPlayer? _magnetVisual;
    private const int MagnetSlot = 2;
    internal const int MagnetMoving = 0x40;
    internal const int MagnetSouth = 2;
    internal bool UsingMagnet => _inventory?.RuntimeState is { Game: OracleGame.Seasons } memory &&
        memory.ReadWramByte(0xd201) == ItemId.MagnetGloves && memory.ReadWramByte(0xd200) != 0;

    internal void StartMagnetGloves(Vector2 input, bool primary)
    {
        if (TopDownSwimming || IsCarryingObject || IsUsingHarp || !_inventory.HasTreasure(TreasureId.MagnetGloves)) return;
        Span<ParentItemSlotState> parents = stackalloc ParentItemSlotState[4];
        CollectLiveParentSlots(parents);
        if (_parentItemUsage.ChooseSlot(ItemId.MagnetGloves, parents) != MagnetSlot) return;
        CancelSwordAttack();
        CancelShovelAction();
        CancelPunchAction();
        // itemCreateChild copies the previous direction before this poll turns Link.
        var childPose = CaptureNativeItemChildPose();
        if (input.LengthSquared() > 0) UpdateFacing(input);
        var memory = _inventory.RuntimeState;
        var slot = NativeObjectSlotBytes.ForParentItem(memory, MagnetSlot);
        slot.Clear();
        slot.WriteChecked(0, _parentItemUsage.Item(ItemId.MagnetGloves).Enabled);
        slot.Write(1, ItemId.MagnetGloves);
        slot.Write(4, 1);
        slot.Write(0x37, 0xff);
        NativeWeaponSlot.Allocate(memory, ItemId.MagnetGloves, 0, 3, childPose);
        ParentItemButtons.Set(memory, MagnetSlot, primary ? 1 : 2);
        memory.SetField("wStatusBarNeedsRefresh", (byte)(memory.ReadField("wStatusBarNeedsRefresh") | 2));
    }

    internal void ClearMagnetGloves(bool released = false)
    {
        if (!UsingMagnet) return;
        var memory = _inventory.RuntimeState;
        if (released)
        {
            _inventory.ReverseMagnetPolarity();
            memory.SetField("wStatusBarNeedsRefresh", (byte)(memory.ReadField("wStatusBarNeedsRefresh") | 1));
        }
        memory.SetField("wMagnetGloveState", 0);
        ParentItemAnimationState.Clear(memory, MagnetSlot, ItemId.MagnetGloves);
        NativeObjectSlotBytes.ForParentItem(memory, MagnetSlot).Clear();
    }

    internal void UpdateMagnetWeaponPost()
    {
        if (_inventory.RuntimeState is not { Game: OracleGame.Seasons } memory ||
            !NativeWeaponSlot.Active(memory, ItemId.MagnetGloves)) return;
        if (!UsingMagnet)
        {
            NativeWeaponSlot.Clear(memory, ItemId.MagnetGloves);
            QueueRedraw();
            return;
        }
        if (_magnetVisual == null)
        {
            var poses = GeneratedTable.Load(AssetRoot + "objects/magnet_gloves.tsv",
                new("ITEM $08", GeneratedTableKeySemantics.Unique, ["poses-base64", "source"], ["source"],
                    headerRequired: true)).SingleRow().EncodedAnimations(0);
            _magnetVisual = new(this, poses.Length);
            _magnetVisual.Load(OracleGraphicsCache.LoadTwoBitSpriteSheet(AssetRoot + "gfx/spr_magnet_gloves.2bpp", 0x80),
                poses, 0, 4, positionedOam: true, paletteVariants: [5]);
        }
        var slot = new NativeObjectSlotBytes(memory, NativeWeaponSlot.Address);
        if (slot.Read(4) == 0)
        {
            var attributes = ObjectCollisionDatabase.For(AssetRoot).ItemAttributes(ItemId.MagnetGloves);
            slot.Write(4, 1);
            slot.Write(0x24, attributes.CollisionType);
            slot.Write(0x1a, 0x81);
            slot.Write(0x1d, 0x52);
        }
        int flags = (memory.ReadField("wMagnetGloveState") & MagnetSouth) == 0 ? 0x0c : 0x0d;
        slot.Write(0x1b, flags);
        slot.Write(0x1c, flags);
        var link = NativeLinkObjectPose.Capture(this);
        slot.Write(0x0b, (int)link.Position.Y & 0xff);
        slot.Write(0x0d, (int)link.Position.X & 0xff);
        slot.Write(0x0f, ObjectZHigh);
        int pose = OracleObjectMath.StrictCardinalDirectionIndex(FacingVector) * 2 + ((memory.FrameCounter >> 1) & 1);
        _magnetVisual.SetAnimation(pose);
        slot.Write(0x30, pose);
        slot.Write(0x20, _magnetVisual.RemainingUpdates);
        slot.Write(0x21, _magnetVisual.CurrentParameter);
        QueueRedraw();
    }

    private void DrawMagnetGloves()
    {
        if (_magnetVisual == null || !UsingMagnet || !NativeWeaponSlot.Active(_inventory.RuntimeState, ItemId.MagnetGloves)) return;
        int palette = NativeWeaponSlot.Read(_inventory.RuntimeState, 0x1c) & 7;
        DrawTexture(_magnetVisual.CurrentTextureForPalette(palette), _magnetVisual.CurrentOffset + Vector2.Down * ObjectZHigh);
    }

    private void UpdateMagnetGloves(ref Vector2 input)
    {
        var memory = _inventory.RuntimeState;
        if (memory.ReadField("wLinkClimbingVine") == 0xff) { ClearMagnetGloves(); return; }
        if (TopDownSwimming || (memory.ReadField("wLinkInAir") & 0x80) != 0 ||
            !ParentItemButtons.IsHeld(memory, MagnetSlot, Input.IsActionPressed("attack"), Input.IsActionPressed("item")))
        {
            ClearMagnetGloves(released: true);
            return;
        }

        _world.PlaySound(SeasonsSoundId.SndMagnetGloves);
        byte state = unchecked((byte)(_inventory.MagnetGlovePolarity * 2 + 1));
        memory.SetField("wMagnetGloveState", state);
        ParentItemAnimationState.SetTurningLocked(memory, MagnetSlot, ItemId.MagnetGloves, true);
        if ((memory.ReadField("wLinkObjectIndex") & 1) != 0) return;
        if (SeasonsItems?.MagnetTarget(Position, (int)_facing) is not Vector2 target) return;
        int angle = OracleObjectMovement.Shared.RelativeAngle(Position, target);
        if ((state & MagnetSouth) == 0) angle ^= ObjectAngle.Down;
        memory.SetField("wMagnetGloveState", (byte)(state | MagnetMoving));
        NativeObjectSlotBytes.ForParentItem(memory, MagnetSlot).WriteChecked(9, angle);
        input = Vector2.Zero;
        _topDownMovementAngle = 0xff;
        if (_world.SideScrolling) ApplySideScrollMovingPlatformVelocity(ObjectSpeed.Speed180, angle);
        else ApplyTopDownObjectSpeed(ObjectSpeed.Speed180, angle, allowWallSlide: true, adjacentWalls: NativeAdjacentWalls);
    }
}
