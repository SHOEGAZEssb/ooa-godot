
namespace Oracles;

/// <summary>Item transactions mutate the live save. Only explicit save flows write it to disk.</summary>
public sealed class InventoryState
{
    public const int InventoryCapacity = 16;
    public const int NumInventoryItems = 0x20;

    private const int RingsObtainedByteCount = 8;
    private const int GashaSpotCount = 0x10;
    internal const int UnappraisedRingCapacity = 0x40;

    private readonly TreasureDatabase _treasures;
    internal string AssetRoot => _treasures.AssetRoot;
    private readonly OracleSaveData _saveData;
    private readonly OracleRuntimeState _runtimeState;
    internal OracleRuntimeState RuntimeState => _runtimeState;
    internal OracleSaveData SaveData => _saveData;
    private readonly Func<int> _currentDungeonIndex;
    private Span<byte> _obtainedTreasureFlags => _saveData.FieldBytes("wObtainedTreasureFlags", 16);
    private Span<byte> _inventoryStorage => _saveData.FieldBytes("wInventoryStorage", InventoryCapacity);
    private Span<byte> _dungeonSmallKeys => _saveData.FieldBytes("wDungeonSmallKeys", 16);
    private Span<byte> _dungeonBossKeys => _saveData.FieldBytes("wDungeonBossKeys", 2);
    private Span<byte> _dungeonCompasses => _saveData.FieldBytes("wDungeonCompasses", 2);
    private Span<byte> _dungeonMaps => _saveData.FieldBytes("wDungeonMaps", 2);
    private Span<byte> _ringBoxContents => _saveData.FieldBytes("wRingBoxContents", 5);
    private Span<byte> _ringsObtained => _saveData.FieldBytes("wRingsObtained", RingsObtainedByteCount);
    private Span<byte> _unappraisedRings => _saveData.FieldBytes("wUnappraisedRings", UnappraisedRingCapacity);
    private byte _unappraisedRingCountBcd
    {
        get => _saveData.ReadField("wNumUnappraisedRingsBcd");
        set => _saveData.WriteField("wNumUnappraisedRingsBcd", value);
    }

    public event Action? Changed;
    public event Action? HealthChanged;
    public event Action? RupeesChanged;
    internal event Action? FullHealthRefillAttempted;
    internal event Action? RupeeCapExceeded;

    public int EquippedB
    {
        get => _saveData.ReadField("wInventoryB");
        private set => _saveData.WriteField("wInventoryB", (byte)value);
    }
    public int EquippedA
    {
        get => _saveData.ReadField("wInventoryA");
        private set => _saveData.WriteField("wInventoryA", (byte)value);
    }
    public int HealthQuarters
    {
        get => _saveData.ReadField("wLinkHealth");
        private set => _saveData.WriteField("wLinkHealth", (byte)value);
    }
    public int MaxHealthQuarters
    {
        get => _saveData.ReadField("wLinkMaxHealth");
        private set => _saveData.WriteField("wLinkMaxHealth", (byte)value);
    }
    public int Rupees
    {
        get => FromBcdWord(ReadWord("wNumRupees"));
        private set => WriteWord("wNumRupees", ToBcdWord(value));
    }
    public int OreChunks => FromBcdWord(ReadWord("wNumOreChunks"));
    private int PirateBellState => _saveData.ReadField("wPirateBellState");
    public int MaxBombs
    {
        get => _saveData.ReadField("wMaxBombs");
        private set => _saveData.WriteField("wMaxBombs", (byte)value);
    }
    public int Bombs
    {
        get => _saveData.ReadField("wNumBombs");
        private set => _saveData.WriteField("wNumBombs", (byte)value);
    }
    public int SwordLevel
    {
        get => _saveData.ReadField("wSwordLevel");
        private set => _saveData.WriteField("wSwordLevel", (byte)value);
    }
    public int ShieldLevel
    {
        get => _saveData.ReadField("wShieldLevel");
        private set => _saveData.WriteField("wShieldLevel", (byte)value);
    }
    public int BraceletLevel
    {
        get => _runtimeState.Game == OracleGame.Seasons ? HasTreasure(TreasureId.Bracelet) ? 1 : 0 : _saveData.ReadField("wBraceletLevel");
        private set => _saveData.WriteField("wBraceletLevel", (byte)value);
    }
    public int SwitchHookLevel
    {
        get => _saveData.ReadField("wSwitchHookLevel");
        private set => _saveData.WriteField("wSwitchHookLevel", (byte)value);
    }
    public int BoomerangLevel => _runtimeState.Game == OracleGame.Seasons ? _saveData.ReadField("wBoomerangLevel") : HasTreasure(TreasureId.Boomerang) ? 1 : 0;
    public int FeatherLevel => _runtimeState.Game == OracleGame.Seasons ? _saveData.ReadField("wFeatherLevel") : HasTreasure(TreasureId.Feather) ? 1 : 0;
    public int SlingshotLevel
    {
        get => _saveData.ReadField("wSlingshotLevel");
        private set => _saveData.WriteField("wSlingshotLevel", (byte)value);
    }
    public int SeedSatchelLevel
    {
        get => _saveData.ReadField("wSeedSatchelLevel");
        private set => _saveData.WriteField("wSeedSatchelLevel", (byte)value);
    }
    public int SatchelSelectedSeeds => _saveData.ReadField("wSatchelSelectedSeeds");
    public int ShooterSelectedSeeds => _saveData.ReadField("wShooterSelectedSeeds");
    public int SlingshotSelectedSeeds => _runtimeState.Game == OracleGame.Seasons ? _saveData.ReadField("wShooterSelectedSeeds") : 0;
    public int SelectedHarpSong
    {
        get => _saveData.ReadField("wSelectedHarpSong");
        private set => _saveData.WriteField("wSelectedHarpSong", (byte)value);
    }
    public int Bombchus
    {
        get => _saveData.ReadField("wNumBombchus");
        private set => _saveData.WriteField("wNumBombchus", (byte)value);
    }
    public int EmberSeeds
    {
        get => _saveData.ReadField("wNumEmberSeeds");
        private set => _saveData.WriteField("wNumEmberSeeds", (byte)value);
    }
    public int ScentSeeds
    {
        get => _saveData.ReadField("wNumEmberSeeds", 1);
        private set => _saveData.WriteField("wNumEmberSeeds", (byte)value, 1);
    }
    public int PegasusSeeds
    {
        get => _saveData.ReadField("wNumEmberSeeds", 2);
        private set => _saveData.WriteField("wNumEmberSeeds", (byte)value, 2);
    }
    public int GaleSeeds
    {
        get => _saveData.ReadField("wNumEmberSeeds", 3);
        private set => _saveData.WriteField("wNumEmberSeeds", (byte)value, 3);
    }
    public int MysterySeeds
    {
        get => _saveData.ReadField("wNumEmberSeeds", 4);
        private set => _saveData.WriteField("wNumEmberSeeds", (byte)value, 4);
    }
    public int GashaSeeds
    {
        get => _saveData.ReadField("wNumGashaSeeds");
        private set => _saveData.WriteField("wNumGashaSeeds", (byte)value);
    }
    public int HeartPieces
    {
        get => _saveData.ReadField("wNumHeartPieces");
        private set => _saveData.WriteField("wNumHeartPieces", (byte)value);
    }
    public int Slates
    {
        get => _saveData.ReadField("wNumSlates");
        private set => _saveData.WriteField("wNumSlates", (byte)value);
    }
    public int Essences
    {
        get => _saveData.ReadField("wEssencesObtained");
        private set => _saveData.WriteField("wEssencesObtained", (byte)value);
    }
    public int TradeItem
    {
        get => _saveData.ReadField("wTradeItem");
        private set => _saveData.WriteField("wTradeItem", (byte)value);
    }
    internal int? ObtainedTradeItem => HasTreasure(TreasureId.TradeItem) ? TradeItem : null;
    public int TuniNutState
    {
        get => _saveData.ReadField("wTuniNutState");
        private set => _saveData.WriteField("wTuniNutState", (byte)value);
    }
    public int ActiveRing
    {
        get => _saveData.ReadField("wActiveRing");
        private set => _saveData.WriteField("wActiveRing", (byte)value);
    }
    public int RingBoxLevel
    {
        get => _saveData.ReadField("wRingBoxLevel");
        private set => _saveData.WriteField("wRingBoxLevel", (byte)value);
    }
    public int RingsAppraised
    {
        get => _saveData.ReadField("wNumRingsAppraised");
        private set => _saveData.WriteField("wNumRingsAppraised", (byte)value);
    }
    public int TotalEnemiesKilled
    {
        get => ReadWord("wTotalEnemiesKilled");
        private set => WriteWord("wTotalEnemiesKilled", value);
    }
    public int TotalRupeesCollected
    {
        get => FromBcdWord(ReadWord("wTotalRupeesCollected"));
        private set => WriteWord("wTotalRupeesCollected", ToBcdWord(value));
    }
    public int RingBoxCapacity => RingBoxSlots(RingBoxLevel);
    private static byte RingBoxSlots(int level) => level switch { 1 => 1, 2 => 3, >= 3 => 5, _ => 0 };

