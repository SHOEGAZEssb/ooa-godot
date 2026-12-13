
namespace Oracles;

/// <summary>Resolves grants, visuals and display text from one game's treasure tables.</summary>
public sealed class TreasureDatabase
{
    public string AssetRoot { get; }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Lazy<TreasureDatabase>> Packs = new(StringComparer.Ordinal);
    internal static TreasureDatabase For(string assetRoot) => Packs.GetOrAdd(assetRoot,
        static root => new Lazy<TreasureDatabase>(() => new TreasureDatabase(root))).Value;


    private readonly Dictionary<string, TreasureObjectRecord> _objects = new();
    private readonly List<TreasureObjectRecord> _objectRows = new();
    private readonly Dictionary<int, TreasureObjectVisualRecord> _objectVisuals = new();
    private readonly Dictionary<int, BehaviourRecord> _behaviours = new();
    private readonly Dictionary<int, GashaMaturityRecord> _gashaMaturity = new();
    private readonly Dictionary<int, ExtraTreasureRecord> _extraItems = new();
    private readonly Dictionary<int, TreasureRemovalRecord> _removedItems = new();
    private readonly int[] _rupeeValues = new int[0x15];
    private readonly byte[] _seedSatchelCapacities;
    private readonly Lookup<string, DisplayRecord> _displayRows =
        new(StringComparer.Ordinal);
    private readonly List<InventoryDisplaySelector> _displaySelectors = new();
    private readonly Dictionary<string, DisplayRecord> _displayPrefixes = new(StringComparer.Ordinal);
    private readonly Dictionary<int, InventoryTextRecord> _inventoryTexts = new();
    private readonly Dictionary<int, InventoryTextRecord> _ringTexts = new();

    private readonly Lazy<bool> _objectSources;
    private readonly Lazy<bool> _visualSources;
    private readonly Lazy<bool> _collectionSources;
    private readonly Lazy<bool> _displaySources;
    private readonly Lazy<bool> _textSources;
    internal void PrepareSources()
    {
        _ = _objectSources.Value;
        _ = _visualSources.Value;
        _ = _collectionSources.Value;
        _ = _displaySources.Value;
        _ = _textSources.Value;
    }

    public int BehaviourCount { get { _ = _collectionSources.Value; return _behaviours.Count; } }
    public IReadOnlyList<TreasureObjectRecord> Objects { get { _ = _objectSources.Value; return _objectRows; } }

    public TreasureDatabase(string assetRoot)
    {
        _ = OracleAssetPack.GameFor(assetRoot);
        AssetRoot = assetRoot;
        _seedSatchelCapacities = OracleAssetCache.ReadBytes(assetRoot + "metadata/seed_satchel_capacities.bin");
        if (_seedSatchelCapacities.Length != 4)
            throw new InvalidOperationException($"{assetRoot} giveTreasure_body@modef requires satchel levels 0 through 3.");

        _objectSources = new(() => { LoadObjects(); return true; });
        _visualSources = new(() => { LoadObjectVisuals(); return true; });
        _displaySources = new(() => { LoadDisplayRows(); LoadDisplayPrefixes(); LoadDisplaySelectors(); return true; });
        _textSources = new(() => { LoadInventoryTexts(); return true; });
        _collectionSources = new(() =>
        {
            LoadBehaviours();
            LoadExtraItems();
            LoadRemovedItems();
            LoadRupeeValues();
            LoadGashaMaturity();
            return true;
        });
    }

    public TreasureObjectRecord GetObject(string name)
    {
        _ = _objectSources.Value;
        return _objects.TryGetValue(name, out TreasureObjectRecord record)
        ? record
        : throw new KeyNotFoundException($"Treasure object {name} was not imported.");
    }

    internal TreasureObjectRecord GetObject(int treasureId, int subid)
    {
        _ = _objectSources.Value;
        foreach (var record in _objectRows)
            if (record.TreasureId == treasureId && record.SubId == subid) return record;
        throw new KeyNotFoundException($"Treasure object ${treasureId:x2}:${subid:x2} was not imported (nextToChestTile override).");
    }

    public TreasureObjectVisualRecord GetObjectVisual(int graphic)
    {
        _ = _visualSources.Value;
        return _objectVisuals.TryGetValue(graphic, out TreasureObjectVisualRecord record)
            ? record
            : throw new KeyNotFoundException(
                $"INTERAC_TREASURE $60 graphic ${graphic:x2} was not imported.");
    }

