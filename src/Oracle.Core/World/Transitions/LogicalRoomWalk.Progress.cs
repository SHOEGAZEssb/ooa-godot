namespace Oracle.Core;

public sealed partial class LogicalRoomWalk
{
    private bool _claimedBySession;

    internal void ClaimSession(Game game, GameplayProgress? checkpoint, RoomAudio audio)
    {
        if (warps.Game != game)
            throw new ArgumentException("The room simulation belongs to a different game.", nameof(game));
        if (_claimedBySession || _frame != 0)
            throw new InvalidOperationException("A gameplay session requires a fresh, unowned room simulation.");
        if (checkpoint is not null)
            RestoreProgress(checkpoint);
        Audio = audio;
        _claimedBySession = true;
    }

    public bool CanSaveProgress => HasStoryFlag(GameplayProgress.OpeningStoryComplete) && !ControlsLocked &&
        !InSideView && Chest?.BlocksControl != true && Vitality.Health > 0 && Vitality.PendingDamage == 0 && Vitality.Knockback == 0 &&
        !Sword.LocksMovement && !Sword.HoldingSword && _featherJump is null && _bracelet?.OwnsAction != true && !BombOwnsAction &&
        _heartPieces.AwardNumber == 0 && Swimming == FlipperStage.Dry;

    public GameplayProgress CaptureProgress()
    {
        if (!CanSaveProgress)
            throw new InvalidOperationException("The player is not available to save progress.");
        var hero = new HeroProgress(checked((ushort)Rupees), checked((byte)Vitality.Health), checked((byte)Vitality.MaxHealth),
            checked((byte)HeartPieces), checked((byte)BombStock), checked((byte)EmberSeeds), checked((byte)PegasusSeeds),
            checked((byte)GaleSeeds), checked((byte)MysterySeeds), SelectedSatchelSeed, HasFlippers, _gashaGrowth.Planted);
        return new(warps.Game, GameplayProgress.OpeningResume(warps.Game), _storyFlags.Order().ToArray(),
            _progress.Snapshot(), Inventory.Snapshot(), DungeonItems.Snapshot(), _treeGrowth.Snapshot(), hero, _gashaGrowth.Snapshot(), _firstGashaHarvestDone, Rings.Snapshot(),
            new(_gashaGrowth.Maturity, _gashaGrowth.HeartAwarded, Vitality.HasPotion), RingCollection.Snapshot(), RingBox.Snapshot(), HasMermaidSuit, _quest);
    }

    /// <summary>Restore a validated checkpoint before beginning a new room visit.</summary>
    public void RestoreProgress(GameplayProgress progress)
    {
        if (_claimedBySession || _frame != 0 || Room.Address != progress.Landing.Room || Position != progress.Landing.Position)
            throw new InvalidOperationException("Only a new session at the saved entry point can restore progress.");
        if (progress.Game != warps.Game || progress.Landing != GameplayProgress.OpeningResume(warps.Game))
            throw new InvalidDataException("The saved entry point is not supported by this game.");

        _storyFlags.UnionWith(progress.StoryFlags);
        _progress.Restore(progress.Rooms);
        Inventory.Restore(progress.Inventory);
        DungeonItems.Restore(progress.Dungeons);
        _treeGrowth.Restore(progress.Trees);
        var hero = progress.Hero;
        Vitality.RestoreHealth(hero.Health, hero.MaxHealth);
        _wallet.Load(hero.Rupees);
        _heartPieces.Load(hero.HeartPieces);
        (BombStock, EmberSeeds, PegasusSeeds, GaleSeeds, MysterySeeds) = (hero.Bombs, hero.Ember, hero.Pegasus, hero.Gale, hero.Mystery);
        (SelectedSatchelSeed, HasFlippers) = (hero.SeedChoice, hero.Flippers);
        RestoreGashaRewardState(progress.FirstGashaHarvestDone, progress.GashaRewards.Maturity, progress.GashaRewards.HeartAwarded);
        Rings.Restore(progress.Rings);
        RingCollection.Restore(progress.RingCollection);
        RingBox.Restore(progress.RingBox, RingCollection);
        HasMermaidSuit = progress.MermaidSuit;
        _quest = progress.Quest;
        Vitality.HoldPotion(progress.GashaRewards.Potion);
        RestoreGashaPlots(hero.PlantedSoil, progress.GashaKills);
        if (warps.Game == Game.Seasons)
            SceneSeason = (Season)progress.Landing.Variant;
        _presentationShown = true;
        RememberFloorEntrance();
    }
}