    internal void WriteRingBoxUpgradeCapacityForText()
    {
        // Ages also calls this before the first box. Seasons checks ownership in the script.
        int nextLevel = !HasTreasure(TreasureId.RingBox) || RingBoxLevel == 1 ? 2 : 3;
        _runtimeState.SetField("wTextNumberSubstitution", RingBoxSlots(nextLevel));
        _runtimeState.SetField("wTextNumberSubstitution", 0, 1);
    }
    public int AnimalCompanion
    {
        get => _saveData.ReadField("wAnimalCompanion");
        private set => _saveData.WriteField("wAnimalCompanion", (byte)value);
    }
    public int FluteIcon => _saveData.ReadField("wFluteIcon");
    public int RememberedCompanionId
    {
        get => _saveData.ReadField("wDeathRespawnBuffer.rememberedCompanionId");
        private set => _saveData.WriteField("wDeathRespawnBuffer.rememberedCompanionId", (byte)value);
    }
    public int ObtainedSeasons
    {
        get => _saveData.ReadField("wObtainedSeasons");
        private set => _saveData.WriteField("wObtainedSeasons", (byte)value);
    }
    internal void ReverseMagnetPolarity() => MagnetGlovePolarity ^= 1;

    public int MagnetGlovePolarity
    {
        get => _saveData.ReadField("wMagnetGlovePolarity");
        private set => _saveData.WriteField("wMagnetGlovePolarity", (byte)value);
    }
    internal static Func<InventoryState, int> BindDisplayIndex(string field) => field switch
    {
        "wSatchelSelectedSeeds" => static inventory => inventory.SatchelSelectedSeeds,
        "wShooterSelectedSeeds" => static inventory => inventory.ShooterSelectedSeeds,
        "wSwordLevel" => static inventory => inventory.SwordLevel,
        "wShieldLevel" => static inventory => inventory.ShieldLevel,
        "wBraceletLevel" => static inventory => inventory.BraceletLevel,
        "wTradeItem" => static inventory => inventory.TradeItem,
        "wFluteIcon" => static inventory => inventory.FluteIcon,
        "wSelectedHarpSong" => static inventory => inventory.SelectedHarpSong,
        "wTuniNutState" => static inventory => inventory.TuniNutState,
        "wSwitchHookLevel" => static inventory => inventory.SwitchHookLevel,
        "wFeatherLevel" => static inventory => inventory.FeatherLevel,
        "wBoomerangLevel" => static inventory => inventory.BoomerangLevel,
        "wPirateBellState" => static inventory => inventory.PirateBellState,
        "wMagnetGlovePolarity" => static inventory => inventory.MagnetGlovePolarity,
        _ => throw new NotSupportedException($"treasureDisplayData1: unsupported native index field {field}.")
    };
    public int UnappraisedRingCount => CountUnappraisedRings();
    public bool IsRingActive(RingId ring) => ActiveRing == (int)ring;

    /// <summary>Out-of-range dungeon IDs read as zero.</summary>
    public int GetDungeonSmallKeys(int dungeon) =>
        dungeon is >= 0 and < 16 ? _dungeonSmallKeys[dungeon] : 0;

    /// <summary>Invalid IDs and empty key counts fail without notifying observers.</summary>
    public bool TryUseDungeonSmallKey(int dungeon)
    {
        if (dungeon is < 0 or >= 16 || _dungeonSmallKeys[dungeon] == 0)
            return false;
        _dungeonSmallKeys[dungeon]--;
        NotifyChanged();
        return true;
    }

    public bool HasDungeonBossKey(int dungeon) => HasDungeonBit(_dungeonBossKeys, dungeon);
    internal void GrantDungeonBossKey(int dungeon)
    {
        if (dungeon is < 0 or >= 16)
            throw new ArgumentOutOfRangeException(nameof(dungeon),$"Invalid boss-key dungeon${dungeon:x2}.");
        if (HasDungeonBossKey(dungeon)) return;
        SetBitVariable(TreasureVariable.DungeonBossKeys,dungeon);
        NotifyChanged();
    }
    public bool HasDungeonCompass(int dungeon) => HasDungeonBit(_dungeonCompasses, dungeon);
    public bool HasDungeonMap(int dungeon) => HasDungeonBit(_dungeonMaps, dungeon);

    public InventoryState(
        TreasureDatabase treasures,
        OracleSaveData? saveData = null,
        Func<int>? currentDungeonIndex = null,
        OracleRuntimeState? runtimeState = null)
    {
        _treasures = treasures;
        OracleGame game = OracleAssetPack.GameFor(treasures.AssetRoot);
        if (saveData is not null && saveData.Game != game || runtimeState is not null && runtimeState.Game != game)
            throw new ArgumentException("Inventory, save, runtime state and treasures must belong to the same game.");
        _runtimeState = runtimeState ?? OracleRuntimeState.CreateInitialized(game);
        _currentDungeonIndex = currentDungeonIndex ?? (() => -1);
        _saveData = saveData ?? OracleSaveData.CreateStandardGame(game);
    }

    public bool HasTreasure(int treasure) => treasure switch
    {
        >= 0x60 and < 0x68 => HasUpgrade(treasure & 7),
        >= 0 and < 0x80 =>
            (_obtainedTreasureFlags[treasure >> 3] & (1 << (treasure & 7))) != 0,
        _ => false
    };

    internal bool HasTreasureObjectForDebug(TreasureObjectRecord treasureObject) =>
        HasTreasure(treasureObject.TreasureId) &&
        (treasureObject.TreasureId != TreasureId.Flute ||
            (AnimalCompanion == treasureObject.Parameter &&
             _saveData.ReadField("wFluteIcon") == treasureObject.Parameter - 0x0a)) &&
        (treasureObject.TreasureId != TreasureId.TradeItem ||
            TradeItem == treasureObject.Parameter);

    internal void CompleteHeartPieceSet(
        TreasureObjectRecord heartContainer)
    {
        ResetCompletedHeartPieceSet();
        GiveCompletedHeartContainer(heartContainer);
    }

    internal void ResetCompletedHeartPieceSet()
    {
        if (HeartPieces != 4)
            throw new InvalidOperationException("A completed Heart Piece set requires four pieces.");

        // textbox.s:func_53eb clears wNumHeartPieces when the 30-update inline
        // display fills its fourth quarter, before the player accepts TX_0049.
        HeartPieces = 0;
        NotifyChanged();
    }

    internal void GiveCompletedHeartContainer(
        TreasureObjectRecord heartContainer)
    {
        if (HeartPieces != 0 ||
            heartContainer.TreasureId != TreasureId.HeartContainer)
        {
            throw new InvalidOperationException(
                "A completed Heart Piece display requires its reset counter and Heart Container treasure.");
        }
        // standardTextStatef calls giveTreasure(TREASURE_HEART_CONTAINER, $04)
        // on the A/B press that replaces the piece text with TX_0049.
        GiveTreasure(heartContainer);
    }

    public int StorageItemAt(int index) =>
        index >= 0 && index < InventoryCapacity ? _inventoryStorage[index] : TreasureId.None;

    public int RingAt(int index) =>
        index >= 0 && index < RingBoxCapacity ? _ringBoxContents[index] : 0xff;

    public int UnappraisedRingAt(int index) =>
        index >= 0 && index < UnappraisedRingCapacity ? _unappraisedRings[index] : 0xff;

    public bool HasAppraisedRing(int ring) =>
        ring is >= 0 and < 0x40 &&
        (_ringsObtained[ring >> 3] & (1 << (ring & 7))) != 0;