    public BehaviourRecord GetBehaviour(int treasureId)
    {
        _ = _collectionSources.Value;
        return _behaviours.TryGetValue(treasureId, out BehaviourRecord record)
        ? record
        : throw new KeyNotFoundException($"Treasure ${treasureId:x2} has no collection behaviour.");
    }

    internal int GetGashaMaturityGain(int treasureId, int parameter)
    {
        _ = _collectionSources.Value;
        return GashaMaturityGain(treasureId, parameter);
    }

    internal byte SeedSatchelCapacity(int level) => (uint)level < _seedSatchelCapacities.Length
        ? _seedSatchelCapacities[level]
        : throw new NotSupportedException($"{AssetRoot} giveTreasure_body@modef: unsupported satchel level ${level:x2}.");

    private int GashaMaturityGain(int treasureId, int parameter)
    {
        if (!_gashaMaturity.TryGetValue(treasureId, out GashaMaturityRecord record))
            return 0;
        return record.ParameterAmount ? parameter : record.Amount;
    }

    internal bool TryGetExtraItem(int treasureId, out ExtraTreasureRecord extra)
    {
        _ = _collectionSources.Value;
        return _extraItems.TryGetValue(treasureId, out extra);
    }

    internal bool TryGetRemovedItems(int treasureId, out TreasureRemovalRecord removed)
    {
        _ = _collectionSources.Value;
        return _removedItems.TryGetValue(treasureId, out removed);
    }

    internal int RupeeValue(int parameter)
    {
        _ = _collectionSources.Value;
        return _rupeeValues[Math.Clamp(parameter, 0, 0x14)];
    }

    private void LoadRupeeValues()
    {
        var table = GeneratedTable.Load(AssetRoot + "metadata/rupee_values.tsv",
            new GeneratedTableSchema("bank0.getRupeeValue", GeneratedTableKeySemantics.Unique,
                ["index", "amount"], ["index"], headerRequired: true));
        if (table.Rows.Count != _rupeeValues.Length)
            throw new InvalidOperationException("getRupeeValue requires all 21 clean-US BCD values.");
        for (int index = 0; index < _rupeeValues.Length; index++)
        {
            var row = table.Rows[index];
            if (row.HexByte(0) != index) throw row.Invalid(0, "source-ordered rupee index");
            _rupeeValues[index] = row.Decimal(1, 0, 999);
        }
    }

    private void LoadExtraItems()
    {
        GeneratedTable table = GeneratedTable.Load(
            AssetRoot + "metadata/treasure_extra_items.tsv",
            new GeneratedTableSchema(
                "giveTreasure_body:@extraItemsToAddTable",
                GeneratedTableKeySemantics.Unique,
                ["treasure-id", "additional-treasure-id", "parameter"],
                ["treasure-id"], headerRequired: true));
        foreach (GeneratedTableRow row in table.Rows)
        {
            int treasure = row.HexByte(0);
            int additional = row.HexByte(1);
            if (!_behaviours.ContainsKey(treasure) || !_behaviours.ContainsKey(additional))
                throw row.Invalid(0, "treasures with imported collection behaviours");
            _extraItems.Add(treasure, new ExtraTreasureRecord(additional, row.HexByte(2)));
        }
        int expected = OracleAssetPack.GameFor(AssetRoot) == OracleGame.Ages ? 4 : 3;
        if (_extraItems.Count != expected)
            throw new InvalidOperationException(
                $"{AssetRoot} giveTreasure_body:@extraItemsToAddTable requires {expected} native rows.");
    }

    private void LoadRemovedItems()
    {
        var table = GeneratedTable.Load(AssetRoot + "metadata/treasure_removed_items.tsv",
            new("giveTreasure_body:@itemsToRemoveTable", GeneratedTableKeySemantics.Unique,
                ["treasure-id", "first-treasure-id", "second-treasure-id"], ["treasure-id"], headerRequired: true));
        foreach (GeneratedTableRow row in table.Rows)
        {
            int treasure = row.HexByte(0), first = row.HexByte(1), second = row.HexByte(2);
            if (!_behaviours.ContainsKey(treasure) || !_behaviours.ContainsKey(first) || !_behaviours.ContainsKey(second))
                throw row.Invalid(0, "treasures with imported collection behaviours");
            _removedItems.Add(treasure, new(first, second));
        }
        int expected = OracleAssetPack.GameFor(AssetRoot) == OracleGame.Ages ? 0 : 3;
        if (_removedItems.Count != expected)
            throw new InvalidOperationException($"{table.Path}: expected {expected} native removal rows.");
    }

