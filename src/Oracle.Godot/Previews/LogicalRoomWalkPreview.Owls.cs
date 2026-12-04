using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

public partial class LogicalRoomWalkPreview
{
    private Texture2D[] _owlArt = [];
    private readonly Dictionary<ushort, NativeTextbox?> _owlHints = [];

    internal void EnableImportedOwls(RoomObjectCatalog objects, byte mode, EmberSeedRules seeds,
        ActorMotion motion, Stream art, Func<ushort, NativeTextbox?> read)
    {
        Span<byte> header = stackalloc byte[6];
        art.ReadExactly(header);
        if (!header[..5].SequenceEqual("OROW\x01"u8) || header[5] != (byte)_game)
            throw new InvalidDataException("Invalid ordinary owl artwork.");
        const int size = 24;
        var pixels = new byte[size * size * 4];
        _owlArt = new Texture2D[4];
        for (var index = 0; index < _owlArt.Length; index++)
        {
            art.ReadExactly(pixels);
            _owlArt[index] = Texture(pixels, size);
        }
        if (art.ReadByte() != -1)
            throw new InvalidDataException("Unexpected bytes after the ordinary owl artwork.");
        _walk.EnableOwlHints(room => objects.Select(room.Address.Group, room.Address.Index, mode),
            hint => _owlHints.TryGetValue(hint, out var cached) ? cached : _owlHints[hint] = read(hint), seeds, motion, _roomRandom);
    }

    internal void EquipFixtureMysterySeeds()
    {
        if (_walk.Owls.Count == 0)
            throw new InvalidDataException("The selected room needs an imported owl part and original artwork.");
        _walk.Inventory.Grant(InventoryItem.SeedSatchel, 1);
        _walk.SetMysterySeeds(2);
        _walk.SelectSatchelSeed(SatchelSeed.Mystery);
    }

    private void DrawOwls(Vector2 origin, Action<Texture2D, Vector2> draw)
    {
        if (_walk.Scrolling is not null || _owlArt.Length == 0)
            return;
        foreach (var owl in _walk.Owls)
            Draw(owl.Position, 0, _owlArt[owl.State == 3 ? 1 : 0]);
        if (_walk.ThrownMysterySeed is { } seed)
            Draw(seed.Position, seed.Z, _owlArt[seed.State == 3 ? 3 : 2]);

        void Draw(WalkingPosition at, short elevation, Texture2D pose) =>
            draw(pose, origin + new Vector2(at.X >> 8, (at.Y >> 8) + (elevation >> 8)) - pose.GetSize() / 2);
    }
}