    internal void MergeRingSecret(ReadOnlySpan<byte> rings)
    {
        if (rings.Length != RingsObtainedByteCount)
            throw new ArgumentException("A ring secret must contain all eight $c616-$c61d bytes.", nameof(rings));
        for (int index = 0; index < rings.Length; index++)
            _ringsObtained[index] |= rings[index];
        NotifyChanged();
    }

    internal void GrantAppraisedRingForDebug(int ring)
    {
        if (ring is < 0 or >= 0x40)
            throw new ArgumentOutOfRangeException(nameof(ring));
        _ringsObtained[ring >> 3] |= (byte)(1 << (ring & 7));
        NotifyChanged();
    }

    /// <summary>
    /// Debits and counts appraisal, then clears bit $40. Keep the entry until both name and description
    /// close.
    /// </summary>
    internal bool TryBeginRingAppraisal(int index, int cost, out int ring)
    {
        ring = UnappraisedRingAt(index);
        if (ring == 0xff || cost < 0 || Rupees < cost)
            return false;

        ring &= 0x3f;
        AddRupeesCore(-cost);
        RingsAppraised = Math.Min(0xff, RingsAppraised + 1);
        _unappraisedRings[index] = (byte)ring;
        NotifyChanged();
        return true;
    }

    /// <summary>Removes the appraisal entry and registers the ring or refunds a duplicate.</summary>
    internal RingAppraisalResult CompleteRingAppraisal(int index, int duplicateRefund)
    {
        int ring = UnappraisedRingAt(index);
        if (ring == 0xff || (ring & 0x40) != 0)
            throw new InvalidOperationException(
                "Only a revealed unappraised ring can be added to the ring list.");

        ring &= 0x3f;
        bool duplicate = HasAppraisedRing(ring);
        _unappraisedRings[index] = 0xff;
        if (!duplicate)
            _ringsObtained[ring >> 3] |= (byte)(1 << (ring & 7));
        NotifyChanged();
        return new RingAppraisalResult(ring, duplicate,
            duplicate ? Math.Max(0, duplicateRefund) : 0);
    }

    internal void ApplyRingAppraisalRefund(int amount)
    {
        if (amount <= 0)
            return;
        AddRupeesCore(amount);
        NotifyChanged();
    }

    internal void PrepareRingAppraisal()
    {
        // ringMenu_state0 calls realignUnappraisedRings. Removal itself only
        // writes $ff, retaining raw holes until this initialization or a grant.
        RealignUnappraisedRings();
        NotifyChanged();
    }

    internal void RefreshUnappraisedRingCount()
    {
        // getNumUnappraisedRings writes this BCD byte independently of raw
        // entries; appraisal state 4 calls it after the result delay.
        _unappraisedRingCountBcd = (byte)ToBcd(CountUnappraisedRings());
        NotifyChanged();
    }

    /// <summary>Moves a ring to one box slot. Selecting its current slot removes it.</summary>
    internal bool SetRingBoxSlotFromList(int slot, int ring)
    {
        if (slot < 0 || slot >= RingBoxCapacity)
            return false;
        if (ring != 0xff && !HasAppraisedRing(ring))
            return false;

        int previousSlot = -1;
        if (ring != 0xff)
        {
            for (int index = 0; index < _ringBoxContents.Length; index++)
            {
                if (_ringBoxContents[index] == ring)
                {
                    previousSlot = index;
                    _ringBoxContents[index] = 0xff;
                    break;
                }
            }
        }
        _ringBoxContents[slot] = previousSlot == slot ? (byte)0xff : (byte)ring;
        NotifyChanged();
        return true;
    }

    internal bool DeactivateRingIfMissingFromBox()
    {
        if (ActiveRing == 0xff)
            return false;
        for (int slot = 0; slot < RingBoxCapacity; slot++)
        {
            if (_ringBoxContents[slot] == ActiveRing)
                return false;
        }
        ActiveRing = 0xff;
        NotifyChanged();
        return true;
    }

    public bool HasUpgrade(int bit) =>
        bit is >= 0 and < 8 &&
        (_runtimeState.ReadField("wUpgradesObtained") & (1 << bit)) != 0;

    internal int LevelForInventoryDisplay(int treasure) => treasure switch
    {
        TreasureId.Shield => ShieldLevel,
        TreasureId.Sword => SwordLevel,
        TreasureId.Bracelet => BraceletLevel,
        TreasureId.SwitchHook => SwitchHookLevel,
        TreasureId.Boomerang => BoomerangLevel,
        TreasureId.Feather => FeatherLevel,
        _ => 0
    };

    internal int BcdAmountForInventoryDisplay(int treasure) => treasure switch
    {
        TreasureId.Bombs => Bombs,
        TreasureId.Bombchus => Bombchus,
        TreasureId.EmberSeeds => EmberSeeds,
        TreasureId.ScentSeeds => ScentSeeds,
        TreasureId.PegasusSeeds => PegasusSeeds,
        TreasureId.GaleSeeds => GaleSeeds,
        TreasureId.MysterySeeds => MysterySeeds,
        TreasureId.Ring => _unappraisedRingCountBcd,
        TreasureId.GashaSeed => GashaSeeds,
        _ => 0
    };

    internal int TreasureQuantityDisplayValue(int treasure)
    {
        // checkTreasureObtained_body's absent-item return retains L from
        // wObtainedTreasureFlags. Both menu and HUD callers still pass that
        // $9a byte to drawTreasureExtraTiles, without testing carry.
        return HasTreasure(treasure) ? BcdAmountForInventoryDisplay(treasure)
            : _runtimeState.FieldAddress("wObtainedTreasureFlags") & 0xff;
    }

    internal bool HasSelectedSatchelSeed()
    {
        int selected = _saveData.ReadField("wSatchelSelectedSeeds");
        return selected is >= 0 and < 5 &&
            BcdAmountForInventoryDisplay(TreasureId.EmberSeeds + selected) != 0;
    }

    internal bool TryConsumeSelectedSatchelSeed(out int seedItem)
        => TryConsumeSelectedSeed(_saveData.ReadField("wSatchelSelectedSeeds"), out seedItem);

    internal bool HasSelectedShooterSeed()
    {
        int selected = _saveData.ReadField("wShooterSelectedSeeds");
        return selected is >= 0 and < 5 &&
            BcdAmountForInventoryDisplay(
                TreasureId.EmberSeeds + selected) != 0;
    }

    internal bool TryConsumeSelectedShooterSeed(out int seedItem)
        => TryConsumeSelectedSeed(_saveData.ReadField("wShooterSelectedSeeds"), out seedItem);

    private bool TryConsumeSelectedSeed(int selectedSeed, out int seedItem)
    {
        seedItem = TreasureId.EmberSeeds + selectedSeed;
        TreasureVariable? variable = selectedSeed switch
        {
            0 => TreasureVariable.EmberSeeds,
            1 => TreasureVariable.ScentSeeds,
            2 => TreasureVariable.PegasusSeeds,
            3 => TreasureVariable.GaleSeeds,
            4 => TreasureVariable.MysterySeeds,
            _ => null
        };
        if (!variable.HasValue)
            return false;
        int count = GetVariable(variable.Value);
        if (count == 0)
            return false;

        int decimalCount = (count >> 4) * 10 + (count & 0x0f);
        decimalCount--;
        SetVariable(variable.Value, ((decimalCount / 10) << 4) | decimalCount % 10);
        NotifyChanged();
        return true;
    }

    public void SelectSatchelSeeds(int seeds) =>
        SetSelectedSeeds("wSatchelSelectedSeeds", seeds);

    public void SelectShooterSeeds(int seeds) =>
        SetSelectedSeeds("wShooterSelectedSeeds", seeds);

    public void SelectSlingshotSeeds(int seeds)
    {
        if (_runtimeState.Game != OracleGame.Seasons)
            throw new NotSupportedException("TREASURE_SLINGSHOT $13 has no selected-seed state in clean US Ages.");
        SetSelectedSeeds("wShooterSelectedSeeds", seeds);
    }

    public void SelectHarpSong(int song)
    {
        if (song is < 1 or > 3 ||
            !HasTreasure(TreasureId.TuneOfEchoes + song - 1))
        {
            throw new InvalidOperationException(
                $"Cannot select unowned Harp song ${song:x2}.");
        }
        if (SelectedHarpSong == song)
            return;
        SelectedHarpSong = song;
        NotifyChanged();
    }