    /// <summary>Uses equipment level and seed selection from the same pack's inventory.</summary>
    public DisplayRecord GetButtonDisplay(int itemId, InventoryState inventory)
        => SelectDisplay(itemId, inventory, levelOverride: 0);

    /// <summary>A positive pickup parameter overrides inventory level only for selectors with index bias -1.</summary>
    public DisplayRecord GetTreasureDisplay(int treasureId, int parameter, InventoryState inventory)
        => SelectDisplay(treasureId, inventory, levelOverride: parameter);

    private DisplayRecord SelectDisplay(int treasureId, InventoryState inventory, int levelOverride)
    {
        if (inventory.AssetRoot != AssetRoot)
            throw new ArgumentException("Inventory display and inventory state must belong to the same game.", nameof(inventory));
        if (treasureId == TreasureId.None)
            return DisplayRecord.Empty;
        _ = _displaySources.Value;
        for (int index = 0; index < _displaySelectors.Count; index++)
        {
            InventoryDisplaySelector selector = _displaySelectors[index];
            if (selector.TreasureId != treasureId) continue;
            // loadTreasureDisplayData@getTableIndices skips to the next
            // Slingshot row only for Seasons' level-$02 upgrade.
            if (treasureId == TreasureId.Slingshot && inventory.SlingshotLevel == 2 &&
                OracleAssetPack.GameFor(AssetRoot) == OracleGame.Seasons)
            {
                if (++index >= _displaySelectors.Count || _displaySelectors[index].TreasureId != treasureId)
                    throw new InvalidOperationException($"{selector.Source}: missing Hyper Slingshot selector.");
                selector = _displaySelectors[index];
            }
            int value = levelOverride > 0 && selector.IndexBias == -1 ? levelOverride : selector.Index(inventory);
            int row = value + selector.IndexBias;
            return GetDisplay(selector.Table, row);
        }
        return GetDisplay("treasureDisplayData_standard", treasureId);
    }

    /// <summary>Uses only the low byte to select text in bank TX_09.</summary>
    public InventoryTextRecord GetInventoryText(int textLow)
    {
        _ = _textSources.Value;
        return _inventoryTexts.TryGetValue(textLow & 0xff, out InventoryTextRecord record)
            ? record
            : throw new KeyNotFoundException(
                $"Inventory text TX_09{textLow & 0xff:x2} was not imported.");
    }

    /// <summary>Masks off the upper two bits before looking up ring text.</summary>
    public InventoryTextRecord GetRingText(int ring)
    {
        _ = _textSources.Value;
        return _ringTexts.TryGetValue(ring & 0x3f, out InventoryTextRecord record)
            ? record
            : throw new KeyNotFoundException(
                $"Inventory ring text ${ring & 0x3f:x2} was not imported.");
    }

    private DisplayRecord GetDisplay(string table, int index)
    {
        _ = _displaySources.Value;
        if (index == -1 && _displayPrefixes.TryGetValue(table, out DisplayRecord prefix)) return prefix;
        if (!_displayRows.TryGetValues(
                table, out IReadOnlyList<DisplayRecord> records) ||
            index < 0 || index >= records.Count)
        {
            throw new InvalidOperationException(
                $"treasureAndDrops.s:loadTreasureDisplayData selected unsupported " +
                $"{table} row ${index:x2}.");
        }
        return records[index];
    }

    private void LoadObjects()
    {
        GeneratedTable table = GeneratedTable.Load(
            AssetRoot + "metadata/treasure_objects.tsv",
            new GeneratedTableSchema(
                "treasure objects",
                GeneratedTableKeySemantics.Aliased,
                [
                    "treasure-object", "treasure-id", "subid", "parameter", "text-id",
                    "graphic", "message-base64", "flags"
                ],
                headerRequired: true));
        foreach (GeneratedTableRow row in table.Rows)
        {
            TreasureObjectRecord record = new TreasureObjectRecord(
                row.RequiredString(0),
                row.HexByte(1),
                row.HexByte(2),
                row.HexByte(3),
                row.HexByteOrSentinel(4, "ffffffff", -1),
                row.HexByte(5),
                row.Base64Utf8(6)) { NativeFlags = row.HexByte(7) };
            if (!_objects.ContainsKey(record.Name))
            {
                _objects.Add(record.Name, record);
                _objectRows.Add(record);
            }
        }
    }

