namespace Oracle.Core;

/// <summary>A chest's room tile, original rising actor, and source-backed event instructions.</summary>
public sealed record ScriptedChestRecipe(byte Tile, byte X, byte Y, byte RiseUpdates, byte Speed, byte GrantLevel, SceneProgram Program, DirectRoomLanding Return)
{
    public ushort Text => Program.TextIds.Single();
}

/// <summary>Room-local chest event: contact, fixed-point motion, and the script's typed effects.</summary>
public sealed class ScriptedChestAcquisition
{
    private readonly ScriptedChestRecipe _recipe;
    private readonly RoomTileState _tiles;
    private readonly SceneScript _script;
    private readonly ItemInventory _inventory;
    private int _riseUpdates;

    public ScriptedChestAcquisition(RoomTileState tiles, ScriptedChestRecipe recipe, ItemInventory inventory)
    {
        _tiles = tiles;
        _inventory = inventory;
        _recipe = recipe;
        TreasurePosition = new((ushort)(recipe.X << 8), (ushort)(recipe.Y << 8));
        _script = new SceneScript(recipe.Program, ApplyEffect, AdvanceMotion);
    }

    public bool Open { get; private set; }
    public bool BlocksControl { get; private set; }
    public bool Visible { get; private set; }
    public byte GrantedTreasure { get; private set; }
    public int? PresentationAge { get; private set; }
    public byte RoomFlags { get; private set; }
    public bool WarpRequested { get; private set; }
    public ushort? Text => _script.Text;
    public WalkingPosition TreasurePosition { get; private set; }

    public void Tick(WalkingPosition position, byte facing, byte walls, bool confirm)
    {
        if (!Open)
            Open = ChestContact.TryOpen(_tiles, _recipe.Tile, position, facing, walls, confirm);
        if (PresentationAge.HasValue && !WarpRequested)
            PresentationAge++;
        _script.Tick(Open ? SceneSignal.ChestOpened : SceneSignal.None, position);
    }

    public void CloseText() => _script.CloseText();

    private bool AdvanceMotion(byte slot)
    {
        if (slot != 0)
            throw new InvalidOperationException("The scripted chest has only one rising actor.");
        TreasurePosition = TreasurePosition with { Y = (ushort)(TreasurePosition.Y - _recipe.Speed) };
        return ++_riseUpdates == _recipe.RiseUpdates;
    }

    private void ApplyEffect(SceneEffect effect, byte value)
    {
        switch (effect)
        {
            case SceneEffect.SetControlLock: BlocksControl = value != 0; break;
            case SceneEffect.SetTreasureVisible: Visible = value != 0; break;
            case SceneEffect.GrantTreasure:
                _inventory.Grant((InventoryItem)value, _recipe.GrantLevel);
                GrantedTreasure = value;
                break;
            case SceneEffect.StartTreasurePresentation: PresentationAge = 0; break;
            case SceneEffect.SetRoomFlag: RoomFlags |= value; break;
            case SceneEffect.RequestRoomWarp: WarpRequested = true; break;
            default: throw new InvalidOperationException($"Unsupported scripted chest effect {effect}.");
        }
    }
}