    internal void RefillSeedSatchel()
    {
        for (int treasure = TreasureId.EmberSeeds; treasure <= TreasureId.MysterySeeds; treasure++)
            if (HasTreasure(treasure)) GiveTreasure(treasure, 0x99);
    }

    internal int[] ObtainedSeedTypes()
    {
        var seeds = new List<int>(5);
        for (int seed = 0; seed < 5; seed++)
        {
            if (HasTreasure(TreasureId.EmberSeeds + seed))
                seeds.Add(seed);
        }
        return seeds.ToArray();
    }

    internal int[] ObtainedHarpSongs()
    {
        var songs = new List<int>(3);
        for (int song = 1; song <= 3; song++)
        {
            if (HasTreasure(TreasureId.TuneOfEchoes + song - 1))
                songs.Add(song);
        }
        return songs.ToArray();
    }

    /// <summary>Selecting the active ring or an empty slot unequips the current ring.</summary>
    public bool EquipRingAt(int index)
    {
        if (index < 0 || index >= RingBoxCapacity) return false;
        int ring = RingAt(index);
        if (ring == 0xff && ActiveRing == 0xff)
            return false;
        ActiveRing = ActiveRing == ring ? 0xff : ring;
        NotifyChanged();
        return true;
    }

    public void EquipA(int item) => EquipButton(item, isA: true);
    public void EquipB(int item) => EquipButton(item, isA: false);

    /// <summary>Minigames temporarily replace wInventoryB/A without moving storage items.</summary>
    internal void SetScriptedEquippedItems(int equippedB, int equippedA)
    {
        if (equippedB is < TreasureId.None or >= NumInventoryItems ||
            equippedA is < TreasureId.None or >= NumInventoryItems)
        {
            throw new ArgumentOutOfRangeException(
                nameof(equippedB),
                $"Invalid scripted equips ${equippedB:x2}/${equippedA:x2}.");
        }
        EquippedB = equippedB;
        EquippedA = equippedA;
        NotifyChanged();
    }

    internal void SetScriptedHealth(int quarters)
    {
        HealthQuarters = Math.Clamp(quarters, 0, MaxHealthQuarters);
        HealthChanged?.Invoke();
        NotifyChanged();
    }

    // bank0.disableActiveRing/enableActiveRing preserve the equipped ring
    // while temporarily making its exact-ID consumers ineligible.
    internal void SetActiveRingEnabled(bool enabled)
    {
        if (enabled && ActiveRing != 0xff) ActiveRing &= ~0x40;
        else if (!enabled) ActiveRing |= 0x40;
        NotifyChanged();
    }
    internal void UnequipRing()
    {
        ActiveRing=0xff;NotifyChanged();
    }
    internal void SetScriptedActiveRing(int ring)
    {
        if(ring is <0 or >255)throw new ArgumentOutOfRangeException(nameof(ring));
        ActiveRing=ring;NotifyChanged();
    }

    /// <summary>A two-handed sword can displace both equipped items. Invalid storage indices do nothing.</summary>
    public void SwapStorageSlotWithButton(int storageIndex, bool isA)
    {
        if (storageIndex < 0 || storageIndex >= InventoryCapacity)
            return;

        int buttonSlot = isA ? 1 : 0;
        // bank2.s:inventoryMenuState1@equipItem: the two-handed sword
        // vacates the selected slot first, then stores B before A.
        if (_inventoryStorage[storageIndex] == TreasureId.BiggoronSword)
        {
            _inventoryStorage[storageIndex] = (byte)GetInventorySlot(buttonSlot);
            SetInventorySlot(buttonSlot, TreasureId.None);
            StoreInFirstBlankSlot(EquippedB);
            StoreInFirstBlankSlot(EquippedA);
            EquippedB = EquippedA = TreasureId.BiggoronSword;
            NotifyChanged();
            return;
        }
        if (GetInventorySlot(buttonSlot) == TreasureId.BiggoronSword)
        {
            EquippedB = EquippedA = TreasureId.None;
            SetInventorySlot(buttonSlot, TreasureId.BiggoronSword);
        }
        int oldButtonItem = GetInventorySlot(buttonSlot);
        SetInventorySlot(buttonSlot, _inventoryStorage[storageIndex]);
        _inventoryStorage[storageIndex] = (byte)oldButtonItem;
        NotifyChanged();
    }

    internal (int B, int? A) StowEquippedItems()
    {
        int b = EquippedB, a = EquippedA;
        EquippedB = EquippedA = TreasureId.None;
        int bSlot = Store(b);
        int? aSlot = a == TreasureId.BiggoronSword ? null : Store(a);
        NotifyChanged();
        return (bSlot, aSlot);

        int Store(int item)
        {
            int slot = _inventoryStorage.IndexOf((byte)TreasureId.None);
            if (slot < 0) throw new InvalidOperationException("No storage slot for the equipped item.");
            _inventoryStorage[slot] = (byte)item;
            return slot;
        }
    }

    private void StoreInFirstBlankSlot(int item)
    {
        if (item == TreasureId.None) return;
        int slot = _inventoryStorage.IndexOf((byte)TreasureId.None);
        if (slot < 0)
            throw new InvalidOperationException(
                "inventoryMenuState1@putItemInFirstBlankSlot: no storage for " +
                $"item ${item:x2} while equipping ITEM_BIGGORON_SWORD $0c.");
        _inventoryStorage[slot] = (byte)item;
    }

    /// <summary>Applies the object's grant parameter through the selected treasure behavior.</summary>
    public void GiveTreasure(TreasureObjectRecord treasureObject)
    {
        GiveTreasure(treasureObject.TreasureId, treasureObject.Parameter);
    }

    internal void ToggleTreasureObjectForDebug(TreasureObjectRecord treasureObject)
    {
        if (!HasTreasureObjectForDebug(treasureObject))
        {
            using (_saveData.BeginMutation())
            {
                if (treasureObject.TreasureId == TreasureId.Flute)
                {
                    // companionScripts.s:companionScript_subid0a_state2 sets
                    // wFluteIcon separately from the Strange Flute treasure.
                    // Debug grants also set the native ready-to-ride bit;
                    // retail collection and global forest flags stay separate.
                    string state = treasureObject.Parameter switch
                    {
                        0x0b => "wRickyState",
                        0x0c => "wDimitriState",
                        0x0d => "wMooshState",
                        _ => throw new NotSupportedException(
                            $"companion state0: debug Flute companion ${treasureObject.Parameter:x2} is unsupported.")
                    };
                    SetVariable(TreasureVariable.AnimalCompanion, treasureObject.Parameter);
                    _saveData.WriteField("wFluteIcon", checked((byte)(treasureObject.Parameter - 0x0a)));
                    if (_saveData is { } save)
                        save.WriteField(state, (byte)(save.ReadField(state) | 0x80));
                }
                GiveTreasure(treasureObject);
            }
            return;
        }

        if (treasureObject.TreasureId is >= 0x60 and < 0x68)
        {
            // the debug toggle explicitly edits upgrade state; the original
            // loseTreasure_helper deliberately leaves this byte alone.
            _runtimeState.SetField("wUpgradesObtained",
                (byte)(_runtimeState.ReadField("wUpgradesObtained") &
                    ~(1 << (treasureObject.TreasureId & 7))));
            ClearTreasureFlag(treasureObject.TreasureId);
            NotifyChanged();
            return;
        }
        _ = LoseTreasure(treasureObject.TreasureId);
    }

    /// <summary>
    /// Clears the obtained bit and first matching slot while preserving variables such as wTradeItem and
    /// wSwordLevel.
    /// </summary>
    internal bool LoseTreasure(int treasure)
    {
        using (_saveData.BeginMutation())
        {
            if (!LoseTreasureCore(treasure)) return false;
            NotifyChanged();
            return true;
        }
    }

    private bool LoseTreasureCore(int treasure)
    {
        if (treasure is < 0 or >= 0x80)
            return false;
        int slot = treasure is > 0 and < NumInventoryItems ? FindInventoryItem(treasure) : -1;
        bool obtained = (_obtainedTreasureFlags[treasure >> 3] & (1 << (treasure & 7))) != 0;
        if (!obtained && slot < 0)
            return false;

        ClearTreasureFlag(treasure);
        // loseTreasure_helper leaves related variables and wUpgradesObtained intact.
        if (slot >= 0) SetInventorySlot(slot, TreasureId.None);
        return true;
    }

