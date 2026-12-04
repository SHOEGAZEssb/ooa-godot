namespace Oracle.Core;

public sealed partial class LogicalRoomWalk
{
    private static readonly SceneProgram GashaHarvestProgram = new(
        new(SceneOp.ShowText, Value: 0x3901),
        new(SceneOp.ApplyEffect, Value: 1, Effect: SceneEffect.GrantTreasure),
        new(SceneOp.ShowText, Value: 0x3904),
        new(SceneOp.ApplyEffect, Effect: SceneEffect.StartRoomTileSequence),
        new(SceneOp.WaitFrames, Value: 79),
        new(SceneOp.End));

    private GashaHarvestRules? _gashaHarvestRules;
    private ActorMotion? _gashaHarvestMotion;
    private OracleRandom? _gashaHarvestRandom;
    private NativeTextbox? _gashaNutPickupText;
    private IReadOnlyDictionary<ushort, NativeTextbox>? _gashaRewardTexts;
    private GashaPrize? _gashaAward;
    private int _gashaShownRupees, _gashaShownHealth;
    private IReadOnlyList<NativeTextbox>? _gashaHeartTexts;
    private HeartPieceAwardTiming? _gashaHeartTiming;
    private NativeTextbox? _gashaHarvestText;
    private GashaNutFlight? _gashaFlight;
    private SceneScript? _gashaHarvestScene;
    private bool _firstGashaHarvestDone;
    private int _gashaShrinkAge = -1;
    private WalkingPosition _gashaShrinkOrigin;
    private byte _gashaShrinkVariant;

    public UnappraisedRings Rings { get; } = new();
    public NativeTextbox? GashaHarvestText => _gashaHarvestText;
    public (WalkingPosition Origin, byte Variant, int Age)? GashaTreeShrink => _gashaShrinkAge < 0
        ? null : (_gashaShrinkOrigin, _gashaShrinkVariant, _gashaShrinkAge);
    public int HudRupees => _gashaAward is null ? Rupees : _gashaShownRupees;
    public int HudHealth => _gashaAward is null ? Vitality.Health : _gashaShownHealth;
    public byte? HeldGashaPrize => _gashaShrinkAge < 0 && _gashaAward is { } prize
        ? (byte)prize.Kind : null;
    public bool HoldingGashaRing => HeldGashaPrize is >= 1 and <= 5;
    public (WalkingPosition Position, short Z)? FlyingGashaNut => _gashaFlight is { Launched: true } flight && _gashaHarvestScene is null
        ? (flight.Position, flight.Z) : null;

    private bool GashaHarvestLocks => _gashaFlight?.Launched == true;

    /// <summary>Enable the native first-harvest reward and the two associated messages.</summary>
    public void EnableGashaHarvest(GashaHarvestRules rules, ActorMotion motion, OracleRandom random,
        NativeTextbox pickup, IReadOnlyDictionary<ushort, NativeTextbox> rewards,
        IReadOnlyList<NativeTextbox>? heartTexts = null, HeartPieceAwardTiming? heartTiming = null)
    {
        if (!rewards.ContainsKey(0x3904))
            throw new InvalidDataException("A Gasha reward needs the ring message.");
        (_gashaHarvestRules, _gashaHarvestMotion, _gashaHarvestRandom, _gashaNutPickupText, _gashaRewardTexts) =
            (rules, motion, random, pickup, rewards);
        (_gashaHeartTexts, _gashaHeartTiming) = (heartTexts, heartTiming);
    }

    /// <summary>Restore the reward history when opening a saved or diagnostic visit.</summary>
    public void RestoreGashaRewardState(bool harvested, ushort maturity, bool heartAwarded = false)
    {
        if (_frame != 0)
            throw new InvalidOperationException("Gasha reward state must be restored before gameplay.");
        _firstGashaHarvestDone = harvested;
        _gashaGrowth.RestoreRewardState(maturity, heartAwarded);
    }

    private bool CanHarvestAgain => _gashaHarvestRules?.Prizes is not null && _gashaRewardTexts?.Count == 6 &&
        _gashaHeartTexts?.Count == 4 && _gashaHeartTiming is not null;

    private void StrikeGashaNut(SwordBlade blade)
    {
        if (_gashaHarvestRules is null || _firstGashaHarvestDone && !CanHarvestAgain ||
            _gashaFlight is not null || FeatherElevation is < 0 ||
            Swimming != FlipperStage.Dry)
            return;
        foreach (var nut in _gashaNuts)
        {
            if (!blade.HitsActor(nut.Position, 4, 4))
                continue;
            _gashaFlight = new(nut);
            return;
        }
    }

