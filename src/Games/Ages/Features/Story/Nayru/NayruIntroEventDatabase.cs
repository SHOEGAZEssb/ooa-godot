
namespace Oracles;

/// <summary>
/// Imported data for the pre-GLOBALFLAG_INTRO_DONE event in present room $39.
/// The original room record contains an unpositioned $6b:$01 spawner, so these
/// actors do not belong in the ordinary positioned-NPC database.
/// </summary>
public sealed class NayruIntroEventDatabase
{
    private readonly Dictionary<int, TextRecord> _texts = new();
    private readonly Dictionary<string, ActorRecord> _actors = new();
    private readonly SharedEffectDatabase _effects = new(AgesGameContent.AssetRoot);
    private readonly Dictionary<string, FleeRecord> _flee = new();
    private readonly Dictionary<int, VignetteRecord> _vignettes = new();
    private readonly List<VignetteMonkeyRecord> _vignetteMonkeys = new();

    public NayruIntroEventRecord Event { get; }
    internal IReadOnlyList<CutsceneCommand> Commands { get; }
    internal IReadOnlyList<CutsceneCommand> GhostCommands { get; }
    internal IReadOnlyList<CutsceneCommand> GhostChargeTailCommands { get; }
    internal IReadOnlyList<CutsceneCommand> HumanVeranCommands { get; }
    internal IReadOnlyList<CutsceneCommand> PossessionCommands { get; }
    internal IReadOnlyList<CutsceneCommand> RalphPossessionCommands { get; }
    internal IReadOnlyList<CutsceneCommand> RalphAftermathCommands { get; }
    internal IReadOnlyList<CutsceneCommand> ImpaAftermathCommands { get; }
    internal IReadOnlyList<CutsceneCommand> PortalTravelCommands { get; }
    internal IReadOnlyList<CutsceneCommand> VignetteLightningCommands { get; }
    internal IReadOnlyList<CutsceneCommand> VignetteOldManCommands { get; }
    internal IReadOnlyList<CutsceneCommand> VignetteGirlCommands { get; }
    internal IReadOnlyList<NativeObjectInstruction> LightningVignettePlacements { get; }
    internal IReadOnlyList<Vector2> LightningVignetteStrikes { get; }
    internal int LightningVignetteInterval { get; }
    internal int LightningVillagerSubId { get; }
    internal IReadOnlyList<CutsceneCommand> BearCommands { get; }
    internal IReadOnlyList<CutsceneCommand> BirdCommands { get; }
    internal IReadOnlyDictionary<string, IReadOnlyList<CutsceneCommand>> AudienceCommands { get; }
    internal IReadOnlyList<CutsceneCommand> VignetteBoyCommands { get; }
    internal IReadOnlyList<CutsceneCommand> VignetteLadyCommands { get; }
    public IReadOnlyList<SingingOamRecord> SingingOam { get; }
    public Color[,] SingingBackgroundPalettes { get; }
    public Color[,] SingingSpritePalettes { get; }
    public Color[,] DarkBackgroundPalettes { get; }
    public Color[] PossessedSpritePalette { get; }
    public Color[] StoneSpritePalette { get; }
    public Color[] BoySpritePalette { get; }
    public IReadOnlyList<VignetteMonkeyRecord> VignetteMonkeys => _vignetteMonkeys;
    internal int MonkeySpawnId { get; }
    internal int MonkeySpawnSubId { get; }
    internal int MonkeyChildCount { get; }
    internal IReadOnlyList<int> MonkeyJumpSpeeds { get; }

