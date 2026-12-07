namespace Oracles;

// makuSeed.s $93:$01 is the falling visual. The Maku Tree script grants the treasure separately.
internal sealed class SeasonsFallingMakuSeedRoomEntity : NativeNpcRoomEntity
{
    private readonly SeasonsGameplaySession _session;
    private readonly SeasonsTalkNpcDatabase _data;
    private readonly NativeObjectInstruction _source;

    internal SeasonsFallingMakuSeedRoomEntity(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data, NativeObjectInstruction source)
        : base(data.Create(source, session.Room, session.World.SpritePalettes), session.Memory, session.Link,
            index => data.Animation(source.Id, index), data.Text)
    { _session = session; _data = data; _source = source; Npc.SetBlocksLink(false); }

    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        var palette=OracleGraphicsData.LoadPaletteColors(SeasonsGameContent.AssetRoot+"npcs/maku-seed-palette.bin");
        for (int shade=0; shade<4; shade++) _session.World.SpritePalettes[7,shade]=palette[shade];
        SeasonsNpcPresentation.ApplySpritePalettes(Npc,_session.World.SpritePalettes);
        WriteByte(0x4b, 0x65);
        WriteByte(0x4d, 0x50);
        WriteByte(0x4f, 0x8b);
        SetAnimation(2);
        Npc.SetScriptVisible(true);
        WriteByte(0x78, -_session.FrameCounter);
        var glow = SpawnSparkle(8, Npc.Position);
        if (glow != null)
        {
            glow.WriteByte(0x56, 0x40);
            glow.WriteByte(0x57, 0xd0 + _session.Entities.InteractionSlots.RequireIndex(this));
        }
        return true;
    }

    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        int z = (ReadByte(0x4f) << 8) | ReadByte(0x4e);
        if (z >= 0xed00) { Delete(); return true; }
        z += 0x80;
        WriteByte(0x4e, z & 255);
        WriteByte(0x4f, z >> 8);
        int height = unchecked((sbyte)(z >> 8));
        Npc.SetScriptDrawOffset(new(0, height));
        int phase = _session.FrameCounter + ReadByte(0x78);
        if ((phase & 15) == 0 && SpawnSparkle(3, Npc.Position) is { } sparkle)
        {
            var offsets = _data.NativeTable("maku-seed-sparkle-offsets");
            int index = (_session.Random.Next().Value & 7) * 2;
            sparkle.WriteByte(0x4b, (int)Npc.Position.Y + height + offsets[index]);
            sparkle.WriteByte(0x4d, (int)Npc.Position.X + unchecked((sbyte)offsets[index + 1]));
        }
        if ((phase & 63) == 0) _session.Sound.PlaySound(SoundId.SndMagicPowder);
        Npc.UpdateDrawPriority(frame.Player.Position, withTerrainEffects: true);
        return true;
    }

    private SeasonsTempleSparkleRoomEntity? SpawnSparkle(int subId, Vector2 position) =>
        _session.Entities.TryAllocateInteraction(() => new SeasonsTempleSparkleRoomEntity(_session, _data,
            _source with { Id = 0x84, SubId = subId, Y = (int)position.Y, X = (int)position.X }, _session.Room));
}
