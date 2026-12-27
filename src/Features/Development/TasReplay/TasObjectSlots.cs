using System.Buffers;

namespace Oracles;

// Some clone objects own managed state rather than a byte-for-byte WRAM struct.
internal interface ITasEnemySlotIdentity
{
    EnemyCombatSourceDescriptor? Source { get; }
}

// Managed NPC owners expose only state they actually retain. A missing
// logical position stays unknown rather than being inferred from rendering.
internal interface ITasNpcSlotState
{
    TasNpcSlotSnapshot? CaptureNativeNpcSlot();
}

internal readonly record struct TasNpcSlotSnapshot(
    int? State, OracleObjectPosition? Position, bool HasAnimation,
    int? ZFixed = null, int? Counter1 = null, int? Substate = null, int? ScriptCommandIndex = null,
    int? NativeSubid = null, int? Enabled = null, int? Counter2 = null, int? Angle = null, int? Speed = null);

// Sample the allocator and the live actor, not the presentation transform or a
// reconstructed identifier. Raw bytes are a separate view of the clone's WRAM mirror.
internal sealed record TasObjectSlots(
    Dictionary<string, TasObjectSlot[]> Slots)
{
    internal static TasObjectSlots Capture(GameplaySession session, Player player, bool? linkOccupied,
        TasRawSlotCache? rawCache = null)
    {
        // Preserve the exact pre-capture WRAM view without allocating and
        // copying unrelated persistent/room bytes and seed-tree state.
        var wram = ArrayPool<byte>.Shared.Rent(0x1000);
        try
        {
            session.Inventory.RuntimeState.CopyWramBytes(0xd000, wram.AsSpan(0, 0x1000));
            return Capture(session, player, linkOccupied, wram, rawCache);
        }
        finally { ArrayPool<byte>.Shared.Return(wram); }
    }

    private static TasObjectSlots Capture(GameplaySession session, Player player, bool? linkOccupied, byte[] wram,
        TasRawSlotCache? rawCache)
    {
        var entities = session.Entities;
        const int baseAddress = 0xd000, pageStride = 0x100, slotBytes = 0x40;

        string Raw(int address)
        {
            var bytes = wram.AsSpan(address - baseAddress, slotBytes);
            return rawCache is null ? TasRawSlotCache.Encode(bytes) : rawCache.Get(bytes, address);
        }

        TasObjectSlot[] Pages(int first, int count, int offset, Action<int,TasObjectSlot> inspect)
        {
            var slots = new TasObjectSlot[count];
            for (int i = 0; i < count; i++)
            {
                int page = first + i, address = baseAddress + page * pageStride + offset;
                var slot = new TasObjectSlot(address, Raw(address)) { occupied = false };
                inspect(page, slot);
                slots[i] = slot;
            }
            return slots;
        }

        int Byte(TasObjectSlot s, int offset) => wram[s.address - baseAddress + offset];
        int Word(TasObjectSlot s, int offset) => Byte(s, offset) | Byte(s, offset + 1) << 8;
        void MirrorFields(TasObjectSlot s)
        {
            foreach (var (name, offset) in CommonBytes)
                s.fields.Add(name, Byte(s, offset));
            s.fields.Add("y_fixed", Word(s, 0x0a));
            s.fields.Add("x_fixed", Word(s, 0x0c));
            s.fields.Add("z_fixed", unchecked((short)Word(s, 0x0e)));
            s.fields.Add("visible", (Byte(s, 0x1a) & 0x80) != 0);
        }

        var parents = new ParentItemSlotState[4];
        player.CollectLiveParentSlots(parents);
        return new(new Dictionary<string, TasObjectSlot[]>()
        {
            ["special"] = Pages(0, 6, 0x00, (i, slot) =>
            {
                // Slots 2–5 alias the reserved parent-item objects.
                if (i == 0)
                {
                    // The Player can own the slot without writing all native bytes.
                    slot.occupied = linkOccupied;
                    if (linkOccupied != true) return;
                    slot.owner = nameof(Player);
                    SetPosition(slot, player.PrecisePosition);
                    slot.fields["visible"] = player.Visible;
                    slot.fields["direction"] = CarriedObjectMotion.DirectionIndex(player.FacingVector);
                }
                else if (i >= 2 && parents[i - 2].Enabled != 0)
                {
                    var parent = parents[i - 2];
                    slot.occupied = true;
                    slot.owner = nameof(Player);
                    // The claim is live even where the parent does not maintain
                    // a full WRAM record. Raw bytes remain a separate diagnostic.
                    if (Byte(slot, 0) != 0) MirrorFields(slot);
                    slot.fields["id"] = (int)parent.Id;
                    if (parent.Id == TreasureId.Shooter)
                    {
                        slot.fields["state"] = Byte(slot, 4);
                        slot.fields["counter2"] = Byte(slot, 7);
                        slot.fields["angle"] = Byte(slot, 9);
                    }
                    if (parent.Id == TreasureId.Sword)
                    {
                        if (player.NativeSwordParentEnabled is int enabled) slot.fields["enabled"] = enabled;
                        if (player.NativeSwordParentSubid is int subid) slot.fields["subid"] = subid;
                        if (player.NativeSwordParentState is int state) slot.fields["state"] = state;
                    }
                }
                else if (Byte(slot, 0) != 0)
                {
                    slot.occupied = true;
                    MirrorFields(slot);
                }
            }),
            ["item"] = Pages(6, 10, 0x00, (i, slot) =>
            {
                if (i == 6 && player.NativeSwordChildAllocated)
                {
                    slot.occupied = true;
                    slot.owner = nameof(Player);
                    slot.fields["id"] = TreasureId.Sword;
                    slot.fields["subid"] = 0;
                    slot.fields["enabled"] = 3; // reserved w1WeaponItem
                    if (player.NativeSwordChildState is int state) slot.fields["state"] = state;
                }
                else if (i == 6 && entities.Somaria?.Weapon is { Finished: false } cane)
                {
                    // The live Cane child, not the parent animation, owns D600.
                    // The displayed integer position does not expose native fractions.
                    slot.occupied = true;
                    slot.owner = nameof(SomariaWeapon);
                    slot.fields["id"] = ItemId.CaneOfSomaria;
                    slot.fields["subid"] = 0;
                    slot.fields["state"] = cane.State;
                    slot.fields["visible"] = cane.Visible;
                }
                else if (i == 6 && player.IsUsingSlingshot)
                {
                    // Seasons' generic seed parent owns the reserved
                    // ITEM $13 weapon for its live animation lifetime.
                    slot.occupied = true;
                    slot.owner = nameof(Player);
                    slot.fields["id"] = TreasureId.Slingshot;
                    slot.fields["subid"] = 0;
                    slot.fields["enabled"] = 3;
                    slot.fields["state"] = 1;
                    SetPosition(slot, player.PrecisePosition);
                    slot.fields["z_fixed"] = player.ObjectZFixed;
                }
                else if (i == 6 && player.NativeShooterChildActive)
                {
                    slot.occupied = true;
                    slot.owner = nameof(NativeShooterWeapon);
                    MirrorFields(slot);
                    slot.fields["health"] = Byte(slot, 0x29);
                    slot.fields["var30"] = Byte(slot, 0x30);
                }
                else if (i == 6 && player.NativePunchChildActive)
                {
                    slot.occupied = true;
                    slot.owner = nameof(NativePunchWeapon);
                    foreach (var (name, offset) in CommonBytes)
                        if (name is "enabled" or "id" or "subid" or "state" or "counter1" or "direction" or "angle")
                            slot.fields[name] = Byte(slot, offset);
                    slot.fields["health"] = Byte(slot, 0x29);
                    slot.fields["x_fixed"] = Word(slot, 0x0c);
                    slot.fields["y_fixed"] = Word(slot, 0x0a);
                    slot.fields["z_fixed"] = unchecked((short)Word(slot, 0x0e));
                    slot.fields["visible"] = false;
                }
                else if (i == 6 && entities.SwitchHook?.Item is { Finished: false } hook)
                {
                    slot.occupied = true;
                    slot.owner = nameof(SwitchHookItem);
                    slot.fields["enabled"] = 3;
                    slot.fields["id"] = 0x0a;
                    slot.fields["subid"] = hook.NativeSubId;
                    slot.fields["state"] = hook.State;
                    slot.fields["substate"] = hook.Substate;
                    slot.fields["counter1"] = hook.Counter;
                    slot.fields["visible"] = hook.NativeVisible;
                    if (hook.State != 0)
                    {
                        SetPosition(slot, hook.PrecisePosition);
                        slot.fields["angle"] = hook.Angle;
                        slot.fields["z_fixed"] = hook.ZHigh * 256;
                    }
                }
                else if (i == 14 && entities.SwitchHook?.Helper is { } helper)
                {
                    slot.occupied = true;
                    slot.owner = nameof(SwitchHookHelper);
                    slot.fields["id"] = 9;
                    slot.fields["enabled"] = 1;
                    slot.fields["state"] = helper.Initialized ? 1 : 0;
                    slot.fields["visible"] = false;
                    SetPosition(slot, helper.Position);
                }
                else if (i == 6 && entities.ReservedCompanionAttack is { } attack)
                {
                    slot.occupied = true;
                    slot.owner = attack.GetType().Name;
                    slot.fields["enabled"] = 1;
                    slot.fields["id"] = 0x28; // shared Ricky/Moosh ITEM_28
                    slot.fields["subid"] = 0;
                    var (pending, counter, z) = attack switch
                    {
                        RickyPunchAttackRoomEntity punch => (punch.InitializationPending, punch.Counter, punch.NativeZFixed),
                        MooshStompAttackRoomEntity stomp => (stomp.InitializationPending, stomp.Counter, stomp.NativeZFixed),
                        _ => throw new InvalidOperationException("Reserved ITEM_28 has an unexpected owner.")
                    };
                    slot.fields["state"] = pending ? 0 : 1;
                    slot.fields["counter1"] = pending ? 0 : counter;
                    slot.fields["visible"] = false;
                    if (!pending)
                    {
                        SetPosition(slot, attack.Node.Position);
                        slot.fields["z_fixed"] = z;
                    }
                }
                else if (i is >= 7 and <= 11)
                {
                    var item = entities.InspectDynamicItemSlot(0xd0 + i);
                    slot.occupied = item.HasValue;
                    if (item is not { } entry) return;
                    slot.owner = entry.Owner.GetType().Name;
                    if (entry.Owner is ShovelItemRoomEntity) MirrorFields(slot);
                    else slot.fields["id"] = entry.Id;
                    if (entry.Owner is EmberSeedRoomEntity { Node: EmberSeedEffect seed } && seed.SeedItem == ItemId.EmberSeed)
                    {
                        if (seed.LaunchKind == SeedLaunchKind.Satchel) slot.fields["subid"] = 0;
                        slot.fields["state"] = seed.State == EmberState.Burning ? 3 : (int)seed.State;
                        slot.fields["counter1"] = seed.FlameCounter;
                        slot.fields["angle"] = seed.NativeAngle;
                        slot.fields["z_fixed"] = seed.ZFixed;
                        slot.fields["anim_counter"] = seed.NativeAnimationCounter;
                        slot.fields["anim_parameter"] = seed.NativeAnimationParameter;
                        slot.fields["visible"] = seed.Visible;
                        SetPosition(slot, seed.PrecisePosition);
                    }
                }
                else if (i == 12 && entities.Bracelet is { LiftedObject: { } tile } bracelet)
                {
                    // w1ReservedItemC is the live carried metatile, not a projected draw position.
                    slot.occupied = true;
                    slot.owner = nameof(BraceletLiftedObject);
                    slot.fields["id"] = ItemId.Bracelet;
                    slot.fields["subid"] = (int)bracelet.LiftedTileId;
                    slot.fields["state"] = tile.Thrown ? 3 : 2;
                    slot.fields["visible"] = tile.Visible;
                    // objectCopyPosition copies Link's logical high bytes, not
                    // the screen-space offset used to present Link during scroll.
                    SetPosition(slot, tile.Thrown || tile.NativeDropPending ? tile.GroundPosition :
                        OracleObjectMath.ToPixelPosition(player.PrecisePosition) + new Vector2(tile.Position.X, 0));
                    slot.fields["z_fixed"] = tile.Thrown || tile.NativeDropPending ? tile.ZFixed : (int)tile.Position.Y << 8;
                    if (tile.NativeDropPending)
                    {
                        slot.fields["substate"] = 3;
                        slot.fields["angle"] = 0xff;
                    }
                    if (tile.Thrown)
                    {
                        slot.fields["angle"] = tile.Angle;
                        slot.fields["speed"] = tile.SpeedRaw;
                    }
                }
                else if (i == 12 && entities.ReservedBraceletChildActive)
                {
                    // A non-tile thrown object keeps its own native object slot plus ITEM C.
                    slot.occupied = true;
                    slot.owner = nameof(IBraceletChildRoomEntity);
                    slot.fields["id"] = ItemId.Bracelet;
                    slot.fields["subid"] = 0;
                    if (entities.ReservedNativeBraceletThrow is { } motion)
                    {
                        slot.fields["state"] = motion.Initialized ? 3 : 0;
                        if (motion.Initialized)
                        {
                            SetPosition(slot, motion.Position);
                            slot.fields["z_fixed"] = motion.ZFixed;
                            slot.fields["angle"] = motion.Angle;
                            slot.fields["speed"] = motion.Speed;
                        }
                    }
                }
                else if (i == 15 && entities.ReservedPegasusDust is { } dust)
                {
                    slot.occupied = true;
                    slot.owner = nameof(PegasusDustRoomEntity);
                    slot.fields["enabled"] = 3;
                    slot.fields["id"] = ItemId.Dust;
                    slot.fields["subid"] = dust.NativeSubid;
                    slot.fields["state"] = 0;
                    slot.fields["substate"] = dust.Substate;
                    slot.fields["counter1"] = dust.NativeCounter;
                    slot.fields["z_fixed"] = dust.NativeZFixed;
                    slot.fields["visible"] = dust.Visible;
                    slot.fields["anim_counter"] = dust.NativeAnimationCounter;
                    slot.fields["anim_parameter"] = dust.NativeAnimationParameter;
                    slot.fields["var30"] = dust.Clouds[0];
                    slot.fields["var33"] = dust.Clouds[3];
                    SetPosition(slot, dust.Position);
                }
                else if (Byte(slot, 0) != 0)
                {
                    slot.occupied = true;
                    MirrorFields(slot);
                }
            }),
            ["interaction"] = Pages(0, 16, 0x40, (i, slot) =>
            {
                var actor = entities.InteractionSlots.Resolve(i);
                if (i == 0 && entities.ReservedKeyDoor is { Opening: true } door)
                {
                    if (actor is not null)
                        throw new InvalidOperationException("Reserved interaction D040 has two live owners.");
                    slot.occupied = true;
                    slot.owner = nameof(DungeonKeyDoorController);
                    slot.fields["id"] = InteractionId.DoorController;
                    slot.fields["subid"] = 0; // reserved key door uses the ordinary opening script
                    slot.fields["enabled"] = door.NativeEnabled;
                    slot.fields["state"] = door.NativeState;
                    slot.fields["substate"] = door.NativeSubstate;
                    slot.fields["counter1"] = door.OpeningCounter;
                    slot.fields["angle"] = door.NativeAngle;
                    // The controller drives background tiles; never a sprite.
                    slot.fields["visible"] = false;
                    SetPosition(slot, door.NativePosition);
                    return;
                }
                // D140 is reserved: the live block controller is not an allocated
                // dynamic adapter. Do not treat the absence of an adapter as empty.
                if (i == 1 && entities.ReservedPushBlock is { Active: true } block)
                {
                    if (actor is not null)
                        throw new InvalidOperationException("Reserved interaction D140 has two live owners.");
                    slot.occupied = true;
                    slot.owner = nameof(PushBlockController);
                    slot.fields["id"] = InteractionId.PushBlock;
                    slot.fields["subid"] = 0; // reserved ordinary pushblock has no variant
                    slot.fields["enabled"] = block.NativeEnabled;
                    slot.fields["state"] = block.NativeState;
                    slot.fields["counter1"] = block.NativeCounter;
                    slot.fields["angle"] = block.NativeAngle;
                    slot.fields["speed"] = block.NativeSpeed;
                    slot.fields["visible"] = block.Visible;
                    slot.fields["z_fixed"] = block.BlockZHigh * 256;
                    slot.fields["var30"] = block.NativeSourceTilePosition;
                    if (block.NativeInitialized) slot.fields["var33"] = block.NativeDestinationTile;
                    SetPosition(slot, block.NativePosition);
                    return;
                }
                slot.occupied = actor is not null;
                slot.owner = actor?.GetType().Name;
                if (actor is null) return;
                if (actor.PresentationNode is OverworldKeyUseEffect key)
                {
                    slot.fields["id"] = InteractionId.OverworldKeySprite;
                    slot.fields["subid"] = key.SubId;
                    slot.fields["state"] = key.State;
                    slot.fields["counter1"] = key.Counter;
                    slot.fields["z_fixed"] = key.ZFixed;
                    slot.fields["visible"] = key.Visible;
                    SetPosition(slot, key.Position);
                }
                if (actor is InteractionSparkleRoomEntity { Sparkle: { Subid: 1 or 2 } sparkle })
                {
                    slot.fields["enabled"] = (entities.IsOutgoingEntity(actor!) ? 2 : 1) | (sparkle.NativeState == 1 ? 0x80 : 0);
                    slot.fields["id"] = InteractionId.Sparkle;
                    slot.fields["subid"] = sparkle.Subid;
                    slot.fields["var03"] = sparkle.SourceAngle;
                    slot.fields["state"] = sparkle.NativeState;
                    // A terminal $84:$01 is allocated clear and never writes
                    // these movement/substate or countdown fields in either ROM.
                    slot.fields["substate"] = 0;
                    slot.fields["counter1"] = 0;
                    slot.fields["counter2"] = 0;
                    slot.fields["direction"] = 0;
                    slot.fields["angle"] = 0;
                    slot.fields["speed"] = 0;
                    slot.fields["anim_counter"] = sparkle.NativeAnimationCounter;
                    slot.fields["anim_parameter"] = sparkle.AnimationParameter;
                    slot.fields["visible"] = sparkle.Visible;
                    slot.fields["visible_flags"] = sparkle.NativeVisibleFlags;
                    slot.fields["z_fixed"] = sparkle.ZHigh * 256;
                    SetPosition(slot, sparkle.Position);
                }
                else if (actor is DustPuffEmitterRoomEntity or PlayHarpSongRoomEntity or VolcanoRoomEntity or AnimatedDecorationRoomEntity or TokayEyeballSlotRoomEntity or NativeStaticAccessoryRoomEntity or TokayShopItemRoomEntity)
                {
                    MirrorFields(slot);
                }
                else if (actor is RemoteMakuConfettiEffect.ConfettiSlot)
                {
                    MirrorFields(slot);
                    slot.fields["var30"] = Byte(slot, 0x30);
                    slot.fields["var33"] = Byte(slot, 0x33);
                }
                else if (actor?.PresentationNode is PickaxeDirtChip dirt)
                {
                    slot.fields["enabled"] = (entities.IsOutgoingEntity(actor) ? 2 : 1) |
                        (dirt.StateInitialized ? 0x80 : 0);
                    slot.fields["id"] = 0x92;
                    slot.fields["subid"] = 6;
                    slot.fields["var03"] = dirt.Palette;
                    slot.fields["state"] = dirt.StateInitialized ? 1 : 0;
                    slot.fields["substate"] = 0;
                    slot.fields["counter1"] = 0;
                    slot.fields["counter2"] = dirt.NativeCounter2;
                    slot.fields["direction"] = 0;
                    slot.fields["angle"] = dirt.NativeAngle;
                    slot.fields["speed"] = dirt.NativeSpeed;
                    slot.fields["z_fixed"] = dirt.ZFixed;
                    slot.fields["visible"] = dirt.Visible;
                    slot.fields["visible_flags"] = dirt.NativeVisibleFlags;
                    slot.fields["anim_counter"] = dirt.NativeAnimationCounter;
                    slot.fields["anim_parameter"] = 0;
                    SetPosition(slot, dirt.PrecisePosition);
                }
                else if (actor is MoonlitGrottoCrystalEventRoomEntity crystalEvent)
                {
                    slot.fields["id"] = AgesInteractionId.DungeonEvents;
                    slot.fields["subid"] = 0x0d;
                    slot.fields["state"] = crystalEvent.NativeState;
                    slot.fields["counter1"] = crystalEvent.NativeCounter1;
                    slot.fields["counter2"] = crystalEvent.NativeCounter2;
                }
                else if (actor is SwitchTileTogglerRoomEntity toggler)
                {
                    slot.fields["id"] = InteractionId.SwitchTileToggler;
                    slot.fields["subid"] = toggler.Record.SubId;
                    slot.fields["state"] = toggler.NativeState;
                    slot.fields["var03"] = toggler.LastSwitchState;
                    slot.fields["x_fixed"] = toggler.Record.X * 256;
                    slot.fields["y_fixed"] = toggler.Record.Y * 256;
                    slot.fields["visible"] = false;
                }
                else if (actor is TimeWarpInteractionRoomEntity timeWarp)
                {
                    slot.fields["enabled"] = 1;
                    slot.fields["id"] = 0xdd;
                    slot.fields["subid"] = timeWarp.Subid;
                    slot.fields["var03"] = timeWarp.Var03;
                    slot.fields["state"] = timeWarp.State;
                    slot.fields["counter1"] = timeWarp.Counter1;
                    slot.fields["substate"] = 0;
                    slot.fields["counter2"] = 0;
                    slot.fields["direction"] = 0;
                    slot.fields["angle"] = 0;
                    slot.fields["speed"] = 0;
                    slot.fields["z_fixed"] = 0;
                    slot.fields["visible"] = timeWarp.Visible;
                    slot.fields["visible_flags"] = timeWarp.VisibleFlags;
                    slot.fields["anim_counter"] = timeWarp.AnimationCounter;
                    slot.fields["anim_parameter"] = timeWarp.AnimationParameter;
                    SetPosition(slot, timeWarp.Position);
                }
                else if (actor?.PresentationNode is DecorationRoomEntity flag && flag.NativeId is int flagId)
                {
                    slot.fields["id"] = flagId;
                    slot.fields["subid"] = flag.NativeSubId;
                    slot.fields["state"] = flag.NativeState;
                    slot.fields["visible"] = flag.Visible;
                    slot.fields["anim_counter"] = flag.NativeAnimationCounter;
                    slot.fields["anim_parameter"] = flag.NativeAnimationParameter;
                    SetPosition(slot, flag.Position);
                }
                else if (actor?.PresentationNode is EraOrSeasonInfoDisplay banner)
                {
                    slot.fields["enabled"] = (entities.IsOutgoingEntity(actor) ? 2 : 1) |
                        (banner.Stage != EraOrSeasonInfoStage.Initializing ? 0x80 : 0);
                    slot.fields["id"] = InteractionId.EraOrSeasonInfo;
                    slot.fields["subid"] = banner.SubId;
                    slot.fields["state"] = (int)banner.Stage;
                    slot.fields["counter1"] = banner.Counter;
                    // The native banner starts zeroed and neither its state
                    // machine nor animation initialization writes movement data.
                    slot.fields["var03"] = 0;
                    slot.fields["substate"] = 0;
                    slot.fields["counter2"] = 0;
                    slot.fields["direction"] = 0;
                    slot.fields["angle"] = 0;
                    slot.fields["speed"] = 0;
                    slot.fields["z_fixed"] = 0;
                    slot.fields["visible"] = banner.Visible;
                    slot.fields["visible_flags"] = banner.Visible ? 0x80 : 0;
                    slot.fields["anim_counter"] = banner.NativeAnimationCounter;
                    slot.fields["anim_parameter"] = banner.NativeAnimationParameter;
                    SetPosition(slot, banner.Position);
                }
                else if (actor is ExclamationMarkRoomEntity mark && mark.Node is NpcCharacter markNpc)
                {
                    slot.fields["id"] = InteractionId.ExclamationMark;
                    slot.fields["subid"] = 0;
                    slot.fields["enabled"] = (entities.IsOutgoingEntity(mark) ? 2 : 1) | (mark.Initialized ? 0x80 : 0);
                    slot.fields["state"] = mark.Initialized ? 1 : 0;
                    slot.fields["counter1"] = mark.Counter;
                    slot.fields["visible"] = markNpc.Visible;
                    if (!mark.Initialized) slot.fields["visible_flags"] = 0;
                    else if (markNpc.NativeDrawFlags is int flags) slot.fields["visible_flags"] = flags;
                    slot.fields["anim_counter"] = mark.Initialized ? markNpc.CurrentAnimationCounter : 0;
                    slot.fields["anim_parameter"] = mark.Initialized ? markNpc.CurrentAnimationParameter : 0;
                    SetPosition(slot, markNpc.Position);
                }
                else if (actor is ContactWarpRoomEntity or DiveWarpRoomEntity)
                {
                    // The contact warp owns an actual initialized interaction
                    // record and never publishes animation or visible bits.
                    MirrorFields(slot);
                }
                else if (actor is WingDungeonCollapseRoomEntity or GreatFairyRoomEntity)
                {
                    // These placed interactions own their physical records.
                    // Fairy animation and palette are still presenter-owned.
                    foreach (var (name, offset) in CommonBytes)
                        if (name is "enabled" or "id" or "subid" or "state" or "substate"
                            || actor is WingDungeonCollapseRoomEntity && name == "counter1")
                            slot.fields[name] = Byte(slot, offset);
                    slot.fields["x_fixed"] = Word(slot, 0x0c);
                    slot.fields["y_fixed"] = Word(slot, 0x0a);
                    slot.fields["z_fixed"] = unchecked((short)Word(slot, 0x0e));
                    slot.fields["visible"] = actor.PresentationNode?.Visible == true;
                }
                else if (actor is GashaSpotRoomEntity && actor.PresentationNode is GashaSpotInteraction gasha)
                {
                    // Real interaction record, not inferred from the soil tile.
                    // Nut/reward animation is presentation-owned and unmeasured.
                    foreach (var (name, offset) in CommonBytes)
                        if (name is "id" or "subid" or "var03" or "state" or "visible_flags")
                            slot.fields[name] = Byte(slot, offset);
                    slot.fields["x_fixed"] = Word(slot, 0x0c);
                    slot.fields["y_fixed"] = Word(slot, 0x0a);
                    slot.fields["z_fixed"] = unchecked((short)Word(slot, 0x0e));
                    slot.fields["visible"] = gasha.Visible;
                }
                else if (actor is FloatingMusicNoteRoomEntity)
                {
                    // This actor owns the native state directly. Animation bytes are not
                    // mirrored by the shared floating-image renderer.
                    foreach (var (name, offset) in CommonBytes)
                        if (name is not ("anim_counter" or "anim_parameter"))
                            slot.fields[name] = Byte(slot, offset);
                    slot.fields["x_fixed"] = Word(slot, 0x0c);
                    slot.fields["y_fixed"] = Word(slot, 0x0a);
                    slot.fields["z_fixed"] = unchecked((short)Word(slot, 0x0e));
                    slot.fields["var30"] = Byte(slot, 0x30);
                    slot.fields["visible"] = (Byte(slot, 0x1a) & 0x80) != 0;
                }
                else if(actor?.PresentationNode is ShootingGalleryGameController gallery)
                {
                    slot.fields["id"]=AgesInteractionId.ShootingGallery;
                    slot.fields["subid"]=3;
                    slot.fields["state"]=gallery.State;
                    slot.fields["counter1"]=gallery.Counter;
                    slot.fields["visible"]=false;
                    SetPosition(slot,gallery.Position);
                }
                else if (actor is GoronCaveRoomEntity { NativeInitializationPending:true } goron &&
                    goron.Npc.Record is {Id:AgesInteractionId.GoronElder,SubId:2})
                {
                    slot.fields["id"]=AgesInteractionId.GoronElder;
                    slot.fields["subid"]=2;
                    slot.fields["state"]=0;
                    slot.fields["visible"]=false;
                    slot.fields["visible_flags"]=0;
                    SetPosition(slot,goron.Npc.Position);
                }
                else if (actor is FallingRockRoomEntity rock)
                {
                    slot.fields["id"] = 0x92;
                    if(rock.SubId==3)
                    {
                        slot.fields["enabled"]=(entities.IsOutgoingEntity(rock)?2:1)|(rock.AlwaysUpdates?0x80:0);
                        slot.fields["anim_counter"]=rock.AnimationCounter;
                        slot.fields["anim_parameter"]=rock.AnimationParameter;
                    }
                    slot.fields["subid"] = rock.SubId;
                    slot.fields["var03"] = rock.Var03;
                    slot.fields["state"] = rock.State;
                    slot.fields["counter1"] = rock.Counter;
                    slot.fields["counter2"] = rock.Counter2;
                    slot.fields["angle"] = rock.Angle;
                    slot.fields["speed"] = rock.Speed;
                    slot.fields["z_fixed"] = rock.ZFixed;
                    slot.fields["visible"] = rock.Visible;
                    if (rock.VisibleFlags is int flags) slot.fields["visible_flags"] = flags;
                    SetPosition(slot, rock.PrecisePosition);
                }
                else if (actor?.PresentationNode is GrassDebrisEffect grass)
                {
                    slot.fields["id"] = grass.InteractionId;
                    slot.fields["subid"] = grass.NativeSubId;
                    slot.fields["state"] = grass.Initialized ? 1 : 0;
                    slot.fields["anim_counter"] = grass.NativeAnimationCounter;
                    slot.fields["anim_parameter"] = grass.Initialized ? grass.CurrentParameter : 0;
                    slot.fields["visible"] = grass.Visible;
                    SetPosition(slot, grass.Position);
                }
                else if (actor is ITasNpcSlotState npcState && actor.PresentationNode is NpcCharacter cutsceneNpc &&
                    npcState.CaptureNativeNpcSlot() is TasNpcSlotSnapshot snapshot)
                {
                    slot.fields["id"] = cutsceneNpc.Record.Id;
                    slot.fields["subid"] = snapshot.NativeSubid ?? cutsceneNpc.Record.SubId;
                    if (snapshot.Enabled is int enabled) slot.fields["enabled"] = enabled;
                    if (snapshot.Counter2 is int counter2) slot.fields["counter2"] = counter2;
                    if (snapshot.Angle is int angle) slot.fields["angle"] = angle;
                    if (snapshot.Speed is int speed) slot.fields["speed"] = speed;
                    slot.fields["var03"] = cutsceneNpc.Record.Var03;
                    if (snapshot.State is int state) slot.fields["state"] = state;
                    if (snapshot.Substate is int substate) slot.fields["substate"] = substate;
                    if (snapshot.Counter1 is int counter) slot.fields["counter1"] = counter;
                    if (snapshot.ScriptCommandIndex is int command) slot.fields["script_command_index"] = command;
                    // The owner retains actual logical position and animation
                    // rather than fabricating a full native WRAM mirror.
                    if (snapshot.Position is OracleObjectPosition logicalPosition)
                    {
                        slot.fields["x_fixed"] = logicalPosition.XFixed;
                        slot.fields["y_fixed"] = logicalPosition.YFixed;
                    }
                    if (snapshot.ZFixed is int z)
                        slot.fields["z_fixed"] = z;
                    slot.fields["visible"] = cutsceneNpc.Visible;
                    if (snapshot.HasAnimation)
                    {
                        slot.fields["anim_counter"] = cutsceneNpc.CurrentAnimationCounter;
                        slot.fields["anim_parameter"] = cutsceneNpc.CurrentAnimationParameter;
                        if (cutsceneNpc.NativeDrawFlags is int flags)
                            slot.fields["visible_flags"] = flags;
                    }
                }
                else if (actor is (NativeNpcRoomEntity or EventOwnedNpcRoomEntity or LeverSlidingBlockRoomEntity or CarpenterExitRoomEntity or SymmetryCompanionBarrierRoomEntity or CarpenterRoomEntity { NativeInitializationPending: true }) && Byte(slot, 0) != 0)
                {
                    MirrorFields(slot);
                    // Native slot allocation starts with zero animation/visibility.
                    // After the first handler visit, the actor owns these live
                    // fields; its WRAM mirror is not an animation clock. A live
                    // interaction can reset state to zero without releasing its
                    // slot or graphics (the native subtype handoff does this).
                    if (actor.PresentationNode is NpcCharacter { NativeState: not null, IsLogicOnly: false } npc &&
                        (Byte(slot, 4) != 0 ||
                         (actor is NativeNpcRoomEntity { NativeInitializationPending: false } && npc.NativeDrawFlags is not null) ||
                         (npc.NativeDrawFlags is int liveFlags && (liveFlags & 0x80) != 0)))
                    {
                        slot.fields["visible"] = npc.Visible;
                        slot.fields["anim_counter"] = npc.CurrentAnimationCounter;
                        slot.fields["anim_parameter"] = npc.CurrentAnimationParameter;
                        if (npc.NativeDrawFlags is int flags) slot.fields["visible_flags"] = flags;
                        else slot.fields.Remove("visible_flags");
                    }
                }
                if (actor is CompanionTutorialRoomEntity tutorial)
                {
                    slot.fields["id"] = tutorial.Record.Id;
                    slot.fields["subid"] = tutorial.Record.SubId;
                    slot.fields["state"] = tutorial.State;
                    slot.fields["visible"] = false;
                    SetPosition(slot, tutorial.Position);
                }
                if (actor is TrampolineRoomEntity trampoline)
                {
                    slot.fields["id"] = 0x7c;
                    slot.fields["subid"] = 0;
                    slot.fields["state"] = trampoline.NativeState;
                    slot.fields["counter1"] = trampoline.NativeCounter1;
                    slot.fields["angle"] = trampoline.NativeAngle;
                    slot.fields["visible"] = trampoline.Visible;
                    SetPosition(slot, trampoline.Position);
                }
                if (actor is DungeonRollerRoomEntity roller)
                {
                    slot.fields["id"] = InteractionId.Roller;
                    slot.fields["subid"] = roller.NativeSubId;
                    slot.fields["state"] = roller.State;
                    slot.fields["counter1"] = roller.PushWait;
                    slot.fields["counter2"] = roller.ReturnWait;
                    slot.fields["angle"] = roller.NativeAngle;
                    slot.fields["anim_counter"] = roller.NativeAnimationCounter;
                    slot.fields["anim_parameter"] = roller.NativeAnimationParameter;
                    slot.fields["visible"] = roller.Visible;
                    SetPosition(slot, roller.Position);
                }
            }),
            ["enemy"] = Pages(0, 16, 0x80, (i, slot) =>
            {
                slot.occupied = entities.EnemySlots.IsReserved(i);
                var actor = entities.EnemySlots.At(i);
                slot.owner = actor?.GetType().Name;
                if (actor is null) return;
                if (actor is ITasEnemySlotIdentity { Source: { } source })
                {
                    slot.fields["id"] = source.Id;
                    slot.fields["subid"] = source.SubId;
                }
                if (actor is TargetCartCrystalRoomEntity crystal)
                {
                    slot.fields["id"] = AgesEnemyId.TargetCartCrystal;
                    slot.fields["subid"] = crystal.SubId;
                    slot.fields["state"] = crystal.NativeState;
                    slot.fields["counter1"] = crystal.NativeCounter;
                    slot.fields["var03"] = crystal.NativeBehaviour;
                    slot.fields["angle"] = crystal.NativeAngle;
                    slot.fields["speed"] = crystal.NativeSpeed;
                    slot.fields["hit_pending"] = crystal.NativeHitPending;
                    if (crystal.NativeState != 0) SetPosition(slot, crystal.NativePosition);
                }
                if (actor is PossessedNayruRoomEntity possession)
                {
                    var possessed = possession.Actor;
                    slot.fields["id"] = 0x61;
                    slot.fields["subid"] = possessed.SubId;
                    slot.fields["state"] = possessed.State;
                    slot.fields["substate"] = possessed.Substate;
                    slot.fields["counter1"] = possessed.Counter;
                    slot.fields["counter2"] = possessed.Counter2;
                    if (possessed.State != 0)
                    {
                        SetPosition(slot, possessed.Position);
                        slot.fields["z_fixed"] = possessed.ZFixed;
                        slot.fields["angle"] = possessed.Angle;
                        slot.fields["speed"] = possessed.Speed;
                    }
                }
                if (actor is VineSproutRoomEntity vine)
                {
                    slot.fields["id"] = AgesEnemyId.VineSprout;
                    slot.fields["subid"] = vine.NativeSubId;
                    slot.fields["state"] = vine.NativeState;
                    slot.fields["substate"] = vine.NativeSubstate;
                    slot.fields["counter1"] = vine.NativeCounter;
                    slot.fields["z_fixed"] = vine.NativeZFixed;
                    if (vine.NativeState != 0) SetPosition(slot, vine.Position);
                }
                if (actor is FlyingTileSpawnerRoomEntity tileSpawner)
                {
                    slot.fields["id"] = tileSpawner.Definition.Id;
                    slot.fields["subid"] = tileSpawner.NativeSubId;
                    slot.fields["state"] = tileSpawner.State == FlyingTileSpawnerState.Uninitialized ? 0 : 1;
                    slot.fields["substate"] = tileSpawner.State == FlyingTileSpawnerState.Waiting ? 1 : 0;
                    slot.fields["var03"] = tileSpawner.State == FlyingTileSpawnerState.Waiting ? tileSpawner.ChildSubId : 0;
                    slot.fields["counter1"] = tileSpawner.Counter;
                    slot.fields["visible"] = tileSpawner.Visible;
                    SetPosition(slot, tileSpawner.Position);
                }
                if (actor is MultipartBossSpawner spawner)
                {
                    slot.fields["state"] = spawner.NativeState;
                    if (spawner.NativePosition is Vector2 position) SetPosition(slot, position);
                }
                if (actor is PumpkinHeadBossRoomEntity body && body.Node is PumpkinHeadBoss boss && boss.BodyNativeState >= 0)
                {
                    SetPosition(slot, boss.NativeChildPosition(1));
                    slot.fields["state"] = boss.BodyNativeState;
                    if (boss.BodyNativeState < 0x10) slot.fields["counter1"] = boss.BodyNativeCounter;
                    slot.fields["z_fixed"] = boss.IntroZFixed(1);
                    slot.fields["health"] = boss.InitializationPending ? 0 : boss.BodyHealth;
                    slot.fields["hit_pending"] = boss.BodyHitPending;
                    slot.fields["invincibility_counter"] = boss.BodyInvincibility;
                    if (boss.IntroActive) slot.fields["visible"] = boss.IntroChildVisible(1);
                    else if (boss.BodyNativeState < 0x10) slot.fields["angle"] = boss.Angle;
                    if (boss.BodyNativeState >= 9)
                    {
                        slot.fields["anim_counter"] = boss.BodyAnimationCounter;
                        slot.fields["anim_parameter"] = boss.BodyAnimationParameter;
                    }
                }
                if (actor is PumpkinHeadFollowerRoomEntity follower)
                {
                    var encounter = follower.Boss;
                    int subId = follower.SubId;
                    if (encounter.IntroActive)
                    {
                        SetPosition(slot, encounter.NativeChildPosition(subId));
                        slot.fields["state"] = encounter.IntroState(subId);
                        slot.fields["z_fixed"] = encounter.IntroZFixed(subId);
                        slot.fields["visible"] = encounter.IntroChildVisible(subId);
                        if (encounter.IntroState(subId) >= 9)
                        {
                            slot.fields["anim_counter"] = encounter.FollowerAnimationCounter(subId);
                            slot.fields["anim_parameter"] = encounter.FollowerAnimationParameter(subId);
                            if (subId == 3) slot.fields["angle"] = encounter.HeadNativeAngle;
                        }
                    }
                    else if (encounter.ExposedLaunchActive)
                    {
                        SetPosition(slot, encounter.NativeChildPosition(subId));
                        slot.fields["state"] = encounter.NativeExposedState(subId);
                        slot.fields["z_fixed"] = encounter.NativeExposedZFixed(subId);
                    }
                    else if (subId == 2 && encounter.GhostDeathStarted)
                    {
                        SetPosition(slot, encounter.GhostPosition);
                        slot.fields["state"] = encounter.NativeExposedState(subId);
                        slot.fields["counter1"] = encounter.GhostDeathCounter;
                        slot.fields["z_fixed"] = encounter.NativeExposedZFixed(subId);
                        slot.fields["visible"] = encounter.GhostVisible;
                        slot.fields["hit_pending"] = encounter.GhostHitPending;
                    }
                    else if (encounter.State is BossState.Active or BossState.PreparingStomp)
                    {
                        SetPosition(slot, encounter.NativeChildPosition(subId));
                        slot.fields["z_fixed"] = encounter.FollowerNormalZFixed(subId);
                        slot.fields["anim_counter"] = encounter.FollowerAnimationCounter(subId);
                        slot.fields["anim_parameter"] = encounter.FollowerAnimationParameter(subId);
                        if (subId == 3) slot.fields["angle"] = encounter.HeadNativeAngle;
                    }
                    if (subId == 2) slot.fields["health"] = encounter.IntroActive && encounter.IntroState(subId) == 0 ? 0 : encounter.GhostHealth;
                }
                if (actor?.PresentationNode is not EnemyCharacter enemy) return;
                SetPosition(slot, enemy.NativeLogicalPosition);
                slot.fields["health"] = enemy.Health;
                slot.fields["visible"] = enemy.Visible;
                // the native trace reports the raw unsigned memory byte, not its signed countdown.
                slot.fields["invincibility_counter"] = unchecked((byte)enemy.InvincibilityCounter);
                slot.fields["knockback_angle"] = enemy.KnockbackAngle;
                slot.fields["knockback_counter"] = enemy.KnockbackCounter;
                slot.fields["hit_pending"] = enemy.NativeHitPending;
                if (enemy is ShadowHagBoss or KingMoblinBoss or PossessedNayruCharacter)
                {
                    // The native slot is reserved before enemyStandardUpdate loads its HP.
                    slot.fields["health"] = enemy.InitializationPending ? 0 : enemy.Health;
                }
                if (enemy is ShadowHagBug hagBug)
                {
                    slot.fields["state"] = hagBug.NativeState;
                    slot.fields["counter1"] = hagBug.NativeCounter1;
                    slot.fields["counter2"] = hagBug.NativeCounter2;
                    slot.fields["angle"] = hagBug.NativeAngle;
                    slot.fields["speed"] = hagBug.NativeSpeed;
                    slot.fields["z_fixed"] = hagBug.ZFixed;
                }
                if (actor is BeamosRoomEntity beamosRoom && enemy is BeamosCharacter beamos)
                {
                    slot.fields["id"] = EnemyId.Beamos;
                    slot.fields["subid"] = beamosRoom.NativeSubId;
                    slot.fields["state"] = beamos.State;
                    slot.fields["counter1"] = beamos.Counter;
                    slot.fields["counter2"] = beamos.Cooldown;
                    slot.fields["angle"] = beamos.Angle;
                }
                if(enemy is BubbleCharacter bubble)
                {
                    slot.fields["id"]=bubble.Record.Id;
                    slot.fields["subid"]=bubble.Record.SubId;
                    slot.fields["state"]=bubble.State;
                    slot.fields["angle"]=bubble.Angle;
                    slot.fields["speed"]=bubble.NativeSpeed;
                }
                if (enemy is CandleCharacter candle)
                {
                    slot.fields["id"] = candle.Record.Id;
                    slot.fields["subid"] = candle.Record.SubId;
                    slot.fields["state"] = candle.State;
                    slot.fields["counter1"] = candle.Counter;
                    slot.fields["angle"] = candle.Angle;
                    slot.fields["speed"] = candle.Speed;
                }
                if (enemy is FlyingTileCharacter flyingTile)
                {
                    slot.fields["id"] = flyingTile.Record.Id;
                    slot.fields["subid"] = flyingTile.Record.SubId;
                    slot.fields["state"] = (int)flyingTile.State;
                    slot.fields["counter1"] = flyingTile.Counter;
                    slot.fields["angle"] = flyingTile.Angle;
                    slot.fields["z_fixed"] = flyingTile.ZFixed;
                    slot.fields["speed"] = flyingTile.InitializationPending ? 0 : flyingTile.SpeedRaw;
                    slot.fields["anim_counter"] = flyingTile.InitializationPending ? 0 : flyingTile.Animation.RemainingUpdates;
                    slot.fields["anim_parameter"] = flyingTile.InitializationPending ? 0 : flyingTile.AnimationParameter;
                }
                if (enemy is BabyCuccoCharacter baby)
                {
                    slot.fields["id"] = baby.Record.Id;
                    slot.fields["subid"] = baby.Record.SubId;
                    slot.fields["state"] = baby.State == BabyCuccoState.Thrown ? 2 : (int)baby.State;
                    slot.fields["z_fixed"] = baby.ZFixed;
                    if (baby.State is BabyCuccoState.Uninitialized or BabyCuccoState.Following or BabyCuccoState.Hopping)
                    {
                        slot.fields["angle"] = baby.NativeAngle;
                        slot.fields["speed"] = baby.NativeSpeed;
                        slot.fields["anim_counter"] = baby.InitializationPending ? 0 : baby.Animation.RemainingUpdates;
                        slot.fields["anim_parameter"] = baby.InitializationPending ? 0 : baby.AnimationParameter;
                        slot.fields["visible_flags"] = baby.InitializationPending ? 0 : 0xc0 | ObjectDrawPriority.ToVisibleBucket(baby.ZIndex);
                    }
                }
                if (enemy is GibdoCharacter gibdo)
                {
                    slot.fields["state"] = gibdo.State;
                    if (gibdo.State == 3) slot.fields["substate"] = gibdo.SwitchHookSubstate;
                    slot.fields["counter1"] = gibdo.Counter;
                    slot.fields["angle"] = gibdo.Angle;
                    slot.fields["z_fixed"] = gibdo.ZFixed;
                    slot.fields["stun_counter"] = gibdo.StunCounter;
                    slot.fields["anim_counter"] = gibdo.InitializationPending ? 0 : gibdo.Animation.RemainingUpdates;
                    slot.fields["anim_parameter"] = gibdo.InitializationPending ? 0 : gibdo.AnimationParameter;
                }
                if (enemy is StalfosCharacter stalfos)
                {
                    slot.fields["state"] = (int)stalfos.State;
                    slot.fields["counter1"] = stalfos.Counter1;
                    slot.fields["angle"] = stalfos.Angle;
                    slot.fields["z_fixed"] = stalfos.ZFixed;
                    slot.fields["stun_counter"] = stalfos.StunCounter;
                }
                if (enemy is SwoopBoss swoop)
                {
                    slot.fields["id"] = swoop.Record.Id;
                    slot.fields["subid"] = swoop.Record.SubId;
                    slot.fields["z_fixed"] = swoop.ZFixed;
                    if (swoop.IntroNativeSubstate is int substate)
                    {
                        slot.fields["state"] = 8;
                        slot.fields["substate"] = substate;
                        slot.fields["counter1"] = swoop.IntroCounter1;
                        slot.fields["counter2"] = swoop.IntroCounter2;
                    }
                }
                if (enemy is SubterrorBoss subterror)
                {
                    // The boss now owns a native identity through the common boss
                    // adapter. Publish its actual handler state, including state zero.
                    bool pending = subterror.InitializationPending;
                    slot.fields["health"] = pending ? 0 : subterror.Health;
                    // The native death helper retains state/substate and replaces counter1.
                    if (!subterror.IsDead)
                    {
                        slot.fields["state"] = pending ? 0 : (int)subterror.State;
                        slot.fields["substate"] = subterror.Substate;
                        slot.fields["counter1"] = subterror.Counter1;
                        slot.fields["counter2"] = subterror.Counter2;
                        slot.fields["angle"] = subterror.NativeAngle;
                        slot.fields["speed"] = subterror.Speed;
                        slot.fields["z_fixed"] = subterror.ZFixed;
                        slot.fields["anim_counter"] = pending ? 0 : subterror.Animation.RemainingUpdates;
                        slot.fields["anim_parameter"] = pending ? 0 : subterror.AnimationParameter;
                    }
                }
                if (enemy is GiantGhiniBoss giant)
                {
                    slot.fields["subid"] = giant.NativeSubId;
                    slot.fields["state"] = giant.NativeState;
                    slot.fields["counter1"] = giant.NativeCounter1;
                    slot.fields["counter2"] = giant.NativeCounter2;
                    slot.fields["angle"] = giant.NativeAngle;
                    slot.fields["z_fixed"] = giant.NativeZFixed;
                    slot.fields["visible"] = giant.NativeBodyVisible;
                    slot.fields["anim_counter"] = giant.InitializationPending ? 0 : giant.Animation.RemainingUpdates;
                    slot.fields["anim_parameter"] = giant.InitializationPending ? 0 : giant.AnimationParameter;
                }
                if (enemy is GiantGhiniChild child)
                {
                    slot.fields["state"] = child.NativeState;
                    slot.fields["counter1"] = child.NativeCounter;
                    slot.fields["angle"] = child.NativeAngle;
                    slot.fields["z_fixed"] = child.ZHigh * 256;
                    slot.fields["anim_counter"] = child.InitializationPending ? 0 : child.Animation.RemainingUpdates;
                    slot.fields["anim_parameter"] = child.InitializationPending ? 0 : child.AnimationParameter;
                }
                if (enemy is GohmaCharacter gohma)
                {
                    slot.fields["z_fixed"] = gohma.ZFixed;
                    if (gohma.EyeNativeState is int state)
                    {
                        slot.fields["state"] = state;
                        slot.fields["substate"] = gohma.EyeNativeSubstate;
                        slot.fields["counter1"] = gohma.Counter;
                        slot.fields["angle"] = gohma.EyeNativeAngle;
                    }
                }
                if (enemy is GohmaGelCharacter gohmaGel)
                {
                    if (gohmaGel.NativeState is int state) slot.fields["state"] = state;
                    slot.fields["angle"] = gohmaGel.NativeAngle;
                    slot.fields["counter1"] = gohmaGel.NativeCounter1;
                    slot.fields["stun_counter"] = gohmaGel.StunCounter;
                    slot.fields["z_fixed"] = gohmaGel.ZFixed;
                }
                if (enemy is WizzrobeCharacter wizzrobe)
                {
                    slot.fields["state"] = wizzrobe.State;
                    slot.fields["substate"] = wizzrobe.SwitchHookSubstate;
                    slot.fields["counter1"] = wizzrobe.Counter1;
                    slot.fields["counter2"] = wizzrobe.Counter2;
                    slot.fields["angle"] = wizzrobe.Angle;
                    slot.fields["speed"] = wizzrobe.Speed;
                    slot.fields["z_fixed"] = wizzrobe.ZFixed;
                    slot.fields["stun_counter"] = wizzrobe.StunCounter;
                    if (wizzrobe.Record.SubId == 1) slot.fields["var30"] = wizzrobe.Reservation;
                }
                if (enemy is WhispCharacter whisp)
                {
                    slot.fields["state"] = whisp.Initialized ? whisp.TransformationState : 0;
                    slot.fields["counter1"] = whisp.Counter1;
                    slot.fields["angle"] = whisp.Angle;
                }
                if (enemy is RollingSpikeCharacter rollingSpike)
                    slot.fields["state"] = rollingSpike.NativeState;
                if (enemy is CarryableBossCharacter carryable)
                {
                    slot.fields["state"] = carryable.State;
                    slot.fields["substate"] = carryable.Substate;
                    slot.fields["z_fixed"] = carryable.ZFixed;
                }
                if (enemy is PincerCharacter pincer)
                {
                    slot.fields["state"] = pincer.State;
                    slot.fields["counter1"] = pincer.Counter1;
                    slot.fields["angle"] = pincer.Angle;
                    slot.fields["speed"] = pincer.Speed;
                    slot.fields["z_fixed"] = pincer.ZFixed;
                    slot.fields["var33"] = pincer.Extended;
                    slot.fields["stun_counter"] = pincer.StunCounter;
                    slot.fields["anim_counter"] = pincer.InitializationPending ? 0 : pincer.Animation.RemainingUpdates;
                    slot.fields["anim_parameter"] = pincer.InitializationPending ? 0 : pincer.AnimationParameter;
                }
                if (enemy is ArmosCharacter armos)
                {
                    slot.fields["state"] = (int)armos.State;
                    slot.fields["counter1"] = armos.Counter;
                    slot.fields["angle"] = armos.Angle;
                    slot.fields["speed"] = armos.InitializationPending ? 0 : armos.SpeedRaw;
                }
                if (enemy is TektiteCharacter tektite)
                {
                    slot.fields["state"] = (int)tektite.State;
                    slot.fields["substate"] = tektite.SwitchHookSubstate;
                    slot.fields["counter1"] = tektite.Counter1;
                    slot.fields["counter2"] = tektite.Counter2;
                    slot.fields["angle"] = tektite.Angle;
                    slot.fields["z_fixed"] = tektite.ZFixed;
                }
                if (enemy is CheepCheepCharacter cheep)
                {
                    slot.fields["state"] = cheep.State;
                    slot.fields["var03"] = cheep.NativeTravelCounter;
                    slot.fields["counter1"] = cheep.Counter;
                    slot.fields["angle"] = cheep.Angle;
                    slot.fields["direction"] = cheep.State == 0 ? 0 : cheep.AnimationIndex;
                    slot.fields["speed"] = cheep.NativeSpeed;
                    slot.fields["anim_counter"] = cheep.State == 0 ? 0 : cheep.Animation.RemainingUpdates;
                    slot.fields["anim_parameter"] = cheep.State == 0 ? 0 : cheep.AnimationParameter;
                }
                if (enemy is CrowCharacter crow)
                {
                    slot.fields["state"] = crow.SourceState;
                    slot.fields["counter1"] = crow.Counter1;
                    slot.fields["counter2"] = crow.Counter2;
                    slot.fields["angle"] = crow.Angle;
                    slot.fields["z_fixed"] = crow.ZFixed;
                    slot.fields["stun_counter"] = crow.StunCounter;
                    slot.fields["var3d"] = crow.NativeInitRandom;
                    slot.fields["anim_counter"] = crow.SourceState == 0 ? 0 : crow.Animation.RemainingUpdates;
                    slot.fields["anim_parameter"] = crow.SourceState == 0 ? 0 : crow.Animation.CurrentParameter;
                }
                if (enemy is SparkCharacter spark)
                {
                    slot.fields["state"] = spark.NativeState;
                    slot.fields["angle"] = spark.Angle;
                    slot.fields["anim_counter"] = spark.Animation.RemainingUpdates;
                    slot.fields["anim_parameter"] = spark.AnimationParameter;
                }
                if (enemy is FacadeCharacter facade)
                {
                    slot.fields["state"] = facade.State;
                    slot.fields["substate"] = facade.Substate;
                    slot.fields["var03"] = facade.Attack;
                    slot.fields["counter1"] = facade.Counter;
                    slot.fields["var30"] = facade.BeetleCount;
                    slot.fields["anim_counter"] = facade.Animation.RemainingUpdates;
                    slot.fields["anim_parameter"] = facade.AnimationParameter;
                }
                if (enemy is ThwompCharacter thwomp)
                {
                    slot.fields["state"] = thwomp.NativeState;
                    slot.fields["angle"] = thwomp.NativeAngle;
                    slot.fields["anim_counter"] = thwomp.Animation.RemainingUpdates;
                    slot.fields["anim_parameter"] = thwomp.AnimationParameter;
                }
                if (enemy is LikeLikeCharacter likeLike)
                {
                    slot.fields["state"] = likeLike.State;
                    slot.fields["counter1"] = likeLike.Counter1;
                    slot.fields["counter2"] = likeLike.Counter2;
                    slot.fields["angle"] = likeLike.Angle;
                    slot.fields["z_fixed"] = likeLike.ZFixed;
                    slot.fields["anim_counter"] = likeLike.Animation.RemainingUpdates;
                    slot.fields["anim_parameter"] = likeLike.AnimationParameter;
                    slot.fields["stun_counter"] = likeLike.StunCounter;
                    slot.fields["hit_pending"] = likeLike.PendingHit;
                }
                if (enemy is PeahatCharacter peahat)
                {
                    slot.fields["state"] = (int)peahat.State;
                    slot.fields["counter1"] = peahat.Counter;
                    slot.fields["angle"] = peahat.Angle;
                    slot.fields["speed"] = peahat.NativeSpeed;
                    slot.fields["z_fixed"] = peahat.ZHigh * 256;
                    slot.fields["anim_counter"] = peahat.Animation.RemainingUpdates;
                    slot.fields["anim_parameter"] = peahat.AnimationParameter;
                }
                if (enemy is WallmasterCharacter wallmaster)
                {
                    slot.fields["state"] = (int)wallmaster.State;
                    slot.fields["counter1"] = wallmaster.Counter;
                    slot.fields["z_fixed"] = wallmaster.ZFixed;
                }
                if (enemy is FloormasterCharacter hand)
                {
                    slot.fields["state"] = hand.State;
                    slot.fields["counter1"] = hand.Counter;
                    slot.fields["angle"] = hand.Angle;
                    slot.fields["speed"] = hand.Speed;
                    slot.fields["z_fixed"] = hand.ZFixed;
                    slot.fields["anim_counter"] = hand.Animation.RemainingUpdates;
                    slot.fields["anim_parameter"] = hand.AnimationParameter;
                    slot.fields["stun_counter"] = hand.StunCounter;
                    if (hand.Record.SubId == 0)
                    {
                        slot.fields["var30"] = hand.LiveChildren;
                        slot.fields["var33"] = hand.RemainingChildren;
                    }
                }
                if (enemy is AquamentusCharacter aquamentus)
                {
                    slot.fields["state"] = aquamentus.State;
                    slot.fields["counter1"] = aquamentus.Counter;
                    slot.fields["counter2"] = aquamentus.Counter2;
                    slot.fields["angle"] = aquamentus.Angle;
                    slot.fields["speed"] = aquamentus.Speed;
                    slot.fields["z_fixed"] = aquamentus.ZFixed;
                    slot.fields["anim_counter"] = aquamentus.Animation.RemainingUpdates;
                    slot.fields["anim_parameter"] = aquamentus.AnimationParameter;
                }
                if (enemy is SpinyBeetleCharacter spiny)
                {
                    // The covered parent still collides while its own sprite is hidden.
                    slot.fields["visible"] = spiny.Visible && spiny.ParentVisible;
                    slot.fields["state"] = (int)spiny.State;
                    slot.fields["counter1"] = spiny.Counter1;
                    slot.fields["angle"] = spiny.Angle;
                }
                if (enemy is DodongoCharacter dodongo)
                {
                    slot.fields["direction"] = dodongo.Direction;
                    slot.fields["angle"] = dodongo.Angle;
                    slot.fields["counter1"] = dodongo.Counter;
                    slot.fields["counter2"] = dodongo.Counter2;
                    slot.fields["var33"] = dodongo.Lives;
                }
                if (enemy.NativeStandardRandom is byte seed) slot.fields["var3d"] = seed;
                if (enemy is ArrowMoblinCharacter moblin)
                {
                    slot.fields["state"] = (int)moblin.State;
                    slot.fields["angle"] = moblin.Angle;
                    slot.fields["counter1"] = moblin.Counter;
                    slot.fields["stun_counter"] = moblin.StunCounter;
                    slot.fields["var30"] = moblin.MoveCycles;
                    slot.fields["z_fixed"] = moblin.ZFixed;
                }
                if (enemy is OctorokCharacter octorok)
                {
                    slot.fields["id"] = octorok.Record.Id;
                    slot.fields["subid"] = octorok.Record.SubId;
                    slot.fields["state"] = (int)octorok.State;
                    slot.fields["angle"] = octorok.Angle;
                    slot.fields["counter1"] = octorok.Counter1;
                    slot.fields["stun_counter"] = octorok.StunCounter;
                    slot.fields["var30"] = octorok.WalkCounter;
                    // scent handling owns the current var3d after standard initialization.
                    slot.fields["var3d"] = octorok.ScentAttractionCounter;
                }
                if (enemy.NativeHoleFallCounter is int hazardCounter)
                {
                    slot.fields["counter1"] = hazardCounter;
                    slot.fields["counter2"] = enemy.NativeHoleFallAnimationFlag;
                }
                if (actor is INativeGaleMotionSource { NativeGaleMotion: { } gale })
                {
                    // collisionEffect29 transfers physical state to the shared
                    // Gale controller until the enemy leaves the camera window.
                    SetPosition(slot, gale.PrecisePosition);
                    slot.fields["state"] = 5;
                    slot.fields["counter2"] = gale.Counter;
                    slot.fields["angle"] = gale.Angle;
                    slot.fields["z_fixed"] = gale.ZFixed;
                    slot.fields["speed"] = 5;
                }
            }),
            ["part"] = Pages(0, 16, 0xc0, (i, slot) =>
            {
                var actor = entities.PartSlots.Resolve(i);
                slot.occupied = actor is not null;
                slot.owner = actor?.GetType().Name;
                if (actor is null) return;
                if(actor.PresentationNode is ShootingGalleryBall ball)
                {
                    slot.fields["id"]=0x38;
                    slot.fields["subid"]=0;
                    slot.fields["state"]=ball.NativeState;
                    slot.fields["angle"]=ball.NativeAngle;
                    slot.fields["speed"]=ball.Speed;
                    slot.fields["counter1"]=ball.CollisionCounter;
                    slot.fields["visible"]=ball.NativeState!=0;
                    if(ball.NativeState<3)
                    {
                        slot.fields["visible_flags"]=ball.NativeState==0?0:0x81;
                        slot.fields["hit_pending"]=ball.State==ShootingGalleryBallState.DeflectionPending;
                    }
                    SetPosition(slot,ball.PrecisePosition);
                }
                else if (actor is SuctionPitRoomEntity sea)
                {
                    slot.fields["enabled"] = entities.IsOutgoingEntity(sea) ? 2 : 1;
                    slot.fields["id"] = 0x2e;
                    slot.fields["subid"] = 0;
                    slot.fields["state"] = sea.State;
                    slot.fields["counter1"] = sea.Counter;
                    slot.fields["visible"] = false;
                }
                else if (actor is TingleBalloonPartRoomEntity balloon)
                {
                    slot.fields["id"] = PartId.TingleBalloon;
                    slot.fields["subid"] = 0;
                    slot.fields["state"] = balloon.State;
                    slot.fields["counter1"] = balloon.Counter;
                    slot.fields["counter2"] = balloon.State == 0 ? 0 : 0xff;
                    slot.fields["visible"] = balloon.Visible;
                    slot.fields["visible_flags"] = balloon.VisibleFlags;
                    slot.fields["z_fixed"] = balloon.ZFixed;
                    slot.fields["anim_counter"] = balloon.AnimationCounter;
                    slot.fields["hit_pending"] = balloon.HitPending;
                    SetPosition(slot, balloon.Position);
                }
                else if (actor is LightableTorchRoomEntity torch)
                {
                    slot.fields["id"] = PartId.LightableTorch;
                    slot.fields["subid"] = torch.NativeSubId;
                    slot.fields["state"] = torch.NativeState;
                    slot.fields["counter1"] = torch.NativeCounter1;
                    slot.fields["counter2"] = torch.NativeCounter2;
                    slot.fields["hit_pending"] = torch.HitPending;
                    slot.fields["z_fixed"] = 0;
                    slot.fields["visible"] = false; // the part changes a background tile, not a sprite.
                    SetPosition(slot, torch.Position);
                }
                else if (actor is TriforceStonePlacedRoomEntity stone)
                {
                    slot.fields["id"] = stone.Id;
                    slot.fields["subid"] = stone.SubId;
                    slot.fields["state"] = stone.State;
                    slot.fields["visible"] = stone.Npc.Visible;
                    SetPosition(slot, stone.Npc.Position);
                }
                else if (actor is TimeWarpParticleRoomEntity timeWarpParticle)
                {
                    slot.fields["enabled"] = timeWarpParticle.State == 0 ? 1 : 0x81;
                    slot.fields["id"] = 0x2b;
                    slot.fields["subid"] = timeWarpParticle.Subid;
                    slot.fields["state"] = timeWarpParticle.State;
                    slot.fields["angle"] = 0;
                    slot.fields["speed"] = timeWarpParticle.Speed;
                    slot.fields["z_fixed"] = 0;
                    slot.fields["visible"] = timeWarpParticle.Visible;
                    slot.fields["visible_flags"] = timeWarpParticle.VisibleFlags;
                    SetPosition(slot, timeWarpParticle.PrecisePosition);
                }
                else if (actor is LightningRoomEntity lightning)
                {
                    slot.fields["id"] = PartId.Lightning;
                    if (lightning.NativeSubId is int subId) slot.fields["subid"] = subId;
                    if (lightning.NativeVar03 is int var03) slot.fields["var03"] = var03;
                    slot.fields["state"] = lightning.State;
                    slot.fields["anim_counter"] = lightning.AnimationCounter;
                    slot.fields["anim_parameter"] = lightning.AnimationParameter;
                    slot.fields["var30"] = lightning.RandomOffset;
                    slot.fields["z_fixed"] = lightning.ZFixed;
                    slot.fields["visible"] = lightning.Node.Visible;
                    if (lightning.VisibleFlags is int flags) slot.fields["visible_flags"] = flags;
                    SetPosition(slot, lightning.Node.Position);
                }
                else if (actor?.PresentationNode is ItemDropEffect drop)
                {
                    slot.fields["id"] = PartId.ItemDrop;
                    slot.fields["subid"] = drop.SubId;
                    slot.fields["var03"] = drop.NativeVar03;
                    slot.fields["state"] = (int)drop.State;
                    slot.fields["counter1"] = drop.Counter;
                    slot.fields["angle"] = drop.Angle;
                    slot.fields["speed"] = drop.Speed;
                    slot.fields["z_fixed"] = drop.ZFixed;
                    slot.fields["health"] = drop.NativeHealth;
                    slot.fields["hit_pending"] = drop.NativeHitPending;
                    slot.fields["invincibility_counter"] = unchecked((byte)drop.InvincibilityCounter);
                    slot.fields["visible"] = drop.Visible;
                    SetPosition(slot, drop.PrecisePosition);
                }
                else if (actor?.PresentationNode is WizzrobeProjectile projectile)
                {
                    slot.fields["id"] = PartId.WizzrobeProjectile;
                    slot.fields["subid"] = 0;
                    slot.fields["state"] = projectile.State;
                    slot.fields["angle"] = projectile.Angle;
                    slot.fields["z_fixed"] = projectile.ZHigh << 8;
                    slot.fields["visible"] = projectile.Visible;
                    slot.fields["hit_pending"] = projectile.PendingCollision;
                    slot.fields["invincibility_counter"] = unchecked((byte)projectile.InvincibilityCounter);
                    SetPosition(slot, projectile.Position);
                }
                else if (actor?.PresentationNode is EnemyArrowProjectile arrow)
                {
                    slot.fields["id"] = PartId.EnemyArrow;
                    slot.fields["subid"] = arrow.SubId;
                    slot.fields["state"] = arrow.NativeState;
                    slot.fields["counter1"] = arrow.Counter;
                    slot.fields["angle"] = arrow.Angle;
                    slot.fields["z_fixed"] = arrow.ZFixed;
                    slot.fields["hit_pending"] = arrow.NativeHitPending;
                    slot.fields["visible"] = arrow.Visible;
                    SetPosition(slot, arrow.Position);
                }
                else if (actor?.PresentationNode is MoblinBoomerangProjectile boomerang)
                {
                    slot.fields["id"] = PartId.MoblinBoomerang;
                    slot.fields["subid"] = 0;
                    slot.fields["state"] = boomerang.NativeState;
                    slot.fields["counter1"] = boomerang.Counter;
                    slot.fields["counter2"] = boomerang.NativeCounter2;
                    slot.fields["angle"] = boomerang.NativeAngle;
                    slot.fields["speed"] = boomerang.SpeedRaw;
                    slot.fields["anim_counter"] = boomerang.NativeAnimationCounter;
                    slot.fields["anim_parameter"] = boomerang.NativeAnimationParameter;
                    slot.fields["hit_pending"] = boomerang.NativeHitPending;
                    slot.fields["invincibility_counter"] = unchecked((byte)boomerang.NativeInvincibility);
                    slot.fields["visible"] = boomerang.Visible;
                    SetPosition(slot, boomerang.Position);
                }
                else if (actor is DetectionHelperRoomEntity detector)
                {
                    slot.fields["id"] = PartId.DetectionHelper;
                    slot.fields["subid"] = detector.SubId;
                    slot.fields["var03"] = detector.Var03;
                    slot.fields["state"] = detector.State;
                    slot.fields["counter1"] = detector.Counter1;
                    slot.fields["counter2"] = detector.Counter2;
                    slot.fields["angle"] = detector.Angle;
                    slot.fields["speed"] = detector.NativeSpeed;
                    slot.fields["health"] = detector.Health;
                    slot.fields["anim_counter"] = detector.NativeAnimationCounter;
                    slot.fields["visible_flags"] = 0;
                    slot.fields["visible"] = detector.Node.Visible;
                    SetPosition(slot, detector.Node.Position);
                }
                else if (actor?.PresentationNode is ShadowHagShadowEffect hagShadow)
                {
                    slot.fields["id"] = PartId.ShadowHagShadow;
                    slot.fields["state"] = hagShadow.NativeState;
                    slot.fields["counter1"] = hagShadow.NativeCounter;
                    slot.fields["angle"] = hagShadow.NativeAngle;
                    slot.fields["speed"] = hagShadow.NativeSpeed;
                    slot.fields["visible"] = hagShadow.Visible;
                    SetPosition(slot, hagShadow.Position);
                }
                else if (actor?.PresentationNode is BossShadowEffect shadow)
                {
                    slot.fields["id"] = PartId.Shadow;
                    slot.fields["subid"] = shadow.Size;
                    slot.fields["var03"] = shadow.YOffset;
                    slot.fields["state"] = shadow.NativeState;
                    slot.fields["visible"] = shadow.Visible;
                    SetPosition(slot, shadow.Position);
                }
            })
        });
    }

    private static void SetPosition(TasObjectSlot slot, Vector2 position)
    {
        var converted = OracleObjectPosition.FromPixels(position);
        slot.fields["x_fixed"] = converted.XFixed;
        slot.fields["y_fixed"] = converted.YFixed;
    }

    private static readonly (string Name, int Offset)[] CommonBytes =
    [
        ("enabled", 0x00), ("id", 0x01), ("subid", 0x02), ("var03", 0x03),
        ("state", 0x04), ("substate", 0x05), ("counter1", 0x06), ("counter2", 0x07),
        ("direction", 0x08), ("angle", 0x09), ("speed", 0x10),
        ("visible_flags", 0x1a), ("anim_counter", 0x20), ("anim_parameter", 0x21),
    ];
}