    private void LoadObjectVisuals()
    {
        GeneratedTable table = GeneratedTable.Load(
            AssetRoot + "metadata/treasure_object_visuals.tsv",
            new GeneratedTableSchema(
                "treasure object visuals",
                GeneratedTableKeySemantics.Unique,
                ["graphic", "sprite", "tile-base", "palette", "default-animation", "animation", "source-grayscale-inverted"],
                ["graphic"],
                headerRequired: true));
        foreach (GeneratedTableRow row in table.Rows)
        {
            int graphic = row.HexByte(0);
            TreasureObjectVisualRecord record = new TreasureObjectVisualRecord(AssetRoot,
                graphic,
                row.RequiredString(1),
                row.HexByte(2),
                row.HexByte(3),
                row.HexByte(4),
                row.RequiredString(5),
                row.Boolean01(6));
            _objectVisuals.Add(graphic, record);
        }

        bool seasons = OracleAssetPack.GameFor(AssetRoot) == OracleGame.Seasons;
        int expectedCount = seasons ? 73 : 84;
        if (_objectVisuals.Count != expectedCount ||
            !_objectVisuals.TryGetValue(0x42, out TreasureObjectVisualRecord smallKey) ||
            smallKey.Sprite != (seasons ? "spr_map_compass_keys" : "spr_map_compass_keys_bookofseals") ||
            smallKey.TileBase != 0x0c || smallKey.Palette != 5 ||
            smallKey.DefaultAnimation != 0 || string.IsNullOrEmpty(smallKey.Animation))
        {
            throw new InvalidOperationException(
                $"{AssetRoot}: INTERAC_TREASURE $60 must include all {expectedCount} native graphics and exact small-key graphic $42 data.");
        }
    }

    private void LoadBehaviours()
    {
        GeneratedTable table = GeneratedTable.Load(
            AssetRoot + "metadata/treasure_behaviours.tsv",
            new GeneratedTableSchema(
                "treasure collection behaviours",
                GeneratedTableKeySemantics.Unique,
                ["treasure-id", "variable", "mode", "sound"],
                ["treasure-id"],
                headerRequired: true));
        foreach (GeneratedTableRow row in table.Rows)
        {
            int treasure = row.HexByte(0);
            string sourceVariable = row.RequiredString(1);
            int rawMode = row.HexByte(2);
            CollectionMode mode = ParseCollectionMode(treasure, sourceVariable, rawMode);
            TreasureVariable variable = ParseTreasureVariable(treasure, sourceVariable, rawMode);
            ValidateBehaviourBinding(treasure, sourceVariable, rawMode, variable, mode);
            _behaviours.Add(treasure, new BehaviourRecord(
                treasure,
                variable,
                mode,
                rawMode,
                ParseSound(row.RequiredString(3))));
        }
    }

    private void LoadGashaMaturity()
    {
        GeneratedTable table = GeneratedTable.Load(
            AssetRoot + "metadata/treasure_gasha_maturity.tsv",
            new GeneratedTableSchema(
                "treasure Gasha maturity",
                GeneratedTableKeySemantics.Unique,
                ["treasure-id", "mode", "amount"],
                ["treasure-id"],
                headerRequired: true));
        foreach (GeneratedTableRow row in table.Rows)
        {
            string mode = row.RequiredString(1);
            bool parameterAmount = mode switch
            {
                "fixed" => false,
                "parameter" => true,
                _ => throw row.Invalid(1, "one of fixed, parameter")
            };
            int treasure = row.HexByte(0);
            _gashaMaturity.Add(
                treasure,
                new GashaMaturityRecord(
                    treasure, parameterAmount, row.UnsignedDecimal(2)));
        }
        if (_gashaMaturity.Count != 4 ||
            GashaMaturityGain(TreasureId.Essence, 0) != 150 ||
            GashaMaturityGain(TreasureId.HeartPiece, 0) != (OracleAssetPack.GameFor(AssetRoot) == OracleGame.Ages ? 36 : 100) ||
            GashaMaturityGain(TreasureId.TradeItem, 0) != 100 ||
            GashaMaturityGain(TreasureId.HeartRefill, 0x18) != 0x18)
        {
            throw new InvalidOperationException(
                "Treasure Gasha maturity table is incomplete.");
        }
    }

