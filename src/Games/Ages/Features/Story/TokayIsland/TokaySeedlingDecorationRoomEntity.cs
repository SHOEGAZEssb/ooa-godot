namespace Oracles;

internal sealed partial class TokaySeedlingDecorationRoomEntity : AnimatedDecorationRoomEntity
{
    internal TokaySeedlingPlotRecord Record { get; }
    internal TokaySeedlingDecorationRoomEntity(TokaySeedlingPlotRecord record, OracleRuntimeState runtime, OracleSaveData save)
        : base(AgesGameContent.AssetRoot, "TokayScentSeedling", new(record.X, record.Y),
            record.Sprite, record.Animation, record.TileBase, record.Palette, runtime, 0x80, 4,
            () => save.HasRoomFlag(record.Group, record.Room, (byte)record.RoomFlag)) => Record = record;
}

internal sealed record TokaySeedlingDecorationSpawn(TokaySeedlingPlotRecord Record)
    : RoomEntitySpawn(UpdateThisFrame: true);
