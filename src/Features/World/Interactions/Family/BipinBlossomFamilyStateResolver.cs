
namespace Oracles;

internal readonly record struct FamilyVariant(int Stage, int Personality);

/// <summary>
/// Owns the live WRAM interpretation of INTERAC_BIPIN_BLOSSOM_FAMILY_SPAWNER
/// $ac. NpcDatabase remains a read-only view of the generated actor tables.
/// </summary>
internal sealed class BipinBlossomFamilyStateResolver
{
    private string AssetRoot => _npcs.AssetRoot;

    private const int AgesRefillMask = 0x02, SeasonsRefillMask = 0x01;

    private readonly NpcDatabase _npcs;
    private BipinBlossomFamilyInteractionDatabase? _interactionsSourceCache;
    private BipinBlossomFamilyInteractionDatabase _interactions => _interactionsSourceCache ??= new(AssetRoot);

    internal BipinBlossomFamilyStateResolver(NpcDatabase npcs)
    {
        _npcs = npcs;
    }

    /// <summary>
    /// Resolve $ac at the game's spawn point, before testing available slots.
    /// Stages $00-$03 have one list and ignore wChildPersonality.
    /// </summary>
    internal static FamilyVariant? SelectVariant(OracleSaveData? save, OracleRuntimeState runtime)
    {
        const int firstPersonalityStage = 4, adultStage = 7, lastStage = 9;
        const int youngPersonalities = 3, adultPersonalities = 4, anyPersonality = -1;
        if (save is null) return new(0, anyPersonality);
        if (save.HasFinishedGame) return null;

        AdvanceStage(save, runtime);
        int stage = save.ReadField("wChildStage");
        if (stage < firstPersonalityStage) return new(stage, anyPersonality);
        int personality = save.ReadField("wChildPersonality");
        if (stage > lastStage || personality >= (stage < adultStage ? youngPersonalities : adultPersonalities))
            throw new NotSupportedException(
                $"{save.Game} bipinBlossomFamilySpawner.s $ac: invalid stage ${stage:x2}, personality ${personality:x2}.");
        return new(stage, personality);
    }

    internal IReadOnlyList<NpcRecord> ResolveRoomNpcs(
        int group,
        int room,
        OracleSaveData? save,
        OracleRuntimeState runtime)
    {
        IReadOnlyList<NpcRecord> placed = _npcs.GetRoomNpcs(group, room);
        if (!_npcs.TryGetFamilyRoomNpcs(
                group, room, out IReadOnlyList<FamilyNpcRecord> family))
        {
            return placed;
        }
        if (SelectVariant(save, runtime) is not { } variant) return placed;

        var result = new List<NpcRecord>(placed.Count + family.Count);
        result.AddRange(placed);
        foreach (FamilyNpcRecord candidate in family)
        {
            if (candidate.Variant != variant)
            {
                continue;
            }
            // keep NpcCharacter.BaseRecord on the imported row. The manager
            // applies ResolveRecord through the same resolver after all
            // spawned actors have been installed and on every later save
            // refresh.
            result.Add(candidate.Record);
        }
        return result;
    }

    internal bool TryResolveDialogue(
        NpcRecord baseRecord,
        OracleSaveData save,
        out Dialogue dialogue)
    {
        dialogue = default;
        if (!_npcs.TryGetFamilyRoomNpcs(
                baseRecord.Group,
                baseRecord.Room,
                out IReadOnlyList<FamilyNpcRecord> family) ||
            !ContainsRecord(family, baseRecord))
        {
            return false;
        }

        NpcRecord resolved = ResolveRecord(baseRecord, save);
        dialogue = new Dialogue(resolved.TextId, resolved.Message);
        return true;
    }

    internal Dialogue Text(
        int textId,
        OracleSaveData save,
        string? childNameOverride = null) =>
        _interactions.Text(textId, save, childNameOverride);

    private NpcRecord ResolveRecord(
        NpcRecord record,
        OracleSaveData save)
    {
        int textId = record.TextId;
        if (save.ChildNamed &&
            save.ReadField("wChildStage") == 0)
        {
            textId = record switch
            {
                { Id: InteractionId.Bipin, SubId: 0x00 } => 0x4301,
                { Id: InteractionId.Blossom, SubId: 0x00 } => 0x4409,
                _ => textId
            };
        }

        Dialogue dialogue = textId == record.TextId
            ? new Dialogue(
                textId,
                BipinBlossomFamilyInteractionDatabase.SubstituteChildName(
                    record.Message,
                    save))
            : _interactions.Text(textId, save);
        return record with
        {
            TextId = dialogue.TextId,
            Message = dialogue.Message
        };
    }

    private static bool ContainsRecord(
        IReadOnlyList<FamilyNpcRecord> family,
        NpcRecord record)
    {
        foreach (FamilyNpcRecord candidate in family)
        {
            if (candidate.Record == record)
                return true;
        }
        return false;
    }

    private static void AdvanceStage(
        OracleSaveData save,
        OracleRuntimeState runtime)
    {
        int refillBits = runtime.ReadField(
            "wSeedTreeRefilledBitset");
        int refillMask = save.Game == OracleGame.Seasons ? SeasonsRefillMask : AgesRefillMask;
        if ((refillBits & refillMask) == 0)
            return;

        int nextStage = save.ReadField(
            "wNextChildStage");
        int requiredEssences = nextStage switch
        {
            1 or 7 => 2,
            3 or 8 => 4,
            4 or 9 => 6,
            _ => 0
        };
        // childSetVar38ToNumEssencesObtained uses checkTreasureObtained in both games.
        int essenceCount = save.HasTreasure(TreasureId.Essence)
            ? System.Numerics.BitOperations.PopCount(save.ReadField("wEssencesObtained"))
            : 0;
        bool saveChanged = false;
        if (nextStage is >= 0 and <= 9 &&
            essenceCount >= requiredEssences)
        {
            saveChanged |= save.WriteField(
                "wChildStage",
                (byte)nextStage);
            int personality = nextStage switch
            {
                4 => DecideInitialPersonality(
                    save.ReadField("wChildStatus")),
                7 => DecideFinalPersonality(
                    save.ReadField(
                        "wChildPersonality"),
                    save.ReadField("wChildStatus")),
                _ => -1
            };
            if (personality >= 0)
            {
                saveChanged |= save.WriteField(
                    "wChildPersonality",
                    (byte)personality);
            }
        }

        runtime.SetField(
            "wSeedTreeRefilledBitset",
            (byte)(refillBits & ~refillMask));
        if (saveChanged)
            save.CommitInventoryChange();
    }

    internal static void InitializeOnGameStart(OracleSaveData save)
    {
        // bipinBlossomFamilySpawner.s:initializeChildOnGameStart.
        int status = save.ReadField("wChildStatus");
        if (status == 0) return;
        save.WriteField("wChildStage", 5);
        save.WriteField("wNextChildStage", 5);
        save.WriteField("wChildPersonality", (byte)DecideInitialPersonality(status));
    }

    private static int DecideInitialPersonality(int status) =>
        status switch
        {
            >= 0x0b => 0,
            >= 0x06 => 1,
            _ => 2
        };

    private static int DecideFinalPersonality(
        int initialPersonality,
        int status) =>
        initialPersonality switch
        {
            0 when status >= 0x1a => 2,
            0 when status >= 0x15 => 1,
            0 => 0,
            1 when status >= 0x13 => 2,
            1 when status >= 0x0f => 0,
            1 => 3,
            2 when status >= 0x0e => 1,
            2 when status >= 0x0a => 0,
            2 => 3,
            _ => 0
        };
}