    private static int ParseSound(string sound) => sound switch
    {
        "SND_NONE" => 0,
        "SND_GETITEM" => SoundId.SndGetItem,
        "SND_GETSEED" => SoundId.SndGetSeed,
        "MUS_GET_ESSENCE" => SoundId.MusGetEssence,
        _ => throw new InvalidOperationException(
            $"Unknown treasure collection sound '{sound}'.")
    };

    private static CollectionMode ParseCollectionMode(int treasure, string variable, int rawMode)
    {
        int mode = rawMode & 0x0f;
        if ((rawMode & ~0x8f) != 0 || !Enum.IsDefined(typeof(CollectionMode), mode))
            throw UnsupportedBehaviour(treasure, variable, rawMode, "unknown collection mode");
        return (CollectionMode)mode;
    }

    private static TreasureVariable ParseTreasureVariable(int treasure, string variable, int rawMode) =>
        variable switch
        {
            // the original giveTreasure redirects a zero variable byte to wShortSecretIndex.
            "$00" => TreasureVariable.ShortSecretIndex,
            "wc608" => TreasureVariable.DummyC608,
            "wAnimalCompanion" => TreasureVariable.AnimalCompanion,
            "wDeathRespawnBuffer.rememberedCompanionId" => TreasureVariable.RememberedCompanionId,
            "wNumBombchus" => TreasureVariable.Bombchus,
            "wLinkHealth" => TreasureVariable.LinkHealth,
            "wLinkMaxHealth" => TreasureVariable.LinkMaxHealth,
            "wNumHeartPieces" => TreasureVariable.HeartPieces,
            "wNumRupees" => TreasureVariable.Rupees,
            "wShieldLevel" => TreasureVariable.ShieldLevel,
            "wNumBombs" => TreasureVariable.Bombs,
            "wSwordLevel" => TreasureVariable.SwordLevel,
            "wSeedSatchelLevel" => TreasureVariable.SeedSatchelLevel,
            "wSwitchHookLevel" => TreasureVariable.SwitchHookLevel,
            "wSelectedHarpSong" => TreasureVariable.SelectedHarpSong,
            "wBraceletLevel" => TreasureVariable.BraceletLevel,
            "wNumEmberSeeds" => TreasureVariable.EmberSeeds,
            "wNumScentSeeds" => TreasureVariable.ScentSeeds,
            "wNumPegasusSeeds" => TreasureVariable.PegasusSeeds,
            "wNumGaleSeeds" => TreasureVariable.GaleSeeds,
            "wNumMysterySeeds" => TreasureVariable.MysterySeeds,
            "wNumGashaSeeds" => TreasureVariable.GashaSeeds,
            "wEssencesObtained" => TreasureVariable.EssencesObtained,
            "wTradeItem" => TreasureVariable.TradeItem,
            "wTuniNutState" => TreasureVariable.TuniNutState,
            "wNumSlates" => TreasureVariable.Slates,
            "wRingBoxLevel" => TreasureVariable.RingBoxLevel,
            "wNumUnappraisedRingsBcd" => TreasureVariable.UnappraisedRings,
            "wDungeonSmallKeys" => TreasureVariable.DungeonSmallKeys,
            "wDungeonBossKeys" => TreasureVariable.DungeonBossKeys,
            "wDungeonCompasses" => TreasureVariable.DungeonCompasses,
            "wDungeonMaps" => TreasureVariable.DungeonMaps,
            "wObtainedSeasons" => TreasureVariable.ObtainedSeasons,
            "wBoomerangLevel" => TreasureVariable.BoomerangLevel,
            "wMagnetGlovePolarity" => TreasureVariable.MagnetGlovePolarity,
            "wSlingshotLevel" => TreasureVariable.SlingshotLevel,
            "wFeatherLevel" => TreasureVariable.FeatherLevel,
            "wNumOreChunks" => TreasureVariable.OreChunks,
            "wPirateBellState" => TreasureVariable.PirateBellState,
            _ => throw UnsupportedBehaviour(treasure, variable, rawMode, "unknown WRAM variable")
        };

