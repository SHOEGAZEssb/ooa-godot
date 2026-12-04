using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

public partial class LogicalRoomWalkPreview
{
    private LavaFallArtwork? _lavaArtwork;
    private Texture2D[] _lavaPoses = [];

    internal void EnableImportedLava(LavaFallTiming timing, LavaFallArtwork? artwork)
    {
        _walk.EnableLavaFall(timing);
        if (artwork is null)
            return;
        if (artwork.Updates != timing.SinkUpdates)
            throw new InvalidDataException("Lava timing does not match the captured poses.");
        _lavaArtwork = artwork;
        _lavaPoses = Enumerable.Range(0, artwork.PoseCount)
            .Select(frame => Texture(artwork.Pose(frame), LavaFallArtwork.Size)).ToArray();
    }

    private Texture2D? LavaPose()
        => _walk.LavaPhase == LavaFallPhase.Sinking && _lavaArtwork is { } art
            ? _lavaPoses[art.PoseForUpdate(_walk.LavaVisualFrame)] : null;

    private void ObserveLava(LavaFallPhase before)
    {
        if (_walk.LavaPhase == before)
            return;
        GD.Print($"LOGICAL_ROOM_LAVA_{_walk.LavaPhase.ToString().ToUpperInvariant()} {_game} {_walk.Room.Address} " +
            $"x={_walk.Position.X:x4} y={_walk.Position.Y:x4} health={_walk.Vitality.Health}");
    }
}