    /// <summary>Overrides the TREASURE_RING placeholder $ff in var34 before ordinary treasure dispatch.</summary>
    internal void GiveUnappraisedRing(int ring)
    {
        if (ring is < 0 or >= 0x40)
            throw new ArgumentOutOfRangeException(nameof(ring));
        GiveTreasure(TreasureId.Ring, ring);
    }

    internal bool TryConsumeSlate()
    {
        if (Slates == 0) return false;
        SetVariable(TreasureVariable.Slates, Slates - 1);
        NotifyChanged();
        return true;
    }

    internal bool ConsumeGashaSeed()
    {
        int count = FromBcd(GashaSeeds);
        if (count == 0)
            return false;
        GashaSeeds = ToBcd(count - 1);
        NotifyChanged();
        return true;
    }

    /// <summary>Subtracts one packed BCD bomb only after successful ITEM_BOMB allocation.</summary>
    internal bool TryConsumeBomb()
    {
        int count = FromBcd(Bombs);
        if (count == 0)
            return false;
        Bombs = ToBcd(count - 1);
        NotifyChanged();
        return true;
    }

    // decNumBombchus runs in the physical child's state-zero handler.
    internal bool TryConsumeBombchu()
    {
        int count = FromBcd(Bombchus);
        if (count == 0) return false;
        Bombchus = ToBcd(count - 1);
        NotifyChanged();
        return true;
    }

    /// <summary>
    /// Writes wNumMysterySeeds without clearing ownership, including before Ambi's guard grants parameter
    /// $00.
    /// </summary>
    internal void SetMysterySeedsFromScript(int value)
    {
        if (value is < 0 or > byte.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(value));
        MysterySeeds = value;
        NotifyChanged();
    }
    internal void SetScentSeedsFromScript(int value)
    {
        if(value<0||value>0x99||(value&15)>9) throw new ArgumentOutOfRangeException(nameof(value));
        ScentSeeds=value; NotifyChanged();
    }

    /// <summary>Tokay trading subtracts packed BCD seeds and preserves ownership at zero.</summary>
    internal bool TryConsumeSeedsFromScript(int treasure, int amount)
    {
        if (amount < 0)
            throw new ArgumentOutOfRangeException(nameof(amount));
        int current = treasure switch
        {
            TreasureId.EmberSeeds => EmberSeeds,
            TreasureId.ScentSeeds => ScentSeeds,
            TreasureId.MysterySeeds => MysterySeeds,
            _ => throw new ArgumentOutOfRangeException(
                nameof(treasure), $"Treasure ${treasure:x2} is not a seed count.")
        };
        int count = FromBcd(current);
        if (count < amount)
            return false;
        int next = ToBcd(count - amount);
        if (treasure == TreasureId.EmberSeeds)
            EmberSeeds = next;
        else if (treasure == TreasureId.ScentSeeds)
            ScentSeeds = next;
        else
            MysterySeeds = next;
        NotifyChanged();
        return true;
    }

    /// <summary>
    /// Restores Mystery Seeds and refills owned types. The level decrement offsets the stolen satchel
    /// pickup's increment.
    /// </summary>
    internal void PrepareReturnedTokaySeedSatchel()
    {
        using (_saveData.BeginMutation())
        {
            GiveTreasureCore(TreasureId.MysterySeeds, 0x99);
            for (int treasure = TreasureId.EmberSeeds;
                 treasure <= 0x24;
                 treasure++)
            {
                if (HasTreasure(treasure))
                    GiveTreasureCore(treasure, 0x99);
            }
            SeedSatchelLevel = Math.Max(0, SeedSatchelLevel - 1);
            NotifyChanged();
        }
    }

    /// <summary>Adds packed BCD $20 to wMaxBombs and refills wNumBombs.</summary>
    internal void IncreaseBombCapacityAndRefill()
    {
        int upgraded = (MaxBombs + 0x20) & 0xff;
        MaxBombs = upgraded;
        Bombs = upgraded;
        NotifyChanged();
    }

    // scriptHelp.bombUpgradeFairy_giveBombUpgrade writes packed BCD capacity
    // before giveTreasure adds/clamps the bomb count and restores ownership.
    internal void ApplyFairyBombCapacityUpgrade(int capacity)
    {
        MaxBombs = capacity;
        GiveTreasureCore(TreasureId.Bombs, capacity);
        NotifyChanged();
    }

    internal void ConfiscateBombs()
    {
        // the helper writes $01, then calls the ordinary packed-BCD decrement.
        Bombs = 1;
        TryConsumeBomb();
    }

    internal bool ApplyFairyHealthPenalty()
    {
        if (HealthQuarters < 4) return false;
        HealthQuarters = 4;
        HealthChanged?.Invoke();
        NotifyChanged();
        return true;
    }

    /// <summary>
    /// Preserves mapleCheckLinkCanDropItem's wrong treasure indices and one-to-five rupee bug. DAA inputs
    /// stay packed BCD.
    /// </summary>
    internal bool TryTakeMapleDrop(int selectedIndex, out int actualIndex)
    {
        actualIndex = selectedIndex;
        bool changed;
        switch (selectedIndex)
        {
            case >= 5 and <= 9:
            {
                // the bug checks treasure IDs $05-$09 rather than the seed
                // treasure IDs $20-$24.
                if (!HasTreasure(selectedIndex))
                    return false;
                int value = selectedIndex switch
                {
                    5 => EmberSeeds,
                    6 => ScentSeeds,
                    7 => PegasusSeeds,
                    8 => GaleSeeds,
                    _ => MysterySeeds
                };
                int count = FromBcd(value);
                if (count < 5)
                    return false;
                int next = ToBcd(count - 5);
                switch (selectedIndex)
                {
                    case 5: EmberSeeds = next; break;
                    case 6: ScentSeeds = next; break;
                    case 7: PegasusSeeds = next; break;
                    case 8: GaleSeeds = next; break;
                    default: MysterySeeds = next; break;
                }
                changed = true;
                break;
            }

            case 10:
            {
                // $0a is TREASURE_SWITCH_HOOK in this mistaken check.
                if (!HasTreasure(TreasureId.SwitchHook))
                    return false;
                int count = FromBcd(Bombs);
                if (count < 4)
                    return false;
                Bombs = ToBcd(count - 4);
                changed = true;
                break;
            }

            case 11 or 12:
                if (HealthQuarters < 12)
                    return false;
                HealthQuarters -= 4;
                HealthChanged?.Invoke();
                actualIndex = 11;
                changed = true;
                break;

            case 13:
                if (Rupees <= 0)
                    return false;
                AddRupeesCore(-1);
                // the routine writes $0c, so Link loses one rupee but scatters
                // the five-rupee Maple item.
                actualIndex = 12;
                changed = true;
                break;

            default:
                return false;
        }

        if (changed)
            NotifyChanged();
        return changed;
    }

    internal void ApplySmogResetPenalty()
    {
        // INTERAC$33 @buttonPressed writes wLinkHealth directly: subtract4
        // only at >=$0c, without damage rings, recoil or invincibility.
        if (HealthQuarters < 0x0c) return;
        HealthQuarters -= 4;
        HealthChanged?.Invoke();
        NotifyChanged();
    }

    /// <summary>Returns true only when health decreases. Damage is in quarter hearts.</summary>
    public bool ApplyDamage(int quarters)
    {
        if (quarters <= 0 || HealthQuarters <= 0)
            return false;

        int previous = HealthQuarters;
        HealthQuarters = Math.Max(0, HealthQuarters - quarters);
        if (previous == HealthQuarters)
            return false;

        // linkApplyDamage consumes TREASURE_POTION $2f at zero health before
        // wLinkDeathTrigger is armed. The potion is not an inventory slot
        // item, so loseTreasure clears only its obtained flag.
        if (HealthQuarters == 0 &&
            HasTreasure(TreasureId.Potion))
        {
            HealthQuarters = MaxHealthQuarters;
            ClearTreasureFlag(TreasureId.Potion);
        }

        HealthChanged?.Invoke();
        NotifyChanged();
        return true;
    }