    private static void ValidateBehaviourBinding(
        int treasure,
        string sourceVariable,
        int rawMode,
        TreasureVariable variable,
        CollectionMode mode)
    {
        bool valid = mode switch
        {
            CollectionMode.None => true,
            CollectionMode.SetBit => variable is TreasureVariable.EssencesObtained or
                TreasureVariable.ObtainedSeasons,
            CollectionMode.SetDungeonBit => variable is TreasureVariable.DungeonBossKeys or
                TreasureVariable.DungeonCompasses or TreasureVariable.DungeonMaps,
            CollectionMode.IncrementDungeonKey => variable == TreasureVariable.DungeonSmallKeys,
            CollectionMode.AddUnappraisedRing => variable == TreasureVariable.UnappraisedRings,
            CollectionMode.SetUpgradeBit => variable == TreasureVariable.ShortSecretIndex,
            CollectionMode.AddRupees => variable is TreasureVariable.Rupees or TreasureVariable.OreChunks,
            _ => IsScalarVariable(variable)
        };
        if (!valid)
            throw UnsupportedBehaviour(treasure, sourceVariable, rawMode,
                $"{mode} cannot target {variable}");
    }

    private static bool IsScalarVariable(TreasureVariable variable) => variable is not
        (TreasureVariable.DungeonSmallKeys or TreasureVariable.DungeonBossKeys or
        TreasureVariable.DungeonCompasses or TreasureVariable.DungeonMaps or
        TreasureVariable.UnappraisedRings);

    private static InvalidOperationException UnsupportedBehaviour(
        int treasure,
        string variable,
        int mode,
        string reason) => new(
            $"Treasure ${treasure:x2} behaviour variable '{variable}' mode ${mode:x2} is unsupported: {reason}.");

    private void LoadDisplayRows()
    {
        GeneratedTable table = GeneratedTable.Load(
            AssetRoot + "metadata/treasure_display.tsv",
            new GeneratedTableSchema(
                "treasure display rows",
                GeneratedTableKeySemantics.Grouped,
                [
                    "table", "index", "treasure-id", "left-sprite", "left-palette",
                    "right-sprite", "right-palette", "extra-mode", "text-low"
                ],
                ["table"],
                headerRequired: true));
        foreach (GeneratedTableRow row in table.Rows)
        {
            DisplayRecord record = new DisplayRecord(
                row.HexByte(2),
                row.HexByte(3),
                row.HexByte(4),
                row.HexByte(5),
                row.HexByte(6),
                row.HexByte(7),
                row.HexByte(8));
            string tableName = row.RequiredString(0);
            List<DisplayRecord> rows = _displayRows.GetOrAdd(tableName);

            int index = row.UnsignedDecimal(1);
            if (index != rows.Count) throw row.Invalid(1, "contiguous native display-row order");
            rows.Add(record);
        }
    }

    private void LoadDisplaySelectors()
    {
        var table = GeneratedTable.Load(AssetRoot + "metadata/treasure_display_selectors.tsv",
            new("loadTreasureDisplayData selectors", GeneratedTableKeySemantics.Ordered,
                ["index", "treasure-id", "variable", "table", "index-bias", "source"], headerRequired: true));
        foreach (GeneratedTableRow row in table.Rows)
        {
            if (row.UnsignedDecimal(0) != _displaySelectors.Count) throw row.Invalid(0, "native selector order");
            string target = row.RequiredString(3);
            if (!_displayRows.TryGetValues(target, out _)) throw row.Invalid(3, "an imported native display table");
            _displaySelectors.Add(new(row.HexByte(1), InventoryState.BindDisplayIndex(row.RequiredString(2)),
                target, row.Decimal(4, -1, 0), row.RequiredString(5)));
        }
        int expected = OracleAssetPack.GameFor(AssetRoot) == OracleGame.Ages ? 10 : 11;
        if (_displaySelectors.Count != expected)
            throw new InvalidOperationException($"{table.Path}: expected {expected} source selectors before the $00 terminator.");
    }

