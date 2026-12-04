namespace Oracle.Core;

public sealed partial class LogicalRoomWalk
{
    private static readonly SceneProgram FirstGashaHarvest = new(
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
    private NativeTextbox? _gashaRingText;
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
    public bool HoldingGashaRing => _gashaHarvestScene?.Text == 0x3904;
    public (WalkingPosition Position, short Z)? FlyingGashaNut => _gashaFlight is { Launched: true } flight && _gashaHarvestScene is null
        ? (flight.Position, flight.Z) : null;

    private bool GashaHarvestLocks => _gashaFlight?.Launched == true;

    /// <summary>Enable the native first-harvest reward and the two associated messages.</summary>
    public void EnableGashaHarvest(GashaHarvestRules rules, ActorMotion motion, OracleRandom random,
        NativeTextbox pickup, NativeTextbox ring)
        => (_gashaHarvestRules, _gashaHarvestMotion, _gashaHarvestRandom, _gashaNutPickupText, _gashaRingText) =
            (rules, motion, random, pickup, ring);

    private void StrikeGashaNut(SwordBlade blade)
    {
        if (_firstGashaHarvestDone || _gashaHarvestRules is null || _gashaFlight is not null || FeatherElevation is < 0 ||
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
                _gashaHarvestScene = new(FirstGashaHarvest, ApplyGashaHarvestEffect);
            }
        }

        ControlsLocked = true;
        PoseAngle = 0xff;
        if (_gashaHarvestText is { } dialogue)
        {
            dialogue.Tick((pressed & 3) != 0, (pressed & 0xf0) != 0, frame);
            if (!dialogue.IsOpen)
            {
                _gashaHarvestText = null;
                _gashaHarvestScene!.CloseText();
            }
            return true;
        }
        if (_gashaShrinkAge >= 0)
            _gashaShrinkAge++;
        if (_gashaHarvestScene is { } scene)
        {
            scene.Tick(SceneSignal.None, Position);
            if (scene.Text is { } line)
            {
                _gashaHarvestText = line == 0x3901 ? _gashaNutPickupText! : _gashaRingText!;
                _gashaHarvestText.Open();
            }
            else if (scene.Complete)
            {
                RemoveHarvestedTree(flight.Nut.Plot);
                (_gashaFlight, _gashaHarvestScene) = (null, null);
                ControlsLocked = false;
            }
        }
        return true;
    }

    private void ApplyGashaHarvestEffect(SceneEffect effect, byte value)
    {
        if (effect == SceneEffect.GrantTreasure && value == 1)
        {
            Rings.Grant(_gashaHarvestRules!.DrawFirstRing(_gashaHarvestRandom!));
            _firstGashaHarvestDone = true;
            Sword.Tick(held: false, available: false);
        }
        else if (effect == SceneEffect.StartRoomTileSequence)
        {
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