    /// <summary>Restores quarter hearts up to the current maximum.</summary>
    public bool Heal(int quarters)
    {
        if (quarters <= 0)
            return false;

        int previous = HealthQuarters;
        HealthQuarters = Math.Min(MaxHealthQuarters, HealthQuarters + quarters);
        if (previous == HealthQuarters)
        {
            if (previous == MaxHealthQuarters)
                FullHealthRefillAttempted?.Invoke();
            return false;
        }

        HealthChanged?.Invoke();
        NotifyChanged();
        return true;
    }

    public void RefillHealth()
    {
        if (HealthQuarters == MaxHealthQuarters)
            return;

        HealthQuarters = MaxHealthQuarters;
        HealthChanged?.Invoke();
        NotifyChanged();
    }

    // both games' scriptHelp.oldMan_takeRupees accept a partial payment.
    // Only an empty wallet takes the broke branch.
    internal bool TryTakeRupeesUpTo(int amount)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(amount);
        if (Rupees == 0) return false;
        AddRupees(-amount);
        return true;
    }

    internal void SpendOreChunks(int amount)
    {
        if (amount < 0 || amount > OreChunks) throw new ArgumentOutOfRangeException(nameof(amount));
        if (amount == 0) return;
        SetVariable(TreasureVariable.OreChunks, OreChunks - amount);
        NotifyChanged();
    }

    public void AddRupees(int amount)
    {
        using (_saveData.BeginMutation())
        {
            if (!AddRupeesCore(amount)) return;
            _saveData.CommitInventoryChange();
        }
        Changed?.Invoke();
    }

    private bool AddRupeesCore(int amount)
    {
        bool totalChanged = amount > 0 && RecordCollectedRupees(amount);
        int previous = Rupees;
        long result = (long)Rupees + amount;
        Rupees = (int)Math.Clamp(result, 0, 999);
        if (result > 999)
        {
            // giveTreasure mode $0e requests SND_RUPEE when its BCD addition
            // exceeds $0999, including when the displayed count is already full.
            RupeeCapExceeded?.Invoke();
        }
        if (previous == Rupees)
            return totalChanged;

        RupeesChanged?.Invoke();
        return true;
    }

    internal void RecordEnemyKill()
    {
        using (_saveData.BeginMutation())
        {
            // enemyDie stops only the lifetime Slayer counter after its award flag
            // is set. Maple, every planted Gasha spot, and Gasha maturity continue
            // advancing for every counted enemy death.
            if (_saveData.HasGlobalFlag(GlobalFlag.Flag1000EnemiesKilled) != true)
            {
                TotalEnemiesKilled = Math.Min(0xffff, TotalEnemiesKilled + 1);
                if (TotalEnemiesKilled >= 1000)
                    _saveData.SetGlobalFlag(GlobalFlag.Flag1000EnemiesKilled);
            }
            int maple = _saveData.ReadField("wMapleKillCounter");
            _saveData.WriteField(
                "wMapleKillCounter", (byte)Math.Min(0xff, maple + 1));

            int credits = RingEffects.GashaKillCredits(this);
            for (int spot = 0; spot < GashaSpotCount; spot++)
            {
                int count = _saveData.ReadField("wGashaSpotKillCounters", spot);
                _saveData.WriteField("wGashaSpotKillCounters", (byte)Math.Min(0xff, count + credits), spot);
            }
            _saveData.AddGashaMaturity(3);
            _saveData.CommitInventoryChange();
        }
        Changed?.Invoke();
    }

    private bool RecordCollectedRupees(int amount)
    {
        if (_saveData.HasGlobalFlag(GlobalFlag.Flag10000RupeesCollected) == true)
            return false;
        long total = (long)TotalRupeesCollected + amount;
        if (total >= 10000)
        {
            // clean-US addDecimalToHlRef writes $63 to BOTH bytes on carry
            // (not $99 as its source comment claims), leaving packed BCD $6363.
            // The award flag then prevents further lifetime-counter changes.
            TotalRupeesCollected = 6363;
            _saveData.SetGlobalFlag(GlobalFlag.Flag10000RupeesCollected);
        }
        else
        {
            TotalRupeesCollected = (int)total;
        }
        return true;
    }

    private int ReadWord(string field) => _saveData.ReadField(field) | _saveData.ReadField(field, 1) << 8;

    private void WriteWord(string field, int value)
    {
        _saveData.WriteField(field, (byte)value);
        _saveData.WriteField(field, (byte)(value >> 8), 1);
    }

    private void NotifyChanged()
    {
        _saveData.CommitInventoryChange();
        Changed?.Invoke();
    }

    internal void AssignAnimalCompanion(int companion)
    {
        if (companion is < 0x0b or > 0x0d)
            throw new ArgumentOutOfRangeException(nameof(companion));
        SetVariable(TreasureVariable.AnimalCompanion, companion);
        NotifyChanged();
    }

    internal void GiveTreasure(int treasure, int parameter)
    {
        using (_saveData.BeginMutation())
        {
            if (_treasures.TryGetRemovedItems(treasure, out TreasureRemovalRecord removed))
            {
                LoseTreasureCore(removed.First);
                LoseTreasureCore(removed.Second);
            }
            GiveTreasureCore(treasure, parameter);
            // the source invokes @giveTreasure once for the extra item;
            // it does not recursively apply @extraItemsToAddTable.
            if (_treasures.TryGetExtraItem(treasure, out var extra))
                GiveTreasureCore(extra.TreasureId, extra.Parameter);
            NotifyChanged();
        }
    }

    /// <summary>Mirrors scriptHelp.interaction6b_refillBombs.</summary>
    internal void RefillBombs()
    {
        using (_saveData.BeginMutation())
        {
            Bombs = MaxBombs;
            NotifyChanged();
        }
    }

    private void GiveTreasureCore(int treasure, int parameter)
    {
        int maturity = _treasures.GetGashaMaturityGain(treasure, parameter);
        if (maturity != 0)
            _saveData.AddGashaMaturity(maturity);
        if (treasure == TreasureId.RingBox && RingBoxLevel == 0)
        {
            _ringBoxContents.Fill(0xff);
            ActiveRing = 0xff;
        }
        AddTreasureToInventory(treasure);
        SetTreasureFlag(treasure);

        BehaviourRecord behaviour = _treasures.GetBehaviour(treasure);
        ApplyParameter(behaviour, parameter);
    }

    private void ApplyParameter(BehaviourRecord behaviour, int parameter)
    {
        TreasureVariable variable = behaviour.Variable;
        switch (behaviour.Mode)
        {
            case CollectionMode.None:
                return;
            case CollectionMode.SetBit:
                SetBitVariable(variable, parameter);
                return;
            case CollectionMode.Increment:
                SetVariable(variable, GetVariable(variable) + 1);
                return;
            case CollectionMode.IncrementBcd:
                SetVariable(variable, AddBcd(GetVariable(variable), 1));
                return;
            case CollectionMode.AddBcd:
                SetVariable(variable, AddBcd(GetVariable(variable), parameter));
                return;
            case CollectionMode.Set:
                SetVariable(variable, parameter);
                return;
            case CollectionMode.SetDungeonBit:
            {
                int dungeon = GetCurrentDungeonIndex();
                if (dungeon >= 0)
                    SetBitVariable(variable, dungeon);
                return;
            }
            case CollectionMode.IncrementDungeonKey:
            {
                int dungeon = GetCurrentDungeonIndex();
                if (dungeon >= 0)
                    _dungeonSmallKeys[dungeon]++;
                return;
            }
            case CollectionMode.SetMinimum:
                if (GetVariable(variable) < parameter)
                    SetVariable(variable, parameter);
                return;
            case CollectionMode.AddUnappraisedRing:
                AddUnappraisedRing(parameter);
                return;
            case CollectionMode.Add:
                SetVariable(variable, GetVariable(variable) + parameter);
                return;
            case CollectionMode.SetUpgradeBit:
                _runtimeState.SetField("wUpgradesObtained",
                    (byte)(_runtimeState.ReadField("wUpgradesObtained") |
                        (1 << (parameter & 7))));
                return;
            case CollectionMode.AddCapped:
                AddCapped(variable, parameter, bcd: false);
                return;
            case CollectionMode.AddBcdCapped:
                AddCapped(variable, parameter, bcd: true);
                return;
            case CollectionMode.AddRupees:
                int amount = _treasures.RupeeValue(parameter);
                if (variable == TreasureVariable.Rupees) AddRupeesCore(amount);
                else
                {
                    int total = OreChunks + amount;
                    SetVariable(TreasureVariable.OreChunks, Math.Min(999, total));
                    if (total > 999) RupeeCapExceeded?.Invoke();
                }
                return;
            case CollectionMode.AddSeeds:
                SetVariable(variable, Math.Min(
                    AddBcd(GetVariable(variable), parameter),
                    _treasures.SeedSatchelCapacity(SeedSatchelLevel)));
                return;
            default:
                throw new InvalidOperationException(
                    $"Treasure ${behaviour.TreasureId:x2} has unsupported mode ${behaviour.RawMode:x2}.");
        }
    }

    private void AddCapped(
        TreasureVariable variable,
        int parameter,
        bool bcd)
    {
        int value = bcd ? AddBcd(GetVariable(variable), parameter) : GetVariable(variable) + parameter;
        int cap = variable switch
        {
            TreasureVariable.LinkHealth => MaxHealthQuarters,
            TreasureVariable.Bombs => MaxBombs,
            _ => 0xff
        };
        int previous = GetVariable(variable);
        SetVariable(variable, Math.Min(value, cap));
        if (variable == TreasureVariable.LinkHealth)
        {
            if (previous != HealthQuarters)
                HealthChanged?.Invoke();
            else if (previous == cap && parameter > 0)
                FullHealthRefillAttempted?.Invoke();
        }
    }

    private void AddTreasureToInventory(int treasure)
    {
        if (treasure < 0 || treasure >= NumInventoryItems)
            return;

        int item = treasure;
        int existing = FindInventoryItem(item);
        if (existing >= 0)
        {
            SetInventorySlot(existing, item);
            return;
        }

        int empty = FindInventoryItem(TreasureId.None);
        if (empty >= 0)
        {
            SetInventorySlot(empty, item);
            // treasureAndDrops.s:addTreasureToInventory handles a newly
            // awarded Biggoron sword in either button by moving the other
            // button's old item to the first available slot.
            if (item == TreasureId.BiggoronSword && empty < 2)
            {
                int other = empty ^ 1;
                int displaced = GetInventorySlot(other);
                SetInventorySlot(other, item);
                if (displaced != TreasureId.None)
                    AddTreasureToInventory(displaced);
            }
        }
    }

    private int FindInventoryItem(int item)
    {
        for (int slot = 0; slot < InventoryCapacity + 2; slot++)
        {
            if (GetInventorySlot(slot) == item)
                return slot;
        }
        return -1;
    }

    private int GetInventorySlot(int slot) => slot switch
    {
        0 => EquippedB,
        1 => EquippedA,
        _ => _inventoryStorage[slot - 2]
    };

    private void SetInventorySlot(int slot, int item)
    {
        if (slot == 0)
            EquippedB = item;
        else if (slot == 1)
            EquippedA = item;
        else
            _inventoryStorage[slot - 2] = (byte)item;
    }

    private void EquipButton(int item, bool isA)
    {
        int slot = FindInventoryItem(item);
        if (slot < 0)
            return;

        int buttonSlot = isA ? 1 : 0;
        int oldButtonItem = GetInventorySlot(buttonSlot);
        SetInventorySlot(buttonSlot, item);
        SetInventorySlot(slot, oldButtonItem);
        NotifyChanged();
    }

    private void SetTreasureFlag(int treasure)
    {
        if (treasure < 0 || treasure >= 0x80)
            return;
        _obtainedTreasureFlags[treasure >> 3] |= (byte)(1 << (treasure & 7));
    }

    private void ClearTreasureFlag(int treasure)
    {
        if (treasure < 0 || treasure >= 0x80)
            return;
        _obtainedTreasureFlags[treasure >> 3] &=
            (byte)~(1 << (treasure & 7));
    }

    private void SetBitVariable(TreasureVariable variable, int bit)
    {
        byte mask = (byte)(1 << (bit & 7));
        switch (variable)
        {
            case TreasureVariable.DungeonBossKeys:
                SetIndexedBit(_dungeonBossKeys, bit, mask);
                break;
            case TreasureVariable.DungeonCompasses:
                SetIndexedBit(_dungeonCompasses, bit, mask);
                break;
            case TreasureVariable.DungeonMaps:
                SetIndexedBit(_dungeonMaps, bit, mask);
                break;
            default:
                SetVariable(variable, GetVariable(variable) | mask);
                break;
        }
    }

    private int GetCurrentDungeonIndex()
    {
        int dungeon = _currentDungeonIndex();
        return dungeon is >= 0 and < 16 ? dungeon : -1;
    }

    private static void SetIndexedBit(Span<byte> values, int bit, byte mask)
    {
        if (bit is < 0 || bit >= values.Length * 8)
            return;
        values[bit >> 3] |= mask;
    }

    private static bool HasDungeonBit(ReadOnlySpan<byte> values, int dungeon) =>
        dungeon >= 0 && dungeon < values.Length * 8 &&
        (values[dungeon >> 3] & (1 << (dungeon & 7))) != 0;

    private int GetVariable(TreasureVariable variable) => variable switch
    {
        TreasureVariable.ShortSecretIndex => _saveData.ReadField("wShortSecretIndex"),
        TreasureVariable.DummyC608 => _saveData.ReadField("wc608"),
        TreasureVariable.AnimalCompanion => AnimalCompanion,
        TreasureVariable.RememberedCompanionId => RememberedCompanionId,
        TreasureVariable.Bombchus => Bombchus,
        TreasureVariable.LinkHealth => HealthQuarters,
        TreasureVariable.LinkMaxHealth => MaxHealthQuarters,
        TreasureVariable.HeartPieces => HeartPieces,
        TreasureVariable.Rupees => Rupees,
        TreasureVariable.ShieldLevel => ShieldLevel,
        TreasureVariable.Bombs => Bombs,
        TreasureVariable.SwordLevel => SwordLevel,
        TreasureVariable.SeedSatchelLevel => SeedSatchelLevel,
        TreasureVariable.SwitchHookLevel => SwitchHookLevel,
        TreasureVariable.SelectedHarpSong => SelectedHarpSong,
        TreasureVariable.BraceletLevel => BraceletLevel,
        TreasureVariable.EmberSeeds => EmberSeeds,
        TreasureVariable.ScentSeeds => ScentSeeds,
        TreasureVariable.PegasusSeeds => PegasusSeeds,
        TreasureVariable.GaleSeeds => GaleSeeds,
        TreasureVariable.MysterySeeds => MysterySeeds,
        TreasureVariable.GashaSeeds => GashaSeeds,
        TreasureVariable.EssencesObtained => Essences,
        TreasureVariable.TradeItem => TradeItem,
        TreasureVariable.TuniNutState => TuniNutState,
        TreasureVariable.Slates => Slates,
        TreasureVariable.RingBoxLevel => RingBoxLevel,
        TreasureVariable.ObtainedSeasons => ObtainedSeasons,
        TreasureVariable.BoomerangLevel => BoomerangLevel,
        TreasureVariable.MagnetGlovePolarity => MagnetGlovePolarity,
        TreasureVariable.SlingshotLevel => SlingshotLevel,
        TreasureVariable.FeatherLevel => FeatherLevel,
        TreasureVariable.OreChunks => OreChunks,
        TreasureVariable.PirateBellState => PirateBellState,
        TreasureVariable.SatchelSelectedSeeds => _saveData.ReadField("wSatchelSelectedSeeds"),
        TreasureVariable.ShooterSelectedSeeds => _saveData.ReadField("wShooterSelectedSeeds"),
        TreasureVariable.SlingshotSelectedSeeds => SlingshotSelectedSeeds,
        _ => throw new InvalidOperationException(
            $"Treasure WRAM variable {variable} is not a scalar binding.")
    };

    internal void SetRestorationItemState(TreasureVariable variable, int value)
    {
        if (variable is not (TreasureVariable.TuniNutState or TreasureVariable.TradeItem))
            throw new ArgumentOutOfRangeException(nameof(variable));
        SetVariable(variable, value);
        NotifyChanged();
    }

    private void SetVariable(TreasureVariable variable, int value)
    {
        int byteValue = value & 0xff;
        switch (variable)
        {
            case TreasureVariable.ShortSecretIndex:
                _saveData.WriteField("wShortSecretIndex", (byte)byteValue);
                break;
            case TreasureVariable.DummyC608:
                _saveData.WriteField("wc608", (byte)byteValue);
                break;
            case TreasureVariable.AnimalCompanion:
                AnimalCompanion = byteValue;
                break;
            case TreasureVariable.RememberedCompanionId:
                RememberedCompanionId = byteValue;
                break;
            case TreasureVariable.Bombchus:
                Bombchus = byteValue;
                break;
            case TreasureVariable.LinkHealth:
                HealthQuarters = Math.Min(value, MaxHealthQuarters);
                HealthChanged?.Invoke();
                break;
            case TreasureVariable.LinkMaxHealth:
                MaxHealthQuarters = byteValue;
                HealthQuarters = Math.Min(HealthQuarters, MaxHealthQuarters);
                HealthChanged?.Invoke();
                break;
            case TreasureVariable.HeartPieces:
                HeartPieces = byteValue;
                break;
            case TreasureVariable.Rupees:
                AddRupeesCore(value - Rupees);
                break;
            case TreasureVariable.ShieldLevel:
                ShieldLevel = byteValue;
                break;
            case TreasureVariable.Bombs:
                Bombs = Math.Min(value, MaxBombs);
                break;
            case TreasureVariable.SwordLevel:
                SwordLevel = byteValue;
                break;
            case TreasureVariable.SeedSatchelLevel:
                SeedSatchelLevel = byteValue;
                break;
            case TreasureVariable.SwitchHookLevel:
                SwitchHookLevel = byteValue;
                break;
            case TreasureVariable.SelectedHarpSong:
                SelectedHarpSong = byteValue;
                break;
            case TreasureVariable.BraceletLevel:
                BraceletLevel = byteValue;
                break;
            case TreasureVariable.EmberSeeds:
                EmberSeeds = byteValue;
                break;
            case TreasureVariable.ScentSeeds:
                ScentSeeds = byteValue;
                break;
            case TreasureVariable.PegasusSeeds:
                PegasusSeeds = byteValue;
                break;
            case TreasureVariable.GaleSeeds:
                GaleSeeds = byteValue;
                break;
            case TreasureVariable.MysterySeeds:
                MysterySeeds = byteValue;
                break;
            case TreasureVariable.GashaSeeds:
                GashaSeeds = byteValue;
                break;
            case TreasureVariable.EssencesObtained:
                Essences = byteValue;
                break;
            case TreasureVariable.TradeItem:
                TradeItem = byteValue;
                break;
            case TreasureVariable.TuniNutState:
                TuniNutState = byteValue;
                break;
            case TreasureVariable.Slates:
                Slates = byteValue;
                break;
            case TreasureVariable.RingBoxLevel:
                RingBoxLevel = byteValue;
                break;
            case TreasureVariable.ObtainedSeasons:
                ObtainedSeasons = byteValue;
                break;
            case TreasureVariable.BoomerangLevel:
                _saveData.WriteField("wBoomerangLevel", (byte)byteValue);
                break;
            case TreasureVariable.FeatherLevel:
                _saveData.WriteField("wFeatherLevel", (byte)byteValue);
                break;
            case TreasureVariable.SlingshotLevel:
                SlingshotLevel = byteValue;
                break;
            case TreasureVariable.MagnetGlovePolarity:
                MagnetGlovePolarity = byteValue;
                break;
            case TreasureVariable.OreChunks:
                WriteWord("wNumOreChunks", ToBcdWord(Math.Clamp(value, 0, 999)));
                break;
            case TreasureVariable.PirateBellState:
                _saveData.WriteField("wPirateBellState", (byte)byteValue);
                break;
            case TreasureVariable.SlingshotSelectedSeeds:
                if (_runtimeState.Game != OracleGame.Seasons)
                    throw new NotSupportedException("Slingshot seed selection requires Seasons.");
                _saveData.WriteField("wShooterSelectedSeeds", (byte)byteValue);

                break;
            default:
                throw new InvalidOperationException(
                    $"Treasure WRAM variable {variable} is not a writable scalar binding.");
        }

    }

    private void AddUnappraisedRing(int parameter)
    {
        int count = RealignUnappraisedRings();
        if (count >= UnappraisedRingCapacity)
        {
            var duplicates = new int[UnappraisedRingCapacity];
            foreach (byte ring in _unappraisedRings)
                duplicates[ring & 0x3f]++;

            int mostDuplicatedRing = 0;
            int mostDuplicates = 0;
            for (int ring = 0; ring < duplicates.Length; ring++)
            {
                // the original updates on ties, choosing the highest ring ID.
                if (duplicates[ring] >= mostDuplicates)
                {
                    mostDuplicates = duplicates[ring];
                    mostDuplicatedRing = ring;
                }
            }

            byte duplicate = (byte)(mostDuplicatedRing | 0x40);
            for (int index = _unappraisedRings.Length - 1; index >= 0; index--)
            {
                if (_unappraisedRings[index] != duplicate)
                    continue;
                _unappraisedRings[index] = 0xff;
                break;
            }
            count = RealignUnappraisedRings();
        }

        _unappraisedRings[count] = (byte)(parameter | 0x40);
        RealignUnappraisedRings();
    }

    private int RealignUnappraisedRings()
    {
        int write = 0;
        for (int read = 0; read < _unappraisedRings.Length; read++)
        {
            byte ring = _unappraisedRings[read];
            if (ring == 0xff)
                continue;
            _unappraisedRings[write++] = ring;
        }
        _unappraisedRings[write..].Fill(0xff);
        _unappraisedRingCountBcd = (byte)ToBcd(write);
        return write;
    }

    private int CountUnappraisedRings()
    {
        int count = 0;
        foreach (byte ring in _unappraisedRings)
        {
            if (ring != 0xff)
                count++;
        }
        return count;
    }

    private void SetSelectedSeeds(string field, int seeds)
    {
        int selected = Math.Clamp(seeds, 0, 4);
        if (!_saveData.WriteField(field, (byte)selected)) return;
        NotifyChanged();
    }

    private static int AddBcd(int current, int add)
    {
        int value = FromBcd(current) + FromBcd(add);
        return ToBcd(Math.Min(value, 99));
    }

    private static int FromBcd(int value) => (value >> 4) * 10 + (value & 0x0f);
    private static int ToBcd(int value) => value / 10 % 10 << 4 | value % 10;
    private static int FromBcdWord(int value) =>
        FromBcd(value & 0xff) + FromBcd(value >> 8 & 0xff) * 100;
    private static int ToBcdWord(int value) =>
        ToBcd(value % 100) | ToBcd(value / 100) << 8;
}