    private void LoadDisplayPrefixes()
    {
        var table = GeneratedTable.Load(AssetRoot + "metadata/treasure_display_prefixes.tsv",
            new("treasure display pointer prefixes", GeneratedTableKeySemantics.Unique,
                ["table", "treasure-id", "left-sprite", "left-palette", "right-sprite", "right-palette", "extra-mode", "text-low", "source"],
                ["table"], headerRequired: true));
        foreach (GeneratedTableRow row in table.Rows)
        {
            string label = row.RequiredString(0);
            if (!_displayRows.TryGetValues(label, out _)) throw row.Invalid(0, "an imported native level table");
            _displayPrefixes.Add(label, new(row.HexByte(1), row.HexByte(2), row.HexByte(3), row.HexByte(4),
                row.HexByte(5), row.HexByte(6), row.HexByte(7)));
            _ = row.RequiredString(8);
        }
        if (_displayPrefixes.Count != 4) throw new InvalidOperationException($"{table.Path}: expected four native -7 pointer prefixes.");
    }

    private void LoadInventoryTexts()
    {
        GeneratedTable table = GeneratedTable.Load(
            AssetRoot + "metadata/inventory_text.tsv",
            new GeneratedTableSchema(
                "inventory text",
                GeneratedTableKeySemantics.Unique,
                ["kind", "index", "name-text-id", "description-text-id", "message-base64"],
                ["kind", "index"],
                headerRequired: true));
        foreach (GeneratedTableRow row in table.Rows)
        {
            string kind = row.RequiredString(0);
            int index = row.HexByte(1);
            InventoryTextRecord record = new InventoryTextRecord(
                kind,
                index,
                row.HexWord(2),
                row.HexWord(3),
                row.Base64Utf8(4));
            Dictionary<int, InventoryTextRecord> destination = kind switch
            {
                "item" => _inventoryTexts,
                "ring" => _ringTexts,
                _ => throw row.Invalid(0, "one of item, ring")
            };
            if (!destination.TryAdd(index, record))
                throw new InvalidOperationException(
                    $"Duplicate {kind} inventory text index ${index:x2}.");
        }

        int blurb = OracleAssetPack.GameFor(AssetRoot) == OracleGame.Ages ? 0x65 : 0x56;
        if (!_inventoryTexts.ContainsKey(0x00) || !_inventoryTexts.ContainsKey(blurb) ||
            _ringTexts.Count != 0x40)
        {
            throw new InvalidOperationException(
                $"{AssetRoot}: inventory text must include TX_0900, TX_09{blurb:x2}, and all 64 rings.");
        }
    }
}

internal readonly record struct GashaMaturityRecord(int TreasureId, bool ParameterAmount, int Amount);

internal readonly record struct ExtraTreasureRecord(int TreasureId, int Parameter);

internal readonly record struct TreasureRemovalRecord(int First, int Second);

internal readonly record struct InventoryDisplaySelector(int TreasureId, Func<InventoryState, int> Index,
    string Table, int IndexBias, string Source);

/// <summary>Pairs the two icon halves with their independent palettes and text selector.</summary>
public readonly record struct DisplayRecord(int TreasureId, int LeftSprite, int LeftPalette, int RightSprite, int RightPalette, int ExtraMode, int TextLow)
{
    public static readonly DisplayRecord Empty = new(Oracles.TreasureId.None, 0, 0, 0, 0, 0xff, 0x00);
    public bool HasIcon => LeftSprite != 0 || RightSprite != 0;
}

/// <summary>Keeps the encoded mode alongside the decoded operation and target field.</summary>
public readonly record struct BehaviourRecord(int TreasureId, TreasureVariable Variable, CollectionMode Mode, int RawMode, int Sound);

/// <summary>Keeps name and description IDs distinct even when displayed as one message.</summary>
public readonly record struct InventoryTextRecord(string Kind, int Index, int NameTextId, int DescriptionTextId, string Message);

/// <summary>Retains the source grayscale convention for palette conversion in the selected pack.</summary>
public readonly record struct TreasureObjectVisualRecord(string AssetRoot, int Graphic, string Sprite, int TileBase, int Palette, int DefaultAnimation, string Animation, bool SourceGrayscaleInverted);

/// <summary>The ID and subID select a pickup. Its parameter feeds the inventory transaction.</summary>
public readonly record struct TreasureObjectRecord(string Name, int TreasureId, int SubId, int Parameter, int TextId, int Graphic, string Message)
{
    /// <summary>Retains m_TreasureSubid spawn, grab and ROOMFLAG_ITEM bits. Synthetic shop rows omit them.</summary>
    public int NativeFlags { get; init; }
}
