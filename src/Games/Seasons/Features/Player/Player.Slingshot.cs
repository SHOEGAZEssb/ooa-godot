namespace Oracles;

public partial class Player
{
    private SlingshotData? _slingshot;

    internal (Texture2D Texture, Vector2 Offset)? SlingshotPose =>
        _publishedParentId == TreasureId.Slingshot && IsUsingSlingshot
            ? _slingshot!.Pose((int)_facing, _inventory.SlingshotLevel, ObjectZHigh) : null;

    internal void StartSlingshotAction(Vector2 input, RoomEntityManager entities, RoomSession rooms, SeedSatchelController satchel)
    {
        if (IsUsingItem || IsCarryingObject || TopDownSwimming || SideScrollSwimming ||
            entities.HasActiveShooterSeed || !_inventory.HasTreasure(TreasureId.Slingshot)) return;
        Span<ParentItemSlotState> parents = stackalloc ParentItemSlotState[4];
        CollectFreeItemParents(parents);
        int slot = _parentItemUsage.ChooseSlot(TreasureId.Slingshot, parents);
        if (slot < 0) return;
        UpdateFacing(input);
        const int hyperLevel = 2, spreadCount = 3, angleMask = 31, quarterTurn = 8;
        int count = _inventory.SlingshotLevel == hyperLevel ? spreadCount : 1;
        if (entities.FreeDynamicItemSlots < count || !_inventory.HasSelectedShooterSeed()) return;
        int item = TreasureId.EmberSeeds + _inventory.SlingshotSelectedSeeds;
        if (!satchel.Seeds.TryGet(item, out var seed))
            throw new InvalidOperationException($"ITEM $13 missing selected seed ${item:x2}.");
        var data = _slingshot ??= new(rooms.AssetRoot);
        BeginSeedParent(TreasureId.Slingshot, slot, data.Frames);
        // seeds.s applies the full satchel offset table to all Slingshot shots, including Gale.
        int direction = (int)_facing;
        var offset = data.Offset(direction);
        seed = seed with { UpOffset = offset, RightOffset = offset, DownOffset = offset, LeftOffset = offset,
            InitialZ = data.Height(direction) };
        for (int i = 0; i < count; i++)
            entities.Spawn<EmberSeedEffect>(new EmberSeedSpawn(PrecisePosition, FacingVector, seed,
                rooms.ActiveGroup, SeedLaunchKind.Slingshot, (direction * quarterTurn + data.Angles[i]) & angleMask,
                ItemCreationZFixed));
        if (!_inventory.TryConsumeSelectedShooterSeed(out int consumed) || consumed != item)
            throw new InvalidOperationException($"ITEM $13 failed to consume seed ${item:x2}.");
    }
}

internal sealed class SlingshotData
{
    internal int Frames { get; }
    internal byte[] Angles { get; }
    private readonly sbyte[] _offsets;
    private readonly string[] _oam;
    private readonly Image _sheet;
    private readonly Dictionary<(int, int), (Texture2D Texture, Vector2 Offset)> _poses = [];

    internal SlingshotData(string root)
    {
        var row = GeneratedTable.Load(root + "metadata/slingshot.tsv", new("ITEM $13", GeneratedTableKeySemantics.Unique,
            ["item", "frames", "angles", "offsets", "weapon-oam", "source"], ["item"], headerRequired: true)).SingleRow();
        Frames = row.UnsignedDecimal(1);
        Angles = row.SplitRequired(2, ',').Select(byte.Parse).ToArray();
        _offsets = row.SplitRequired(3, ',').Select(value => unchecked((sbyte)byte.Parse(value))).ToArray();
        _oam = row.SplitRequired(4, '|').ToArray();
        if (row.HexByte(0) != TreasureId.Slingshot || Frames == 0 || Angles.Length != 3 || _offsets.Length != 12 || _oam.Length != 4)
            throw row.Invalid(0, "ITEM $13 timing, three shot angles and four directional poses");
        _sheet = OracleGraphicsCache.LoadImage(root + "gfx/spr_slingshot.png");
    }

    internal Vector2I Offset(int direction) => new(_offsets[direction * 3 + 1], _offsets[direction * 3]);
    internal int Height(int direction) => _offsets[direction * 3 + 2];

    internal (Texture2D Texture, Vector2 Offset) Pose(int direction, int level, int z)
    {
        // spr_slingshot encodes transparent OBJ shade zero as black.
        if (!_poses.TryGetValue((direction, level), out var pose))
            _poses[(direction, level)] = pose = OracleOamCompositor.BuildPositionedOamTexture(
                _sheet, _oam[direction], tileBase: 0, basePalette: level, paletteOverride: null, sourceGrayscaleInverted: true);
        return (pose.Texture, pose.Offset + Vector2.Down * z);
    }
}