/// <summary>Selects how a treasure parameter changes its target, including packed BCD and dungeon operations.</summary>
public enum CollectionMode
{
    None = 0x0,
    SetBit = 0x1,
    Increment = 0x2,
    IncrementBcd = 0x3,
    AddBcd = 0x4,
    Set = 0x5,
    SetDungeonBit = 0x6,
    IncrementDungeonKey = 0x7,
    SetMinimum = 0x8,
    AddUnappraisedRing = 0x9,
    Add = 0xa,
    SetUpgradeBit = 0xb,
    AddCapped = 0xc,
    AddBcdCapped = 0xd,
    AddRupees = 0xe,
    AddSeeds = 0xf
}

internal readonly record struct RingAppraisalResult(int Ring, bool Duplicate, int Refund);

/// <summary>Identifies the save field targeted by a treasure behavior.</summary>
public enum TreasureVariable
{
    ShortSecretIndex,
    DummyC608,
    AnimalCompanion,
    RememberedCompanionId,
    Bombchus,
    LinkHealth,
    LinkMaxHealth,
    HeartPieces,
    Rupees,
    ShieldLevel,
    Bombs,
    SwordLevel,
    SeedSatchelLevel,
    SwitchHookLevel,
    SelectedHarpSong,
    BraceletLevel,
    EmberSeeds,
    ScentSeeds,
    PegasusSeeds,
    GaleSeeds,
    MysterySeeds,
    GashaSeeds,
    EssencesObtained,
    TradeItem,
    TuniNutState,
    Slates,
    RingBoxLevel,
    UnappraisedRings,
    DungeonSmallKeys,
    DungeonBossKeys,
    DungeonCompasses,
    DungeonMaps,
    ObtainedSeasons,
    BoomerangLevel,
    MagnetGlovePolarity,
    OreChunks,
    PirateBellState,
    SlingshotLevel,
    FeatherLevel,
    SatchelSelectedSeeds,
    ShooterSelectedSeeds,
    SlingshotSelectedSeeds
}
