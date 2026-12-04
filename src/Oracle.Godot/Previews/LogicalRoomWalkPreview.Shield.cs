using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

public partial class LogicalRoomWalkPreview
{
    private Texture2D[] _woodenShield = [];

    internal void EquipFixtureWoodenShield() => _walk.Inventory.Grant(InventoryItem.Shield, 1);

    internal void LoadWoodenShieldArt(Stream artwork)
    {
        using var reader = new BinaryReader(artwork, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(5).AsSpan().SequenceEqual("ORWD\x01"u8) || reader.ReadByte() != (byte)_game)
            throw new InvalidDataException("Invalid ordinary wooden shield artwork.");
        const int size = 32;
        var pixels = new byte[size * size * 4];
        _woodenShield = new Texture2D[4];
        for (var index = 0; index < _woodenShield.Length; index++)
        {
            artwork.ReadExactly(pixels);
            _woodenShield[index] = Texture(pixels, size);
        }
        if (artwork.ReadByte() != -1)
            throw new InvalidDataException("Unexpected bytes after the ordinary shield artwork.");
    }

    private Texture2D? WoodenShieldPose()
        => _walk.RaisedShield is not null && _woodenShield.Length != 0 ? _woodenShield[_walk.Facing] : null;

    private void ObserveWoodenShield()
    {
        if (_walk.Enemies is not { } enemies || _walk.RaisedShield is null)
            return;
        foreach (var stone in enemies.OctorokStones.Where(stone => stone.ShieldDeflected))
            GD.Print($"LOGICAL_ROOM_SHIELD_DEFLECTION {_game} {_walk.Room.Address} frame={_walk.Frame} " +
                $"stone-angle={stone.Angle} z={stone.Z} health={_walk.Vitality.Health}");
    }
}
