using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;

namespace Oracles;

public sealed partial class ValidationRoot : GameRoot
{
    private bool _agesFixtureInitialized;
    private int _neutralInputFrames;
    private int _executedValidationCount;
    private int _skippedValidationCount;
    private int _failedValidationCount;
    private bool _continueOnFailure;
    private bool _skipRomValidation;
    private HashSet<string>? _validationFilters;
    private bool _listValidations;
    private int _validationOrdinal;
    private int _shardIndex;
    private int _shardCount = 1;
    private readonly List<ValidationScenario> _registeredValidations = [];
    private ValidationCutsceneTrace? _enterPastCommandTrace;
    private ValidationCombatEffectAudit _combatEffectAudit = null!;
    private ValidationScriptResources? _scriptResources;

    public override void _Ready()
    {
        if (OS.GetCmdlineUserArgs().Contains("--profile-startup"))
        {
            AddFixtureSound();
            BeginStartupProfile();
            return;
        }
        _listValidations = OS.GetCmdlineUserArgs().Contains("--validate-list");
        foreach (string argument in OS.GetCmdlineUserArgs())
        {
            const string prefix = "--validate-only=";
            if (argument.StartsWith(prefix, StringComparison.Ordinal))
                _validationFilters = new(argument[prefix.Length..].Split(','), StringComparer.Ordinal);
        }
        if (_listValidations)
        {
            SetProcess(false);
            RunValidation();
            return;
        }
        if (!OS.GetCmdlineUserArgs().Contains("--validate-no-script-retention"))
            _scriptResources = new ValidationScriptResources();
        ResetValidationInput();
    }

    private void AddFixtureSound()
    {
        var sound = new OracleSoundEngine { Name = "SoundEngine" };
        sound.SelectContent(new OracleSoundData(OracleAssetPack.ForGame(OracleGame.Ages)));
        AddChild(sound);
        sound.Owner = this;
    }

    private void EnsureAgesFixture()
    {
        if (_agesFixtureInitialized) return;
        AddFixtureSound();
        base._Ready();
        _agesFixtureInitialized = true;
        _combatEffectAudit = new ValidationCombatEffectAudit();
        SetProcess(false);
    }

    public override void _Input(InputEvent input)
    {
        if (_agesFixtureInitialized) base._Input(input);
    }

    public override void _Process(double delta)
    {
        if (_startupProfile is not null)
        {
            AdvanceStartupProfile(delta);
            return;
        }
        // Scene entry can retain a just-pressed input edge for the remainder
        // of that real frame. Let it expire without advancing gameplay, since
        // the suite performs many original-engine updates synchronously.
        if (AnyValidationInputJustPressed())
        {
            _neutralInputFrames = 0;
            return;
        }
        if (++_neutralInputFrames < 2)
            return;

        SetProcess(false);
        RunValidation();
    }

