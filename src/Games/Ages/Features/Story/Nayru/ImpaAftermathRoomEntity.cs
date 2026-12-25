namespace Oracles;

/// <summary>INTERAC_IMPA $31:$01: retains her native slot through recovery and the item-giving script.</summary>
internal sealed class ImpaAftermathRoomEntity : NativeNpcRoomEntity
{
    private readonly RoomEventContext _context;
    private readonly NayruIntroEventDatabase _data;
    private readonly Action<NpcCharacter> _collapsed, _restored;
    private readonly Action<GroundTreasurePickup> _gift;
    private int _collapsedOffset;

    internal ImpaAftermathRoomEntity(NpcCharacter npc, RoomEventContext context, NayruIntroEventDatabase data,
        Action<NpcCharacter> collapsed, Action<NpcCharacter> restored, Action<GroundTreasurePickup> gift)
        : base(npc, context.Entities.RuntimeState, context.Player,
            index => data.Actor("AftermathImpa").Animation(index), text => data.Text(text).Message)
    {
        _context = context; _data = data; _collapsed = collapsed; _restored = restored; _gift = gift;
        InitializationGraphics = () => InteractionGraphicsHeaders.For(npc.AssetRoot).Get(npc.Record.Id, npc.Record.SubId);
        InitializationGraphicsOnlyOnRoomArrival = false;
        npc.DeferNativeGraphics();
        npc.SetAnimationRate(0);
        npc.SetBlocksLink(false);
    }

    protected override bool CanUpdateNpc => Npc.Active;

    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        Npc.InitializeDeferredGraphics();
        Npc.SetFixedDrawPriority(ObjectDrawPriority.FromVisible(0xc2), withTerrainEffects: true);
        Npc.SetScriptVisible(true);
        _collapsedOffset = ((Npc.SourceGraphicsWidth + 127) / 128) * 0x200;
        Npc.AppendScriptGraphics("spr_impafainted");
        Npc.SetGraphicsSourceOffset(_collapsedOffset);
        WriteByte(0x7b, Npc.Record.TileBase + _context.Entities.ObjectGraphics.ResidentTileBase(
            InteractionGraphicsHeaders.For(Npc.AssetRoot).Get(Npc.Record.Id, Npc.Record.SubId)));
        WriteByte(0x5c, 0x0a); WriteByte(0x5d, 0x60);
        SetAnimation(6);
        Script = new ImpaScriptHost(this, _context, _data.ImpaAftermathCommands, _gift);
        Script.SetTraceSink(_context.CommandTraceSink);
        _collapsed(Npc);
        return false;
    }

    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        switch (ReadByte(0x45))
        {
            case 0:
                if (_context.Entities.RuntimeState.ReadWramByte(0xcfd0) != 0x20)
                    Npc.AdvanceAnimationUpdates(1);
                else
                {
                    WriteByte(0x45, 1);
                    WriteByte(0x7d, ReadByte(0x4d));
                    WriteByte(0x46, 60);
                }
                break;
            case 1:
                int counter = (ReadByte(0x46) - 1) & 255;
                WriteByte(0x46, counter);
                if (counter == 0) WriteByte(0x45, 2);
                else WriteByte(0x4d, ReadByte(0x7d) + (_context.Entities.NextRandomValue() & 1) - 1);
                break;
            case 2:
                Script!.AdvanceObjectUpdate(frame.Player);
                if (!Finished) Npc.AdvanceAnimationUpdates(ReadByte(0x47) != 0 ? 2 : 1);
                break;
            default: throw new InvalidOperationException("Unsupported native Impa recovery substate.");
        }
        return true;
    }

    internal void RestoreNormalSpriteSheet()
    {
        WriteByte(0x5d, ReadByte(0x7b));
        WriteByte(0x5c, 2);
        Npc.SetGraphicsSourceOffset(0);
        _restored(Npc);
    }

    // Source-aware component tests stage the existing native script at a
    // declared instruction boundary, using the same interpreter and slot.
    internal void StartScriptAt(int index)
    {
        WriteByte(0x45, 2);
        WriteByte(0x46, 0);
        Script!.BindObject(Npc, index);
    }

    private sealed class ImpaScriptHost(ImpaAftermathRoomEntity owner, RoomEventContext context,
        IReadOnlyList<CutsceneCommand> commands, Action<GroundTreasurePickup> gift)
        : NpcInteractionCommandHost(owner, context.Rooms, context.Entities, context.Dialogue, commands)
    {
        public override int ReadMemory(string binding) => binding == "LinkedGame" ? (IsLinkedGame ? 1 : 0) : base.ReadMemory(binding);
        public override void SetActorMovementAnimation(string actor, int angle, string encodedAnimation) =>
            owner.SetAnimation(((angle + 4) & 0x18) >> 3);
        protected override void OnScriptTreasureSpawned(GroundTreasurePickup treasure) => gift(treasure);
        public override void RunNativeHandler(string handler)
        {
            if (handler == "RestoreImpaSpriteSheet") owner.RestoreNormalSpriteSheet();
            else if (handler == "ResetMusic") context.Sound.PlayRoomMusic(context.Rooms.ActiveGroup, context.Rooms.CurrentRoom.Id, context.Rooms.SaveData);
            else if (handler.StartsWith("LinkDirection:", StringComparison.Ordinal))
                context.Player.RequestNativeScriptFacing(owner, Convert.ToInt32(handler["LinkDirection:".Length..],16));
            else throw UnsupportedCommand(handler);
        }
    }
}