    private bool TickGashaHarvest(byte pressed, int frame)
    {
        if (_gashaFlight is not { } flight)
            return false;

        if (_gashaHarvestScene is null)
        {
            var collected = flight.Tick(_gashaHarvestMotion!, Position);
            if (!flight.Launched)
                return false;
            _gashaNuts.Remove(flight.Nut);
            if (collected)
            {
                _loot.PartSlots.Release(flight.Nut.PartSlot);
                _gashaHarvestScene = new(GashaHarvestProgram, ApplyGashaHarvestEffect);
            }
        }

        ControlsLocked = true;
        PoseAngle = 0xff;
        if (_gashaHarvestText is { } dialogue)
        {
            dialogue.Tick((pressed & 3) != 0, (pressed & 0xf0) != 0, frame);
            if (dialogue.IsOpen && _gashaAward is { Kind: GashaPrizeKind.HeartPiece } && _gashaHeartTiming is { } timing)
                _heartPieces.Advance(dialogue.PublicationIndex, timing, Vitality);
            if (!dialogue.IsOpen)
            {
                _gashaHarvestText = null;
                _gashaHarvestScene!.CloseText();
            }
            AdvanceGashaHud(frame);
            return true;
        }
        // The native tree does not start to disappear until the counters have caught up.
        if (_gashaAward is not null && _gashaShrinkAge < 0 &&
            (_gashaShownRupees != Rupees || _gashaShownHealth != Vitality.Health))
        {
            AdvanceGashaHud(frame);
            return true;
        }
        if (_gashaShrinkAge >= 0)
            _gashaShrinkAge++;
        if (_gashaHarvestScene is { } scene)
        {
            scene.Tick(SceneSignal.None, Position);
            if (scene.Text is { } line)
            {
                // The second ShowText is a reward cue; its native line depends on the draw.
                _gashaHarvestText = line == 0x3901 ? _gashaNutPickupText!
                    : _gashaAward is { Kind: GashaPrizeKind.HeartPiece } ? _gashaHeartTexts![_heartPieces.AwardNumber - 1]
                    : _gashaRewardTexts![_gashaAward!.Value.Text];
                _gashaHarvestText.Open();
            }
            else if (scene.Complete)
            {
                RemoveHarvestedTree(flight.Nut.Plot);
                (_gashaFlight, _gashaHarvestScene, _gashaAward) = (null, null, null);
                ControlsLocked = false;
            }
        }
        AdvanceGashaHud(frame);
        return true;
    }

    private void AdvanceGashaHud(int frame)
    {
        if (_gashaAward is null)
            return;
        _gashaShownRupees += Math.Sign(Rupees - _gashaShownRupees);
        if (_gashaShownHealth > Vitality.Health)
            _gashaShownHealth--;
        else if (_gashaShownHealth < Vitality.Health && (frame & 3) == 0)
            _gashaShownHealth++;
    }

    private void ApplyGashaHarvestEffect(SceneEffect effect, byte value)
    {
        if (effect == SceneEffect.GrantTreasure && value == 1)
        {
            GrantGashaPrize();
            Sword.Tick(held: false, available: false);
        }
        else if (effect == SceneEffect.StartRoomTileSequence)
        {
            if (_gashaAward is { Kind: GashaPrizeKind.HeartPiece })
                _heartPieces.Complete(Vitality);
            _gashaShrinkAge = 0;
            var plot = _gashaFlight!.Nut.Plot;
            var spot = _roomGashaSpots.Single(spot => spot.Id == plot);
            _gashaShrinkOrigin = new((ushort)((spot.X & 0xf0) << 8), (ushort)(((spot.Y & 0xf0) - 16) << 8));
            _gashaShrinkVariant = _gashaHarvestRules!.ShrinkVariant(plot);
            foreach (var cell in GashaTreeCells(plot))
                _tiles.ReplaceLogical(cell, _tiles.ChangedTiles[cell], 0);
        }
        else
            throw new InvalidDataException("Invalid Gasha harvest effect.");
    }

    private void GrantGashaPrize()
    {
        var plot = _gashaFlight!.Nut.Plot;
        var rules = _gashaHarvestRules!;
        var random = _gashaHarvestRandom!;
        var prize = rules.Prizes?.Roll(plot, _gashaGrowth.Maturity, !_firstGashaHarvestDone,
            _gashaGrowth.HeartAwarded, random) ??
            new GashaPrize(GashaPrizeKind.RingTier3, 0x2d, rules.DrawFirstRing(random), 0x3904);
        if (_firstGashaHarvestDone)
            _gashaGrowth.Mature(-200);
        _firstGashaHarvestDone = true;
        (_gashaAward, _gashaShownRupees, _gashaShownHealth) = (prize, Rupees, Vitality.Health);

        if (prize.IsRing)
            Rings.Grant(prize.Parameter);
        else
            switch (prize.Kind)
            {
                case GashaPrizeKind.HeartPiece:
                    _gashaGrowth.AwardHeart();
                    _gashaGrowth.Mature(warps.Game == Game.Ages ? 36 : 100);
                    _heartPieces.Collect();
                    break;
                case GashaPrizeKind.Potion:
                    if (Vitality.HasPotion)
                        Vitality.Refill();
                    Vitality.HoldPotion();
                    break;
                case GashaPrizeKind.Rupees:
                    _wallet.Credit(200);
                    break;
                case GashaPrizeKind.Fairy or GashaPrizeKind.Hearts:
                    Vitality.Heal(prize.Parameter);
                    _gashaGrowth.Mature(prize.Parameter);
                    break;
                default:
                    throw new InvalidDataException("Unknown Gasha prize.");
            }
    }

    private void RemoveHarvestedTree(byte plot)
    {
        _gashaGrowth.Clear(plot);
        if (_gashaHarvestRules!.FinalSoil(plot) is { } replacement)
            foreach (var cell in GashaTreeCells(plot))
                _tiles.ReplaceLogical(cell, replacement, 0);
        _roomGashaSpots = _roomGashaSpots.Where(spot => spot.Id != plot).ToArray();
    }

    private int[] GashaTreeCells(byte plot)
    {
        var tile = _roomGashaSpots.Single(spot => spot.Id == plot).Tile;
        return tile >= 16 && (tile & 15) < 9 && _tiles.ChangedTiles.ContainsKey(tile) &&
            _tiles.ChangedTiles.ContainsKey(tile - 16) && _tiles.ChangedTiles.ContainsKey(tile + 1) &&
            _tiles.ChangedTiles.ContainsKey(tile - 15) ? [tile - 16, tile - 15, tile, tile + 1] : [];
    }
}