    public NayruIntroEventDatabase()
    {
        GeneratedTableRow eventRow = GeneratedTable.Load(
            AgesGameContent.AssetRoot + "cutscenes/nayru_intro_event.tsv",
            new GeneratedTableSchema(
                "initial Nayru event",
                GeneratedTableKeySemantics.Ordered,
                [
                    "group", "room", "intro-flag", "completion-room-flag", "bear-room-flag",
                    "trigger-x", "trigger-y", "bear-delay", "bear-move-speed",
                    "post-bear-text", "singing-frames", "skip-window",
                    "sprite-scroll-period", "sprite-scroll-steps", "possession-fade-hold",
                    "portal-position", "portal-tile", "vignette-count", "npc-jump-speed-z",
                    "npc-jump-gravity", "dark-fade-frames", "white-fade-out-frames",
                    "white-fade-in-frames", "nayru-ascent-speed-z", "nayru-transfer-z",
                    "nayru-landing-delay", "nayru-fall-speed-z", "nayru-fall-gravity", "nayru-portal-wait", "vignette-caption-wait",
                    "vignette-caption-text", "vignette-post-caption-wait",
                    "nayru-landing-x", "nayru-landing-y", "portal-lightning-x", "portal-lightning-y"
                ],
                headerRequired: true)).SingleRow();
        Event = new NayruIntroEventRecord(
            eventRow.Decimal(0, 0, 7),
            eventRow.HexByte(1),
            eventRow.HexByte(2),
            eventRow.HexByte(3),
            eventRow.HexByte(4),
            eventRow.Decimal(5),
            eventRow.Decimal(6),
            eventRow.UnsignedDecimal(7),
            eventRow.HexByte(8),
            eventRow.UnsignedDecimal(9),
            eventRow.UnsignedDecimal(10),
            eventRow.UnsignedDecimal(11),
            eventRow.UnsignedDecimal(12),
            eventRow.UnsignedDecimal(13),
            eventRow.UnsignedDecimal(14),
            eventRow.HexByte(15),
            eventRow.HexByte(16),
            eventRow.UnsignedDecimal(17),
            eventRow.Decimal(18),
            eventRow.Decimal(19),
            eventRow.UnsignedDecimal(20),
            eventRow.UnsignedDecimal(21),
            eventRow.UnsignedDecimal(22),
            eventRow.Decimal(23),
            eventRow.Decimal(24),
            eventRow.UnsignedDecimal(25),
            eventRow.Decimal(26),
            eventRow.Decimal(27),
            eventRow.UnsignedDecimal(28),
            eventRow.UnsignedDecimal(29), eventRow.HexWord(30), eventRow.UnsignedDecimal(31),
            eventRow.HexByte(32), eventRow.HexByte(33), eventRow.HexByte(34), eventRow.HexByte(35));
        Commands = CutsceneCommandCatalog.Load(
            AgesGameContent.AssetRoot + "cutscenes/nayru_intro_commands.tsv");
        GhostCommands = CutsceneCommandCatalog.Load(
            AgesGameContent.AssetRoot + "cutscenes/nayru_ghost_commands.tsv");
        GhostChargeTailCommands = CutsceneCommandCatalog.Load(
            AgesGameContent.AssetRoot + "cutscenes/nayru_ghost_charge_tail_commands.tsv");
        VignetteLightningCommands = CutsceneCommandCatalog.Load(AgesGameContent.AssetRoot + "cutscenes/nayru_lightning_vignette_commands.tsv");
        VignetteOldManCommands = CutsceneCommandCatalog.Load(AgesGameContent.AssetRoot + "cutscenes/nayru_vignette_oldman_commands.tsv");
        VignetteGirlCommands = CutsceneCommandCatalog.Load(AgesGameContent.AssetRoot + "cutscenes/nayru_vignette_girl_commands.tsv");
        var placements = GeneratedTable.Load(AgesGameContent.AssetRoot + "cutscenes/nayru_lightning_vignette_placements.tsv",
            new("Nayru lightning vignette native placements", GeneratedTableKeySemantics.Ordered,
                ["index", "id", "subid", "y", "x"], headerRequired: true)).Rows;
        LightningVignettePlacements = placements.Select(row => new NativeObjectInstruction(0, 0, 2, false, 0,
            row.HexByte(1), row.HexByte(2), row.HexByte(3), row.HexByte(4), 0, 0, 0, 0, "objects/ages/extraData3.s:objectData7705")).ToArray();
        var strikes = GeneratedTable.Load(AgesGameContent.AssetRoot + "cutscenes/nayru_lightning_vignette_strikes.tsv",
            new("Nayru native lightning strike positions", GeneratedTableKeySemantics.Ordered,
                ["index", "y", "x", "interval", "villager-subid"], headerRequired: true)).Rows;
        LightningVignetteStrikes = strikes.Select(row => new Vector2(row.HexByte(2), row.HexByte(1))).ToArray();
        LightningVignetteInterval = strikes[0].UnsignedDecimal(3);
        LightningVillagerSubId = strikes[0].HexByte(4);
        if (LightningVignettePlacements.Count != 4 || LightningVignetteStrikes.Count != 4 ||
            strikes.Any(row => row.UnsignedDecimal(3) != LightningVignetteInterval || row.HexByte(4) != LightningVillagerSubId))
            throw new InvalidOperationException("The imported lightning vignette must retain its four placements and four strikes.");
        PortalTravelCommands = CutsceneCommandCatalog.Load(
            AgesGameContent.AssetRoot + "cutscenes/nayru_portal_travel_commands.tsv");
        ImpaAftermathCommands = CutsceneCommandCatalog.Load(AgesGameContent.AssetRoot + "cutscenes/nayru_impa_aftermath_commands.tsv");
        RalphAftermathCommands = CutsceneCommandCatalog.Load(AgesGameContent.AssetRoot + "cutscenes/nayru_ralph_aftermath_commands.tsv");
        RalphPossessionCommands = CutsceneCommandCatalog.Load(
            AgesGameContent.AssetRoot + "cutscenes/nayru_ralph_possession_commands.tsv");
        PossessionCommands = CutsceneCommandCatalog.Load(
            AgesGameContent.AssetRoot + "cutscenes/nayru_possession_commands.tsv");
        HumanVeranCommands = CutsceneCommandCatalog.Load(
            AgesGameContent.AssetRoot + "cutscenes/nayru_human_commands.tsv");
        BearCommands = CutsceneCommandCatalog.Load(
            AgesGameContent.AssetRoot + "cutscenes/nayru_bear_commands.tsv");
        BirdCommands = CutsceneCommandCatalog.Load(
            AgesGameContent.AssetRoot + "cutscenes/nayru_bird_commands.tsv");
        AudienceCommands = new Dictionary<string, IReadOnlyList<CutsceneCommand>>(StringComparer.Ordinal)
        {
            ["Monkey"] = CutsceneCommandCatalog.Load(AgesGameContent.AssetRoot + "cutscenes/nayru_monkey_commands.tsv"),
            ["Rabbit"] = CutsceneCommandCatalog.Load(AgesGameContent.AssetRoot + "cutscenes/nayru_rabbit_commands.tsv"),
            ["Boy"] = CutsceneCommandCatalog.Load(AgesGameContent.AssetRoot + "cutscenes/nayru_boy_commands.tsv")
        };
        VignetteBoyCommands = CutsceneCommandCatalog.Load(
            AgesGameContent.AssetRoot + "cutscenes/nayru_vignetteboy_commands.tsv");
        VignetteLadyCommands = CutsceneCommandCatalog.Load(
            AgesGameContent.AssetRoot + "cutscenes/nayru_vignettelady_commands.tsv");
        if (Commands[^1] is not CutsceneEndCommand || GhostCommands[^1] is not CutsceneEndCommand ||
            HumanVeranCommands[^1] is not CutsceneEndCommand || GhostChargeTailCommands[^1] is not CutsceneEndCommand ||
            PossessionCommands[^1] is not CutsceneEndCommand || RalphPossessionCommands[^1] is not CutsceneEndCommand ||
            PortalTravelCommands[^1] is not CutsceneEndCommand)
        {
            throw new InvalidOperationException(
                "Initial Nayru command streams must terminate in scriptend.");
        }

        GeneratedTable actorTable = GeneratedTable.Load(
            AgesGameContent.AssetRoot + "cutscenes/nayru_intro_actors.tsv",
            new GeneratedTableSchema(
                "initial Nayru actors",
                GeneratedTableKeySemantics.Unique,
                [
                    "index", "id", "subid", "y", "x", "var03", "name", "sprite",
                    "tile-base", "palette", "default-animation", "animation-0", "animation-1",
                    "animation-2", "animation-3", "animation-4", "animation-5", "animation-6",
                    "animation-7", "animation-8", "animation-9", "animation-10",
                    "initial-animation", "extra-sprite"
                ],
                ["name"],
                headerRequired: true));
        foreach (GeneratedTableRow row in actorTable.Rows)
        {
            string[] animations = new string[11];
            for (int index = 0; index < animations.Length; index++)
                animations[index] = row.String(11 + index);
            ActorRecord actor = new ActorRecord(
                row.UnsignedDecimal(0),
                row.HexByte(1),
                row.HexByte(2),
                row.HexByte(3),
                row.HexByte(4),
                row.HexByte(5),
                row.RequiredString(6),
                row.RequiredString(7),
                row.UnsignedDecimal(8),
                row.UnsignedDecimal(9),
                row.UnsignedDecimal(10),
                animations,
                row.UnsignedDecimal(22),
                row.String(23));
            _actors.Add(actor.Name, actor);
        }
        if (_actors.Count != 18)
            throw new InvalidOperationException(
                $"Expected 18 initial Nayru cutscene actor templates, got {_actors.Count}.");

        GeneratedTable vignetteTable = GeneratedTable.Load(
            AgesGameContent.AssetRoot + "cutscenes/nayru_intro_vignettes.tsv",
            new GeneratedTableSchema(
                "initial Nayru vignettes",
                GeneratedTableKeySemantics.Unique,
                ["index", "group", "room", "duration"],
                ["index"],
                headerRequired: true));
        foreach (GeneratedTableRow row in vignetteTable.Rows)
        {
            VignetteRecord vignette = new VignetteRecord(
                row.UnsignedDecimal(0),
                row.Decimal(1, 0, 7),
                row.HexByte(2),
                row.UnsignedDecimal(3));
            _vignettes.Add(vignette.Index, vignette);
        }
        if (_vignettes.Count != 3)
            throw new InvalidOperationException(
                $"Expected three initial Nayru vignette records, got {_vignettes.Count}.");

        GeneratedTable monkeyTable = GeneratedTable.Load(
            AgesGameContent.AssetRoot + "cutscenes/nayru_intro_vignette_monkeys.tsv",
            new GeneratedTableSchema(
                "initial Nayru vignette monkeys",
                GeneratedTableKeySemantics.Unique,
                ["index", "y", "x", "stone-counter", "animation"],
                ["index"],
                headerRequired: true));
        foreach (GeneratedTableRow row in monkeyTable.Rows)
        {
            _vignetteMonkeys.Add(new VignetteMonkeyRecord(
                row.UnsignedDecimal(0),
                row.HexByte(1),
                row.HexByte(2),
                row.UnsignedDecimal(3),
                row.UnsignedDecimal(4)));
        }
        if (_vignetteMonkeys.Count != 10)
            throw new InvalidOperationException(
                $"Expected ten initial Nayru vignette monkeys, got {_vignetteMonkeys.Count}.");
        var monkeySpawn = GeneratedTable.Load(AgesGameContent.AssetRoot + "cutscenes/nayru_vignette_monkey_spawn.tsv",
            new("native monkey parent and jump speeds", GeneratedTableKeySemantics.Ordered,
                ["id", "subid", "children", "jump-speeds"], headerRequired: true)).SingleRow();
        MonkeySpawnId = monkeySpawn.HexByte(0); MonkeySpawnSubId = monkeySpawn.HexByte(1);
        MonkeyChildCount = monkeySpawn.UnsignedDecimal(2);
        MonkeyJumpSpeeds = monkeySpawn.RequiredString(3).Split(',').Select(value => int.Parse(value,
            System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        if (MonkeySpawnId != 0x39 || MonkeySpawnSubId != 1 || MonkeyChildCount + 1 != _vignetteMonkeys.Count || MonkeyJumpSpeeds.Count != 4)
            throw new InvalidOperationException("The native monkey parent placement, child count or jump table is invalid.");

        GeneratedTable fleeTable = GeneratedTable.Load(
            AgesGameContent.AssetRoot + "cutscenes/nayru_intro_flee.tsv",
            new GeneratedTableSchema(
                "initial Nayru audience escape",
                GeneratedTableKeySemantics.Unique,
                [
                    "actor", "delay", "angle", "speed-raw", "wait-jump-speed-z",
                    "wait-gravity", "repeat-wait-jump", "escape-jump-speed-z",
                    "escape-gravity", "repeat-escape-jump", "wait-for-landing",
                    "wait-animation", "escape-animation", "clear-escape-z-high",
                    "initial-escape-animation-base64", "wait-animation-updates", "escape-animation-updates"
                ],
                ["actor"],
                headerRequired: true));
        foreach (GeneratedTableRow row in fleeTable.Rows)
        {
            FleeRecord record = new FleeRecord(
                row.RequiredString(0), row.UnsignedDecimal(1), row.Decimal(2),
                row.HexByte(3), row.Decimal(4), row.Decimal(5), row.Boolean01(6),
                row.Decimal(7), row.Decimal(8), row.Boolean01(9),
                row.Boolean01(10), row.Decimal(11, -1, 255), row.UnsignedDecimal(12),
                row.Boolean01(13), row.Base64Utf8(14), row.Decimal(15, 1, 2), row.Decimal(16, 1, 2));
            _flee.Add(record.Actor, record);
        }
        if (_flee.Count != 5)
            throw new InvalidOperationException(
                $"Expected five initial Nayru audience escape records, got {_flee.Count}.");

        GeneratedTable textTable = GeneratedTable.Load(
            AgesGameContent.AssetRoot + "cutscenes/nayru_intro_text.tsv",
            new GeneratedTableSchema(
                "initial Nayru text",
                GeneratedTableKeySemantics.Unique,
                ["text-id", "textbox-position", "utf8-base64"],
                ["text-id"],
                headerRequired: true));
        foreach (GeneratedTableRow row in textTable.Rows)
        {
            int id = row.HexWord(0);
            _texts.Add(id, new TextRecord(
                id,
                row.Decimal(1),
                row.Base64Utf8(2)));
        }
        if (_texts.Count != 33)
            throw new InvalidOperationException(
                $"Expected 33 initial Nayru cutscene texts, got {_texts.Count}.");

        var oam = new List<SingingOamRecord>();
        GeneratedTable oamTable = GeneratedTable.Load(
            AgesGameContent.AssetRoot + "cutscenes/nayru_singing_oam.tsv",
            new GeneratedTableSchema(
                "Nayru singing OAM",
                GeneratedTableKeySemantics.Repeated,
                ["y", "x", "tile", "flags"],
                headerRequired: true));
        foreach (GeneratedTableRow row in oamTable.Rows)
        {
            oam.Add(new SingingOamRecord(
                row.HexByte(0),
                row.HexByte(1),
                row.HexByte(2),
                row.HexByte(3)));
        }
        if (oam.Count != 39)
            throw new InvalidOperationException(
                $"Expected 39 Nayru singing sprites, got {oam.Count}.");
        SingingOam = oam;
        SingingBackgroundPalettes = ReadPalettes(
            AgesGameContent.AssetRoot + "cutscenes/nayru_singing_bg_palette.bin", 8, false);
        SingingSpritePalettes = ReadPalettes(
            AgesGameContent.AssetRoot + "cutscenes/nayru_singing_sprite_palette.bin", 7, true);
        DarkBackgroundPalettes = ReadPalettes(
            AgesGameContent.AssetRoot + "cutscenes/nayru_intro_dark_bg_palette.bin", 6, false);
        Color[,] possessed = ReadPalettes(
            AgesGameContent.AssetRoot + "cutscenes/nayru_possessed_sprite_palette.bin", 1, true);
        PossessedSpritePalette = new Color[4];
        for (int color = 0; color < PossessedSpritePalette.Length; color++)
            PossessedSpritePalette[color] = possessed[0, color];
        Color[,] stone = ReadPalettes(
            AgesGameContent.AssetRoot + "cutscenes/nayru_stone_sprite_palette.bin", 1, true);
        StoneSpritePalette = CopyPalette(stone, 0);
        Color[,] standard = ReadPalettes(
            AgesGameContent.AssetRoot + "inventory/palette_sprites.bin", 6, true);
        BoySpritePalette = CopyPalette(standard, 2);
    }

    public ActorRecord Actor(string name) => _actors.TryGetValue(name, out ActorRecord actor)
        ? actor
        : throw new InvalidOperationException($"Unknown initial Nayru cutscene actor '{name}'.");

    internal ActorRecord IntroPlacement(NativeObjectInstruction instruction) =>
        _actors.Values.Single(actor => actor.Id == instruction.Id && actor.SubId == instruction.SubId &&
            actor.X == instruction.X && actor.Y == instruction.Y && actor.Var03 == instruction.Var03);

    internal bool HasActor(string name) => _actors.ContainsKey(name);

    public TextRecord Text(int id) => _texts.TryGetValue(id, out TextRecord text)
        ? text
        : throw new InvalidOperationException(
            $"Initial Nayru cutscene text TX_{id:x4} was not imported.");

    public EffectRecord Effect(string name) => _effects.Effect(name);

    public FleeRecord Flee(string actor) => _flee.TryGetValue(actor, out FleeRecord record)
        ? record
        : throw new InvalidOperationException(
                $"Unknown initial Nayru audience escape actor '{actor}'.");

    public VignetteRecord Vignette(int index) =>
        _vignettes.TryGetValue(index, out VignetteRecord record)
            ? record
            : throw new InvalidOperationException(
                $"Unknown initial Nayru vignette index {index}.");

    private static Color[,] ReadPalettes(string path, int count, bool transparentZero)
    {
        byte[] bytes = OracleAssetCache.ReadBytes(path);
        if (bytes.Length != count * 4 * 3)
            throw new InvalidOperationException(
                $"{path} should contain {count * 12} palette bytes, got {bytes.Length}.");
        var palettes = new Color[count, 4];
        for (int palette = 0; palette < count; palette++)
        for (int color = 0; color < 4; color++)
        {
            int offset = (palette * 4 + color) * 3;
            palettes[palette, color] = new Color(
                bytes[offset] / 31.0f,
                bytes[offset + 1] / 31.0f,
                bytes[offset + 2] / 31.0f,
                transparentZero && color == 0 ? 0.0f : 1.0f);
        }
        return palettes;
    }

    private static Color[] CopyPalette(Color[,] palettes, int index)
    {
        var palette = new Color[4];
        for (int color = 0; color < palette.Length; color++)
            palette[color] = palettes[index, color];
        return palette;
    }
}

/// <summary>Selects a temporary room view for a fixed number of updates.</summary>
public readonly record struct VignetteRecord(int Index, int Group, int Room, int Duration);

/// <summary>Keeps the stone counter with the actor's initial pose in the vignette.</summary>
public readonly record struct VignetteMonkeyRecord(int Index, int Y, int X, int StoneCounter, int Animation);

/// <summary>Preserves the script's textbox position alongside the native ID and resolved message.</summary>
public readonly record struct TextRecord(int Id, int TextboxPosition, string Message);

/// <summary>One singing-screen sprite in hardware Y, X, tile, flags order.</summary>
public readonly record struct SingingOamRecord(int Y, int X, int Tile, int Flags);

/// <summary>The intro trigger and room completion flags gate different stages of the gathering.</summary>
public readonly record struct NayruIntroEventRecord(
    int Group,
    int Room,
    int IntroFlag,
    int CompletionRoomFlag,
    int BearRoomFlag,
    int TriggerX,
    int TriggerY,
    int BearDelayFrames,
    int BearMoveSpeed,
    int PostBearTextFrames,
    int SingingFrames,
    int SingingSkipWindow,
    int SingingScrollPeriod,
    int SingingScrollSteps,
    int PossessionFadeHoldFrames,
    int PortalPosition,
    int PortalTile,
    int VignetteCount,
    int NpcJumpSpeedZ,
    int NpcJumpGravity,
    int DarkFadeFrames,
    int WhiteFadeOutFrames,
    int WhiteFadeInFrames,
    int NayruAscentSpeedZ,
    int NayruTransferZ,
    int NayruLandingDelay,
    int NayruFallSpeedZ,
    int NayruFallGravity,
    int NayruPortalWait,
    int VignetteCaptionWait,
    int VignetteCaptionText,
    int VignettePostCaptionWait,
    int NayruLandingX,
    int NayruLandingY,
    int PortalLightningX,
    int PortalLightningY);

/// <summary>Encodes the delay and jump parameters separately from the actor's escape angle and speed.</summary>
public readonly record struct FleeRecord(
    string Actor,
    int Delay,
    int Angle,
    int SpeedRaw,
    int WaitJumpSpeedZ,
    int WaitGravity,
    bool RepeatWaitJump,
    int EscapeJumpSpeedZ,
    int EscapeGravity,
    bool RepeatEscapeJump,
    bool WaitForLanding,
    int WaitAnimation,
    int EscapeAnimation,
    bool ClearEscapeZHigh,
    string InitialEscapeAnimation,
    int WaitAnimationUpdates,
    int EscapeAnimationUpdates);

/// <summary>The event spawner supplies placement order and var03 independently of ordinary NPC tables.</summary>
public readonly record struct ActorRecord(
    int Index,
    int Id,
    int SubId,
    int Y,
    int X,
    int Var03,
    string Name,
    string SpriteName,
    int TileBase,
    int Palette,
    int DefaultAnimation,
    string[] Animations,
    int InitialAnimation,
    string ExtraSprite)
{
    /// <summary>Requires a populated animation slot.</summary>
    /// <exception cref="InvalidOperationException">The index is absent or the entry is empty.</exception>
    public string Animation(int index)
    {
        if (index < 0 || index >= Animations.Length || string.IsNullOrEmpty(Animations[index]))
            throw new InvalidOperationException($"Initial Nayru actor {Name} ${Id:x2}:${SubId:x2} has no animation ${index:x2}.");
        return Animations[index];
    }

    /// <summary>Creates an event-owned actor with the same default animation in every direction.</summary>
    public NpcRecord ToNpcRecord(int group, int room)
    {
        string animation = Animation(DefaultAnimation);
        return new NpcRecord(group, room, Id, SubId, Y, X, Var03, 0, SpriteName, TileBase, Palette, DefaultAnimation, false, animation, animation, animation, animation, string.Empty, NpcImplementationClassification.EventOwned);
    }
}
