using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

public partial class LogicalRoomWalkPreview
{
    private Texture2D[] _pegasusStartPoses = [];
    private LayoutAddress _pegasusRoom;
    private WalkingPosition _pegasusPosition;
    private int _pegasusFrame = -1;

    internal void EnableImportedPegasus(PegasusMotion motion, PegasusStartArtwork? artwork)
    {
        _walk.EnablePegasusMotion(motion);
        if (artwork is not null)
            _pegasusStartPoses = Enumerable.Range(0, PegasusStartArtwork.Frames)
                .Select(frame => Texture(artwork.Pose(frame), PegasusStartArtwork.Size)).ToArray();
    }

    internal void EquipFixturePegasus()
    {
        _walk.Inventory.Grant(InventoryItem.SeedSatchel, 1);
        _walk.SelectSatchelSeed(SatchelSeed.Pegasus);
        _walk.SetPegasusSeeds(3);
    }

    private void ObservePegasus(int oldTime)
    {
        if (oldTime == 0 && _walk.PegasusTime != 0)
        {
            (_pegasusRoom, _pegasusPosition, _pegasusFrame) = (_walk.Room.Address, _walk.Position, _walk.Frame);
            GD.Print($"LOGICAL_ROOM_PEGASUS_START {_game} {_pegasusRoom} time={_walk.PegasusTime} stock={_walk.PegasusSeeds}");
        }
        else if (oldTime != 0 && _walk.PegasusTime == 0)
            GD.Print($"LOGICAL_ROOM_PEGASUS_END {_game} {_walk.Room.Address}");
    }

    private void DrawPegasusStart(Vector2 origin, Action<Texture2D, Vector2> draw)
    {
        var index = _walk.Frame - _pegasusFrame;
        if (_pegasusFrame < 0 || _pegasusRoom != _walk.Room.Address || (uint)index >= _pegasusStartPoses.Length)
            return;
        var art = _pegasusStartPoses[index];
        var point = origin + new Vector2(_pegasusPosition.X >> 8, _pegasusPosition.Y >> 8);
        draw(art, point - art.GetSize() / 2);
    }
}