    private async void RunValidation()
    {
        try
        {
            _skipRomValidation = OS.GetCmdlineUserArgs().Contains("--skip-rom-validation");
            _continueOnFailure = OS.GetCmdlineUserArgs().Contains("--validate-continue-on-failure");
            _profileValidationMemory = OS.GetCmdlineUserArgs().Contains("--validate-memory-profile");
            foreach (string argument in OS.GetCmdlineUserArgs())
            {
                const string prefix = "--validate-shard=";
                if (!argument.StartsWith(prefix, StringComparison.Ordinal))
                    continue;
                string[] parts = argument[prefix.Length..].Split('/');
                if (parts.Length != 2 ||
                    !int.TryParse(parts[0], out int index) ||
                    !int.TryParse(parts[1], out int count) ||
                    count < 1 || index < 1 || index > count)
                {
                    throw new InvalidOperationException(
                        "Expected --validate-shard=INDEX/COUNT with 1 <= INDEX <= COUNT.");
                }
                _shardIndex = index - 1;
                _shardCount = count;
                FailIf(_validationFilters is not null || _listValidations,
                    "--validate-shard cannot be combined with --validate-only or --validate-list.");
            }
            FailIf(_listValidations && _validationFilters is not null,
                "--validate-list cannot be combined with --validate-only.");
            RegisterValidations();
            await RunRegisteredValidations();
            if (_listValidations)
            {
                GetTree().Quit(0);
                return;
            }
            GD.Print($"Validation finished: {_executedValidationCount} passed, " +
                $"{_skippedValidationCount} skipped, {_failedValidationCount} failed.");
            GD.Print($"VALIDATION_COMPLETE shard={_shardIndex + 1}/{_shardCount} " +
                $"executed={_executedValidationCount} skipped={_skippedValidationCount} " +
                $"registered={_validationOrdinal} failed={_failedValidationCount}");
            ReportRoomEventCleanup();
            // AudioStreamPlayer.Stop queues its native playback for the
            // AudioServer mixer/update handoff. Let those engine phases run
            // before quitting a suite that creates and tears down output.
            if (!string.IsNullOrEmpty(OS.GetEnvironment("OOA_MENU_SCREENSHOT_OUTPUT"))) EnsureAgesFixture();
            if (_agesFixtureInitialized) _scene.ProcessMode = ProcessModeEnum.Disabled;
            if (_failedValidationCount == 0)
            {
                await CaptureSaveOptionsScreens();
                await CaptureBootLoadingScreen();
                await CaptureGameSelectScreens();
            }
            // Finalize unused managed image/texture readers while Godot is
            // alive, then let it drain their deferred native references. Do
            // this once per worker, outside scenario execution and timing.
            _scriptResources?.Dispose();
            _scriptResources = null;
            ulong playbackId = _agesFixtureInitialized ? ReleaseValidationAudioOutput(_sound) : 0;
            await WaitForValidationAudioOutputShutdown(playbackId);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (_failedValidationCount != 0)
                throw new InvalidOperationException($"{_failedValidationCount} validation scenarios failed; all assigned scenarios were attempted.");
            GetTree().Quit(0);
        }
        catch (Exception exception)
        {
            _scriptResources?.Dispose();
            _scriptResources = null;
            GD.PushError($"Validation failed.\n{exception}");
            GetTree().Quit(1);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static ulong ReleaseValidationAudioOutput(OracleSoundEngine sound)
    {
        ulong id = ((AudioStreamGeneratorPlayback?)typeof(OracleSoundEngine)
            .GetField("_playback", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .GetValue(sound))?.GetInstanceId() ?? 0;
        sound.ReleaseOutput();
        return id;
    }

    private async Task WaitForValidationAudioOutputShutdown(params ulong[] instanceIds)
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        // The mixer releases its native reference asynchronously; collect
        // the managed binding again after that handoff, before quitting.
        var outputShutdown = System.Diagnostics.Stopwatch.StartNew();
        while (instanceIds.Any(id => id != 0 && GodotObject.IsInstanceIdValid(id)) && outputShutdown.Elapsed.TotalSeconds < 2)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        FailIf(instanceIds.Any(id => id != 0 && GodotObject.IsInstanceIdValid(id)),
            "The AudioServer retained stopped generator output after its shutdown handoff.");
    }

    private static void FailIf(
        [DoesNotReturnIf(true)] bool condition,
        string message)
    {
        if (condition)
            throw new InvalidOperationException(message);
    }

    private static void FailIf([DoesNotReturnIf(true)] bool condition,
        [InterpolatedStringHandlerArgument("condition")] ref ValidationFailureMessage message)
    {
        if (condition) throw new InvalidOperationException(message.GetText());
    }

    private static void ResetValidationInput()
    {
        // The runner can be entered through a scene change while an editor or
        // joypad event is still marked just-pressed for the current frame.
        // Explicit frame simulations must start from neutral WRAM-style input.
        foreach (string action in new[]
        {
            "attack", "item", "move_up", "move_right", "move_down", "move_left",
            "map", "inventory"
        })
        {
            Input.ActionRelease(action);
        }
    }

    private static bool AnyValidationInputJustPressed() =>
        Input.IsActionJustPressed("attack") || Input.IsActionJustPressed("item") ||
        Input.IsActionJustPressed("move_up") || Input.IsActionJustPressed("move_right") ||
        Input.IsActionJustPressed("move_down") || Input.IsActionJustPressed("move_left") ||
        Input.IsActionJustPressed("map") || Input.IsActionJustPressed("inventory");

    private void RunIsolatedValidation(Action validation, bool requiresRom = false, bool usesAgesFixture = true)
        => _registeredValidations.Add(new(validation.Method.Name, validation, requiresRom, UsesAgesFixture: usesAgesFixture));

    private void RunIsolatedValidation(Func<Task> validation, bool requiresRom = false, bool usesAgesFixture = true)
        => _registeredValidations.Add(new(validation.Method.Name, validation, requiresRom, UsesAgesFixture: usesAgesFixture));

    private async Task RunRegisteredValidations()
    {
        string[] names = _registeredValidations.Select(scenario => scenario.Name).ToArray();
        FailIf(names.Distinct(StringComparer.Ordinal).Count() != names.Length, "Validation names must be unique, including matrix ranges.");
        ValidateRequestedScenarios(names, _validationFilters);
        if (_listValidations)
        {
            string[] listed = names.Concat(_registeredValidations.Select(scenario => scenario.TimingFamily)
                .OfType<string>()).Distinct(StringComparer.Ordinal).ToArray();
            foreach (string name in listed) GD.Print($"VALIDATION_SCENARIO {name}");
            GD.Print($"VALIDATION_LIST_COMPLETE count={listed.Length}");
            return;
        }
        Dictionary<string, double>? weights = null;
        const string prefix = "--validate-timing-profile=";
        foreach (string argument in OS.GetCmdlineUserArgs())
            if (argument.StartsWith(prefix, StringComparison.Ordinal))
                weights = ValidationShardPlanner.ParseWeights(File.ReadLines(argument[prefix.Length..]), argument[prefix.Length..]);
        if (weights is not null) ValidationCaseRanges.SeedTimingWeights(_registeredValidations, weights);
        int[] assignments = ValidationShardPlanner.Assign(names, _shardCount, weights);
        GD.Print($"VALIDATION_SCHEDULING mode={(weights is null ? "round-robin" : "timings")} registered={assignments.Length}");
        foreach (var scenario in _registeredValidations)
        {
            int ordinal = _validationOrdinal++;
            if (assignments[ordinal] == _shardIndex) await ExecuteIsolatedValidation(scenario);
        }
    }

    private static void ValidateRequestedScenarios(string[] names, HashSet<string>? requested)
    {
        if (requested is null) return;
        foreach (string name in requested)
            FailIf(!names.Contains(name, StringComparer.Ordinal),
                $"No validation method named '{name}' was registered.");
    }

    private async Task ExecuteIsolatedValidation(ValidationScenario scenario)
    {
        Delegate validation = scenario.Run;
        string name = scenario.Name;
        if (_validationFilters is not null && !_validationFilters.Contains(name))
        {
            return;
        }

        if (scenario.RequiresRom && _skipRomValidation)
        {
            _skippedValidationCount++;
            GD.Print($"VALIDATION_SKIPPED name={name} reason=rom-required");
            return;
        }

        _executedValidationCount++;
        _executingValidationName = name;
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        if (scenario.UsesAgesFixture)
        {
            EnsureAgesFixture();
            _scene.ProcessMode = ProcessModeEnum.Inherit;
            ReinitializeGameplayForValidation();
            _sound.AttachPlayRequestAudit();
            _combatEffectAudit.Clear();
            _combat.SetEffectObserver(_combatEffectAudit);
            _enterPastCommandTrace = null;
            _player.ApplicationUpdateOwned = false;
            _dialogue.ApplicationUpdateOwned = false;
            _entities.GameButtonJustPressedSource = static () => false;
        }
        else if (_agesFixtureInitialized) _scene.ProcessMode = ProcessModeEnum.Disabled;
        OracleGraphicsCache.SetObserver(null);
        ResetValidationInput();

        double setupMs = System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        try
        {
            if (validation is Func<Task> asynchronous)
                await asynchronous();
            else
                ((Action)validation)();
            if (scenario.UsesAgesFixture) await ValidateScenarioRoomEventCleanup(name);
            GD.Print(FormattableString.Invariant(
                $"VALIDATION_TIMING name={name} setup_ms={setupMs:F3} total_ms={System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds:F3}"));
        }
        catch (Exception exception)
        {
            if (_continueOnFailure)
            {
                _executedValidationCount--;
                _failedValidationCount++;
                GD.Print(FormattableString.Invariant(
                    $"VALIDATION_TIMING name={name} setup_ms={setupMs:F3} total_ms={System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds:F3}"));
                GD.PushError($"Isolated validation {name} failed.\n{exception}");
                return;
            }
            throw new InvalidOperationException(
                $"Isolated validation {name} failed.",
                exception);
        }
    }

    private void ValidateRepresentativeRooms() =>
        _world.ValidateRepresentativeRooms();

    private void ValidateStartupTransitionFromRoom011()
    {
        LoadValidationRoom(0, 0x11);
        ValidateStartupTransition();
    }

    private void ValidateSymmetryTransitionFromRoom022()
    {
        LoadValidationRoom(0, 0x22);
        ValidateSymmetryTransition();
    }

    private void RegisterValidations()
    {
        RunIsolatedValidation(ValidateGameplaySceneGraph);
        RunIsolatedValidation(ValidateApplicationFixedUpdateScheduler);
        RunIsolatedValidation(ValidateApplicationValidationFixture);
        RunIsolatedValidation(ValidateApplicationSessionLifetime);
        RunIsolatedValidation(ValidateGraphicsCacheLifetime);
        RunIsolatedValidation(ValidateRoomTileBatches);
        RunIsolatedValidation(ValidateMatrixRangePlanning);
        RunIsolatedValidation(ValidateFailureDiagnostics);
        RunIsolatedValidation(ValidateSpritePixelSnapshots);
        RunIsolatedValidation(ValidateHotPaths);
        RunIsolatedValidation(ValidateControllerMovement);
        RunIsolatedValidation(ValidateControllerDirectionCombinations);
        RunIsolatedValidation(ValidateGeneratedTableReader);
        RunIsolatedValidation(ValidateGameContentBoundaries);
        RunIsolatedValidation(ValidateSharedRoomRuntime, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSharedMainThreadClock);
        RunIsolatedValidation(ValidateSharedTileProperties, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSharedInventoryPresentation, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSharedTreasureDisplay, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSharedTreasureCollection, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSharedTreasureVisualsRom, requiresRom: true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSharedParentItemUsage, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSharedLinkItemData, requiresRom: true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSharedTerrainData, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSharedCommonEffects, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSharedPlayerWorld);
        RunIsolatedValidation(ValidateSharedAirRom, requiresRom: true);
        RunIsolatedValidation(ValidateSharedInventoryScreen, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSharedScreenPalettes, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSharedScrollGraphics, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSharedRememberedCompanions, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSharedCheckpoints);
        RunIsolatedValidation(ValidateSharedObjectDispatcher);
        RunIsolatedValidation(ValidateSharedGameKeysRom, requiresRom: true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateFireKeeseProfileRom, requiresRom: true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSharedGameplaySession, requiresRom: true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateStrangeForceInitializationCheckpoint, requiresRom: true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSubrosiaKeyDoorCheckpoint, requiresRom: true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsOverworldKeyholesCheckpoint, requiresRom: true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsGhiniGravesCheckpoint, requiresRom: true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsMooshInitializationCheckpoint, requiresRom: true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsRickyInitializationCheckpoint, requiresRom: true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsDrowningCheckpoint, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsSwordCheckpoint, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSharedDungeonLayouts, requiresRom: true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSharedDiggingEnemyData, requiresRom: true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSharedTileInteractionData, requiresRom: true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSharedPushTileDataRom, requiresRom: true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSharedOpenedChests, requiresRom: true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsWorldRooms, requiresRom: true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsNativeWarpDestinations, requiresRom: true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsUnavailableWarps, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsWaterfallPriority, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsRodAcquisition, requiresRom: true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsSeasonPowers, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsRodUse, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsRodSwingRom, requiresRom: true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsSokra, requiresRom: true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsTempleRoutes, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsRodSelectionRom, requiresRom: true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsVasuShopDoorway, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsTickTockDoorway, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsVasuTutorial, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsVasuAppraisal, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsVasuSnakes, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsVasuRingSecrets, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsVasuCancellation, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsTalkNpcPredicates, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsTalkNpcConversations, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsOldManCave, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsRosaChase, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsDance, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsDanceRom, requiresRom: true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsDancePrizes, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsRosaChaseRom, requiresRom: true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsSubrosiaPortal, requiresRom: true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsTalkNpcNativeUpdates, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsTalkNpcBindings, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsMiscNpcState, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsSokraMittensAndBooks, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsFirstSwordBindings, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsFirstSwordApproach, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsFirstSwordPuzzles, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsPushBlockShuttersRom, requiresRom: true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateGenericNpcScriptRom, requiresRom: true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsFirstSwordSequence, requiresRom: true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsFirstMakuTree, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsMakuBubbleRom, requiresRom: true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsMakuGate, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsGnarledKeyholeRom, requiresRom: true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsGnarledEntranceWarp, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsRootDungeonBlockRoom, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSharedEnemyChestRom,requiresRom:true);
        RunIsolatedValidation(ValidateSeasonsRootDungeonMapChest, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsRootDungeonFirstKey, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsRootDungeonMinecartRom,requiresRom:true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsRootDungeonSwitchRom,requiresRom:true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsRootDungeonEnemiesRom,requiresRom:true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsRootDungeonTrapRoom, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsRootDungeonCompassPath, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsRootDungeonSecondKey, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsBrotherGoriyasRom,requiresRom:true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsRootDungeonBombPassage, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsRootDungeonMiniboss, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsRootDungeonSatchel, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsSatchelProducerRom,requiresRom:true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsGashaProducerRom,requiresRom:true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsHerosCaveGasha, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsFloormasterRom,requiresRom:true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsRootDungeonBossKey, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsRootDungeonHandGrab, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsRootDungeonBossApproach, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsRootDungeonHandQuota, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsAquamentusRom,requiresRom:true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsAquamentusCapacityRom,requiresRom:true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsRootDungeonBoss, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsRootDungeonEssence, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsRootDungeonEssenceRom,requiresRom:true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsRootDungeonMakuRom,requiresRom:true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsRootDungeonGasha, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsBrotherGoriyaAllocationRom,requiresRom:true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsFirstSwordEnemiesRom, requiresRom: true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsHerosCaveWell, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSharedFlagCatalogs, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSharedMap);
        RunIsolatedValidation(ValidateSharedGameplayScene, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsOpeningAssets, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsFrontend, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSharedFrontendFileEntry, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsMenuAssets, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsOpeningFlow, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsPersistence, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsSavedEntranceWarp, usesAgesFixture: false);
        RunIsolatedValidation(ValidateMenuLifecycleFoundation);
        RunIsolatedValidation(ValidateRepresentativeRooms);
        RunIsolatedValidation(ValidateNuunCompanionLayouts);
        RunIsolatedValidation(ValidateNuunHighlands);
        RunIsolatedValidation(ValidateNuunEnemyStates);
        RunIsolatedValidation(ValidateNuunWaterfall);
        RunIsolatedValidation(ValidateOracleObjectMath);
        RunIsolatedValidation(ValidateOracleRandom);
        RunIsolatedValidation(ValidateOracleRandomRom, requiresRom: true);
        RunIsolatedValidation(ValidateOracleMovementRom, requiresRom: true);
        RunIsolatedValidation(ValidateOracleAnglesRom, requiresRom: true);
        RunIsolatedValidation(ValidateOracleVerticalMotionRom, requiresRom: true);
        RunIsolatedValidation(ValidatePlacementBufferRom, requiresRom: true);
        RunIsolatedValidation(ValidateRoomPlacementRom, requiresRom: true);
        RunIsolatedValidation(ValidateMixedRoomPlacementRom, requiresRom: true);
        RunIsolatedValidation(ValidateEnemyAiRom, requiresRom: true);
        RunIsolatedValidation(ValidateEnemyAiGameplayRom, requiresRom: true);
        RunIsolatedValidation(ValidateFireProjectileTargetsRom, requiresRom: true);
        RunIsolatedValidation(ValidateSubterrorDrillDistanceRom, requiresRom: true);
        RunIsolatedValidation(ValidateSubterrorDrillFractionsRom, requiresRom: true);
        RunIsolatedValidation(ValidateSubterrorPlanarPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateSwoopFlyingMovementRom, requiresRom: true);
        RunIsolatedValidation(ValidateSwoopStompTargetRom, requiresRom: true);
        RunIsolatedValidation(ValidateSwoopBounceAngleRom, requiresRom: true);
        RunIsolatedValidation(ValidateVinePushMovementRom, requiresRom: true);
        RunIsolatedValidation(ValidateMapleBookAdmissionRom, requiresRom: true);
        RunIsolatedValidation(ValidateMapleBookFlightRom, requiresRom: true);
        RunIsolatedValidation(ValidateMapleBookTradeRom, requiresRom: true);
        RunIsolatedValidation(ValidateMapleBookOarAdmissionRom, requiresRom: true);
        RunIsolatedValidation(ValidateMapleNoTargetContinuationRom, requiresRom: true);
        RunIsolatedValidation(ValidateMaplePartRetirementPhaseRom, requiresRom: true);
        RunIsolatedValidation(ValidateMapleBombReleaseRom, requiresRom: true);
        RunIsolatedValidation(ValidateMapleBoomerangAttachmentRom, requiresRom: true);
        RunIsolatedValidation(ValidateMapleSwitchHookAttachmentRom, requiresRom: true);
        RunIsolatedValidation(ValidateMapleHeartPieceAdmissionRom, requiresRom: true);
        RunIsolatedValidation(ValidateMapleBodyPickupRom, requiresRom: true);
        RunIsolatedValidation(ValidateMapleRetainedAttachedTargetRom, requiresRom: true);
        RunIsolatedValidation(ValidatePalaceSimulatedMovementRom, requiresRom: true);
        RunIsolatedValidation(ValidateTowerGuardMovementPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidatePostD7MovementPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidatePreTowerMovementPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateRalphMovementPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateCarpenterScriptPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateCarpenterDeparturePublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidatePalaceActorMovementPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidatePalaceRewardFlightPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateForestSoldierMovementPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateScrollModeSuppressionRom, requiresRom: true);
        RunIsolatedValidation(ValidateMapleScatterMovementRom, requiresRom: true);
        RunIsolatedValidation(ValidateMapleItemPullRom, requiresRom: true);
        RunIsolatedValidation(ValidateMapleItemHandoffRom, requiresRom: true);
        RunIsolatedValidation(ValidateMapleMainFlightHandoffRom, requiresRom: true);
        RunIsolatedValidation(ValidateMapleRecoilMovementRom, requiresRom: true);
        RunIsolatedValidation(ValidateMapleCollisionHeightRom, requiresRom: true);
        RunIsolatedValidation(ValidateMapleContactGatesRom, requiresRom: true);
        RunIsolatedValidation(ValidateMapleRaceMovementRom, requiresRom: true);
        RunIsolatedValidation(ValidateMapleDepartureMovementRom, requiresRom: true);
        RunIsolatedValidation(ValidateMapleRiseHandoffRom, requiresRom: true);
        RunIsolatedValidation(ValidateWaterTektiteRom, requiresRom: true);
        RunIsolatedValidation(ValidateGiantBladeTrapRom, requiresRom: true);
        RunIsolatedValidation(ValidateBubbleRom, requiresRom: true);
        RunIsolatedValidation(ValidateBariRom, requiresRom: true);
        RunIsolatedValidation(ValidateFloormasterRom, requiresRom: true);
        RunIsolatedValidation(ValidateWizzrobeRom, requiresRom: true);
        RunIsolatedValidation(ValidateCandleRom, requiresRom: true);
        RunIsolatedValidation(ValidateVireProjectileRom, requiresRom: true);
        RunIsolatedValidation(ValidateWallArrowShooterRom, requiresRom: true);
        RunIsolatedValidation(ValidateVireRom, requiresRom: true);
        RunIsolatedValidation(ValidateOctogonEncounterRom, requiresRom: true);
        RunIsolatedValidation(ValidateOctogonEntryRom, requiresRom: true);
        RunIsolatedValidation(ValidateOctogonCombatRom, requiresRom: true);
        RunIsolatedValidation(ValidateOctogonSpritesRom, requiresRom: true);
        RunIsolatedValidation(ValidateOctogonBubbleRom, requiresRom: true);
        RunIsolatedValidation(ValidateOctogonDeathRom, requiresRom: true);
        RunIsolatedValidation(ValidateOctogonDiveRom, requiresRom: true);
        RunIsolatedValidation(ValidateMermaidPatternsRom, requiresRom: true);
        RunIsolatedValidation(ValidateMermaidCubeRom, requiresRom: true);
        RunIsolatedValidation(ValidateMermaidChangingFloorRom, requiresRom: true);
        RunIsolatedValidation(ValidateMermaidBossKeyRom, requiresRom: true);
        RunIsolatedValidation(ValidateMermaidEraWallsRom, requiresRom: true);
        RunIsolatedValidation(ValidateMermaidTorchOrderRom, requiresRom: true);
        RunIsolatedValidation(ValidateMermaidSpinnerRom, requiresRom: true);
        RunIsolatedValidation(ValidateMermaidChestRom, requiresRom: true);
        RunIsolatedValidation(ValidateSeaChestRom, requiresRom: true);
        RunIsolatedValidation(ValidateMermaidFloorsRom, requiresRom: true);
        RunIsolatedValidation(ValidateMermaidDungeonAdmission);
        RunIsolatedValidation(ValidateMermaidBridgeRom, requiresRom: true);
        RunIsolatedValidation(ValidateMermaidConjunctionRom, requiresRom: true);
        RunIsolatedValidation(ValidateMermaidEssenceRom, requiresRom: true);
        RunIsolatedValidation(ValidateEnemyHitRecoveryRom, requiresRom: true);
        RunIsolatedValidation(ValidateEnemyKnockbackRom, requiresRom: true);
        RunIsolatedValidation(ValidateEnemyDeathHandoffRom, requiresRom: true);
        RunIsolatedValidation(ValidateLinkCollisionRom, requiresRom: true);
        RunIsolatedValidation(ValidateLinkCollisionGameplayRom, requiresRom: true);
        RunIsolatedValidation(ValidateLinkTerrainBoundaryRom, requiresRom: true);
        RunIsolatedValidation(ValidateLinkScreenBoundaryRom, requiresRom: true);
        RunIsolatedValidation(ValidateLinkSwimmingRom, requiresRom: true);
        RunIsolatedValidation(ValidateSideViewLaddersRom, requiresRom: true);
        RunIsolatedValidation(ValidateSideViewWaterRom, requiresRom: true);
        RunIsolatedValidation(ValidateSideViewPitsRom, requiresRom: true);
        RunIsolatedValidation(ValidateSideViewPlatformsRom, requiresRom: true);
        RunIsolatedValidation(ValidateSideViewPlatformScriptsRom, requiresRom: true);
        RunIsolatedValidation(ValidateLinkHazardRecoveryRom, requiresRom: true);
        RunIsolatedValidation(ValidateLinkDamageRom, requiresRom: true);
        RunIsolatedValidation(ValidateLinkInvincibilityRom, requiresRom: true);
        RunIsolatedValidation(ValidateLinkDamageGameplayRom, requiresRom: true);
        RunIsolatedValidation(ValidateSpikeTilesRom, requiresRom: true);
        RunIsolatedValidation(ValidateObjectCollisionGeometryRom, requiresRom: true);
        RunIsolatedValidation(ValidateCollisionMasksRom, requiresRom: true);
        RunIsolatedValidation(ValidateSharedObjectCollisionDataRom, requiresRom: true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateLinkContactGeometryRom, requiresRom: true);
        RunIsolatedValidation(ValidateCollisionOrderRom, requiresRom: true);
        RunIsolatedValidation(ValidateObjectAnimationRom, requiresRom: true);
        RunIsolatedValidation(ValidateAnimationGameplayRom, requiresRom: true);
        RunIsolatedValidation(ValidateTreasureArithmeticRom, requiresRom: true);
        RunIsolatedValidation(ValidateTreasureGrantsRom, requiresRom: true);
        RunIsolatedValidation(ValidateRingGrantCapacityRom, requiresRom: true);
        RunIsolatedValidation(ValidateTreasureGameplayRom, requiresRom: true);
        RunIsolatedValidation(ValidateItemSlotAllocationRom, requiresRom: true);
        RunIsolatedValidation(ValidateItemButtonDispatchRom, requiresRom: true);
        RunIsolatedValidation(ValidateItemUseGameplayRom, requiresRom: true);
        RunIsolatedValidation(ValidateSwordTimingRom, requiresRom: true);
        RunIsolatedValidation(ValidateSwordPokeRom, requiresRom: true);
        RunIsolatedValidation(ValidateSwordCollisionRngRom, requiresRom: true);
        RunIsolatedValidation(ValidateSwordGameplayRom, requiresRom: true);
        RunIsolatedValidation(ValidateSwordAirRom, requiresRom: true);
        RunIsolatedValidation(ValidateSwordContactHandoffRom, requiresRom: true);
        RunIsolatedValidation(ValidateBombFuseExplosionRom, requiresRom: true);
        RunIsolatedValidation(ValidateBombPickupThrowRom, requiresRom: true);
        RunIsolatedValidation(ValidateBombGameplayRom, requiresRom: true);
        RunIsolatedValidation(ValidateBraceletGrabLiftRom, requiresRom: true);
        RunIsolatedValidation(ValidateBraceletCarryThrowRom, requiresRom: true);
        RunIsolatedValidation(ValidateBraceletGameplayRom, requiresRom: true);
        RunIsolatedValidation(ValidateFeatherJumpPhysicsRom, requiresRom: true);
        RunIsolatedValidation(ValidateFeatherAirMovementRom, requiresRom: true);
        RunIsolatedValidation(ValidateFeatherGameplayRom, requiresRom: true);
        RunIsolatedValidation(ValidateFeatherSideViewRom, requiresRom: true);
        RunIsolatedValidation(ValidateFeatherIceMomentumRom, requiresRom: true);
        RunIsolatedValidation(ValidateScrollTimingRom, requiresRom: true);
        RunIsolatedValidation(ValidateScrollHandoffRom, requiresRom: true);
        RunIsolatedValidation(ValidateBreakableSourceMasksRom, requiresRom: true);
        RunIsolatedValidation(ValidateDropSelectionRom, requiresRom: true);
        RunIsolatedValidation(ValidateTileMutationRom, requiresRom: true);
        RunIsolatedValidation(ValidateTileBreakGameplayRom, requiresRom: true);
        RunIsolatedValidation(ValidateChangedTileQueueRom, requiresRom: true);
        RunIsolatedValidation(ValidateChangedTileGraphicsRom, requiresRom: true);
        RunIsolatedValidation(ValidateChangedTileScrollRom, requiresRom: true);
        RunIsolatedValidation(ValidateCompanionDirectionsRom, requiresRom: true);
        RunIsolatedValidation(ValidateCompanionTerrainRom, requiresRom: true);
        RunIsolatedValidation(ValidateSpecialMovementPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateCompanionGroundPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateCompanionMovementGameplayRom, requiresRom: true);
        RunIsolatedValidation(ValidateCompanionMountRom, requiresRom: true);
        RunIsolatedValidation(ValidateCompanionEquippedItemsRom, requiresRom: true);
        RunIsolatedValidation(ValidateRickyAbilitiesRom, requiresRom: true);
        RunIsolatedValidation(ValidateMooshAbilitiesRom, requiresRom: true);
        RunIsolatedValidation(ValidateDimitriAbilitiesRom, requiresRom: true);
        RunIsolatedValidation(ValidateCompanionTraversalRom, requiresRom: true);
        RunIsolatedValidation(ValidateCompanionHazardsRom, requiresRom: true);
        RunIsolatedValidation(ValidateRickyLongJumpsRom, requiresRom: true);
        RunIsolatedValidation(ValidateMooshFlutterAndWaterRom, requiresRom: true);
        RunIsolatedValidation(ValidateCompanionFluteArrivalRom, requiresRom: true);
        RunIsolatedValidation(ValidateCompanionAnimationRom, requiresRom: true);
        RunIsolatedValidation(ValidateDimitriCarryGatesRom, requiresRom: true);
        RunIsolatedValidation(ValidateDimitriCarryOffsetsRom, requiresRom: true);
        RunIsolatedValidation(ValidateDimitriThrowRom, requiresRom: true);
        RunIsolatedValidation(ValidateDimitriMouthMasksRom, requiresRom: true);
        RunIsolatedValidation(ValidateCompanionAttackTilesRom, requiresRom: true);
        RunIsolatedValidation(ValidateDimitriSwallowRom, requiresRom: true);
        RunIsolatedValidation(ValidateDimitriUnblockedPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateMooshCliffPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateFairyFlightPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateFairyControllerSlotsRom, requiresRom: true);
        RunIsolatedValidation(ValidateFairyRevealSlotsRom, requiresRom: true);
        RunIsolatedValidation(ValidateFairyExitSlotsRom, requiresRom: true);
        RunIsolatedValidation(ValidateFairyPendingCutsceneRom, requiresRom: true);
        RunIsolatedValidation(ValidateCompanionControllerSlotsRom, requiresRom: true);
        RunIsolatedValidation(ValidateCompanionRewardBirthSlotsRom, requiresRom: true);
        RunIsolatedValidation(ValidateCompanionCleanupSlotsRom, requiresRom: true);
        RunIsolatedValidation(ValidateSharedCompanionSlotMemory, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSharedCompanionInitializationRom, requiresRom: true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSharedSpecialObjectOwnership);
        RunIsolatedValidation(ValidateSharedRoomResetRom, requiresRom: true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateVireEntranceSlotsRom, requiresRom: true);
        RunIsolatedValidation(ValidateTuniNutSlotsRom, requiresRom: true);
        RunIsolatedValidation(ValidateGoronScriptPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateGoronDebrisPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateTargetCrystalPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateTargetDebrisPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateGhostChildrenFleeRom, requiresRom: true);
        RunIsolatedValidation(ValidateImpaApproachPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateImpaScriptPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateImpaLinkPositioningRom, requiresRom: true);
        RunIsolatedValidation(ValidateImpaStonePushPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateTwinrovaRevealPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateDefeatedMoblinPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateMooshGhiniCircleRom, requiresRom: true);
        RunIsolatedValidation(ValidateNayruGhostPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateNayruBearWalkRom, requiresRom: true);
        RunIsolatedValidation(ValidateNayruMonkeyEscapeAnimationRom, requiresRom: true);
        RunIsolatedValidation(ValidateNayruAudienceFleeRom, requiresRom: true);
        RunIsolatedValidation(ValidateNayruCoordinatedMovementRom, requiresRom: true);
        RunIsolatedValidation(ValidateNayruGhostRiseRom, requiresRom: true);
        RunIsolatedValidation(ValidateNayruLinkMotionRom, requiresRom: true);
        RunIsolatedValidation(ValidateFakeOctorokPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateCompanionScrollRom, requiresRom: true);
        RunIsolatedValidation(ValidateRickyTornadoAllocationRom, requiresRom: true);
        RunIsolatedValidation(ValidateCompanionUpdateGatesRom, requiresRom: true);
        RunIsolatedValidation(ValidateCompanionDeparturesRom, requiresRom: true);
        RunIsolatedValidation(ValidateCompanionFluteSpawnRom, requiresRom: true);
        RunIsolatedValidation(ValidateCompanionFluteGatesRom, requiresRom: true);
        RunIsolatedValidation(ValidateCompanionRememberedSpawnRom, requiresRom: true);
        RunIsolatedValidation(ValidateCompanionPresetsRom, requiresRom: true);
        RunIsolatedValidation(ValidateCompanionPresetPrecedenceRom, requiresRom: true);
        RunIsolatedValidation(ValidateCompanionPersistenceRom, requiresRom: true);
        RunIsolatedValidation(ValidateCompanionRememberedEligibilityRom, requiresRom: true);
        RunIsolatedValidation(ValidateCompanionSpawnInitializationRom, requiresRom: true);
        RunIsolatedValidation(ValidateCompanionSpawnScrollRom, requiresRom: true);
        RunIsolatedValidation(ValidateDimitriWaterDismountRom, requiresRom: true);
        RunIsolatedValidation(ValidateDimitriDepartureRom, requiresRom: true);
        RunIsolatedValidation(ValidateDimitriConstructionRom, requiresRom: true);
        RunIsolatedValidation(ValidateDimitriDepartureGatesRom, requiresRom: true);
        RunIsolatedValidation(ValidateRickyGloveSpawnerRom, requiresRom: true);
        RunIsolatedValidation(ValidateTreasureRupeeValues);
        RunIsolatedValidation(ValidateCpuDecimalArithmetic);
        RunIsolatedValidation(ValidateCpuCallBoundaries);
        RunIsolatedValidation(ValidateRomFixtureMemory, requiresRom: true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateAnimationCounterBoundaries);
        RunIsolatedValidation(ValidateRoomEventTimeline);
        RunIsolatedValidation(ValidateRoomEventScheduling);
        RunIsolatedValidation(ValidateSharedRoomEventHosts);
        RunIsolatedValidation(ValidateCutsceneCommandSchema);
        RunIsolatedValidation(ValidateCutsceneDefaultDeny);
        RunIsolatedValidation(ValidateSaveDataFoundation);
        RunIsolatedValidation(ValidateSaveStore);
        RunIsolatedValidation(ValidateTreasureInterpreter);
        RunIsolatedValidation(ValidateDungeonCollectibles);
        RunIsolatedValidation(ValidateRoomTileChanges);
        RunIsolatedValidation(ValidateRoomLoadTileEventsRom, requiresRom: true);
        RunIsolatedValidation(ValidateRoomEntryEffectsRom, requiresRom: true);
        RunIsolatedValidation(ValidateRoomObjectLoadLifetimeRom, requiresRom: true);
        RunIsolatedValidation(ValidateRoomInitializationPreambleRom, requiresRom: true);
        RunIsolatedValidation(ValidateRoomRootAdmissionRom, requiresRom: true);
        RunIsolatedValidation(ValidateSharedMapleAdmissionRom, requiresRom: true);
        RunIsolatedValidation(ValidateSharedWalkingAnimationRom, requiresRom: true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSharedLinkAnimationRom, requiresRom: true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSharedParentAnimationRom, requiresRom: true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSharedParentButtonsRom, requiresRom: true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSharedStaticObjectsRom, requiresRom: true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSharedRememberedCompanionInitializationRom, requiresRom: true);
        RunIsolatedValidation(ValidateRoomEntryEffectsGameplay);
        RunIsolatedValidation(ValidateRollingRidgeVines);
        RunIsolatedValidation(ValidateExplicitSavePersistence);
        RunIsolatedValidation(ValidateMenuPresentationData);
        RunIsolatedValidation(ValidateFrontendIntro);
        RunIsolatedValidation(ValidateFrontendIntroRom, requiresRom: true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateFrontendFixedUpdates, usesAgesFixture: false);
        RunIsolatedValidation(ValidateMainMenu);
        RunIsolatedValidation(ValidateSecretEntryBackground);
        RunIsolatedValidation(ValidateNewFileSecretCodecRom, requiresRom: true);
        RunIsolatedValidation(ValidateNewFileSecretMenuRom, requiresRom: true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateMainMenuRom, requiresRom: true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateInventoryFramePixelsRom, requiresRom: true);
        RunIsolatedValidation(ValidateInventoryMissingEssenceTextRom, requiresRom: true);
        RunIsolatedValidation(ValidateInventoryEssenceReplayRom, requiresRom: true);
        RunIsolatedValidation(ValidateInventoryItemFramesRom, requiresRom: true);
        RunIsolatedValidation(ValidateInventoryPassiveFramesRom, requiresRom: true);
        RunIsolatedValidation(ValidateInventoryQuestFramesRom, requiresRom: true);
        RunIsolatedValidation(ValidateInventoryRingFramesRom, requiresRom: true);
        RunIsolatedValidation(ValidateInventorySubmenuFramesRom, requiresRom: true);
        RunIsolatedValidation(ValidateInventorySharedSlotFramesRom, requiresRom: true);
        RunIsolatedValidation(ValidateInventoryRetainedPaletteRom, requiresRom: true);
        RunIsolatedValidation(ValidateInventorySubmenuPositionsRom, requiresRom: true);
        RunIsolatedValidation(ValidateInventorySubmenuAvailabilityRom, requiresRom: true);
        RunIsolatedValidation(ValidateInventorySubmenuInitialSelectionRom, requiresRom: true);
        RunIsolatedValidation(ValidateInventorySubmenuHudPixelsRom, requiresRom: true);
        RunIsolatedValidation(ValidateMapFramePixelsRom, requiresRom: true);
        RunIsolatedValidation(ValidateInteriorMapFramePixelsRom, requiresRom: true);
        RunIsolatedValidation(ValidateLargeInteriorMapFramePixelsRom, requiresRom: true);
        RunIsolatedValidation(ValidateRetainedDungeonMapFramePixelsRom, requiresRom: true);
        RunIsolatedValidation(ValidateGaleMapFramePixelsRom, requiresRom: true);
        RunIsolatedValidation(ValidateDungeonMapFramePixelsRom, requiresRom: true);
        RunIsolatedValidation(ValidateAlternateDungeonMapFramePixelsRom, requiresRom: true);
        RunIsolatedValidation(ValidateMapBackgroundSubstitutionsRom, requiresRom: true);
        RunIsolatedValidation(ValidateMapCellsRom, requiresRom: true);
        RunIsolatedValidation(ValidateDungeonMapRom, requiresRom: true);
        RunIsolatedValidation(ValidateRingListMenuRom, requiresRom: true);
        RunIsolatedValidation(ValidateRingListTextSpeedsRom, requiresRom: true);
        RunIsolatedValidation(ValidateRingScrollPixelsRom, requiresRom: true);
        RunIsolatedValidation(ValidateRingAllIconsPixelsRom, requiresRom: true);
        RunIsolatedValidation(ValidateHudHeartBeepRingRom, requiresRom: true);
        RunIsolatedValidation(ValidateSaveQuitMenuRom, requiresRom: true);
        RunIsolatedValidation(ValidateSaveIntegrityRom, requiresRom: true);
        RunIsolatedValidation(ValidateSavedHealthInitializationRom, requiresRom: true);
        RunIsolatedValidation(ValidateContinueInitializationRom, requiresRom: true);
        RunIsolatedValidation(ValidateShopCheckpointInitializationRom, requiresRom: true);
        RunIsolatedValidation(ValidateShieldLifecycleRom, requiresRom: true);
        RunIsolatedValidation(ValidateShieldInterruptionsRom, requiresRom: true);
        RunIsolatedValidation(ValidateBraceletLeverRom, requiresRom: true);
        RunIsolatedValidation(ValidateShieldAirborneRom, requiresRom: true);
        RunIsolatedValidation(ValidateShieldWaterRom, requiresRom: true);
        RunIsolatedValidation(ValidateShieldUnderwaterRom, requiresRom: true);
        RunIsolatedValidation(ValidateBoomerangLifecycleRom, requiresRom: true);
        RunIsolatedValidation(ValidateBoomerangTerrainRom, requiresRom: true);
        RunIsolatedValidation(ValidateBoomerangAllocationRom, requiresRom: true);
        RunIsolatedValidation(ValidateBoomerangDropsRom, requiresRom: true);
        RunIsolatedValidation(ValidateBoomerangAirborneRom, requiresRom: true);
        RunIsolatedValidation(ValidateRaftBoomerangRom, requiresRom: true);
        RunIsolatedValidation(ValidateMinecartBoomerangRom, requiresRom: true);
        RunIsolatedValidation(ValidateSwitchHookLifecycleRom, requiresRom: true);
        RunIsolatedValidation(ValidateSwitchHookTileExchangeRom, requiresRom: true);
        RunIsolatedValidation(ValidateSwitchHookWaterExchangeRom, requiresRom: true);
        RunIsolatedValidation(ValidateSwitchHookUnderwaterExchangeRom, requiresRom: true);
        RunIsolatedValidation(ValidateSwitchHookAllocationRom, requiresRom: true);
        RunIsolatedValidation(ValidateSwitchHookAirborneRom, requiresRom: true);
        RunIsolatedValidation(ValidateShovelLifecycleRom, requiresRom: true);
        RunIsolatedValidation(ValidateShovelTilesRom, requiresRom: true);
        RunIsolatedValidation(ValidateShovelDropsRom, requiresRom: true);
        RunIsolatedValidation(ValidateShovelClearingRom, requiresRom: true);
        RunIsolatedValidation(ValidateShovelWaterRom, requiresRom: true);
        RunIsolatedValidation(ValidateShovelSwimEntryRom, requiresRom: true);
        RunIsolatedValidation(ValidateShovelAirborneRom, requiresRom: true);
        RunIsolatedValidation(ValidateMermaidSwimmingRom, requiresRom: true);
        RunIsolatedValidation(ValidateMermaidDivingRom, requiresRom: true);
        RunIsolatedValidation(ValidateMermaidSeaSwimmingRom, requiresRom: true);
        RunIsolatedValidation(ValidateMermaidSeaDivingGatesRom, requiresRom: true);
        RunIsolatedValidation(ValidateDeepWaterDiveRom, requiresRom: true);
        RunIsolatedValidation(ValidateDiveOntoZoraRom, requiresRom: true);
        RunIsolatedValidation(ValidateDeepWaterDungeonDiveRom, requiresRom: true);
        RunIsolatedValidation(ValidateMermaidUnderwaterRom, requiresRom: true);
        RunIsolatedValidation(ValidateUnderwaterWalkGraphics);
        RunIsolatedValidation(ValidateUnderwaterWaves);
        RunIsolatedValidation(ValidateUnderwaterSurfacingMasksRom, requiresRom: true);
        RunIsolatedValidation(ValidateUnderwaterSurfaceRom, requiresRom: true);
        RunIsolatedValidation(ValidateUnderwaterEquippedSurfaceRom, requiresRom: true);
        RunIsolatedValidation(ValidateUnderwaterItemsRom, requiresRom: true);
        RunIsolatedValidation(ValidateUnderwaterAllowedItemsRom, requiresRom: true);
        RunIsolatedValidation(ValidateUnderwaterDungeonSurfaceRom, requiresRom: true);
        RunIsolatedValidation(ValidateJabuFloodedTilesetsRom, requiresRom: true);
        RunIsolatedValidation(ValidateJabuWaterTilesRom, requiresRom: true);
        RunIsolatedValidation(ValidateJabuWaterTilePairsRom, requiresRom: true);
        RunIsolatedValidation(ValidateJabuWaterControllerRom, requiresRom: true);
        RunIsolatedValidation(ValidateAncientTombPanelsRom, requiresRom: true);
        RunIsolatedValidation(ValidateAncientTombSlateRom, requiresRom: true);
        RunIsolatedValidation(ValidateAncientTombEssenceRom, requiresRom: true);
        RunIsolatedValidation(ValidateAncientTombGloveRom, requiresRom: true);
        RunIsolatedValidation(ValidateAncientTombScriptsRom, requiresRom: true);
        RunIsolatedValidation(ValidateTargetGhiniRom, requiresRom: true);
        RunIsolatedValidation(ValidateTargetGhiniStairs);
        RunIsolatedValidation(ValidateAncientTombWallRom, requiresRom: true);
        RunIsolatedValidation(ValidateAncientTombSarcophagusRom, requiresRom: true);
        RunIsolatedValidation(ValidateAncientTombEnemyKeyRom, requiresRom: true);
        RunIsolatedValidation(ValidateBlueStalfosRom, requiresRom: true);
        RunIsolatedValidation(ValidateRamrockRom, requiresRom: true);
        RunIsolatedValidation(ValidatePlacedRespawnableBushRom, requiresRom: true);
        RunIsolatedValidation(ValidateAncientTombRoomClosure);
        RunIsolatedValidation(ValidateBabyLinkRom, requiresRom: true);
        RunIsolatedValidation(ValidateJabuRedTrapsRom, requiresRom: true);
        RunIsolatedValidation(ValidateJabuIronMaskRom, requiresRom: true);
        RunIsolatedValidation(ValidateJabuIronMaskHookRom, requiresRom: true);
        RunIsolatedValidation(ValidateJabuPincerRom, requiresRom: true);
        RunIsolatedValidation(ValidateAnglerFishRom, requiresRom: true);
        RunIsolatedValidation(ValidateAnglerFishPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidatePlasmarineRom, requiresRom: true);
        RunIsolatedValidation(ValidatePlasmarineHookRom, requiresRom: true);
        RunIsolatedValidation(ValidateJabuEssenceRom, requiresRom: true);
        RunIsolatedValidation(ValidateJabuLongHookRom, requiresRom: true);
        RunIsolatedValidation(ValidateJabuHookKeyRom, requiresRom: true);
        RunIsolatedValidation(ValidatePollutedWaterTilesRom, requiresRom: true);
        RunIsolatedValidation(ValidateUnderwaterHoleRom, requiresRom: true);
        RunIsolatedValidation(ValidateSuctionPitsRom, requiresRom: true);
        RunIsolatedValidation(ValidateOceanHazardsRom, requiresRom: true);
        RunIsolatedValidation(ValidateUnderwaterWarpHoleRom, requiresRom: true);
        RunIsolatedValidation(ValidateUnderwaterWaterRom, requiresRom: true);
        RunIsolatedValidation(ValidateUnderwaterCliffCoastRom, requiresRom: true);
        RunIsolatedValidation(ValidateUnderwaterCurrentRom, requiresRom: true);
        RunIsolatedValidation(ValidateUnderwaterFloorRom, requiresRom: true);
        RunIsolatedValidation(ValidateUnderwaterConveyorRom, requiresRom: true);
        RunIsolatedValidation(ValidateUnderwaterCurrentEdgesRom, requiresRom: true);
        RunIsolatedValidation(ValidateConveyorMovementRom, requiresRom: true);
        RunIsolatedValidation(ValidateLavaRecoveryRom, requiresRom: true);
        RunIsolatedValidation(ValidateLedgeJumpRom, requiresRom: true);
        RunIsolatedValidation(ValidateOutdoorLedgeTilesRom, requiresRom: true);
        RunIsolatedValidation(ValidateIndoorLedgeTilesRom, requiresRom: true);
        RunIsolatedValidation(ValidateUnderwaterLedgeTilesRom, requiresRom: true);
        RunIsolatedValidation(ValidateUnderwaterIndoorLedgeTilesRom, requiresRom: true);
        RunIsolatedValidation(ValidateWallSquishRom, requiresRom: true);
        RunIsolatedValidation(ValidateRaftMountRom, requiresRom: true);
        RunIsolatedValidation(ValidateRaftMovementPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateRaftWaterTilesRom, requiresRom: true);
        RunIsolatedValidation(ValidateRaftDismountRom, requiresRom: true);
        RunIsolatedValidation(ValidateRaftSlotLifecycleRom, requiresRom: true);
        RunIsolatedValidation(ValidateRaftInteractionAdmissionRom, requiresRom: true);
        RunIsolatedValidation(ValidateRaftTransformedMountRom, requiresRom: true);
        RunIsolatedValidation(ValidateDebugSavestateRafts);
        RunIsolatedValidation(ValidateRaftUpdateAdmissionRom, requiresRom: true);
        RunIsolatedValidation(ValidateNativeForcedMovementAdmissionRom, requiresRom: true);
        RunIsolatedValidation(ValidateRaftSwordARom, requiresRom: true);
        RunIsolatedValidation(ValidateRaftSwordBRom, requiresRom: true);
        RunIsolatedValidation(ValidateRaftShieldARom, requiresRom: true);
        RunIsolatedValidation(ValidateRaftShieldBRom, requiresRom: true);
        RunIsolatedValidation(ValidateRaftSatchelARom, requiresRom: true);
        RunIsolatedValidation(ValidateRaftSatchelBRom, requiresRom: true);
        RunIsolatedValidation(ValidateRaftPegasusARom, requiresRom: true);
        RunIsolatedValidation(ValidateRaftPegasusBRom, requiresRom: true);
        RunIsolatedValidation(ValidateRaftFeatherRom, requiresRom: true);
        RunIsolatedValidation(ValidateRaftSeedShooterRom, requiresRom: true);
        RunIsolatedValidation(ValidateMinecartMountRom, requiresRom: true);
        RunIsolatedValidation(ValidateMinecartCollisionItemRom, requiresRom: true);
        RunIsolatedValidation(ValidateMinecartTracksRom, requiresRom: true);
        RunIsolatedValidation(ValidateMinecartApproachRom, requiresRom: true);
        RunIsolatedValidation(ValidateMinecartSwordMountRom, requiresRom: true);
        RunIsolatedValidation(ValidateMinecartShieldRom, requiresRom: true);
        RunIsolatedValidation(ValidateMinecartPegasusRom, requiresRom: true);
        RunIsolatedValidation(ValidateMinecartSeedShooterRom, requiresRom: true);
        RunIsolatedValidation(ValidateMinecartDoorsRom, requiresRom: true);
        RunIsolatedValidation(ValidateMinecartDoorControllersRom, requiresRom: true);
        RunIsolatedValidation(ValidateDungeonDoorScriptsRom, requiresRom: true);
        RunIsolatedValidation(ValidatePushBlockTriggerRom, requiresRom: true);
        RunIsolatedValidation(ValidateMinecartShutterRespawnRom, requiresRom: true);
        RunIsolatedValidation(ValidateIndoorLavaRecoveryRom, requiresRom: true);
        RunIsolatedValidation(ValidateUnderwaterLavaRecoveryRom, requiresRom: true);
        RunIsolatedValidation(ValidateUnderwaterIndoorLavaRecoveryRom, requiresRom: true);
        RunIsolatedValidation(ValidateUnderwaterWhirlpoolRom, requiresRom: true);
        RunIsolatedValidation(ValidatePegasusLifecycleRom, requiresRom: true);
        RunIsolatedValidation(ValidatePegasusAirborneRom, requiresRom: true);
        RunIsolatedValidation(ValidatePegasusItemInterruptionsRom, requiresRom: true);
        RunIsolatedValidation(ValidatePegasusGatesRom, requiresRom: true);
        RunIsolatedValidation(ValidatePegasusShieldScrollRom, requiresRom: true);
        RunIsolatedValidation(ValidateHeartRingLifecycleRom, requiresRom: true);
        RunIsolatedValidation(ValidateHeartRingWallSlideRom, requiresRom: true);
        RunIsolatedValidation(ValidateHeartRingSideViewRom, requiresRom: true);
        RunIsolatedValidation(ValidateLinkAirRecoilRom, requiresRom: true);
        RunIsolatedValidation(ValidateLinkAirProjectileContactRom, requiresRom: true);
        RunIsolatedValidation(ValidateLinkContactDamageHandoffRom, requiresRom: true);
        RunIsolatedValidation(ValidateCarriedContactDamageRom, requiresRom: true);
        RunIsolatedValidation(ValidateSeedSatchelLifecycleRom, requiresRom: true);
        RunIsolatedValidation(ValidateSeedSatchelAirborneRom, requiresRom: true);
        RunIsolatedValidation(ValidateSeedSatchelCapacityRom, requiresRom: true);
        RunIsolatedValidation(ValidateSeedSatchelClearingRom, requiresRom: true);
        RunIsolatedValidation(ValidateSeedSatchelReflectorRom, requiresRom: true);
        RunIsolatedValidation(ValidateGaleSatchelIndoorRom, requiresRom: true);
        RunIsolatedValidation(ValidateGaleSatchelAirborneRom, requiresRom: true);
        RunIsolatedValidation(ValidateGaleCaptureRom, requiresRom: true);
        RunIsolatedValidation(ValidateGaleMenuAcceptRom, requiresRom: true);
        RunIsolatedValidation(ValidateGaleAcceptedArrivalRom, requiresRom: true);
        RunIsolatedValidation(ValidateGaleAllDestinationsRom, requiresRom: true);
        RunIsolatedValidation(ValidateGaleArrivalMenuGatesRom, requiresRom: true);
        RunIsolatedValidation(ValidateGaleArrivalMenuResumeRom, requiresRom: true);
        RunIsolatedValidation(ValidateGalePromptFramesRom, requiresRom: true);
        RunIsolatedValidation(ValidateMapAreaTextFramesRom, requiresRom: true);
        RunIsolatedValidation(ValidateMapFadeFramesRom, requiresRom: true);
        RunIsolatedValidation(ValidateMapConditionalTextFramesRom, requiresRom: true);
        RunIsolatedValidation(ValidateRingMenuLifecycleRom, requiresRom: true);
        RunIsolatedValidation(ValidateGaleCaptureGatesRom, requiresRom: true);
        RunIsolatedValidation(ValidateGaleMenuNavigationRom, requiresRom: true);
        RunIsolatedValidation(ValidateSeedSatchelWaterRom, requiresRom: true);
        RunIsolatedValidation(ValidateSeedShooterLifecycleRom, requiresRom: true);
        RunIsolatedValidation(ValidateSeedShooterAirborneRom, requiresRom: true);
        RunIsolatedValidation(ValidateSeedShooterCapacityRom, requiresRom: true);
        RunIsolatedValidation(ValidateSeedShooterEyeRom, requiresRom: true);
        RunIsolatedValidation(ValidateSeedShooterAmmoRom, requiresRom: true);
        RunIsolatedValidation(ValidateSeedShooterGalePegasusRom, requiresRom: true);
        RunIsolatedValidation(ValidateSeedShooterExclusiveAndClearRom, requiresRom: true);
        RunIsolatedValidation(ValidateSeedShooterReflectorRom, requiresRom: true);
        RunIsolatedValidation(ValidateShieldProjectileRom, requiresRom: true);
        RunIsolatedValidation(ValidateHudRom, requiresRom: true);
        RunIsolatedValidation(ValidateHudItemPixelsRom, requiresRom: true);
        RunIsolatedValidation(ValidateHudVisibilityRom, requiresRom: true);
        RunIsolatedValidation(ValidateHudHeartBeepRom, requiresRom: true);
        RunIsolatedValidation(ValidateHudHeartBeepRecoveryRom, requiresRom: true);
        RunIsolatedValidation(ValidateHudHeartBeepMountedRom, requiresRom: true);
        RunIsolatedValidation(ValidateHudHeartBeepInstrumentRom, requiresRom: true);
        RunIsolatedValidation(ValidatePauseMenuFluteTextCompletionRom, requiresRom: true);
        RunIsolatedValidation(ValidateHudHeartBeepShockRom, requiresRom: true);
        RunIsolatedValidation(ValidatePauseMenuRom, requiresRom: true);
        RunIsolatedValidation(ValidatePauseMenuFadeColorsRom, requiresRom: true);
        RunIsolatedValidation(ValidatePauseMenuChordPromotionRom, requiresRom: true);
        RunIsolatedValidation(ValidatePauseMenuGatesRom, requiresRom: true);
        RunIsolatedValidation(ValidatePauseMenuHarpGatesRom, requiresRom: true);
        RunIsolatedValidation(ValidatePauseMenuFluteGatesRom, requiresRom: true);
        RunIsolatedValidation(ValidatePauseMenuHarpCompletionRom, requiresRom: true);
        RunIsolatedValidation(ValidatePauseMenuDeathGatesRom, requiresRom: true);
        RunIsolatedValidation(ValidatePauseMenuScrollGatesRom, requiresRom: true);
        RunIsolatedValidation(ValidateHudHeartBeepScrollRom, requiresRom: true);
        RunIsolatedValidation(ValidatePauseMenuShockGatesRom, requiresRom: true);
        RunIsolatedValidation(ValidatePauseMenuGaleGatesRom, requiresRom: true);
        RunIsolatedValidation(ValidatePauseMenuToggleGatesRom, requiresRom: true);
        RunIsolatedValidation(ValidateHudHeartBeepToggleRom, requiresRom: true);
        RunIsolatedValidation(ValidatePauseMenuLockMasksRom, requiresRom: true);
        RunIsolatedValidation(ValidateRingAppraisalTextSpeedsRom, requiresRom: true);
        RunIsolatedValidation(ValidateRingAppraisalRetentionRom, requiresRom: true);
        RunIsolatedValidation(ValidateRingAppraisalRepeatedRemovalRom, requiresRom: true);
        RunIsolatedValidation(ValidateNameEntryKeyboardRom, requiresRom: true);
        RunIsolatedValidation(ValidateNameEntryEditingRom, requiresRom: true);
        RunIsolatedValidation(ValidateNameEntryAutofireRom, requiresRom: true);
        RunIsolatedValidation(ValidateDialoguePagingRom, requiresRom: true);
        RunIsolatedValidation(ValidateDialogueFormattingRom, requiresRom: true);
        RunIsolatedValidation(ValidateDialogueChoicesRom, requiresRom: true);
        RunIsolatedValidation(ValidateDialogueDefaultChoiceRom, requiresRom: true);
        RunIsolatedValidation(ValidateNpcConversationRom, requiresRom: true);
        RunIsolatedValidation(ValidateRoom3ceRom, requiresRom: true);
        RunIsolatedValidation(ValidateRoom3cfRom, requiresRom: true);
        RunIsolatedValidation(ValidateNewGameIntro);
        RunIsolatedValidation(ValidateNewGameIntroRom, requiresRom: true);
        RunIsolatedValidation(ValidateNewGameIntroInputRom, requiresRom: true);
        RunIsolatedValidation(ValidateGameplayScenePreload);
        RunIsolatedValidation(ValidateDeferredGameplayAssets);
        RunIsolatedValidation(ValidatePreparedIntroHandoff);
        RunIsolatedValidation(ValidatePirateShipCourse);
        RunIsolatedValidation(ValidatePirateShipBoarding);
        RunIsolatedValidation(ValidatePirateShipScrollPreload);
        RunIsolatedValidation(ValidatePirateShipScrollPreloadRom, requiresRom: true);
        RunIsolatedValidation(ValidatePirateCaptainExchange);
        RunIsolatedValidation(ValidatePirateShipDeparture);
        RunIsolatedValidation(ValidatePirateCrewDialogueAndCancellation);
        RunIsolatedValidation(ValidatePirateShipNativeRom, requiresRom: true);
        RunIsolatedValidation(ValidateImpaHelpFreeze);
        RunIsolatedValidation(ValidateImpaFollowerScroll);
        RunIsolatedValidation(ValidateImpaGraphicsContinuation);
        RunIsolatedValidation(ValidateBootLoading);
        RunIsolatedValidation(ValidateGameSelect);
        RunIsolatedValidation(ValidateGameSelectAudio, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSoundEngine);
        RunIsolatedValidation(ValidateSoundDriverControls);
        RunIsolatedValidation(ValidateSoundDriverHandoffs);
        RunIsolatedValidation(ValidateSoundApuTiming);
        RunIsolatedValidation(ValidateSoundMixerBoundaries);
        RunIsolatedValidation(ValidateSoundDriverCatalog00To1f);
        RunIsolatedValidation(ValidateSoundDriverCatalog20To3f);
        RunIsolatedValidation(ValidateSoundDriverCatalog40To5f);
        RunIsolatedValidation(ValidateSoundDriverCatalog60To7f);
        RunIsolatedValidation(ValidateSoundDriverCatalog80To9f);
        RunIsolatedValidation(ValidateSoundDriverCataloga0Tobf);
        RunIsolatedValidation(ValidateSoundDriverCatalogc0Tode);
        RunIsolatedValidation(ValidateSoundApplicationBatching);
        RunIsolatedValidation(ValidateSoundOutputTiming);
        RunIsolatedValidation(ValidateSoundShortEffects);
        RunIsolatedValidation(ValidateGraphicsCache);
        RunIsolatedValidation(ValidateSpritePaletteReaders);
        RunIsolatedValidation(ValidateMonochromeFonts);
        RunIsolatedValidation(ValidateBufferedTilemaps);
        RunIsolatedValidation(ValidateNpcPaletteRebuildOffsets);
        RunIsolatedValidation(ValidateCompanionWallMasks);
        RunIsolatedValidation(ValidateBackgroundPaletteState);
        RunIsolatedValidation(ValidateVanillaTilesets);
        RunIsolatedValidation(ValidateDebugFlagMenu);
        RunIsolatedValidation(ValidateDebugObjectSpawner);
        RunIsolatedValidation(ValidateDebugObjectPreviews);
        RunIsolatedValidation(ValidateDebugCollision);
        RunIsolatedValidation(ValidateRemovedDebugRoomShortcuts);
        RunIsolatedValidation(ValidateDeathRespawnCheckpoints);
        RunIsolatedValidation(ValidateSavedStatePreservationRom, requiresRom: true);
        RunIsolatedValidation(ValidateStartupTransitionFromRoom011);
        RunIsolatedValidation(ValidateScreenTransitionSourceBoundaries);
        RunIsolatedValidation(ValidateScreenTransitionSourceTiming);
        RunIsolatedValidation(ValidateScreenTransitionRendering);
        RunIsolatedValidation(ValidateRoomRasterization);
        RunIsolatedValidation(ValidateRoomPackTransitions);
        RunIsolatedValidation(ValidateRoomTransitionSounds);
        RunIsolatedValidation(ValidateScreenTransitionGraphicsPayloads);
        RunIsolatedValidation(ValidateSymmetryTransitionFromRoom022);
        RunIsolatedValidation(ValidateSigns);
        RunIsolatedValidation(ValidateDialogueClockInputIsolation);
        RunIsolatedValidation(ValidateNpcImplementationManifest);
        RunIsolatedValidation(ValidateOceanNpcSelectionRom, requiresRom: true);
        RunIsolatedValidation(ValidateOceanTextExpansionRom, requiresRom: true);
        RunIsolatedValidation(ValidateKingZoraOceanStory);
        RunIsolatedValidation(ValidateKingZoraQuestChoiceHandoff);
        RunIsolatedValidation(ValidateRoom3efSeaFairy);
        RunIsolatedValidation(ValidateRoom3efSeaFairyRom, requiresRom: true);
        RunIsolatedValidation(ValidateOceanScaleAndStormGuardsRom, requiresRom: true);
        RunIsolatedValidation(ValidateOceanZoraPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateOceanZoraAlignmentRom, requiresRom: true);
        RunIsolatedValidation(ValidatePalaceRalphPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateJabuExteriorOpeningRom, requiresRom: true);
        RunIsolatedValidation(ValidateKingZoraSwordSecret);
        RunIsolatedValidation(ValidateNpcs);
        RunIsolatedValidation(ValidateDialogueScreenContext);
        RunIsolatedValidation(ValidateDialoguePaging);
        RunIsolatedValidation(ValidateRooms171And181);
        RunIsolatedValidation(ValidateDekuForestSoldierCutscene);
        RunIsolatedValidation(ValidateDekuForestPalaceCutscene);
        RunIsolatedValidation(ValidatePalaceEntranceGuardCollision);
        RunIsolatedValidation(ValidatePalaceSoldierGatesRom, requiresRom: true);
        RunIsolatedValidation(ValidatePalaceRalphRom, requiresRom: true);
        RunIsolatedValidation(ValidateZeldaRescueRom, requiresRom: true);
        RunIsolatedValidation(ValidateZeldaKidnappedRom, requiresRom: true);
        RunIsolatedValidation(ValidateZeldaRescueLifecycle);
        RunIsolatedValidation(ValidateRoomEventRetirement);
        RunIsolatedValidation(ValidateScriptActorRetirement);
        RunIsolatedValidation(ValidatePalaceFriendlySoldiersRom, requiresRom: true);
        RunIsolatedValidation(ValidateAmbiGuardsRom, requiresRom: true);
        RunIsolatedValidation(ValidateGuardSomariaRemovalRom, requiresRom: true);
        RunIsolatedValidation(ValidatePalaceButtonsRom, requiresRom: true);
        RunIsolatedValidation(ValidatePalaceApproachRom, requiresRom: true);
        RunIsolatedValidation(ValidateCompanionWeaponUpdateGatesRom, requiresRom: true);
        RunIsolatedValidation(ValidateEnemyInitializationGatesRom, requiresRom: true);
        RunIsolatedValidation(ValidateEnemyInitializationRngOrderRom, requiresRom: true);
        RunIsolatedValidation(ValidateOctorokInitializationRom, requiresRom: true);
        RunIsolatedValidation(ValidatePartInitializationGatesRom, requiresRom: true);
        RunIsolatedValidation(ValidateBeamosBeamPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateShadowHagShadowPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateAlwaysUpdatePartsScrollRom, requiresRom: true);
        RunIsolatedValidation(ValidatePatchCreationPhaseRom, requiresRom: true);
        RunIsolatedValidation(ValidatePatchStaircasePublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidatePatchCartPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidatePoePublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateRaftonPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateRaftwreckCenteringRom, requiresRom: true);
        RunIsolatedValidation(ValidateRaftwreckWindRom, requiresRom: true);
        RunIsolatedValidation(ValidateRaftwreckFlashCountersRom, requiresRom: true);
        RunIsolatedValidation(ValidateRaftwreckControllerRom, requiresRom: true);
        RunIsolatedValidation(ValidateRaftwreckMountedRom, requiresRom: true);
        RunIsolatedValidation(ValidateRaftwreckCancellationRom, requiresRom: true);
        RunIsolatedValidation(ValidateRalphRaftonMovementRom, requiresRom: true);
        RunIsolatedValidation(ValidateRalphRaftonAlignmentRom, requiresRom: true);
        RunIsolatedValidation(ValidateTokayTheftMovementRom, requiresRom: true);
        RunIsolatedValidation(ValidateTokayTheftCancellation);
        RunIsolatedValidation(ValidateRickyRawPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateCompanionNativeAdmissionRom, requiresRom: true);
        RunIsolatedValidation(ValidateRickyTornadoPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateGalleryIncomingPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateNativeScreenBoundaryRom, requiresRom: true);
        RunIsolatedValidation(ValidateGalleryReflectionRom, requiresRom: true);
        RunIsolatedValidation(ValidateGalleryDebrisRom, requiresRom: true);
        RunIsolatedValidation(ValidateTokaySocketScriptRom, requiresRom: true);
        RunIsolatedValidation(ValidateTokayCookPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateRosaShovelPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateTokayDimitriPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateTokayDimitriScriptRom, requiresRom: true);
        RunIsolatedValidation(ValidateWildTokayManagerScriptRom, requiresRom: true);
        RunIsolatedValidation(ValidateWildTokayControllerRom, requiresRom: true);
        RunIsolatedValidation(ValidateWildTokayMeatRom, requiresRom: true);
        RunIsolatedValidation(ValidateWildTokayParticipantRom, requiresRom: true);
        RunIsolatedValidation(ValidateWildTokayResultRom, requiresRom: true);
        RunIsolatedValidation(ValidateTokayEscapePublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateTokaySeedlingPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidatePolsVoiceInstrumentGatesRom, requiresRom: true);
        RunIsolatedValidation(ValidateMoonlitInitializationGatesRom, requiresRom: true);
        RunIsolatedValidation(ValidateVolcanoInitializationGatesRom, requiresRom: true);
        RunIsolatedValidation(ValidatePalaceScrollPreloadRom, requiresRom: true);
        RunIsolatedValidation(ValidatePalacePossessionRom, requiresRom: true);
        RunIsolatedValidation(ValidateBlackTowerSeedRom, requiresRom: true);
        RunIsolatedValidation(ValidateBlackTowerSeedGates);
        RunIsolatedValidation(ValidateBlackTowerConfrontationRom, requiresRom: true);
        RunIsolatedValidation(ValidateBlackTowerConfrontationCancellation);
        RunIsolatedValidation(ValidateBlackTowerFlamesRom, requiresRom: true);
        RunIsolatedValidation(ValidateBlackTowerBlockerPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateBlackTowerPatrolPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateVeranSpiderRom, requiresRom: true);
        RunIsolatedValidation(ValidateVeranSpiderDrawingRom, requiresRom: true);
        RunIsolatedValidation(ValidateVeranSpiderItemsRom, requiresRom: true);
        RunIsolatedValidation(ValidateBlackTowerPossessionRom, requiresRom: true);
        RunIsolatedValidation(ValidateBlackTowerPossessionScrollRom, requiresRom: true);
        RunIsolatedValidation(ValidateVeranFairyRom, requiresRom: true);
        RunIsolatedValidation(ValidateVeranFairyProjectileRom, requiresRom: true);
        RunIsolatedValidation(ValidateBlackTowerEscapeAttemptRom, requiresRom: true);
        RunIsolatedValidation(ValidateNpcTerrainBoundsRom, requiresRom: true);
        RunIsolatedValidation(ValidateVeranFinalTurtleRom, requiresRom: true);
        RunIsolatedValidation(ValidateTwinrovaRom, requiresRom: true);
        RunIsolatedValidation(ValidateTwinrovaProjectileRom, requiresRom: true);
        RunIsolatedValidation(ValidateTwinrovaAllocationRom, requiresRom: true);
        RunIsolatedValidation(ValidateVeranBeeContactRom, requiresRom: true);
        RunIsolatedValidation(ValidateVeranBeeShieldRom, requiresRom: true);
        RunIsolatedValidation(ValidateVeranBeeAllocationRom, requiresRom: true);
        RunIsolatedValidation(ValidateVeranFinalShieldRom, requiresRom: true);
        RunIsolatedValidation(ValidateVeranFinalBumpRom, requiresRom: true);
        RunIsolatedValidation(ValidateVeranBossItemsRom, requiresRom: true);
        RunIsolatedValidation(ValidateVeranBossSomariaRom, requiresRom: true);
        RunIsolatedValidation(ValidateVeranChildBeeItemsRom, requiresRom: true);
        RunIsolatedValidation(ValidateVeranChildBeeGameplayRom, requiresRom: true);
        RunIsolatedValidation(ValidateVeranFaceRom, requiresRom: true);
        RunIsolatedValidation(ValidateVeranOutgoingSwirlRom, requiresRom: true);
        RunIsolatedValidation(ValidateVeranDeathFadeRom, requiresRom: true);
        RunIsolatedValidation(ValidateBlackTowerEndingOutdoorRom, requiresRom: true);
        RunIsolatedValidation(ValidateBlackTowerEndingPalaceRom, requiresRom: true);
        RunIsolatedValidation(ValidateBlackTowerEndingFarewellRom, requiresRom: true);
        RunIsolatedValidation(ValidateBlackTowerRestoredFamilyRom, requiresRom: true);
        RunIsolatedValidation(ValidateBlackTowerRestoredRabbitsRom, requiresRom: true);
        RunIsolatedValidation(ValidateBlackTowerEndingScreensRom, requiresRom: true);
        RunIsolatedValidation(ValidateBlackTowerCreditsTitleRom, requiresRom: true);
        RunIsolatedValidation(ValidateLinkedCreditsTitleRom, requiresRom: true);
        RunIsolatedValidation(ValidateLinkedCreditsZeldaRom, requiresRom: true);
        RunIsolatedValidation(ValidateLinkedCreditsTroupeRom, requiresRom: true);
        RunIsolatedValidation(ValidateLinkedCreditsFamilyRom, requiresRom: true);
        RunIsolatedValidation(ValidateLinkedCreditsCompanionsRom, requiresRom: true);
        RunIsolatedValidation(ValidateLinkedCreditsStaffRollRom, requiresRom: true);
        RunIsolatedValidation(ValidateLinkedEndingFinaleRom, requiresRom: true);
        RunIsolatedValidation(ValidateBlackTowerCreditsMakuRom, requiresRom: true);
        RunIsolatedValidation(ValidateCreditsHorizontalRom, requiresRom: true);
        RunIsolatedValidation(ValidateCreditsPerformanceRom, requiresRom: true);
        RunIsolatedValidation(ValidateCreditsSwordRom, requiresRom: true);
        RunIsolatedValidation(ValidateCreditsConstructionRom, requiresRom: true);
        RunIsolatedValidation(ValidateCreditsVerticalRom, requiresRom: true);
        RunIsolatedValidation(ValidateEndingFinaleRom, requiresRom: true);
        RunIsolatedValidation(ValidateEndingSecretRom, requiresRom: true);
        RunIsolatedValidation(ValidateGameTransferSecretRom, requiresRom: true);
        RunIsolatedValidation(ValidateBackgroundAnimationInitializationRom, requiresRom: true);
        RunIsolatedValidation(ValidateBlackTowerPossessionCancellation);
        RunIsolatedValidation(ValidateAmbiLinkStateRom, requiresRom: true);
        RunIsolatedValidation(ValidatePalaceRescueRom, requiresRom: true);
        RunIsolatedValidation(ValidateNayruRescueWarpRom, requiresRom: true);
        RunIsolatedValidation(ValidateNayruRescueMovementPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateNayruRescueNativePublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateRoom173SoldierPair);
        RunIsolatedValidation(ValidateSharedTownNpcRecords);
        RunIsolatedValidation(ValidateForestNpcRecords);
        RunIsolatedValidation(ValidatePostgameNpcRecords);
        RunIsolatedValidation(ValidateAdlarAndRupeeGift);
        RunIsolatedValidation(ValidatePastNayruAndImpaRecords);
        RunIsolatedValidation(ValidateWaitingNayruAnimals);
        RunIsolatedValidation(ValidateCheapScrubPurchases);
        RunIsolatedValidation(ValidateAdvanceShopRecord);
        RunIsolatedValidation(ValidateAdvanceShopMovementPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateRalphBeforeCurrentsRecord);
        RunIsolatedValidation(ValidateRoom174PastOldLady);
        RunIsolatedValidation(ValidateRoom177PastOldLady);
        RunIsolatedValidation(ValidateRoom046OldLady);
        RunIsolatedValidation(ValidateRoom166Villager);
        RunIsolatedValidation(ValidateRoom147Villager);
        RunIsolatedValidation(ValidateRoom147Zelda);
        RunIsolatedValidation(ValidateRoom5f1Zelda);
        RunIsolatedValidation(ValidateRoom5f1ZeldaRom, requiresRom: true);
        RunIsolatedValidation(ValidateRoom190DekuScrub);
        RunIsolatedValidation(ValidateRoom168Woman);
        RunIsolatedValidation(ValidateRoom168LinkedSubrosian);
        RunIsolatedValidation(ValidateRoom165Woman);
        RunIsolatedValidation(ValidateRoom165Ambi);
        RunIsolatedValidation(ValidateRoom165Ralph);
        RunIsolatedValidation(ValidateIslandBusinessScrubs);
        RunIsolatedValidation(ValidateRoom1cbRosa);
        RunIsolatedValidation(ValidateRoom2fdRosa);
        RunIsolatedValidation(ValidateTingleSecret);
        RunIsolatedValidation(ValidateRooms182And192NpcInteractions);
        RunIsolatedValidation(ValidateRoom183MiscManAndDrops);
        RunIsolatedValidation(ValidateRoom184StoneRabbitsAndSoldier);
        RunIsolatedValidation(ValidateRooms193And194NpcInteractions);
        RunIsolatedValidation(ValidateRoom22fPostman, requiresRom: true);
        RunIsolatedValidation(ValidateRoom3f7KnowItAllBirds);
        RunIsolatedValidation(ValidateRoom24eOldMan);
        RunIsolatedValidation(ValidateRoom5ecLibraryNpcs);
        RunIsolatedValidation(ValidateRoom5e4FairyPowder);
        RunIsolatedValidation(ValidateRoom5e4BookPaths);
        RunIsolatedValidation(ValidateRoom5e4LibrarySecret);
        RunIsolatedValidation(ValidateLibraryTransitionInitialization);
        RunIsolatedValidation(ValidateLibraryCancellation);
        RunIsolatedValidation(ValidateRoom5c8BookOfSeals);
        RunIsolatedValidation(ValidateRoom5d0LibraryReaders);
        RunIsolatedValidation(ValidatePresentLibraryCancellationAndMasks);
        RunIsolatedValidation(ValidateLibraryReadersRom, requiresRom: true);
        RunIsolatedValidation(ValidateLibraryBookRewardRom, requiresRom: true);
        RunIsolatedValidation(ValidateLibraryPodiumPathRom, requiresRom: true);
        RunIsolatedValidation(ValidateRoom23eToiletHand);
        RunIsolatedValidation(ValidateRoom2e9ShootingGallery);
        RunIsolatedValidation(ValidateRoom39eInteractions);
        RunIsolatedValidation(ValidateRoom3aeInteractions);
        RunIsolatedValidation(ValidateRoom20eNpcInteractions);
        RunIsolatedValidation(ValidateHouse20eEntry);
        RunIsolatedValidation(ValidateRoom10eBottomEntry);
        RunIsolatedValidation(ValidateTroyHouseRooms);
        RunIsolatedValidation(ValidateRooms145And3fcNpcInteractions);
        RunIsolatedValidation(ValidateRoom148NpcInteractions);
        RunIsolatedValidation(ValidateRoom149FamilyInteractions);
        RunIsolatedValidation(ValidateRoom149FamilyScreenTransition);
        RunIsolatedValidation(ValidateRoom149StonePresentationRom, requiresRom: true);
        RunIsolatedValidation(ValidateRoom157NpcInteractions);
        RunIsolatedValidation(ValidateRoom158NpcInteractions);
        RunIsolatedValidation(ValidateRoom175NpcInteractions);
        RunIsolatedValidation(ValidateRoom176NpcInteractions);
        RunIsolatedValidation(ValidateRoom186NpcInteractions);
        RunIsolatedValidation(ValidateLowerBlackTowerInteractions);
        RunIsolatedValidation(ValidateNpcFlagVisibility);
        RunIsolatedValidation(ValidateRunningBipinPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateGraveyardGhostKidsCutscene);
        RunIsolatedValidation(ValidateBipinBlossomNaming);
        RunIsolatedValidation(ValidateFamilyNpcScripts);
        RunIsolatedValidation(ValidateFamilyChildSlackerReward);
        RunIsolatedValidation(ValidateFamilyChildArboristSeed);
        RunIsolatedValidation(ValidateFamilyChildNativeMotion);
        RunIsolatedValidation(ValidateFamilyBlossomStage6Advice);
        RunIsolatedValidation(ValidateFamilyChildWarriorReward);
        RunIsolatedValidation(ValidateFamilyChildSingerSong);
        RunIsolatedValidation(ValidateFaroreScript);
        RunIsolatedValidation(ValidateFaroreDialogueInput);
        RunIsolatedValidation(ValidateFaroreChestPresentation);
        RunIsolatedValidation(ValidateFaroreUpgradePresentation);
        RunIsolatedValidation(ValidateFaroreChestAllocationFailure);
        RunIsolatedValidation(ValidateFaroreSecretResponses);
        RunIsolatedValidation(ValidateFaroreRewards);
        RunIsolatedValidation(ValidateFaroreUnlinkedSecrets);
        RunIsolatedValidation(ValidateFaroreUpgradeVariants);
        RunIsolatedValidation(ValidateImpaIntroEncounter);
        RunIsolatedValidation(ValidateInitialNayruBearReplay);
        RunIsolatedValidation(ValidateInitialNayruObjectArithmetic);
        RunIsolatedValidation(ValidateInitialNayruLinkedGift);
        RunIsolatedValidation(ValidateInitialNayruStoneChild);
        RunIsolatedValidation(ValidateNayruStoneChildPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateCleanSeasZoraPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateCleansedFairyPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateJabuBubblePublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateSeaFairyRayPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateInitialNayruSingingBoundary);
        RunIsolatedValidation(ValidateInitialNayruRecovery);
        RunIsolatedValidation(ValidateInitialNayruPossessionCounters);
        RunIsolatedValidation(ValidateMakuTreeDisappearanceCutscene);
        RunIsolatedValidation(ValidateMakuSproutRescueCutscene);
        RunIsolatedValidation(ValidateRoom05bCompanionTutorial);
        RunIsolatedValidation(ValidateRooms079And089Interactions);
        RunIsolatedValidation(ValidateRoom025Carpenters);
        RunIsolatedValidation(ValidateSymmetryNpcs);
        RunIsolatedValidation(ValidatePatchRestoration);
        RunIsolatedValidation(ValidateSymmetryNutHandoff);
        RunIsolatedValidation(ValidateSymmetrySecrets);
        RunIsolatedValidation(ValidateTuniNutPlacement);
        RunIsolatedValidation(ValidateTuniNutPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateSymmetryHouseExitPalette);
        RunIsolatedValidation(ValidateSymmetryFidelity);
        RunIsolatedValidation(ValidateSymmetryDungeonEntrance);
        RunIsolatedValidation(ValidateVolcanoEruption);
        RunIsolatedValidation(ValidateVolcanoRockLifecycle);
        RunIsolatedValidation(ValidateVolcanoShakeRng);
        RunIsolatedValidation(ValidateVolcanoRumblePauses);
        RunIsolatedValidation(ValidateFallingBoulderMotion);
        RunIsolatedValidation(ValidateFallingBoulderRooms);
        RunIsolatedValidation(ValidateFallingBoulderContact);
        RunIsolatedValidation(ValidateRoom06aRickyGloves);
        RunIsolatedValidation(ValidateRickyScriptedCompanionRom, requiresRom: true);
        RunIsolatedValidation(ValidateRickyInteractionPlacementRom, requiresRom: true);
        RunIsolatedValidation(ValidateMooshScriptedCompanionRom, requiresRom: true);
        RunIsolatedValidation(ValidateMooshInteractionPlacementRom, requiresRom: true);
        RunIsolatedValidation(ValidateSharedRickyInitialStateRom, requiresRom: true);
        RunIsolatedValidation(ValidateRickyRiding);
        RunIsolatedValidation(ValidateCompanionWaitingFidelity);
        RunIsolatedValidation(ValidateMountedCompanionHurtbox);
        RunIsolatedValidation(ValidateMooshCliffFidelity);
        RunIsolatedValidation(ValidateCompanionAttackFidelity);
        RunIsolatedValidation(ValidateRoom098RickyGlovesPickup);
        RunIsolatedValidation(ValidateRoom06bMooshGoodbye);
        RunIsolatedValidation(ValidateMooshGoodbyePlacementRom, requiresRom: true);
        RunIsolatedValidation(ValidateScriptedCompanionScrollRom, requiresRom: true);
        RunIsolatedValidation(ValidateForestCompanionBodiesRom, requiresRom: true);
        RunIsolatedValidation(ValidateForestPlacementCapacityRom, requiresRom: true);
        RunIsolatedValidation(ValidateForestFluteHandoffRom, requiresRom: true);
        RunIsolatedValidation(ValidateForestRescueHandoffRom, requiresRom: true);
        RunIsolatedValidation(ValidateForestControllerScrollRom, requiresRom: true);
        RunIsolatedValidation(ValidateRoom06cMooshRescue);
        RunIsolatedValidation(ValidateMakuTreeSavedCutscene);
        RunIsolatedValidation(ValidateMakuTreeAdviceAndLayout);
        RunIsolatedValidation(ValidateMakuTreeFlowerTransitionPresentation);
        RunIsolatedValidation(ValidateMakuSeedSequence);
        RunIsolatedValidation(ValidateMakuLinkedRevealActorsRom, requiresRom: true);
        RunIsolatedValidation(ValidateMakuSeedReturnAndCancellation);
        RunIsolatedValidation(ValidateMakuLateAdviceProgression);
        RunIsolatedValidation(ValidateRoom056Comedian);
        RunIsolatedValidation(ValidateRoom07cPoe);
        RunIsolatedValidation(ValidateRoom22ePoe);
        RunIsolatedValidation(ValidateRoom20fCheval);
        RunIsolatedValidation(ValidateRoom179RalphAfterCheval);
        RunIsolatedValidation(ValidateRoom197RalphAfterRafton);
        RunIsolatedValidation(ValidateRooms21eAnd21fRafton);
        RunIsolatedValidation(ValidateRaft);
        RunIsolatedValidation(ValidateRaftFidelity);
        RunIsolatedValidation(ValidateRaftwreckCutscene);
        RunIsolatedValidation(ValidateTokayTheftCutscene);
        RunIsolatedValidation(ValidateTokayIslandInteractions);
        RunIsolatedValidation(ValidateTokayItemRecoveryGameplay);
        RunIsolatedValidation(ValidateTokayRecoveryScriptRom, requiresRom: true);
        RunIsolatedValidation(ValidateTokayGenericNpcRom, requiresRom: true);
        RunIsolatedValidation(ValidateTokayShopkeeperScriptRom, requiresRom: true);
        RunIsolatedValidation(ValidateTokayMuseumStatuesRom, requiresRom: true);
        RunIsolatedValidation(ValidateTokayShieldScriptRom, requiresRom: true);
        RunIsolatedValidation(ValidateTokayVineScriptRom, requiresRom: true);
        RunIsolatedValidation(ValidateTokayCookScriptRom, requiresRom: true);
        RunIsolatedValidation(ValidateTokayTradingGameplay);
        RunIsolatedValidation(ValidateTokayNativeFidelity);
        RunIsolatedValidation(ValidateTokayBusinessScrubs);
        RunIsolatedValidation(ValidateTokayPresentationAndSocket);
        RunIsolatedValidation(ValidateTokaySecret);
        RunIsolatedValidation(ValidateRoom35eSubrosian);
        RunIsolatedValidation(ValidateRoom3f8Npcs);
        RunIsolatedValidation(ValidatePlenSecret);
        RunIsolatedValidation(ValidateTokayDimitriScrollEntry);
        RunIsolatedValidation(ValidateTokayDimitriDeparture);
        RunIsolatedValidation(ValidateWildTokayGameplay);
        RunIsolatedValidation(ValidateWildTokayLossAndCancellation);
        RunIsolatedValidation(ValidateTokayRescueEmberEffects);
        RunIsolatedValidation(ValidateDimitriCompanion);
        RunIsolatedValidation(ValidateDimitriCarrying);
        RunIsolatedValidation(ValidateDimitriFlute);
        RunIsolatedValidation(ValidateFlutePresentation);
        RunIsolatedValidation(ValidateDebugRickyFlute);
        RunIsolatedValidation(ValidateDebugDimitriFlute);
        RunIsolatedValidation(ValidateDebugMooshFlute);
        RunIsolatedValidation(ValidateDimitriWaterReturn);
        RunIsolatedValidation(ValidateDimitriCliff);
        RunIsolatedValidation(ValidateDimitriUnmountedHole);
        RunIsolatedValidation(ValidateDimitriForestRescue);
        RunIsolatedValidation(ValidateDimitriForestRescueLinked);
        RunIsolatedValidation(ValidateDimitriForestEntry);
        RunIsolatedValidation(ValidateRoom034Interactions);
        RunIsolatedValidation(ValidateRickyForestQuest);
        RunIsolatedValidation(ValidateRickyForestQuestLinked);
        RunIsolatedValidation(ValidateMooshForestQuest);
        RunIsolatedValidation(ValidateMooshForestQuestLinked);
        RunIsolatedValidation(ValidateDimitriForestQuest);
        RunIsolatedValidation(ValidateDimitriForestQuestLinked);
        RunIsolatedValidation(ValidateForestHintFairies);
        RunIsolatedValidation(ValidateRoom070ForestFairySecret);
        RunIsolatedValidation(ValidateTokayIslandWorldObjects);
        RunIsolatedValidation(ValidateTalusPeaksVines);
        RunIsolatedValidation(ValidateRoom2e6MaskSalesman);
        RunIsolatedValidation(ValidateRoom2f5OldZora);
        RunIsolatedValidation(ValidateRoom2e7Mamamu);
        RunIsolatedValidation(ValidateRoom2e7MamamuDog);
        RunIsolatedValidation(ValidateMamamuRoamingDog);
        RunIsolatedValidation(ValidateRoom5c3Gorons);
        RunIsolatedValidation(ValidateRoom5c3GoronBoundaries);
        RunIsolatedValidation(ValidateRoom5c3GoronEntry);
        RunIsolatedValidation(ValidateGoronDanceScrollEntry);
        RunIsolatedValidation(ValidateGoronFileLoad);
        RunIsolatedValidation(ValidateRoom2ffDanceSubrosians);
        RunIsolatedValidation(ValidateNpcInitializationVisibility);
        RunIsolatedValidation(ValidateEventNpcArrivalVisibility);
        RunIsolatedValidation(ValidateDeferredEventArrivalVisibility);
        RunIsolatedValidation(ValidateGoronVillagers);
        RunIsolatedValidation(ValidateGoronTrades);
        RunIsolatedValidation(ValidateGoronBombStatues);
        RunIsolatedValidation(ValidateGoronDance);
        RunIsolatedValidation(ValidateGoronGallery);
        RunIsolatedValidation(ValidateGoronBigBang);
        RunIsolatedValidation(ValidateGoronBigBangPartLifetime);
        RunIsolatedValidation(ValidateGoronBigBangExplosion);
        RunIsolatedValidation(ValidateGoronTargetCarts);
        RunIsolatedValidation(ValidateTroySecret);
        RunIsolatedValidation(ValidateGoronTunnel);
        RunIsolatedValidation(ValidateGoronHints);
        RunIsolatedValidation(ValidateRoom2e8DumbbellMan);
        RunIsolatedValidation(ValidateRoom38fTokkey);
        RunIsolatedValidation(ValidateTokkeyMovementPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateRoom050BombUpgradeFairy);
        RunIsolatedValidation(ValidateRoom2f3DepressedBoy);
        RunIsolatedValidation(ValidateNayruIntroCutscene);
        RunIsolatedValidation(ValidateRalphPortalDepartureEvent);
        RunIsolatedValidation(ValidateRalphPortalMovementPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateAnimations);
        RunIsolatedValidation(ValidateLinkItemGeneratedData);
        RunIsolatedValidation(ValidateSwordBush);
        RunIsolatedValidation(ValidateAirborneSwordRendering);
        RunIsolatedValidation(ValidateShield);
        RunIsolatedValidation(ValidateBombs);
        RunIsolatedValidation(ValidateSeedSatchel);
        RunIsolatedValidation(ValidateSeedShooter);
        RunIsolatedValidation(ValidateScentSeed);
        RunIsolatedValidation(ValidateGaleSeeds);
        RunIsolatedValidation(ValidateGaleSeedTutorial);
        RunIsolatedValidation(ValidateHarp);
        RunIsolatedValidation(ValidateHarpPlaybackRom, requiresRom: true);
        RunIsolatedValidation(ValidateHarpEffectsRom, requiresRom: true);
        RunIsolatedValidation(ValidateSeedTrees);
        RunIsolatedValidation(ValidateRoom180OwlStatue);
        RunIsolatedValidation(ValidateGashaSpots);
        RunIsolatedValidation(ValidateMapleEvents, requiresRom: true);
        RunIsolatedValidation(ValidateSeasonsMapleEncounters, requiresRom: true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSeasonsMapleEggRom, requiresRom: true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateObjectSpeedTable);
        RunIsolatedValidation(ValidateEnemyBehaviorTables);
        RunIsolatedValidation(ValidateEnemyMovementReturnFlags);
        RunIsolatedValidation(ValidateEnemyCornerCharges);
        RunIsolatedValidation(ValidateEnemyPlacementRules);
        RunIsolatedValidation(ValidateEnemyObjectPlacementOrder);
        RunIsolatedValidation(ValidatePlacementScratch);
        RunIsolatedValidation(ValidateRoom465PolsVoices);
        RunIsolatedValidation(ValidateRoom462Moldorms);
        RunIsolatedValidation(ValidateHardhatAndSpinyBeetles);
        RunIsolatedValidation(ValidateSpikedBeetles);
        RunIsolatedValidation(ValidateKeese);
        RunIsolatedValidation(ValidatePeahat);
        RunIsolatedValidation(ValidateTektiteSourceBehavior);
        RunIsolatedValidation(ValidateSwordMaskedMoblinSourceBehavior);
        RunIsolatedValidation(ValidateRoom060Enemies);
        RunIsolatedValidation(ValidateRoom060EnemyCombat);
        RunIsolatedValidation(ValidateGraveyardCrowsAndDropProducers);
        RunIsolatedValidation(ValidateCrowPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateMissingEnemyVariantsRom, requiresRom: true);
        RunIsolatedValidation(ValidateMissingEnemyPlacements);
        RunIsolatedValidation(ValidateOffscreenCrowFlockRom, requiresRom: true);
        RunIsolatedValidation(ValidateSpinyVariantsRom, requiresRom: true);
        RunIsolatedValidation(ValidateCrowChargeCountersRom, requiresRom: true);
        RunIsolatedValidation(ValidateCuccoAttackerPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateCuccoHopPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateEyesoarChildPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateEyesoarBodyPublicationRom, requiresRom: true);
        RegisterValidationMatrix(ValidateFloormasterPlacementPublicationRom, 32, 4);
        RunIsolatedValidation(ValidateFlyingTilePublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateFountainHeartPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateGhiniPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateGiantGhiniBodyRom, requiresRom: true);
        RunIsolatedValidation(ValidateGiantGhiniChildRom, requiresRom: true);
        RunIsolatedValidation(ValidateGiantGhiniContactRom, requiresRom: true);
        RunIsolatedValidation(ValidateBossInitializationRom, requiresRom: true);
        RunIsolatedValidation(ValidateBossHeaderBindings);
        RunIsolatedValidation(ValidateHeadThwompDropperPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateHeadThwompFireballPublicationRom, requiresRom: true);
        RegisterValidationMatrix(ValidateHeadThwompCircularPublicationRom, 32, 4);
        RunIsolatedValidation(ValidateKingMoblinBombPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateKingMoblinMinionHandoffRom, requiresRom: true);
        RunIsolatedValidation(ValidateKingMoblinBodyPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateLeeverPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateMoblinBoomerangPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateMoblinBoomerangBirthRom, requiresRom: true);
        RunIsolatedValidation(ValidateMoldormPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidatePeahatTerrainRom, requiresRom: true);
        RunIsolatedValidation(ValidatePlasmarinePublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidatePumpkinBodyPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidatePumpkinStompPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidatePumpkinGhostSeekRom, requiresRom: true);
        RegisterValidationMatrix(ValidatePumpkinGhostTerrainRom, 4, 1);
        RunIsolatedValidation(ValidatePumpkinProjectileBirthRom, requiresRom: true);
        RunIsolatedValidation(ValidatePumpkinProjectileMotionRom, requiresRom: true);
        RunIsolatedValidation(ValidateShadowHagBodyPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateShadowHagBugPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateStalfosBoneBouncePublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateStalfosBoneFlightPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateStalfosWalkPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateStalfosDodgePublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateOctoroks);
        RunIsolatedValidation(ValidateOctorokItemDispatchRom, requiresRom: true);
        RunIsolatedValidation(ValidateRiverZoraItemDispatchRom, requiresRom: true);
        RunIsolatedValidation(ValidateWallmasterCollisionIdentityRom, requiresRom: true);
        RunIsolatedValidation(ValidateWallmasterBiggoronMaskRom, requiresRom: true);
        RunIsolatedValidation(ValidateOctorokMovementMemoryRom, requiresRom: true);
        RunIsolatedValidation(ValidatePeahatMovementMemoryRom, requiresRom: true);
        RunIsolatedValidation(ValidateStalfosMovementMemoryRom, requiresRom: true);
        RunIsolatedValidation(ValidateMovingOrbMovementMemoryRom, requiresRom: true);
        RunIsolatedValidation(ValidateMovingPlatformMovementMemoryRom, requiresRom: true);
        RunIsolatedValidation(ValidateCircularPlatformMovementMemoryRom, requiresRom: true);
        RunIsolatedValidation(ValidateRoom043Enemies);
        RunIsolatedValidation(ValidateBuzzBlobPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateScentSeedAttraction);
        RunIsolatedValidation(ValidateTokayIslandEnemies);
        RunIsolatedValidation(ValidateArrowMoblins);
        RunIsolatedValidation(ValidateCrownDungeonArrowMoblins);
        RunIsolatedValidation(ValidateHerosCavePuzzles);
        RunIsolatedValidation(ValidateSharedDungeonScripts);
        RunIsolatedValidation(ValidateSavedMonkeysRom);
        RunIsolatedValidation(ValidateSavedMonkeyAdmissionRom);
        RunIsolatedValidation(ValidateSavedMonkeyTalkRom);
        RunIsolatedValidation(ValidateFaroreMemory);
        RunIsolatedValidation(ValidateSecretListRom);
        RunIsolatedValidation(ValidateSharedSwitchesAndSarcophagi);
        RunIsolatedValidation(ValidateSharedDecorationsAndGasha);
        RunIsolatedValidation(ValidateSharedEntryText);
        RunIsolatedValidation(ValidateSymmetryCompanionBarrier);
        RunIsolatedValidation(ValidateHerosCaveSignals);
        RunIsolatedValidation(ValidateHerosCavePortals);
        RunIsolatedValidation(ValidateHerosCavePortalScroll);
        RunIsolatedValidation(ValidateHerosCaveRewards);
        RunIsolatedValidation(ValidateCrownDungeonBeamosSourceData);
        RunIsolatedValidation(ValidateCrownDungeonBeamosTiming);
        RunIsolatedValidation(ValidateCrownDungeonBeamosBeam);
        RunIsolatedValidation(ValidateCrownDungeonFireballShooterSourceData);
        RunIsolatedValidation(ValidateCrownDungeonLikeLikeSourceData);
        RunIsolatedValidation(ValidateCrownDungeonLikeLikeStateMachine);
        RunIsolatedValidation(ValidateCrownDungeonLikeLikeContact);
        RunIsolatedValidation(ValidateCrownDungeonLikeLikeSeeds);
        RunIsolatedValidation(ValidateCrownDungeonBallChainSourceData);
        RunIsolatedValidation(ValidateCrownDungeonBallChainMotion);
        RunIsolatedValidation(ValidateCrownDungeonSpikedBallCollisions);
        RunIsolatedValidation(ValidateCrownDungeonBallChainRoom);
        RunIsolatedValidation(ValidateCrownDungeonBallChainSeeds);
        RunIsolatedValidation(ValidateBallChainStatus);
        RunIsolatedValidation(ValidateEnemyStatusCounter);
        RunIsolatedValidation(ValidateEnemyHighKnockback);
        RunIsolatedValidation(ValidateCrownDungeonSmasherSourceData);
        RunIsolatedValidation(ValidateCrownDungeonSmasherMotion);
        RunIsolatedValidation(ValidateCrownDungeonSmasherGrabProtocol);
        RunIsolatedValidation(ValidateCrownDungeonSmasherThrowMotion);
        RunIsolatedValidation(ValidateCrownDungeonSmasherDeath);
        RunIsolatedValidation(ValidateCrownDungeonSmasherInitialization);
        RunIsolatedValidation(ValidateCrownDungeonSmasherLiveAllocation);
        RunIsolatedValidation(ValidateCrownDungeonSmasherRoomLifecycle);
        RunIsolatedValidation(ValidateCrownDungeonSmasherWeaponResponses);
        RunIsolatedValidation(ValidateCrownDungeonSmasherGroundPush);
        RunIsolatedValidation(ValidateCrownDungeonSmasherBraceletLoop);
        RunIsolatedValidation(ValidateCrownDungeonSmasherReservedCollision);
        RunIsolatedValidation(ValidateCrownDungeonSmasherSwitchHook);
        RunIsolatedValidation(ValidateCrownDungeonSmasherRoomEntry);
        RunIsolatedValidation(ValidateCrownDungeonSmasherHeldExpiration);
        RunIsolatedValidation(ValidateCrownDungeonSmasherRewardHandoff);
        RunIsolatedValidation(ValidateCrownDungeonSomariaPlacement);
        RunIsolatedValidation(ValidateCrownDungeonSomariaGraphics);
        RunIsolatedValidation(ValidateCrownDungeonSomariaGroundStates);
        RunIsolatedValidation(ValidateCrownDungeonSomariaCarryThrow);
        RunIsolatedValidation(ValidateCrownDungeonSomariaSwing);
        RunIsolatedValidation(ValidateSomariaLiveBlock);
        RunIsolatedValidation(ValidateSomariaReplacementRom, requiresRom: true);
        RunIsolatedValidation(ValidateSomariaSwingRom, requiresRom: true);
        RunIsolatedValidation(ValidateBiggoronSwordDataRom, requiresRom: true);
        RunIsolatedValidation(ValidateBombchuDataRom, requiresRom: true);
        RunIsolatedValidation(ValidateBombchuGameplayRom, requiresRom: true);
        RunIsolatedValidation(ValidateBiggoronSwordGameplayRom, requiresRom: true);
        RunIsolatedValidation(ValidateSeasonsBiggoronSwordRom, requiresRom: true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateBiggoronSwordNoKnockbackRom, requiresRom: true);
        RunIsolatedValidation(ValidateSomariaSideViewRom, requiresRom: true);
        RunIsolatedValidation(ValidateSomariaHazardsRom, requiresRom: true);
        RunIsolatedValidation(ValidateSomariaBlockRom, requiresRom: true);
        RunIsolatedValidation(ValidateSomariaPushRom, requiresRom: true);
        RunIsolatedValidation(ValidateSomariaCarryThrowRom, requiresRom: true);
        RunIsolatedValidation(ValidateSomariaCarryCancellationRom, requiresRom: true);
        RunIsolatedValidation(ValidateSomariaCollisionData);
        RunIsolatedValidation(ValidateSomariaSpikedBall);
        RunIsolatedValidation(ValidateSomariaEnemyDamage);
        RunIsolatedValidation(ValidateSomariaZol);
        RunIsolatedValidation(ValidateSomariaGel);
        RunIsolatedValidation(ValidateSomariaEnemyContactRom, requiresRom: true);
        RunIsolatedValidation(ValidateCrownSomariaHeldDamage);
        RunIsolatedValidation(ValidateCrownGelItemTiming);
        RunIsolatedValidation(ValidateSomariaSmasherRom, requiresRom: true);
        RunIsolatedValidation(ValidateSmogProjectile);
        RunIsolatedValidation(ValidateSmogProjectileLive);
        RunIsolatedValidation(ValidateSmogWallMovement);
        RunIsolatedValidation(ValidateSmogFireTimer);
        RunIsolatedValidation(ValidateSmogIntro);
        RunIsolatedValidation(ValidateSmogFullEnemySplit);
        RunIsolatedValidation(ValidateSmogFullControllerAllocation);
        RunIsolatedValidation(ValidateSmogSmallCloud);
        RunIsolatedValidation(ValidateSmogMergedCloud);
        RunIsolatedValidation(ValidateSmogLargeCloud);
        RunIsolatedValidation(ValidateSmogCollisions);
        RunIsolatedValidation(ValidateSmogNativeDeath);
        RunIsolatedValidation(ValidateSmogLive);
        RunIsolatedValidation(ValidateSmogControllerData);
        RunIsolatedValidation(ValidateSmogTiles);
        RunIsolatedValidation(ValidateSmogMerge);
        RunIsolatedValidation(ValidateClinkNativeTiming);
        RunIsolatedValidation(ValidateKillPuffNativeTiming);
        RunIsolatedValidation(ValidateSmogDoorAlias);
        RunIsolatedValidation(ValidateCrownEnemyCornerKnockback);
        RunIsolatedValidation(ValidateSmogCommonStates);
        RunIsolatedValidation(ValidateSmogLastProjectileSlot);
        RunIsolatedValidation(ValidateSmogController);
        RunIsolatedValidation(ValidateSmogSentinel);
        RunIsolatedValidation(ValidateSmogPlayerCoordinates);
        RunIsolatedValidation(ValidateSmogLinkLock);
        RunIsolatedValidation(ValidateSmogPlacement);
        RunIsolatedValidation(ValidateSmogEntry);
        RunIsolatedValidation(ValidateSmogOwnerEffects);
        RunIsolatedValidation(ValidateSmogControllerAdapter);
        RunIsolatedValidation(ValidateSmogControllerLive);
        RunIsolatedValidation(ValidateSmogReward);
        RunIsolatedValidation(ValidateSmogSetupReset);
        RunIsolatedValidation(ValidateCrownPlatforms);
        RunIsolatedValidation(ValidateCrownPlatformMovementScratch);
        RunIsolatedValidation(ValidateSeedShooterEyeStatueData);
        RunIsolatedValidation(ValidateSeedShooterEyeStatueState);
        RunIsolatedValidation(ValidateSeedShooterEyeStatueLive);
        RunIsolatedValidation(ValidateCrownEyeChest);
        RunIsolatedValidation(ValidateLinkOnSpawnedChest);
        RunIsolatedValidation(ValidateCrownEyeChestBoundaries, requiresRom: true);
        RunIsolatedValidation(ValidateCrownPatternChests, requiresRom: true);
        RunIsolatedValidation(ValidateCrownPatternHint);
        RunIsolatedValidation(ValidatePushBlockSynchronizerData);
        RunIsolatedValidation(ValidateInteractionSlotOrder);
        RunIsolatedValidation(ValidateSynchronizedPushBlocks, requiresRom: true);
        RunIsolatedValidation(ValidateSynchronizedBlockButton, requiresRom: true);
        RunIsolatedValidation(ValidateSynchronizedBlockScroll, requiresRom: true);
        RunIsolatedValidation(ValidateSynchronizedBlockPending, requiresRom: true);
        RunIsolatedValidation(ValidateCrownPushInitialization, requiresRom: true);
        RunIsolatedValidation(ValidateSynchronizedBlockAllocation, requiresRom: true);
        RunIsolatedValidation(ValidateSynchronizedBlockQueue, requiresRom: true);
        RunIsolatedValidation(ValidateCrownPushContact, requiresRom: true);
        RunIsolatedValidation(ValidateCrownPushDestination, requiresRom: true);
        RunIsolatedValidation(ValidatePuzzleTrapReset, requiresRom: true);
        RunIsolatedValidation(ValidateCrownTrapJump);
        RunIsolatedValidation(ValidateCrownTrapFall);
        RunIsolatedValidation(ValidateCrownWallFollowers);
        RunIsolatedValidation(ValidateLinkSquish);
        RunIsolatedValidation(ValidateWallSquish);
        RunIsolatedValidation(ValidateButtonBridge, requiresRom: true);
        RunIsolatedValidation(ValidateTimedSeedReflectors);
        RunIsolatedValidation(ValidateCrownTorches);
        RunIsolatedValidation(ValidateCrownTorchTileQueue);
        RunIsolatedValidation(ValidateCrownRetractableChest);
        RunIsolatedValidation(ValidateCrownPlacedAllocation);
        RunIsolatedValidation(ValidatePlacedPartPoolRom, requiresRom: true);
        RunIsolatedValidation(ValidateProjectilePartAdmissionRom, requiresRom: true);
        RunIsolatedValidation(ValidateBurnPartAdmissionRom, requiresRom: true);
        RunIsolatedValidation(ValidateArrowPartAdmissionRom, requiresRom: true);
        RunIsolatedValidation(ValidateMoblinSharedHandlerRom, requiresRom: true);
        RunIsolatedValidation(ValidateCuccoPartAdmissionRom, requiresRom: true);
        RunIsolatedValidation(ValidateRemainingPartAdmissionRom, requiresRom: true);
        RunIsolatedValidation(ValidateEnemySlotLifetime, usesAgesFixture: false);
        RunIsolatedValidation(ValidateObjectSlotLifetime, usesAgesFixture: false);
        RunIsolatedValidation(ValidateNativeCategories);
        RunIsolatedValidation(ValidateEnemyAdmissionRom, requiresRom: true);
        RunIsolatedValidation(ValidateMoonlitEnemyAdmissionRom, requiresRom: true);
        RunIsolatedValidation(ValidateScriptEnemyAdmissionRom, requiresRom: true);
        RunIsolatedValidation(ValidateInteractionEffectAdmissionRom, requiresRom: true);
        RunIsolatedValidation(ValidateEraInteractionAdmissionRom, requiresRom: true);
        RunIsolatedValidation(ValidatePickaxeInteractionAdmissionRom, requiresRom: true);
        RunIsolatedValidation(ValidatePickaxePresentationRom, requiresRom: true);
        RunIsolatedValidation(ValidateVolcanoTokayInteractionAdmissionRom, requiresRom: true);
        RunIsolatedValidation(ValidateCuccoReplacementRom, requiresRom: true);
        RunIsolatedValidation(ValidateSeedShooterReservedAngleRom, requiresRom: true);
        RunIsolatedValidation(ValidateUncheckedEffectSoundAliasesRom, requiresRom: true);
        RunIsolatedValidation(ValidateSparkleSoundAliasesRom, requiresRom: true);
        RunIsolatedValidation(ValidateCrownButtons, requiresRom: true);
        RunIsolatedValidation(ValidateCrownButtonHeight, requiresRom: true);
        RunIsolatedValidation(ValidateCrownButtonChestItem);
        RunIsolatedValidation(ValidateChangedTileQueue);
        RunIsolatedValidation(ValidateParentItemUsage);
        RunIsolatedValidation(ValidateDynamicItemSlots);
        RunIsolatedValidation(ValidateCrownDungeonSmasherLinkResponses);
        RunIsolatedValidation(ValidateCrownDungeonBraceletLiftCancellation);
        RunIsolatedValidation(ValidateLikeLikePlayerGrab);
        RunIsolatedValidation(ValidateCrownDungeonFireballShooter);
        RunIsolatedValidation(ValidateFireballCounterRoomEntry);
        RunIsolatedValidation(ValidateNativeFireballCollisions);
        RunIsolatedValidation(ValidateCrownDungeonSwordEnemies);
        RunIsolatedValidation(ValidateCrownDungeonSwordSeedCollisions);
        RunIsolatedValidation(ValidateSymmetryEnemies);
        RunIsolatedValidation(ValidateCheepCheeps);
        RunIsolatedValidation(ValidateCheepCheepPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateArrowDarknuts);
        RunIsolatedValidation(ValidateLynelRom, requiresRom: true);
        RunIsolatedValidation(ValidateLynelGameplayRom, requiresRom: true);
        RunIsolatedValidation(ValidateLynelCombatRom, requiresRom: true);
        RunIsolatedValidation(ValidateLynelPlacementsAndContacts);
        RunIsolatedValidation(ValidatePodobooTowers);
        RunIsolatedValidation(ValidateHostileProjectileLifecycle);
        RunIsolatedValidation(ValidateEnemyShieldBumps);
        RunIsolatedValidation(ValidateLiveEnemyShieldCollisions, requiresRom: true);
        RunIsolatedValidation(ValidateEnemySwordKnockback);
        RunIsolatedValidation(ValidateEnemyDamageBlink);
        RunIsolatedValidation(ValidateEnemyHazards);
        RunIsolatedValidation(ValidateStalfos);
        RunIsolatedValidation(ValidateZolsAndGels);
        RunIsolatedValidation(ValidateItemDrops);
        RunIsolatedValidation(ValidateTerrainShadows);
        RunIsolatedValidation(ValidateMapleDropShadows);
        RunIsolatedValidation(ValidateMapleTransitionVisibility);
        RunIsolatedValidation(ValidateFountainDecorations);
        RunIsolatedValidation(ValidateDiggingEnemies);
        RunIsolatedValidation(ValidateTimePortals);
        RunIsolatedValidation(ValidateTimeWarpLandingFidelity);
        RunIsolatedValidation(ValidateTimePortalContactFidelity);
        RunIsolatedValidation(ValidateHiddenPortalSpots);
        RunIsolatedValidation(ValidateRoom141WaterPushblocks);
        RunIsolatedValidation(ValidateEnterPastEvent);
        RunIsolatedValidation(ValidateEnterPastMovementPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateCrescentIslandPastStairs);
        RunIsolatedValidation(ValidateRoom5ccDiveWarp);
        RunIsolatedValidation(ValidateSharedWarpData, requiresRom: true, usesAgesFixture: false);
        RunIsolatedValidation(ValidateHouseWarp);
        RunIsolatedValidation(ValidateCaveWarps);
        RunIsolatedValidation(ValidateMakuTreeSouthExitReveal);
        RunIsolatedValidation(ValidateTerrain);
        RunIsolatedValidation(ValidateLinkMovementScratch);
        RunIsolatedValidation(ValidateSwordBeamScratch);
        RunIsolatedValidation(ValidateBombMovementScratch);
        RunIsolatedValidation(ValidateBombScrolling);
        RunIsolatedValidation(ValidateSeedMovementScratch);
        RunIsolatedValidation(ValidateDropMovementScratch);
        RunIsolatedValidation(ValidateDropConveyors);
        RunIsolatedValidation(ValidateGaleMovementScratch);
        RunIsolatedValidation(ValidateBoomerangMovementScratch);
        RunIsolatedValidation(ValidateSwitchHookMovementScratch);
        RunIsolatedValidation(ValidateBraceletMovementScratch);
        RunIsolatedValidation(ValidatePushBlockMovementScratch);
        RunIsolatedValidation(ValidateFallingHoleMovementScratch, requiresRom: true);
        RunIsolatedValidation(ValidateLinkTopDownSwimming);
        RunIsolatedValidation(ValidateLinkSideScrollSwimming);
        RunIsolatedValidation(ValidateSideScrollPitRespawn);
        RunIsolatedValidation(ValidateSideScrollSwimmingGameplay);
        RunIsolatedValidation(ValidateLedgeInteractionState);
        RunIsolatedValidation(ValidateFloorDoorRespawnState);
        RunIsolatedValidation(ValidateGetItemState);
        RunIsolatedValidation(ValidateSideScrollSwimmingExits);
        RunIsolatedValidation(ValidateSideScrollSwimmingBubbles);
        RunIsolatedValidation(ValidateSideScrollBubblePublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateSideScrollSwimmingKinematics);
        RunIsolatedValidation(ValidateLinkTerrainEffects);
        RunIsolatedValidation(ValidateSpikeTileLanding);
        RunIsolatedValidation(ValidateHealth);
        RunIsolatedValidation(ValidateLinkDamagePaletteAssets);
        RunIsolatedValidation(ValidateChests);
        RunIsolatedValidation(ValidateChestRoomLookupRom, requiresRom: true);
        RunIsolatedValidation(ValidateInventoryFoundation);
        RunIsolatedValidation(ValidateInventoryByteOwnership, usesAgesFixture: false);
        RunIsolatedValidation(ValidateSaveOptions);
        RunIsolatedValidation(ValidateSaveMenuBackgroundIsolation);
        RunIsolatedValidation(ValidateInventoryIconFidelity);
        RunIsolatedValidation(ValidateRingFunctionality);
        RunIsolatedValidation(ValidateBraceletChestAndPushGate);
        RunIsolatedValidation(ValidatePushBlocks, requiresRom: true);
        RunIsolatedValidation(ValidateDungeonMechanics);
        RunIsolatedValidation(ValidateRoom29eOrbBridge,requiresRom:true);
        RunIsolatedValidation(ValidateRollingRidgeButtonBridges);
        RunIsolatedValidation(ValidateAncientTombEntrance, requiresRom: true);
        RunIsolatedValidation(ValidateMoblinKeepCollapsingFloor);
        RunIsolatedValidation(ValidateRoom054SeedCliffsAndBridge);
        RunIsolatedValidation(ValidateRoom449EchoingHowl);
        RunIsolatedValidation(ValidateRoom44aShadowHagBoss);
        RunIsolatedValidation(ValidateRoom44bMoonlitGrottoInteractions);
        RunIsolatedValidation(ValidateRoom44eMoonlitGrotto);
        RunIsolatedValidation(ValidateRoom44dSubterrorMiniboss);
        RunIsolatedValidation(ValidateRoom456MoonlitGrotto);
        RunIsolatedValidation(ValidateRoom458MoonlitGrotto);
        RunIsolatedValidation(ValidateRoom45eMoonlitGrotto);
        RunIsolatedValidation(ValidateRoom45bMoonlitGrotto);
        RunIsolatedValidation(ValidateFlyingTileBiggoronRom, requiresRom: true);
        RunIsolatedValidation(ValidateFlyingTileBombIdentityRom, requiresRom: true);
        RunIsolatedValidation(ValidateRoom461MoonlitGrotto);
        RunIsolatedValidation(ValidateMoonlitGrottoCrystalCutsceneFreeze);
        RunIsolatedValidation(ValidateRoom464MoonlitGrotto, requiresRom:true);
        RunIsolatedValidation(ValidateDungeonSpinner, requiresRom: true);
        RunIsolatedValidation(ValidateSkullDungeonShroudedStalfos);
        RunIsolatedValidation(ValidateSkullDungeonFallingRopes);
        RunIsolatedValidation(ValidateSkullDungeonBladeTraps);
        RunIsolatedValidation(ValidateSkullDungeonStalfos);
        RunIsolatedValidation(ValidateEnemyLavaAvoidance);
        RunIsolatedValidation(ValidateSkullDungeonGibdos);
        RunIsolatedValidation(ValidateSkullDungeonFireKeese);
        RunIsolatedValidation(ValidateFireKeeseBiggoronHitStatusRom, requiresRom: true);
        RunIsolatedValidation(ValidateFireKeeseBombHitStatusRom, requiresRom: true);
        RunIsolatedValidation(ValidateFireKeeseScreenTransition);
        RunIsolatedValidation(ValidateSwitchHookSourceData);
        RunIsolatedValidation(ValidateSwitchHookFlight);
        RunIsolatedValidation(ValidateSwitchHookTileExchange);
        RunIsolatedValidation(ValidateSwitchHookGibdoExchange);
        RunIsolatedValidation(ValidateSwitchHookStalfosAndRope);
        RunIsolatedValidation(ValidateSwitchHookSandCrab);
        RunIsolatedValidation(ValidateSwitchHookSandCrabRom, requiresRom: true);
        RunIsolatedValidation(ValidateSwitchHookSplitGels);
        RunIsolatedValidation(ValidateSwitchHookGelDamageRom, requiresRom: true);
        RunIsolatedValidation(ValidateSwitchHookShroudedStalfos);
        RunIsolatedValidation(ValidateSwitchHookDeflection);
        RunIsolatedValidation(ValidateSkullDungeonColorGels);
        RunIsolatedValidation(ValidateColorGelPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateSkullDungeonFloors, requiresRom: true);
        RunIsolatedValidation(ValidateSkullDungeonPatterns, requiresRom: true);
        RunIsolatedValidation(ValidateSkullDungeonCubes, requiresRom: true);
        RunIsolatedValidation(ValidateSkullDungeonFillers, requiresRom: true);
        RunIsolatedValidation(ValidateSkullDungeonLevers);
        RunIsolatedValidation(ValidateSkullDungeonPlatforms, requiresRom: true);
        RunIsolatedValidation(ValidateSkullDungeonMinecarts);
        RunIsolatedValidation(ValidateSkullDungeonRails, requiresRom: true);
        RunIsolatedValidation(ValidateSwitchHookDungeonSwitches, requiresRom: true);
        RunIsolatedValidation(ValidateSwitchHookKeese);
        RunIsolatedValidation(ValidateSkullHookDamage);
        RunIsolatedValidation(ValidateSkullPeahatCycle);
        RunIsolatedValidation(ValidateSkullSideViewTraversal);
        RunIsolatedValidation(ValidateSkullMinibossPortal);
        RunIsolatedValidation(ValidateSkullZolCycles);
        RunIsolatedValidation(ValidateSkullZolSword);
        RunIsolatedValidation(ValidateSkullMoldormObjects);
        RunIsolatedValidation(ValidateSkullMoldormReferences);
        RunIsolatedValidation(ValidateSkullMoldormPartWrites);
        RunIsolatedValidation(ValidateSkullMoldormSwordWrite);
        RunIsolatedValidation(ValidateSkullDeathPartLifecycle);
        RunIsolatedValidation(ValidateSkullMoldormItemSwitchWrites);
        RunIsolatedValidation(ValidateSkullMoldormHitTiming);
        RunIsolatedValidation(ValidateSkullMoldormHazards);
        RunIsolatedValidation(ValidateTopDownAirSteering);
        RunIsolatedValidation(ValidatePegasusProjectiles);
        RunIsolatedValidation(ValidateSkullBossPegasus);
        RunIsolatedValidation(ValidateSkullBossSeeds);
        RunIsolatedValidation(ValidateSkullSeedScan);
        RunIsolatedValidation(ValidateSkullNativeSeeds);
        RunIsolatedValidation(ValidateSkullStunMotion);
        RunIsolatedValidation(ValidateSkullOrbScripts, requiresRom: true);
        RunIsolatedValidation(ValidateSkullStationaryOrb, requiresRom: true);
        RunIsolatedValidation(ValidateSkullEnergyBeads);
        RunIsolatedValidation(ValidateBlueEnergyPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateSkullEssenceObjects);
        RunIsolatedValidation(ValidateArmosWarriorSourceData);
        RunIsolatedValidation(ValidateArmosBodyPublicationRom, requiresRom: true);
        RunIsolatedValidation(ValidateEyesoarSourceData);
        RunIsolatedValidation(ValidateEyesoarFight);
        RunIsolatedValidation(ValidateSkullEssenceSequence);
        RunIsolatedValidation(ValidateCrownEssence);
        RunIsolatedValidation(ValidateCrownEntranceGates);
        RunIsolatedValidation(ValidateCrownPortal);
        RunIsolatedValidation(ValidateCrownOwlAllocation);
        RunIsolatedValidation(ValidateTingleSparkleLifecycle);
        RunIsolatedValidation(ValidateCrownOwlDialogue);
        RunIsolatedValidation(ValidateCrownShutterContact, requiresRom: true);
        RunIsolatedValidation(ValidateCrownShutterSwitchHook, requiresRom: true);
        RunIsolatedValidation(ValidateCrownShutterTriggers, requiresRom: true);
        RunIsolatedValidation(ValidateCrownShutterSomaria, requiresRom: true);
        RunIsolatedValidation(ValidateCrownShutterTiming, requiresRom: true);
        RunIsolatedValidation(ValidateCrownShutterPause, requiresRom: true);
        RunIsolatedValidation(ValidateCrownShutterScroll, requiresRom: true);
        RunIsolatedValidation(ValidateCrownShutterPalette, requiresRom: true);
        RunIsolatedValidation(ValidateCrownStatueRoutes);
        RunIsolatedValidation(ValidateCrownSquishDeath);
        RunIsolatedValidation(ValidateSmasherCommonStates);
        RunIsolatedValidation(ValidateSmasherCornerKnockback);
        RunIsolatedValidation(ValidateSmasherNativeBytes);
        RunIsolatedValidation(ValidateSmasherScrollAllocation);
        RunIsolatedValidation(ValidateSmasherUnlinkedExpiry);
        RunIsolatedValidation(ValidateCrownSparkSeeds);
        RunIsolatedValidation(ValidateCrownBoomerangTransformation);
        RunIsolatedValidation(ValidateBoomerangFlight);
        RunIsolatedValidation(ValidateBoomerangInput);
        RunIsolatedValidation(ValidateCrownBoomerangCollisions);
        RunIsolatedValidation(ValidateBoomerangDrops);
        RunIsolatedValidation(ValidateBallChainAllocation);
        RunIsolatedValidation(ValidateDrowningStateBoundary);
        RunIsolatedValidation(ValidateSomariaSatchelInput, requiresRom: true);
        RunIsolatedValidation(ValidateSomariaFeatherInput, requiresRom: true);
        RunIsolatedValidation(ValidateSomariaParentPriority, requiresRom: true);
        RunIsolatedValidation(ValidateSomariaInstrumentInput);
        RunIsolatedValidation(ValidateSomariaOtherInput, requiresRom: true);
        RunIsolatedValidation(ValidateCrownModalStair);
        RunIsolatedValidation(ValidateCrownWarpMarker);
        RunIsolatedValidation(ValidateCrownRecoilStair);
        RunIsolatedValidation(ValidateCrownWallFollowerSomaria);
        RunIsolatedValidation(ValidateCrownWhispSeeds);
        RunIsolatedValidation(ValidateCrownWallFollowerMelee);
        RunIsolatedValidation(ValidateCrownWallFollowerBeam);
        RunIsolatedValidation(ValidateSmasherWarpFade);
        RunIsolatedValidation(ValidateCrownShutterCoverage, requiresRom: true);
        RunIsolatedValidation(ValidateCrownChestRewards);
        RunIsolatedValidation(ValidateCrownKeyLocks, requiresRom: true);
        RunIsolatedValidation(ValidateCrownKeyAllocation, requiresRom: true);
        RunIsolatedValidation(ValidateCrownKeyTiming);
        RunIsolatedValidation(ValidateCrownKeyDoorTiming, requiresRom: true);
        RunIsolatedValidation(ValidateCrownKeyDoorEdges, requiresRom: true);
        RunIsolatedValidation(ValidateCrownKeyDoorDeath, requiresRom: true);
        RunIsolatedValidation(ValidateCrownKeyDoorContention, requiresRom: true);
        RunIsolatedValidation(ValidateCrownKeyDoorSwitchHook, requiresRom: true);
        RunIsolatedValidation(ValidateCrownKeyDoorScroll, requiresRom: true);
        RunIsolatedValidation(ValidateCrownStairs);
        RunIsolatedValidation(ValidateCrownStairEnemyFadeInitialization);
        RunIsolatedValidation(ValidateCrownSwordEnemyFadeInitialization);
        RunIsolatedValidation(ValidateCrownPassageReturns);
        RunIsolatedValidation(ValidateCrownEnemyStairs);
        RunIsolatedValidation(ValidateCrownExteriorWarp);
        RunIsolatedValidation(ValidateCrownMinorChestRewards);
        RunIsolatedValidation(ValidateCrownRaisedFloor);
        RunIsolatedValidation(ValidateCrownToggleTiles, requiresRom: true);
        RunIsolatedValidation(ValidateCrownToggleCutscene, requiresRom: true);
        RunIsolatedValidation(ValidateCrownToggleExit, requiresRom: true);
        RunIsolatedValidation(ValidateCrownToggleStair, requiresRom: true);
        RunIsolatedValidation(ValidateCrownStairGates);
        RunIsolatedValidation(ValidateCrownCarriedStair);
        RunIsolatedValidation(ValidateCrownItemStair);
        RunIsolatedValidation(ValidateCrownJumpStair);
        RunIsolatedValidation(ValidateCrownExchangeStair);
        RunIsolatedValidation(ValidateCrownToggleQueue, requiresRom: true);
        RunIsolatedValidation(ValidateCrownToggleScan, requiresRom: true);
        RunIsolatedValidation(ValidateCrownOrbPlacements);
        RunIsolatedValidation(ValidatePuzzlePuffTiming);
        RunIsolatedValidation(ValidateArmosWarriorFight);
        RunIsolatedValidation(ValidateKingMoblinFight);
        RunIsolatedValidation(ValidateKingMoblinDefeatTiming);
        RunIsolatedValidation(ValidateKingMoblinBombsAndRecentering);
        RunIsolatedValidation(ValidateDefeatedMoblinSequence);
        RunIsolatedValidation(ValidateKingMoblinCancellation);
        RunIsolatedValidation(ValidateRoom2cfCucco);
        RunIsolatedValidation(ValidateRoom2e3Interactions);
        RunIsolatedValidation(ValidateRoom5b6Interactions);
        RunIsolatedValidation(ValidateRoom5bfInteractions);
        RunIsolatedValidation(ValidateSpiritsGraveEntranceInteractions);
        RunIsolatedValidation(ValidateEyePuzzleRom, requiresRom: true);
        RunIsolatedValidation(ValidateFinalDungeonEntryRom, requiresRom: true);
        RunIsolatedValidation(ValidateFinalDungeonEntryLifecycle);
        RunIsolatedValidation(ValidateRoomOfRitesRitualRom, requiresRom: true);
        RunIsolatedValidation(ValidateRoomOfRitesRitualLifecycle);
        RunIsolatedValidation(ValidateTwinrovaFlameCutsceneRom, requiresRom: true);
        RunIsolatedValidation(ValidateTwinrovaFlameCutsceneLifecycle);
        RunIsolatedValidation(ValidateTwinrovaMergeRom, requiresRom: true);
        RunIsolatedValidation(ValidateTwinrovaArenaLayoutRom, requiresRom: true);
        RunIsolatedValidation(ValidateMergedTwinrovaArenaRom, requiresRom: true);
        RunIsolatedValidation(ValidateMergedTwinrovaDamageRom, requiresRom: true);
        RunIsolatedValidation(ValidateTwinrovaAttackPartsRom, requiresRom: true);
        RunIsolatedValidation(ValidateTwinrovaMinionsRom, requiresRom: true);
        RunIsolatedValidation(ValidateGanonRevivalRom, requiresRom: true);
        RunIsolatedValidation(ValidateGanonCombatRom, requiresRom: true);
        RunIsolatedValidation(ValidateGanonSwordCollisionsRom, requiresRom: true);
        RunIsolatedValidation(ValidateGanonDeathRom, requiresRom: true);
        RunIsolatedValidation(ValidateMergedTwinrovaSwordRom, requiresRom: true);
        RunIsolatedValidation(ValidateRoomOfRitesBouldersRom, requiresRom: true);
        RunIsolatedValidation(ValidateLinkedFlameOfSorrowRom, requiresRom: true);
        RunIsolatedValidation(ValidateZeldaKidnappingRom, requiresRom: true);
        RunIsolatedValidation(ValidateFlameOfDespairRom, requiresRom: true);
        RunIsolatedValidation(ValidatePreRitesPalaceRom, requiresRom: true);
        RunIsolatedValidation(ValidatePreRitesOracleWarpRom, requiresRom: true);
        RunIsolatedValidation(ValidateLinkedImpaWarningRom, requiresRom: true);
        RunIsolatedValidation(ValidateLinkedLeadInCancellation);
        RunIsolatedValidation(ValidateMakuConfettiSlotsRom, requiresRom: true);
        RunIsolatedValidation(ValidateRoomOfRitesCollapseRom, requiresRom: true);
        RunIsolatedValidation(ValidateRoomOfRitesReunionRom, requiresRom: true);
        RunIsolatedValidation(ValidateOverworldKeyholeAndGraveyardGate,requiresRom:true);
        RunIsolatedValidation(ValidateKeyholeControlCancellation);
        RunIsolatedValidation(ValidateCrownDungeonEntrance,requiresRom:true);
        RunIsolatedValidation(ValidateMermaidsCaveEntrances,requiresRom:true);
        RunIsolatedValidation(ValidateLibraryKeyholeRom,requiresRom:true);
        RunIsolatedValidation(ValidateDarkRoomInteractions);
        RunIsolatedValidation(ValidateDungeonKeyDoors, requiresRom: true);
        RunIsolatedValidation(ValidateSpiritsGrave);
        RunIsolatedValidation(ValidateMapScreen);
        RunIsolatedValidation(ValidateMapPresentationContract);
        RunIsolatedValidation(ValidateLynnaShopInteractions);
        RunIsolatedValidation(ValidateSyrupShopInteractions);
        RunIsolatedValidation(ValidateSyrupShopGraphics);
        RunIsolatedValidation(ValidateSyrupShopFadeVisibility);
        RunIsolatedValidation(ValidateObjectDrawOrder);
        RunIsolatedValidation(ValidateItemDropDrawPriority);
        RunIsolatedValidation(ValidateHiddenShopInteractions);
        RunIsolatedValidation(ValidateVasuShopInteractions);
        RunIsolatedValidation(ValidateVasuComplete);
        RunIsolatedValidation(ValidateVasuRedSnakeRingSecret);
        RunIsolatedValidation(ValidateRoom196LinkedFemaleVillager);
        RunIsolatedValidation(ValidateRoom078LinkedOldLady);
        RunIsolatedValidation(ValidateRoom0a0MasterDiver);
        RunIsolatedValidation(ValidateRoom12dSmithSubrosian);
        RunIsolatedValidation(ValidateVasuHelpBooks);
        RunIsolatedValidation(ValidatePostD7Handoff);
        RunIsolatedValidation(ValidatePostD7HandoffRom, requiresRom: true);
        RunIsolatedValidation(ValidatePostD7StoneRom, requiresRom: true);
        RunIsolatedValidation(ValidatePostD7ReentryRom, requiresRom: true);
        RunIsolatedValidation(ValidateRemoteMakuFirstEssenceCutscene);
        RunIsolatedValidation(ValidateRemoteMakuSecondEssenceCutscene);
        RunIsolatedValidation(ValidateRemoteMakuConfettiDrawOrder);
        RunIsolatedValidation(ValidateRemoteMakuConfettiCoordinates);
        RunIsolatedValidation(ValidateMapleCutsceneGates);
        RunIsolatedValidation(ValidateRemoteMakuHudPlacement);
        RunIsolatedValidation(ValidateRemoteMakuHarpCutscene);
        RunIsolatedValidation(ValidatePostD3RemoteMakuCutscene);
        RunIsolatedValidation(ValidateFairiesWoodsSequence, requiresRom: true);
        RunIsolatedValidation(ValidateFairiesWoodsNativeControl, requiresRom: true);
        RunIsolatedValidation(ValidateGameOverRestart);
        RunIsolatedValidation(ValidateSaveAndQuitToTitle);
        RunIsolatedValidation(ValidateRoom083Interactions);
        RunIsolatedValidation(ValidateFountainFairies);
        RunIsolatedValidation(ValidateDebugSavestates);
        RunIsolatedValidation(ValidateDebugSavestateMinecarts);
        RunIsolatedValidation(ValidateDebugSavestateCompanions);
        RunIsolatedValidation(ValidateInventoryFlagIsolation);
        RunIsolatedValidation(ValidateMovingSideScrollPlatforms);
        RunIsolatedValidation(ValidateNativePlatformPlacement);
        RunIsolatedValidation(ValidateNativePlacementDeclarations, usesAgesFixture: false);
        RunIsolatedValidation(ValidateWingDungeon, requiresRom:true);
        RunIsolatedValidation(ValidateHeadThwompFidelity);

    }
}
