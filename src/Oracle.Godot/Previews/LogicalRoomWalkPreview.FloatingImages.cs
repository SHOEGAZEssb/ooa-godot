using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

public partial class LogicalRoomWalkPreview
{
    private readonly Dictionary<NpcDialogue, int> _emitterClocks = [];
    private readonly List<FloatingImage> _floatingImages = [];
    private (FloatingImageArtwork Data, ActorMotion Motion, Texture2D Texture)? _floatingImageArt;

    internal void EnableFloatingImages(FloatingImageArtwork image, ActorMotion motion)
        => _floatingImageArt = (image, motion, Texture(image.Rgba, FloatingImageArtwork.Size));

    private void TickFloatingImages(LayoutAddress previousRoom, bool freezeEmitters)
    {
        if (_floatingImageArt is not { } assets)
            return;
        if (previousRoom != _walk.Room.Address)
        {
            _emitterClocks.Clear();
            _floatingImages.Clear();
            return;
        }

        foreach (var image in _floatingImages)
            image.Tick(_walk.Frame - 1);
        _floatingImages.RemoveAll(image => !image.Visible);

        // Floating interactions request updates even when a textbox freezes the singer.
        if (freezeEmitters || _walk.Scrolling is not null || _walk.DoorwayActive || _walk.PanoramaFrame is not null ||
            _walk.PresentationActors.Any())
            return;
        foreach (var npc in _walk.Npcs)
        {
            if (!_npcArt.TryGetValue(npc.Placement, out var art) || !art.Idle.EmitsFloatingImages)
                continue;
            var tick = _emitterClocks.GetValueOrDefault(npc, -1) + 1;
            _emitterClocks[npc] = tick;
            if (art.Idle.FloatingImageCueAt(tick) is not { } cue)
                continue;
            _floatingImages.Add(new(assets.Data, assets.Motion, new(
                unchecked((ushort)(npc.Position.X + (cue.X << 8))),
                unchecked((ushort)(npc.Position.Y + (cue.Y << 8)))), cue.VeerRight));
        }
    }

    private int NpcIdleClock(NpcDialogue npc, NpcIdleArtwork art, int fallback)
        => art.EmitsFloatingImages && _floatingImageArt is not null
            ? Math.Max(0, _emitterClocks.GetValueOrDefault(npc, -1))
            : fallback;

    private void DrawFloatingImages(Vector2 topLeft, Action<Texture2D, Vector2> draw)
    {
        if (_floatingImageArt is not { } assets)
            return;
        foreach (var image in _floatingImages)
        {
            var x = image.Position.X >> 8;
            var y = image.Position.Y >> 8;
            if (y >= 0xe0)
                y -= 256;
            if (x >= 0xf0)
                x -= 256;
            draw(assets.Texture, topLeft + new Vector2(x, y) - assets.Texture.GetSize() / 2);
        }
    }
}
