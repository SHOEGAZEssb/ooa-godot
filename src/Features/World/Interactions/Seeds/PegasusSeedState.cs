
namespace Oracles;

/// <summary>Session-owned wPegasusSeedCounter and the Satchel's parent-only $22 branch.</summary>
public sealed class PegasusSeedState
{
    private readonly InventoryState _inventory;
    private readonly RoomEntityManager _entities;
    internal string AssetRoot => _inventory.AssetRoot;
    internal PegasusSeedRecord Data { get; }
    internal PegasusSeedState(InventoryState inventory, RoomEntityManager entities)
    {
        if (inventory.AssetRoot != entities.AssetRoot || !ReferenceEquals(inventory.RuntimeState, entities.RuntimeState) ||
            !ReferenceEquals(inventory.SaveData, entities.SaveData))
            throw new ArgumentException("Pegasus requires the selected inventory, save and runtime owners.");
        _inventory = inventory; _entities = entities; Data = PegasusSeedRecord.Load(AssetRoot);
    }

    internal int RawCounter
    {
        get => _entities.RuntimeState.ReadField("wPegasusSeedCounter") |
            (_entities.RuntimeState.ReadField("wPegasusSeedCounter", 1) << 8);
        private set
        {
            _entities.RuntimeState.SetField("wPegasusSeedCounter", (byte)value);
            _entities.RuntimeState.SetField("wPegasusSeedCounter", (byte)(value >> 8), 1);
        }
    }
    public bool Active => RawCounter != 0;
    public int NormalSpeed => Data.NormalSpeed;
    public int GrassSpeed => Data.GrassSpeed;
    public int StairsSpeed => Data.StairsSpeed;

    internal void TryUse()
    {
        if (Active || !_inventory.HasSelectedSatchelSeed()) return;
        if (!_inventory.TryConsumeSelectedSatchelSeed(out int consumed) || consumed != 0x22)
            throw new InvalidOperationException("Pegasus Satchel parent consumed a seed other than ITEM $22.");
        RawCounter = Data.Counter;
        _entities.RequestPegasusDust(this, signal: false);
    }

    public void Clear() => RawCounter = 0;

    public void AdvanceCounter()
    {
        int counter = RawCounter & 0x7fff;
        int decrement = RingEffects.PegasusSeedTimerDecrement(_inventory);
        int mask = decrement == 1 ? 7 : 15, signal = 0;
        for (int i = 0; i < decrement; i++)
        {
            counter = Math.Max(0, counter - 1);
            if (counter == 0) { RawCounter = 0; return; }
            if ((counter & mask) == 0) signal = 0x8000;
        }
        RawCounter = counter | signal;
    }

    public void AnimateWalking()
    {
        // the high bit is not consumed here. Each native animation call can
        // increment ITEM_DUST.subid; its low bit gates allocation in state2.
        if ((RawCounter & 0x8000) == 0) return;
        _entities.RequestPegasusDust(this, signal: true);
        _entities.RequestSound(Data.StepSound);
    }
}

internal sealed record PegasusSeedRecord(int Counter, int NormalSpeed, int GrassSpeed,
    int StairsSpeed, int DustTile, int DustFlags, int StepSound, PegasusDustFrame[][] Animations)
{
    internal static PegasusSeedRecord Load(string assetRoot)
    {
        var table = GeneratedTable.Load(assetRoot + "metadata/pegasus_seed.tsv",
            new GeneratedTableSchema("Pegasus seed", GeneratedTableKeySemantics.Unique,
                ["item", "counter", "normal-speed", "grass-speed", "stairs-speed", "dust-tile",
                 "dust-flags", "step-sound", "initial-animation", "cloud1", "cloud2", "cloud3", "source"],
                ["item"], headerRequired: true));
        if (table.Rows.Count != 1 || table.Rows[0].HexByte(0) != 0x22)
            throw new InvalidOperationException("Expected one Pegasus Satchel ITEM $22 record.");
        var row = table.Rows[0];
        var animations = new PegasusDustFrame[4][];
        var cursorTable = GeneratedTable.Load(assetRoot + "metadata/pegasus_dust_animation_cursors.tsv",
            new GeneratedTableSchema("Pegasus dust native animation cursors", GeneratedTableKeySemantics.Unique,
                ["animation", "frame", "cursor"], ["animation", "frame"], headerRequired: true));
        for (int animation = 0; animation < animations.Length; animation++)
        {
            string encoded = row.RequiredString(8 + animation);
            var definition = OracleGraphicsCache.GetAnimationDefinition(encoded);
            if (definition.LoopStart != 0) throw new InvalidOperationException("Unexpected Pegasus dust loop.");
            var frames = definition.Frames;
            var rows = cursorTable.Rows.Where(entry => entry.UnsignedDecimal(0) == animation)
                .OrderBy(entry => entry.UnsignedDecimal(1)).ToArray();
            if (rows.Length != frames.Length)
                throw new InvalidOperationException($"{cursorTable.Path}: missing source cursor rows for animation {animation}.");
            animations[animation] = rows.Select((entry, frame) => entry.UnsignedDecimal(1) == frame &&
                entry.HexWord(2) is >= 0x4000 and <= 0x7fff
                ? new PegasusDustFrame(frames[frame], entry.HexWord(2))
                : throw entry.Invalid(2, "ordered native animation cursor")).ToArray();
        }
        if (cursorTable.Rows.Count != animations.Sum(animation => animation.Length))
            throw new InvalidOperationException($"{cursorTable.Path}: unexpected cursor rows.");
        return new(row.HexWord(1), row.HexByte(2), row.HexByte(3), row.HexByte(4),
            row.HexByte(5), row.HexByte(6), row.HexByte(7), animations);
    }
}

// One imported frame owns both its rendered data and its source cursor.
internal sealed record PegasusDustFrame(AnimationFrameDefinition Visual, int NativeCursor);