internal sealed record TasObjectSlot(int address, string raw)
{
    public bool? occupied { get; set; }
    public string? owner { get; set; }
    private Dictionary<string, object>? _fields;
    public Dictionary<string, object> fields => _fields ??= new();

    internal bool SameSnapshot(TasObjectSlot other)
    {
        if (ReferenceEquals(this, other)) return true;
        if (address != other.address || raw != other.raw || occupied != other.occupied || owner != other.owner)
            return false;
        int count = _fields?.Count ?? 0;
        if (count != (other._fields?.Count ?? 0)) return false;
        if (count == 0) return true;
        foreach (var (key, value) in _fields!)
            if (!other._fields!.TryGetValue(key, out var previous) || !Equals(value, previous)) return false;
        return true;
    }
}


/// <summary>Reuses immutable raw-slot strings only for byte-identical consecutive snapshots.</summary>
internal sealed class TasRawSlotCache
{
    private const int BaseAddress = 0xd000, SlotBytes = 0x40, SlotCount = 64;
    private static readonly string EmptyRawSlot = new('0', SlotBytes * 2);
    private readonly byte[] _previous = new byte[SlotCount * SlotBytes];
    private readonly string?[] _raw = new string?[SlotCount];

    internal static string Encode(ReadOnlySpan<byte> bytes) =>
        bytes.IndexOfAnyExcept((byte)0) < 0 ? EmptyRawSlot : Convert.ToHexStringLower(bytes);

    internal string Get(ReadOnlySpan<byte> bytes, int address)
    {
        int offset = address - BaseAddress;
        int slot = offset / SlotBytes;
        var previous = _previous.AsSpan(offset, SlotBytes);
        var prior = _raw[slot];
        if (prior is not null && bytes.SequenceEqual(previous)) return prior;
        var raw = Encode(bytes);
        bytes.CopyTo(previous);
        return _raw[slot] = raw;
    }
}
